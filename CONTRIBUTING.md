# 参与开发

轻移保留 Raw Accel 上游工程路径，以便继续合并底层更新。桌面扩展集中在 `grapher/CurveEditing` 和 `grapher/Desktop`。

1. 准备 Windows x64、Windows PowerShell 5.1、.NET SDK 与 .NET Framework 4.7.2 引用程序集。
2. 从官方 v1.7.1 发行版准备依赖，或执行 `scripts/get-official.ps1`。
3. 执行 `scripts/build.ps1 -OfficialDirectory C:\path\to\RawAccel`。默认校验/获取固定 Microsoft VC++ 运行库输入、编译、运行离线检查，并在 `artifacts\LightMove-0.6.0` 生成单文件 EXE、`.sha256` 与 `build-info.json`。也可用 `-VcRedistPath` 传入已通过固定大小/SHA-256/版本/Authenticode 校验的文件。
4. 以小而明确的变更提交 PR，说明行为变化和验证结果。默认测试不安装 VC++ 或驱动，不写 HKLM，不启动主程序。

不要提交个人驱动设置、备份、真实输入日志、账户信息、构建产物或已下载的 Microsoft/上游安装器二进制；`artifacts/` 已被忽略。官方驱动与封装库保持原始文件；修改底层驱动不属于当前桌面版本构建流程。

新增或升级第三方依赖时，必须更新 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) 与 `third-party/` 下的来源、改动说明和完整许可；发行包必须随附全部许可。Microsoft Visual C++ Redistributable 使用 Microsoft 许可，不能标成 MIT。

桌面截图工具不可用时，应明确区分离屏渲染与用户实机确认。默认测试不向真实驱动写入；实际写入测试需要明确授权。

详见 [开发指南](docs/DEVELOPMENT.md)、[架构说明](docs/ARCHITECTURE.md) 和 [测试说明](tests/README.md)。
