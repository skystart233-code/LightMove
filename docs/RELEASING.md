# 发布流程

轻移的正式仓库是 [skystart233-code/LightMove](https://github.com/skystart233-code/LightMove)，默认分支为 `main`。迁移完成后，历史仓库 [skystart233-code/rawaccel](https://github.com/skystart233-code/rawaccel) 保留为公开存档，不再作为发布入口。

公开同步前先审阅 README、功能、许可归属与发布资产。任何推送、创建仓库、Release 或归档操作都必须由维护者明确确认；本文件不构成自动发布授权。0.6.0-preview 已完成本地交付构建、验证与发布准备，推送和创建 prerelease 仍待维护者授权。

## 发布前检查

1. 在干净的独立 checkout 中工作，确认 `git status` 无未提交改动。扫描 tracked files 与历史路径，确认没有个人配置、账户数据、密钥、令牌、日志或真实鼠标输入记录。
2. 检查产品文档、issue 模板、workflow 和下载链接指向 `skystart233-code/LightMove`；保留 `RawAccelOfficial/rawaccel`、`0cch/ShakeToFindCursor` 与 `JamesNK/Newtonsoft.Json` 等上游来源链接。README 必须说明这是基于上游的独立仓库，不声称全部原创。
3. 核对 `LICENSE`、`third-party/ShakeToFindCursor/LICENSE`、`third-party/Newtonsoft.Json/LICENSE.md` 三份完整 MIT 文本，[THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md)，以及 [Microsoft VC++ 通知](../third-party/Microsoft.VCRedist/NOTICE.md)。确认 `packaging/build-lightmove.ps1` 会把三份 MIT 文本、Microsoft 通知、`vc-redist.json` 和原始 `VC_redist.x64.exe` 放入发行包。Microsoft 组件不得标成 MIT。
4. 功能发布执行完整构建、离线检查与实机验证；仓库迁移发布**不得重编译已验证二进制**，应复用原 Release 的 EXE，核对字节与 SHA-256 后原样上传。0.6.0-preview 为功能发布，但发布复用已完成验证的本地 EXE，不重新编译或替换其字节；CI 只验证发布 commit 的源码构建与解包检查。保留旧 `v0.5.0-preview` tag 与资产不动。
5. 从准备发布的 tag 用 `git archive` 生成新的源代码 ZIP；不得复用旧 source ZIP。0.6.0 单文件已内嵌全部许可，不再需要 companion 许可 ZIP。
6. 更新 `project.json`、`CHANGELOG.md` 与版本说明。功能发布才提升桌面版本；迁移发布保留原版本号。原始驱动兼容版本不要随桌面版本修改。
7. 发布说明明确：本次是功能发布还是仓库迁移、是否重编译、EXE 的 SHA-256、源码 ZIP 的来源 commit/tag、`SHA256SUMS.txt` 的作用，以及尚未完成的验证范围。

## 发布步骤

1. 审核通过后提交到 `main`，创建版本 tag；0.6.0-preview 使用已准备的发布 commit 与 annotated tag。
2. 确认远端仓库 `skystart233-code/LightMove` 已存在且为 public、非 fork，默认分支为 `main`；推送 `main` 与 tag 时使用 `--atomic`，不使用 force。
3. 确认 tag 指向发布 commit；0.6.0-preview 的 Windows CI 必须对应这个 commit。
4. 创建 prerelease Release，附上：0.6.0 单文件 EXE、同名 `.sha256`、从该 tag 生成的新 source ZIP，以及覆盖 EXE 与 source ZIP 的 `SHA256SUMS.txt`。EXE 已内置三份完整 MIT 文本和 Microsoft 通知；不再依赖 companion 许可 ZIP 补齐。可另附可读许可副本，但不得把 Microsoft 组件标成 MIT。
5. 核对 Release 资产名称、大小与 SHA-256；确认旧 `v0.5.0-preview` tag 与资产仍可访问且未被替换。
6. 等待发布 commit 的 Windows build and checks 完成并确认结论成功，不能把旧 commit 的结果当作本次 CI 通过；成功后才把 draft 发布为 prerelease，并使用 `--latest=false`。
7. 再次核对新仓库 default `main`、public、`isFork=false`、Release 为已发布 prerelease，以及资产完整。

## 边界

Windows 界面包目前无额外代码签名；随附 Raw Accel 驱动保持官方签名，Microsoft 安装程序保持 Microsoft 签名与许可。0.6.0-preview 已完成 85 项安装专项、1,718 项编辑器 / 桌面检查（含前述 85 项，不重复相加）、7 项真实输入窗口生命周期检查、`--extract-only` 文件 / 哈希 / 许可检查，以及 1280×860 模拟引导页检查。未在干净系统执行真实 VC++ / 驱动安装、真实 UAC 取消 / 重试、Microsoft 许可界面、真实 3010 重启后生效或 1638 另一版本场景；等待重启 / 取消等自动测试为替身结果。不能据本机通过宣称已完成所有设备兼容验证，也不能把尚未执行或属于旧 commit 的远端 CI 写成已经通过。
