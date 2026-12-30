<p align="center">
  <img src="doc/assets/lightmove-icon.png" alt="" width="76">
</p>
<h1 align="center">轻移 LightMove</h1>
<p align="center"><strong>手少挪一点，光标多走一点。</strong></p>
<p align="center">Windows 鼠标手感调节工具 · 慢移稳准，轻扫跨屏。</p>
<p align="center">
  <a href="https://github.com/skystart233-code/LightMove/releases/download/v0.7.0-preview/LightMove-0.7.0-preview-windows-x64.exe"><strong>下载 Windows x64 单文件</strong></a>
  &nbsp; · &nbsp; <a href="https://github.com/skystart233-code/LightMove/releases/tag/v0.7.0-preview">0.7.0 预览版与校验值</a>
  &nbsp; · &nbsp; <a href="README.zh-CN.md">使用指南</a>
</p>

从左屏的表格移到右屏的聊天窗口，鼠标已经到了桌沿。把灵敏度调高，跨屏轻松了，回来选一个字却总是划过头。

轻移的灵感来自轨迹球。它保留普通鼠标熟悉的指向方式，也借鉴了轨迹球用小动作走长距离的体验。**慢慢挪，保留落点精度。快速轻扫，让光标走得更远。** 你可以继续用手里这只鼠标，减少大幅来回移动手腕和抬起鼠标重新定位的次数。

![轻移首页，左侧开关和实时红点显示当前倍率，下方可选预设、校准手感或管理应用规则](doc/assets/lightmove-home-07.png)

<p align="center"><sub>0.7.0 预览版实机界面 · 图中红点使用模拟输入演示</sub></p>

## 花 15 秒，试出差别

1. **先选「均衡顺手」。** 慢慢选中一句话里的一个字，再快速扫向屏幕的另一端。
2. **用同样的动作再试一次。** 等倒计时结束，手感会自动还原。留意跨屏需要挪多远，以及减速后能不能点准。
3. **喜欢就保留。** 再点一次预设，选择「保留手感」。之后随时可以用首页大开关对比原速。

| 如果你经常… | 可以先试 | 留意这个动作 |
| --- | --- | --- |
| 选文字、拉参考线、修图 | 精细办公 | 慢移时能否停在细线边缘 |
| 在文档、网页和聊天之间切换 | 均衡顺手 | 快移后能否直接点中小按钮 |
| 用两块屏幕或带鱼屏 | 快速跨屏 | 横扫一次能否减少一次抬鼠标 |
| 已经习惯自己的移动节奏 | 校准我的手感 | 按平时的习惯慢移、快扫，各 6 秒 |

## 一只鼠标，几种用法

**画图时求准，切屏时求快。** 在「按应用切换」中给常用软件选一套手感。软件保持前台约两秒后切换，离开时恢复。找不到指针时，快速来回摇晃鼠标就能短暂放大指针。

**看得见每一次提速。** 红点跟着手速移动。在「高级曲线」里，灰色虚线是当前手感，蓝点是你能拖动的预览。觉得微调太灵敏，就把左侧蓝点拉低一点。想少挪几厘米，就从右侧小幅加速开始。支持网格吸附、撤回、重做和保存个人预设。

**看看今天少挪了多远。** 选填鼠标的硬件 DPI，轻移会估算当天行程，与同样光标位移所需的 1× 行程比较。统计默认关闭，结果只保存在本机。数值是估算，不能用来衡量手腕负担或健康效果。

## 下载与升级

适用于 **Windows 10 / 11 x64**，需要 .NET Framework 4.7.2 或更高版本。[下载 EXE](https://github.com/skystart233-code/LightMove/releases/download/v0.7.0-preview/LightMove-0.7.0-preview-windows-x64.exe) 后直接打开即可。单文件包含 Raw Accel 官方驱动和 Microsoft VC++ x64 运行库，无需另找下载地址。

- **第一次使用**　按引导安装缺少的组件，安装驱动需要管理员授权。请先保存工作，按提示重启。轻移不会自行重启电脑。
- **从旧版升级**　先在托盘退出旧版，再打开新版。首次解包会尝试带入旧版保存的曲线和个人预设。建议先[备份配置](README.zh-CN.md#本地文件)。已经顺手的曲线可以直接沿用。
- **核对下载**　社区预览版启动器未做代码签名。请从本仓库的 [Releases](https://github.com/skystart233-code/LightMove/releases) 下载，对照 SHA256SUMS.txt 检查文件。包内沿用 Raw Accel v1.7.1 签名驱动。

## 想切回来？

| 目的 | 操作 |
| --- | --- |
| 马上结束试用 | 按 Esc 或点「还原」。试用窗口正常运行时，15 秒未确认也会还原 |
| 暂时用 1× | 点首页大开关，或在快捷键可用时按 Ctrl + Alt + F9 |
| 回到升级时的手感 | 点「恢复初始手感」。这会恢复首次记录的基础曲线，并暂停应用规则 |
| 完全退出 | 右键托盘图标选择「退出轻移」。已保存的驱动曲线可能继续生效，如需原速请先切回 1× |

轻移根据移动速度调整光标倍率，不会改写鼠标硬件 DPI。1× 以轻移的输入输出为准，Windows 指针设置仍可能影响最终表现。试用期间请保持程序运行。若进程被强制结束或驱动通信失败，请重新打开并检查手感。

## 开发与验证

0.7 将曲线插值、校准、试用计时、应用规则匹配和行程估算移入 Rust。Windows 界面与托盘继续使用 C# / WinForms，底层沿用 Raw Accel 驱动和封装库。新旧曲线算法的数值对照、单文件解包校验及桌面交互测试都可在 Windows 上复现。

[构建说明](rust/README.md) · [架构](docs/ARCHITECTURE.md) · [验证记录](docs/VALIDATION.md) · [更新记录](CHANGELOG.md) · [反馈问题](https://github.com/skystart233-code/LightMove/issues)

## 致谢与许可

轻移由社区独立维护，基于 [Raw Accel v1.7.1](https://github.com/RawAccelOfficial/rawaccel/releases/tag/v1.7.1) 扩展。感谢上游作者和贡献者。摇晃查找指针功能改编自 [0CCh 的 ShakeToFindCursor](https://github.com/0cch/ShakeToFindCursor)。早期版本保留在[历史仓库](https://github.com/skystart233-code/rawaccel)。

项目采用 [MIT 许可](LICENSE)。Raw Accel、ShakeToFindCursor 和 Newtonsoft.Json 的许可随包提供。Microsoft Visual C++ Redistributable 适用 Microsoft 自身许可。详见[第三方声明与分发要求](THIRD_PARTY_NOTICES.md)。
