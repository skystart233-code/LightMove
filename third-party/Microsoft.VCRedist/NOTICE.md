# Microsoft Visual C++ 2015-2022 Redistributable (x64)

本目录记录 LightMove 0.6.0-preview 离线单文件 EXE 中随附的 Microsoft 组件。该组件不是 MIT 许可，也不属于 LightMove 的 MIT 代码。

| 项目 | 值 |
|---|---|
| 组件 | Microsoft Visual C++ 2015-2022 Redistributable (x64) |
| 文件 | `VC_redist.x64.exe` |
| 版本 | 14.44.35211.0 |
| 大小 | 25,635,768 字节 |
| SHA-256 | `cc0ff0eb1dc3f5188ae6300faef32bf5beeba4bdd6e8e445a9184072096b713b` |
| 固定来源 | https://download.visualstudio.microsoft.com/download/pr/990c720a-46ce-4dc7-87b9-c2eb615d34b9/CC0FF0EB1DC3F5188AE6300FAEF32BF5BEEBA4BDD6E8E445A9184072096B713B/VC_redist.x64.exe |
| Authenticode | Valid · CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US |
| Microsoft 许可与再分发说明 | https://learn.microsoft.com/en-us/cpp/windows/redistributing-visual-cpp-files?view=msvc-170 |

## 分发与安装

- 该安装程序按 Microsoft 的再分发条款随 LightMove 一起提供，**不是** MIT 许可。LightMove 的 MIT 许可只覆盖 LightMove 自己的代码，以及分别标注为 MIT 的 Raw Accel、ShakeToFindCursor 和 Newtonsoft.Json 组件。
- 构建时只下载、校验并嵌入原始安装程序，不修改、不拆分、不替换签名；构建和测试不会执行它。
- 运行时的安装只能由用户在引导页点击主按钮触发。安装程序保留 Microsoft 原版界面、Microsoft 许可文本和 Windows 管理员授权（UAC）交互；LightMove 不绕过、不预先接受许可，也不以 quiet 模式静默安装。
- 安装参数固定为 `/install /norestart`；LightMove 不会自动重启电脑，只会在安装完成后提示用户保存工作并由用户确认是否重启。
- 固定 SHA-256、大小、版本和 Authenticode 校验位于 `packaging/vc-redist.json`、`grapher/Setup/VcRedistInfo.cs` 和构建脚本中；运行时还会再次核对解包后的文件。
