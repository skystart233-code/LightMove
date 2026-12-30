# 轻移 0.7.0-preview Rust 预览版

Rust 核心负责曲线计算、手感校准、应用规则匹配、试用计时和鼠标行程估算。Windows 桌面沿用 WinForms，使用 Raw Accel 官方驱动及原有安装引导。编辑器通过 C ABI 调用 Rust，曲线仍可导出为 Raw Accel 1.7.1 支持的查找表。

## 在 Windows x64 构建

需要 Node.js、x86_64-pc-windows-msvc Rust、Visual Studio C++ 构建工具及 Windows SDK、.NET SDK 和 .NET Framework 4.7.2 引用程序集。从仓库根目录运行以下命令。前两行准备兼容构建依赖和 WinForms 资源，已准备时可跳过。

```powershell
$official = & .\scripts\get-official.ps1
.\scripts\build.ps1 -OfficialDirectory $official
node rust/build.mjs
node rust/check.mjs --timeout
```

- 构建脚本默认复用 `artifacts/LightMove-0.6.0/app` 中的官方依赖和 `artifacts/zh-CN-build` 中的 WinForms 资源。首次准备可沿用仓库的 0.6 构建流程。也可通过 `LIGHTMOVE_PREPARED_APP` 和 `LIGHTMOVE_BUILD_RESOURCES` 指定这两处目录。`LIGHTMOVE_RUSTC` 和 `LIGHTMOVE_DOTNET` 可指定编译器路径。
- 单文件位于 `artifacts/LightMove-0.7.0-preview/LightMove-0.7.0-preview-windows-x64.exe`。`node rust/build.mjs --app-only` 构建 `artifacts/LightMove-0.7.0-preview/app` 中的桌面程序并执行 Rust 单测。
- 预览版的提取目录是 `%LOCALAPPDATA%\Programs\LightMove-Rust`，偏好保存在 `%LOCALAPPDATA%\LightMove`。首次打包运行可从旧版复制已保存配置和预设。Raw Accel 驱动及当前生效曲线由 Windows 共享。要实际切换曲线，请先退出正在运行的轻移。
- `node rust/check.mjs` 只提取软件包，核对 Rust DLL、应用程序、驱动、VC++ 运行库与许可文件的 SHA-256，再运行 Rust 和原有 C# 曲线算法的数值对照。检查后在单文件旁生成 `.sha256`。
- `--home` 在本次提取的目录中另外运行首页测试，使用内存驱动回调。`--timeout` 同时执行15 秒超时回滚和两轮校准测试。HomeAcceptance 使用实际提取的程序与依赖作为编译和运行输入。检查生成的截图和测试数据留在 `artifacts/LightMove-0.7.0-preview/extract-check-*`。
- Rust 核心也可独立用 `cargo test --manifest-path rust/Cargo.toml --offline` 测试。

## 核心接口

Windows x64 使用 `extern "C"`。控制点数组交错存放速度与倍率，长度为控制点数的两倍。输入与输出指针由调用方提供且需要正确对齐，在调用期间保持对应范围可读或可写。函数只在成功时写出结果。

| 函数 | 参数与返回 |
| --- | --- |
| `lm_calibrate` | 慢移和快扫的正速度样本，单位为驱动计数每毫秒。单组至少 12 个、至多 65,536 个样本。过滤非数、非正值及大于 1000 的项，按分位数计算 6 个点。强度 0、1、2 的末端倍率为 1.5、1.8、2.2。输出 12 个 `f64`。状态 0 成功，1 样本不足，2 速度差异不足，3 参数无效。 |
| `lm_preset` | 同样的三个强度，生成六个固定速度点。输出 12 个 `f64`，返回 0 或 3。 |
| `lm_is_neutral` | 2–12 个控制点。全部倍率接近 1 时返回 1，其余有效曲线返回 0，参数无效返回 -1。 |
| `lm_evaluate` | 原版 `CurveModel.Evaluate` 的 Hermite 曲线插值。非法坐标或速度返回 NaN。 |
| `lm_export` | 原版 `CurveModel.Export`。以点对数为容量单位，最多输出 128 对。返回点数，参数无效返回 -1，容量不足返回 -2。 |
| `lm_sample` | 原版 `CurveModel.ExportedValue`，在导出表内部线性采样。非法坐标或速度返回 NaN。 |
| `lm_distance` | 输入输出计数向量长度、倍率与 100–64000 的鼠标 DPI，输出实际行程估计和相对原速的估计差值，单位为米。返回 0 或 3。 |
| `lm_trial_remaining` | 使用同一单调时钟的两个毫秒值。试用限时 15 秒，到期或时钟回退返回 0。 |
| `lm_match_app` | Windows 应用文件名和多行「名称=编号」规则，两组 UTF-16 缓冲区及各自长度。规则编号 0–2 对应预设，3 对应原速。返回编号或 -1。 |

校准输入由现有 Raw Input 回调转送，使用同一套红点速度反查估计。行程统计根据用户输入的 DPI 和生效倍率估算，原始鼠标移动记录不保存。试用超时由桌面进程执行，真实驱动安装、应用兼容性和强制结束进程时的恢复仍需实机验证。
