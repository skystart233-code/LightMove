# 开发指南

## 目录

| 目录 / 文件 | 用途 |
|---|---|
| `grapher/CurveEditing/` | 白色曲线工作台、实时标记、吸附、撤回、现代窗口组件、安装引导 |
| `grapher/Setup/` | VC++ / 驱动检测、安装协调、固定哈希与提权启动桥 |
| `grapher/Desktop/` | 偏好、托盘生命周期、单实例恢复、摇晃识别和原生指针恢复 |
| `grapher/Models/` | 继承上游的数据与设备层；扩展驱动事务及独立输入接收器 |
| `packaging/` | EXE 启动器、`vc-redist.json` 固定清单及单文件打包脚本 |
| `scripts/` | 官方依赖准备、构建、测试入口 |
| `tests/` | 曲线、界面、启动设置及输入生命周期检查 |
| `doc/assets/` | 图标、界面图和明确标注的模拟演示 |
| `docs/` | 项目开发、架构、发布及来源说明 |
| `third-party/` | 复用组件的固定来源版本、改动说明及完整许可；Microsoft 组件只放通知，不标 MIT |
| `THIRD_PARTY_NOTICES.md` | 第三方组件清单、许可与分发要求 |
| `.github/workflows/` | Windows 构建检查；不自动公开发布 |
| `artifacts/` | 忽略版本控制的构建输出 |
| `driver/`、`wrapper/`、`installer/` 等 | 上游原有源码，保留相对路径 |
| `project.json` | 桌面版本、口号、平台与上游依赖版本 |

## 0.7 构建

需要 Windows x64、Node.js、Rust MSVC、Visual Studio C++ 工具及 .NET 构建环境。先用下面两条 PowerShell 命令准备上游依赖和兼容构建，再执行 `node rust/build.mjs` 和 `node rust/check.mjs --timeout`。发布文件在 `artifacts/LightMove-0.7.0-preview/`。详见 [Rust 说明](../rust/README.md)。

### 兼容构建与依赖准备

```powershell
$official = & .\scripts\get-official.ps1
.\scripts\build.ps1 -OfficialDirectory $official
```

也可将已解压的官方目录直接传入。默认生成 `artifacts/LightMove-0.6.0/LightMove-0.6.0-preview-windows-x64.exe`、`.sha256` 与 `build-info.json`。首次构建会从 `packaging/vc-redist.json` 的固定 Microsoft URL 获取 VC++ 运行库到 `artifacts/prerequisites`，并校验大小、SHA-256、版本和 Authenticode；也可传 `-VcRedistPath` 使用已通过同一组校验的本地文件。构建只读取/嵌入原始安装程序，不执行它。

`scripts/vc-redist-common.ps1` 负责固定清单校验；`grapher/Setup/VcRedistInfo.cs` 必须与清单一致，否则构建失败。底层驱动版本与官方封装兼容检测保持上游 v1.7.1；桌面包版本独立记录在 `project.json`，发行版使用 `version`，兼容构建使用 `legacyVersion`。

新增或升级第三方组件时，必须更新 `THIRD_PARTY_NOTICES.md`、`third-party/` 下的来源与完整许可，并确认 `packaging/build-lightmove.ps1` 会把全部许可带入发行包。发行包缺少任一许可时不得发布。

## 安装引导

启动器本身只引用 .NET Framework / WinForms，不加载 mixed-mode wrapper。它先把内置负载解包到 `%LocalAppData%\Programs\LightMove-Rust\preview-<hash>`，核对随附 VC++ 安装程序，然后：

1. 通过 `VcRuntimeProbe` 读取 64/32 注册表视图；同版本或更新版本就绪，旧版本进入安装，缺失/坏值保守处理。
2. 需要时由 `SystemSetupRunner` 把固定哈希的 Microsoft 安装程序复制到当前用户私有临时目录，重新核对后以 `/install /norestart` 启动；安装结束前保持读共享锁，保留 Microsoft GUI、许可与 UAC。
3. 运行环境通过后，才启动驱动的官方安装器（由同一 EXE 的 `--install-driver-helper` 提权入口执行），继续核对官方驱动哈希和 SCM 运行状态。驱动文件与筛选器存在但服务未运行时属于「已安装、等待重启」，不是可启动状态。
4. 任一步取消/失败可重试；0 只有复核就绪才算成功，3010 立即进入重启提示且不继续驱动，1638 复核已装版本；驱动新装后提示重启，不自动重启。
5. 等待重启状态写入应用目录的 `setup-pending-restart.json`，绑定当前 Windows 启动标识（WMI LastBootUpTime，失败时用启动时长回退）。同一启动周期内重新打开仍阻止启动且不重复安装；启动标识变化后清除并重新检测。
6. 环境全部就绪时才启动 `LightMove.exe`。`--extract-only` 只解包并核对，不安装、不启动、不写 LocalAppData；`--prepare-only` 保持原有准备路径语义。

所有路径与参数固定在代码中；不从 JSON、命令行或用户输入接受任意可执行文件。`SetupCoordinator` 通过 `ISetupRunner` / 注册表读取接口注入测试替身。

## 运行

`app/rawaccel.exe` 默认打开现代工作台。`--legacy` 保留上游中文界面入口；发行 EXE 不需要这个参数。`--background` 仅在启动设置允许时收进托盘。已有实例时再次运行会唤回原窗口；后台重复运行不弹窗。

`app/LightMove.CursorGuard.exe` 使用同一编译内容的专用恢复入口，由主程序管理，不应单独启动。它不进入驱动后端；父进程退出或心跳超时后负责还原指针。

## 验证边界

默认检查使用驱动默认数据或回调，不改变真实驱动配置。另有 Windows 运行项和托盘行为的替身检查；没有为了测试修改用户真正的开机启动项。真实输入跟随、托盘菜单和登录后启动应在 Windows 桌面验收。当前机器尚未通过一次真实注销 / 重启验证自动启动。

`--setup-only` 运行安装协调、版本判断、顺序、重复点击和坏哈希拒绝测试；这些测试使用替身，不运行 VC / 驱动安装器，不写 HKLM，不启动主程序。`--render-setup` 只渲染模拟引导页。真实干净系统上的 VC / 驱动安装、UAC 取消、Microsoft 许可界面和重启后驱动生效尚未验证；本次交付没有执行真实安装。不要声称缺少 .NET Framework 的精简系统也能仅靠本 EXE 离线运行。

CI 配置已提供；只有推送到 GitHub 后才会执行。不得把尚未执行的远端 CI 写成已经通过。CI 只构建检查，不发布 Release。

`tests/run-curve-editor-tests.ps1 -BuildDirectory <app目录> -TestArguments --cursor-locator-only` 可单独运行指针检查，不修改系统指针。显式运行 `CurveEditorTests.exe --live-native-cursor` 会短暂替换真实系统指针并验证恢复，执行前应退出其他轻移实例；此模式不写驱动配置，不属于默认 CI。
