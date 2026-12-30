
use super::*;
use std::ptr::{null, null_mut};

fn close(left: f64, right: f64) {
    assert!((left - right).abs() < 1e-11, "{left} != {right}");
}

#[test]
fn presets_keep_the_existing_control_points() {
    for (strength, limit) in [1.5, 1.8, 2.2].into_iter().enumerate() {
        let mut xy = [0.0; 12];
        assert_eq!(unsafe { lm_preset(strength as i32, xy.as_mut_ptr()) }, 0);
        assert_eq!([xy[0], xy[2], xy[4], xy[6], xy[8], xy[10]], [0.0, 3.0, 10.0, 20.0, 40.0, 60.0]);
        assert_eq!(&xy[..4], &[0.0, 1.0, 3.0, 1.0]);
        close(xy[5], 1.0 + (limit - 1.0) * 0.25);
        close(xy[7], 1.0 + (limit - 1.0) * 0.58);
        close(xy[9], 1.0 + (limit - 1.0) * 0.90);
        assert_eq!(xy[11], limit);
    }
}

#[test]
fn calibration_uses_robust_speed_percentiles() {
    let mut slow = vec![4.0; 30];
    let mut fast = vec![25.0; 30];
    slow.extend([f64::NAN, f64::INFINITY, -2.0, 0.0, 888.0, 2000.0]);
    fast.extend([f64::NAN, 1.0, 80.0, 1500.0]);
    for (strength, gain) in [1.5, 1.8, 2.2].into_iter().enumerate() {
        let mut xy = [0.0; 12];
        assert_eq!(unsafe { lm_calibrate(slow.as_ptr(), slow.len() as i32, fast.as_ptr(), fast.len() as i32, strength as i32, xy.as_mut_ptr()) }, 0);
        assert_eq!(&xy[..4], &[0.0, 1.0, 4.0, 1.0]);
        close(xy[10], 27.5);
        assert_eq!(xy[11], gain);
        let curve = Curve::from_coordinates(&xy).unwrap();
        for pair in curve.points().windows(2) {
            assert!(pair[1].x - pair[0].x >= GAP);
            assert!(pair[1].y >= pair[0].y);
        }
    }
}

#[test]
fn calibration_rejects_missing_or_similar_samples() {
    let enough = [6.0; 12];
    let different = [6.25; 12];
    let mut xy = [-1.0; 12];
    assert_eq!(unsafe { lm_calibrate(null(), 0, enough.as_ptr(), 12, 1, xy.as_mut_ptr()) }, 1);
    assert_eq!(unsafe { lm_calibrate(enough.as_ptr(), 12, different.as_ptr(), 12, 1, xy.as_mut_ptr()) }, 2);
    assert_eq!(unsafe { lm_calibrate(null(), 12, different.as_ptr(), 12, 1, xy.as_mut_ptr()) }, 3);
    assert_eq!(unsafe { lm_calibrate(enough.as_ptr(), 12, different.as_ptr(), 12, 3, xy.as_mut_ptr()) }, 3);
    assert_eq!(xy, [-1.0; 12]);
}

#[test]
fn calibration_respects_legacy_point_spacing_at_the_speed_limits() {
    for (slow, fast) in [(0.001, 1.5), (1.0, 2.0), (453.0, 1000.0)] {
        let coordinates = calibration(&[slow; 20], &[fast; 20], 2.2).unwrap();
        let curve = Curve::from_coordinates(&coordinates).unwrap();
        assert!(curve.last().x <= 1000.0);
        assert!(curve.points().windows(2).all(|pair| pair[1].x - pair[0].x >= GAP));
    }
}

#[test]
fn interpolation_matches_flat_endpoints_and_legacy_weighted_tangent() {
    let curve = Curve::from_coordinates(&[0.0, 1.0, 2.0, 2.0, 6.0, 4.0, 8.0, 3.0]).unwrap();
    close(curve.evaluate(-1.0), 1.0);
    close(curve.evaluate(1.0), 1.375);
    close(curve.evaluate(4.0), 3.25);
    close(curve.evaluate(7.0), 3.5);
    close(curve.evaluate(10.0), 3.0);
    let uneven = Curve::from_coordinates(&[0.0, 1.0, 2.0, 2.0, 6.0, 6.0]).unwrap();
    close(uneven.evaluate(1.0), 1.5 - 9.0 / 56.0);
}

#[test]
fn lookup_export_keeps_legacy_sampling_and_flat_sentinel() {
    for control_count in 2..=12 {
        let xy: Vec<_> = (0..control_count).flat_map(|i| [i as f64 * 4.0, 1.0 + 0.4 * i as f64]).collect();
        let curve = Curve::from_coordinates(&xy).unwrap();
        let mut lut = [0.0; 128 * 2];
        let pairs = unsafe { lm_export(xy.as_ptr(), control_count, lut.as_mut_ptr(), 128) };
        assert!((1..=128).contains(&pairs));
        assert_eq!(pairs as usize, curve.export_count());
        let last = &lut[2 * (pairs as usize - 2)..2 * pairs as usize];
        close(lut[0], 0.001);
        assert_eq!(last[0], curve.last().x);
        assert_eq!(last[1], last[3]);
        assert!(last[2] > last[0]);
        for pair in lut[..pairs as usize * 2].chunks_exact(2) {
            close(unsafe { lm_sample(xy.as_ptr(), control_count, pair[0]) }, pair[1]);
        }
        let midpoint = (lut[0] + lut[2]) / 2.0;
        close(unsafe { lm_sample(xy.as_ptr(), control_count, midpoint) }, (lut[1] + lut[3]) / 2.0);
    }
}

#[test]
fn curve_buffers_reject_invalid_ranges_before_writing() {
    let xy = [0.0, 1.0, 1.0, 1.0];
    let near = [0.0, 1.0, 1.0, 1.000_000_01];
    let flat = [0.0, 2.0, 1.0, 2.0];
    let bad = [0.0, 1.0, 0.01, 1.0];
    let mut lut = [-1.0; 4];
    unsafe {
        assert_eq!(lm_is_neutral(xy.as_ptr(), 2), 1);
        assert_eq!(lm_is_neutral(near.as_ptr(), 2), 1);
        assert_eq!(lm_is_neutral(flat.as_ptr(), 2), 0);
        assert_eq!(lm_is_neutral(bad.as_ptr(), 2), -1);
        assert_eq!(lm_export(null(), 2, lut.as_mut_ptr(), 2), -1);
        assert_eq!(lm_export(xy.as_ptr(), 2, null_mut(), 2), -1);
        assert_eq!(lm_export(xy.as_ptr(), 2, lut.as_mut_ptr(), 2), -2);
        assert!(lm_evaluate(xy.as_ptr(), 2, f64::NAN).is_nan());
        assert!(lm_sample(xy.as_ptr(), i32::MAX, 1.0).is_nan());
    }
    assert_eq!(lut, [-1.0; 4]);
}

#[test]
fn distance_uses_output_counts_and_handles_negative_savings() {
    let mut estimate = [0.0; 2];
    unsafe {
        assert_eq!(lm_distance(1600.0, 2.0, 800, estimate.as_mut_ptr()), 0);
        close(estimate[0], 0.0254);
        close(estimate[1], 0.0254);
        assert_eq!(lm_distance(800.0, 0.5, 800, estimate.as_mut_ptr()), 0);
        close(estimate[0], 0.0508);
        close(estimate[1], -0.0254);
        assert_eq!(lm_distance(0.0, 1.0, 100, estimate.as_mut_ptr()), 0);
        assert_eq!(estimate, [0.0; 2]);
        assert_eq!(lm_distance(1.0, 0.0, 800, estimate.as_mut_ptr()), 3);
        assert_eq!(lm_distance(1.0, 1.0, 99, estimate.as_mut_ptr()), 3);
        assert_eq!(lm_distance(f64::MAX, f64::MIN_POSITIVE, 800, estimate.as_mut_ptr()), 3);
        assert_eq!(estimate, [0.0; 2]);
    }
}

#[test]
fn trial_expires_after_fifteen_seconds_or_clock_rollback() {
    for (elapsed, remaining) in [(0, 15), (999, 15), (1000, 14), (14_999, 1), (15_000, 0), (-1, 0)] {
        assert_eq!(lm_trial_remaining(100, 100 + elapsed), remaining);
    }
    assert_eq!(lm_trial_remaining(i64::MIN, i64::MAX), 0);
}

#[test]
fn app_rules_accept_unicode_and_validate_the_whole_set() {
    assert_eq!(match_app("Rhino.EXE", "rhino=0\r\n设计软件.exe=2\n"), 0);
    assert_eq!(match_app("设计软件", "rhino=0\r\n设计软件.exe=2\n"), 2);
    assert_eq!(match_app("demo", "Other=0"), -1);
    for bad in ["Rhino=1\nrhino.exe=2", "rhino=1\nother=?", "rhino=4", "rhino=1\n=3",
        "rhino=1\nbad/path.exe=0", "rhino=1\nC:\\Apps\\other.exe=2", "rhino=1\n.exe=2",
        "rhino=1\n..\r.exe=3", "rhino=1\nprefix.exe="] {
        assert_eq!(match_app("rhino", bad), -1, "{bad}");
    }
    let name: Vec<u16> = "画图.exe".encode_utf16().collect();
    let rules: Vec<u16> = "画图=3".encode_utf16().collect();
    unsafe {
        assert_eq!(lm_match_app(name.as_ptr(), name.len() as i32, rules.as_ptr(), rules.len() as i32), 3);
        assert_eq!(lm_match_app([0xD800].as_ptr(), 1, rules.as_ptr(), rules.len() as i32), -1);
        assert_eq!(lm_match_app(name.as_ptr(), name.len() as i32, null(), 0), -1);
    }
}
