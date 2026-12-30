//! LightMove curve and calibration core.
//!
//! Public entry points use a C ABI for the Windows desktop host. See README.md
//! for the units, return codes, and pointer requirements.

#![deny(unsafe_op_in_unsafe_fn)]

use std::{collections::HashSet, mem::align_of, slice};

const MAX_POINTS: usize = 12;
const GAP: f64 = 0.25;
const MAX_SPEED: f64 = 10_000.0;
const MAX_CALIBRATION_SPEED: f64 = 1_000.0;
const MAX_SAMPLES: i32 = 65_536;
const MIN_SAMPLES: usize = 12;

#[derive(Clone, Copy, Debug, Default)]
struct Point {
    x: f64,
    y: f64,
}

struct Curve {
    points: [Point; MAX_POINTS],
    tangents: [f64; MAX_POINTS],
    count: usize,
}

impl Curve {
    fn from_coordinates(xy: &[f64]) -> Option<Self> {
        if xy.len() < 4 || xy.len() > MAX_POINTS * 2 || xy.len() % 2 != 0 || xy[0] != 0.0 {
            return None;
        }
        let count = xy.len() / 2;
        let mut points = [Point::default(); MAX_POINTS];
        let mut slopes = [0.0; MAX_POINTS - 1];
        let mut widths = [0.0; MAX_POINTS - 1];
        for (i, pair) in xy.chunks_exact(2).enumerate() {
            let (x, y) = (pair[0], pair[1]);
            if !(0.0..=MAX_SPEED).contains(&x) || !(0.1..=16.0).contains(&y) {
                return None;
            }
            points[i] = Point { x, y };
            if i > 0 {
                let width = x - points[i - 1].x;
                if width < GAP {
                    return None;
                }
                widths[i - 1] = width;
                slopes[i - 1] = (y - points[i - 1].y) / width;
            }
        }
        let mut tangents = [0.0; MAX_POINTS];
        for i in 1..count - 1 {
            // The weighted harmonic mean preserves shape on each segment.
            // Leave the endpoint tangents and local extrema flat.
            if slopes[i - 1] * slopes[i] > 0.0 {
                let w1 = 2.0 * widths[i] + widths[i - 1];
                let w2 = widths[i] + 2.0 * widths[i - 1];
                tangents[i] = (w1 + w2) / (w1 / slopes[i - 1] + w2 / slopes[i]);
            }
        }
        Some(Self { points, tangents, count })
    }

    fn points(&self) -> &[Point] {
        &self.points[..self.count]
    }

    fn last(&self) -> Point {
        self.points[self.count - 1]
    }

    fn evaluate(&self, speed: f64) -> f64 {
        if speed <= 0.0 {
            return self.points[0].y;
        }
        if speed >= self.last().x {
            return self.last().y;
        }
        let next = self.points().partition_point(|point| point.x < speed);
        let left = self.points[next - 1];
        let right = self.points[next];
        let width = right.x - left.x;
        let u = (speed - left.x) / width;
        let u2 = u * u;
        let u3 = u2 * u;
        (2.0 * u3 - 3.0 * u2 + 1.0) * left.y
            + (u3 - 2.0 * u2 + u) * width * self.tangents[next - 1]
            + (-2.0 * u3 + 3.0 * u2) * right.y
            + (u3 - u2) * width * self.tangents[next]
    }

    fn subdivisions(&self) -> usize {
        // Signed Raw Accel 1.7.1 wrapper requires at most 128 pairs.
        (126 / (self.count - 1)).min(16)
    }

    fn export_count(&self) -> usize {
        (self.count - 1) * self.subdivisions() + 2
    }

    fn export(&self) -> impl Iterator<Item = Point> + '_ {
        let subdivisions = self.subdivisions();
        let last = self.last();
        self.points()
            .windows(2)
            .flat_map(move |pair| {
                (0..subdivisions).map(move |i| {
                    let x = (pair[0].x + (pair[1].x - pair[0].x) * i as f64 / subdivisions as f64)
                        .max(0.001);
                    Point { x, y: self.evaluate(x) }
                })
            })
            .chain([last, Point { x: last.x + (last.x * 0.05).max(1.0), y: last.y }])
    }

    fn exported_value(&self, speed: f64) -> f64 {
        let mut points = self.export();
        let mut previous = points.next().expect("curve contains at least two points");
        if speed <= previous.x {
            return previous.y;
        }
        if speed >= self.last().x {
            return self.last().y;
        }
        for current in points {
            if speed <= current.x {
                let fraction = (speed - previous.x) / (current.x - previous.x);
                return previous.y + fraction * (current.y - previous.y);
            }
            previous = current;
        }
        previous.y
    }
}

fn max_gain(strength: i32) -> Option<f64> {
    [1.5, 1.8, 2.2].get(usize::try_from(strength).ok()?).copied()
}

fn curve_coordinates(speeds: [f64; 6], gain: f64) -> [f64; 12] {
    let range = gain - 1.0;
    [
        speeds[0], 1.0, speeds[1], 1.0,
        speeds[2], 1.0 + range * 0.25, speeds[3], 1.0 + range * 0.58,
        speeds[4], 1.0 + range * 0.90, speeds[5], gain,
    ]
}

fn quantile(sorted: &[f64], quantile: f64) -> f64 {
    let index = (sorted.len() - 1) as f64 * quantile;
    let low = index as usize;
    let high = index.ceil() as usize;
    sorted[low] + (sorted[high] - sorted[low]) * (index - low as f64)
}

fn sorted_speeds(samples: &[f64]) -> Vec<f64> {
    let mut result: Vec<_> = samples
        .iter()
        .copied()
        .filter(|speed| (0.0..=MAX_CALIBRATION_SPEED).contains(speed) && *speed > 0.0)
        .collect();
    result.sort_unstable_by(f64::total_cmp);
    result
}

fn calibration(slow: &[f64], fast: &[f64], gain: f64) -> Result<[f64; 12], i32> {
    let slow = sorted_speeds(slow);
    let fast = sorted_speeds(fast);
    if slow.len() < MIN_SAMPLES || fast.len() < MIN_SAMPLES {
        return Err(1);
    }
    // Percentiles limit the influence of the fastest stray motions and slow entries
    // when starting or ending a sweep. Keep the first segment at a gain of 1.
    let plateau = quantile(&slow, 0.85).max(GAP);
    let fast_midpoint = quantile(&fast, 0.55);
    if fast_midpoint < (plateau * 1.45).max(plateau + GAP * 4.0) {
        return Err(2);
    }
    let top = (quantile(&fast, 0.88) * 1.1)
        .max(fast_midpoint + GAP * 2.0)
        .min(MAX_CALIBRATION_SPEED);
    let middle = fast_midpoint.min(top - GAP * 2.0);
    if middle < plateau + GAP * 2.0 {
        return Err(2);
    }
    let rising = (plateau + (middle - plateau) * 0.45).clamp(plateau + GAP, middle - GAP);
    let fast_rise = middle + (top - middle) * 0.5;
    let coordinates = curve_coordinates([0.0, plateau, rising, middle, fast_rise, top], gain);
    // Minimize cancellation around the exact spacing limit. An extreme sample
    // set that fails the existing desktop model validation can be sampled again.
    Curve::from_coordinates(&coordinates).ok_or(2)?;
    Ok(coordinates)
}

fn exe_key(name: &str) -> Option<String> {
    let name = name.trim();
    if name.is_empty()
        || name.len() > 1024
        || name.starts_with('.')
        || name.ends_with('.')
        || name.chars().any(|c| c.is_control() || r#"\/:*?"<>|="#.contains(c))
    {
        return None;
    }
    let normalized = name.to_lowercase();
    let base = normalized.strip_suffix(".exe").unwrap_or(&normalized);
    if base.is_empty() || base.ends_with('.') || base.ends_with(char::is_whitespace) {
        return None;
    }
    Some(base.to_owned())
}

fn match_app(name: &str, rules: &str) -> i32 {
    let Some(wanted) = exe_key(name) else { return -1 };
    let mut seen = HashSet::new();
    let mut matched = -1;
    for line in rules.lines() {
        let line = line.trim();
        if line.is_empty() {
            continue;
        }
        let Some((name, value)) = line.split_once('=') else { return -1 };
        let Some(key) = exe_key(name) else { return -1 };
        if !seen.insert(key.clone()) {
            return -1;
        }
        let profile = match value.trim() {
            "0" => 0, "1" => 1, "2" => 2, "3" => 3,
            _ => return -1,
        };
        if key == wanted {
            matched = profile;
        }
    }
    matched
}

fn aligned<T>(pointer: *const T) -> bool {
    !pointer.is_null() && (pointer as usize) % align_of::<T>() == 0
}

// The caller must keep the pointer readable for count elements throughout the call.
// Null for zero-length buffers is allowed. Alignment and length validation do not
// establish whether native memory is readable.
unsafe fn checked_slice<'a, T>(ptr: *const T, count: i32, max: i32) -> Option<&'a [T]> {
    if !(0..=max).contains(&count) {
        return None;
    }
    if count == 0 {
        return Some(&[]);
    }
    if !aligned(ptr) {
        return None;
    }
    Some(unsafe { slice::from_raw_parts(ptr, count as usize) })
}

unsafe fn read_curve(xy: *const f64, n: i32) -> Option<Curve> {
    if !(2..=MAX_POINTS as i32).contains(&n) {
        return None;
    }
    let xy = unsafe { checked_slice(xy, n * 2, MAX_POINTS as i32 * 2) }?;
    Curve::from_coordinates(xy)
}

/// # Safety
/// The sample buffers must be readable for their declared lengths and out must
/// be writable for 12 doubles on success.
#[no_mangle]
pub unsafe extern "C" fn lm_calibrate(
    slow: *const f64,
    ns: i32,
    fast: *const f64,
    nf: i32,
    strength: i32,
    out: *mut f64,
) -> i32 {
    let Some(gain) = max_gain(strength) else { return 3 };
    if !aligned(out) {
        return 3;
    }
    let Some(slow) = (unsafe { checked_slice(slow, ns, MAX_SAMPLES) }) else { return 3 };
    let Some(fast) = (unsafe { checked_slice(fast, nf, MAX_SAMPLES) }) else { return 3 };
    match calibration(slow, fast, gain) {
        Ok(xy) => {
            unsafe { out.copy_from_nonoverlapping(xy.as_ptr(), xy.len()) };
            0
        }
        Err(status) => status,
    }
}

/// # Safety
/// out must be writable for 12 doubles on success.
#[no_mangle]
pub unsafe extern "C" fn lm_preset(strength: i32, out: *mut f64) -> i32 {
    let Some(gain) = max_gain(strength) else { return 3 };
    if !aligned(out) {
        return 3;
    }
    let xy = curve_coordinates([0.0, 3.0, 10.0, 20.0, 40.0, 60.0], gain);
    unsafe { out.copy_from_nonoverlapping(xy.as_ptr(), xy.len()) };
    0
}

/// # Safety
/// xy must be readable for 2 * n doubles.
#[no_mangle]
pub unsafe extern "C" fn lm_is_neutral(xy: *const f64, n: i32) -> i32 {
    let Some(curve) = (unsafe { read_curve(xy, n) }) else { return -1 };
    i32::from(curve.points().iter().all(|point| (point.y - 1.0).abs() <= 1e-6))
}

/// # Safety
/// out must be writable for two doubles on success.
#[no_mangle]
pub unsafe extern "C" fn lm_distance(counts: f64, gain: f64, dpi: i32, out: *mut f64) -> i32 {
    if !counts.is_finite() || counts < 0.0 || !gain.is_finite() || gain <= 0.0
        || !(100..=64_000).contains(&dpi) || !aligned(out)
    {
        return 3;
    }
    let at_one = counts * (0.0254 / f64::from(dpi));
    let moved = at_one / gain;
    if !moved.is_finite() {
        return 3;
    }
    let result = [moved, at_one - moved];
    unsafe { out.copy_from_nonoverlapping(result.as_ptr(), result.len()) };
    0
}

#[no_mangle]
pub extern "C" fn lm_trial_remaining(start_ms: i64, now_ms: i64) -> i32 {
    match now_ms.checked_sub(start_ms) {
        Some(elapsed) if (0..15_000).contains(&elapsed) => ((15_999 - elapsed) / 1000) as i32,
        _ => 0,
    }
}

/// # Safety
/// name and rules must be readable for their declared lengths in UTF-16 units.
#[no_mangle]
pub unsafe extern "C" fn lm_match_app(
    name: *const u16,
    len: i32,
    rules: *const u16,
    rules_len: i32,
) -> i32 {
    let Some(name) = (unsafe { checked_slice(name, len, 1024) }) else { return -1 };
    let Some(rules) = (unsafe { checked_slice(rules, rules_len, 65_536) }) else { return -1 };
    let (Ok(name), Ok(rules)) = (String::from_utf16(name), String::from_utf16(rules)) else { return -1 };
    match_app(&name, &rules)
}

/// # Safety
/// xy must be readable for 2 * n doubles, and out must be writable for
/// 2 * capacity doubles if a result is written. capacity counts pairs.
#[no_mangle]
pub unsafe extern "C" fn lm_export(
    xy: *const f64,
    n: i32,
    out: *mut f64,
    capacity: i32,
) -> i32 {
    let Some(curve) = (unsafe { read_curve(xy, n) }) else { return -1 };
    if capacity < 0 || !aligned(out) {
        return -1;
    }
    let len = curve.export_count();
    if (capacity as usize) < len {
        return -2;
    }
    for (i, point) in curve.export().enumerate() {
        unsafe {
            out.add(2 * i).write(point.x);
            out.add(2 * i + 1).write(point.y);
        }
    }
    len as i32
}

/// # Safety
/// xy must be readable for 2 * n doubles.
#[no_mangle]
pub unsafe extern "C" fn lm_sample(xy: *const f64, n: i32, speed: f64) -> f64 {
    if !speed.is_finite() {
        return f64::NAN;
    }
    unsafe { read_curve(xy, n) }.map_or(f64::NAN, |curve| curve.exported_value(speed))
}

/// # Safety
/// xy must be readable for 2 * n doubles.
#[no_mangle]
pub unsafe extern "C" fn lm_evaluate(xy: *const f64, n: i32, speed: f64) -> f64 {
    if !speed.is_finite() {
        return f64::NAN;
    }
    unsafe { read_curve(xy, n) }.map_or(f64::NAN, |curve| curve.evaluate(speed))
}

#[cfg(test)]
mod tests;
