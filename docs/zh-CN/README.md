[English](../../README.md) | [简体中文](README.md)

# iStart

| 平台 | 独立预览版本 | 下载 |
| --- | --- | --- |
| [苹果电脑版](MACOS.md) · macOS 13 及以上，Apple 芯片和 Intel | [Mac 0.1.0-preview.1](https://github.com/morrowfactory/istart/releases/tag/mac-v0.1.0-preview.1) | [Mac 通用 DMG](https://github.com/morrowfactory/istart/releases/download/mac-v0.1.0-preview.1/iStart-Mac-0.1.0-preview.1-universal.dmg) |
| Windows 10/11 · x64 | [Windows 0.2.0-preview.36](https://github.com/morrowfactory/istart/releases/tag/v0.2.0-preview.36) | [Windows 安装包](https://github.com/morrowfactory/istart/releases/download/v0.2.0-preview.36/iStart-Setup-0.2.0-preview.36.exe) |

## iStart Windows 版

把常用软件、最近文件、文件夹和网站集中到一个紧凑的 Windows 个人开始菜单，让桌面更清爽。

**0.2.0-preview.36 预览版**

在「我的软件」中单击图标或列表行即可打开软件。本版修复了记事本等商店应用可能无法打开的问题，「我的电脑」也采用相同的 Windows 系统调用。Windows 拒绝启动时，iStart 会提示原因，启动次数保持不变。安装包包含离线运行环境和中英文资源。详见[安装包优化](PACKAGE_SIZE.md)。

界面默认跟随 Windows 显示语言，可手动选择简体中文或 English，立即应用并保存。中文系统使用简体中文，英文及暂未支持的系统语言使用英文。主菜单、设置、截屏和升级页提供中英文；软件名、文件名、网址及发布说明保持原文。详见[语言说明与验证](LOCALIZATION.md)。

[下载 Windows x64 安装包](https://github.com/morrowfactory/istart/releases/download/v0.2.0-preview.36/iStart-Setup-0.2.0-preview.36.exe) · [版本与校验文件](https://github.com/morrowfactory/istart/releases/tag/v0.2.0-preview.36) · [所有版本](https://github.com/morrowfactory/istart/releases)

| Windows 11 Fluent | Google |
| --- | --- |
| ![顶部导航的我的电脑](../prototypes/computer-windows-zh-CN.png) | ![侧边导航的我的电脑](../prototypes/computer-google-zh-CN.png) |

## 快速上手

- **打开和收起**　单击任务栏 iStart 图标打开或恢复菜单，再点一次或按 Esc 收起。在设置中启用接管后，也可以使用 Win 键和开始按钮。接管暂停时，点菜单底部的 **+** 重试。详见[接入与恢复](RESIDENT_VALIDATION.md)。
- **查找软件**　打开后直接输入软件名或程序路径。搜索先匹配本机软件列表，再取前 30 项。悬停图标可分别查看 Windows 切换计数与 iStart 启动记录。详见[活动来源](ACTIVITY_VIEWS.md)。
- **打开软件**　在「我的软件」中单击图标或列表行即可打开。文件、文件夹和网站仍然双击打开。
- **截屏**　悬停剪刀图标查看当前生效的快捷键。默认组合被占用时，iStart 会尝试[备用快捷键](SCREENSHOT_VALIDATION.md)。

## 当前功能

**preview.26 稳定性改进。** Shell 图标移到后台，软件扫描复用 30 秒内的成功结果，恢复窗口时保护菜单尺寸，焦点重试取消模拟修饰键。此前报告的误删文字仍未查明原因。详见[历史排查与检查](FOREGROUND_VALIDATION.md#当前稳定性排查2026-10-29)。

preview.21 加固 Win10/11 开始入口：输入钩子使用专用消息线程，减少主界面卡顿导致的失效；Win10 原生 Start 按钮点击时重新验证位置和 HWND。任务栏重建、显示与系统设置变化会丢弃旧定位，自动化检测超时可使用原生窗口后备；启动时短暂重试。界面超过约 2 秒不响应时放行后续原生输入。目标仍是已知 Win10/11 版本，尚不代表 Win10 实机通过。

打开菜单时自动聚焦搜索框。点击其他控件或开始输入后，iStart 会停止重试。由后台程序唤起菜单时，Windows 可能拒绝切换前台。底部“启用接入”可主动接管系统开始按钮；未启用时系统开始按钮仍打开原生菜单。

**preview.27 定位调整：** 首次启动、图标/重复运行和已接管的开始入口都从所选屏幕工作区的左下角弹出，保留最多 8 个物理像素间距。原生模式也会定位，不跟随居中的开始按钮或上次拖动的窗口位置。开始按钮点击选择所在屏幕；其他入口在激活 iStart 前记录前台窗口屏幕。后台启动仍保持隐藏。

活动缓存保存在本机，重启后恢复列表。软件、最近文件、文件夹和网站按本机时间每天 12:30 和 18:00 更新，打开菜单直接显示已保存的内容。没有缓存时先在后台补读一次，错过的更新时间在启动或恢复后补更新一次。读取失败时沿用上次记录。

截屏首选 **Alt+Shift+A**。如已占用，保留当前能用的快捷键，或依次尝试 **Ctrl+Alt+A** 和 **Ctrl+Alt+Shift+A**。悬停剪刀图标或进入设置可以查看实际生效的组合。释放冲突后，重新打开设置即可重试首选组合。Ctrl+Shift+S 仅在手动选择时启用。选择「关闭」会注销全局截屏快捷键。

工具栏改为紧凑图标，双击选区或 Enter 完成复制，右键先重选、再次右键取消；Ctrl+Z 撤销、Ctrl+Y 重做、Ctrl+C 复制、Ctrl+S 保存、Esc 取消。全局快捷键截取鼠标所在显示器；菜单按钮仍截取菜单所在显示器。

preview.19 新增“截屏”：菜单顶部点击后隐藏 iStart，拖选当前显示器的范围；支持移动选区、拖动边角缩放，以及彩色箭头、圆圈、方框、画笔、文字和矩形马赛克。工具栏跟随选区，点击“完成”复制图片或保存 PNG；Esc 取消、Ctrl+Z 撤销、Ctrl+C 复制。文字按 Enter 完成，Shift+Enter 换行。截图不会自动保存或上传；不包含文字识别、翻译和滚动长截图。

菜单包含“我的电脑”和应用内升级。公开安装包与校验信息见上方发布链接。

| 入口 | 显示内容 | 排序与限制 |
| --- | --- | --- |
| 我的软件 | 有活动依据的软件和手动添加项。悬停可查看 Windows 切换计数和 iStart 启动记录 | 默认显示常用前 30 个。搜索先匹配名称、程序路径和应用标识，再取前 30 个 |
| 最近打开 | iStart、Windows、WPS、LibreOffice、FreeCAD 等留下记录的有效文件 | 最近优先、去重，最多 100 项；不显示文件夹和程序 |
| 常用文件夹 | 已添加目录及本机活动中的目录 | 默认常用优先，同页按钮切换最近打开；按窗口空位补充 |
| 我的网站 | Chrome 和 Edge 的有限本机浏览历史，按域名合并 | 默认常用优先，同页按钮切换最近网址清单，最多 30 个 |
| 我的电脑 | 硬盘分区、可用容量、回收站、网络、可展开的 7 个控制面板大类（不含轻松使用） | 点击系统项目打开 Windows 原生页面；支持当前页搜索 |

活动记录是有限的本机依据，不是全系统完整统计；FreeCAD 来源使用保存的 MRU 列表，不能凭空恢复缺失或尚未保存的记录。详见[读取范围](ACTIVITY_VIEWS.md)。

- 在「设置 → 外观风格」中点击预览图即可切换。Windows 11 Fluent 采用顶部导航，每行 6 个软件。Google 采用侧边导航和圆角搜索框，每行 5 个软件。切换时保留当前页面和搜索内容，自动记住选择。
- 桌面、任务栏、窗口、安装器和菜单使用统一 iStart 图标。
- 软件和文件夹可拖入添加；支持图标/列表显示、搜索和隐藏。
- 保留 Windows 原生菜单恢复、账户和电源入口。
- 已移除独立软件推荐区、未分类、新建分类和分类名称输入框；旧入口数据保留兼容。

界面示意使用测试磁盘容量。实际内容来自当前账户的本机系统与活动记录。详见[文档目录](INDEX.md)。

## 安装与使用

1. 下载并运行安装包，按中文向导选择位置与选项，查看实际安装进度。
2. 安装仅用于当前账户，无需管理员权限，也无需另装 .NET。新安装默认不创建桌面快捷方式、不启用开机启动、不接管开始入口；可按需勾选。
3. 从五个入口访问内容，直接输入搜索文字；拖入软件快捷方式和文件夹可添加入口。
4. 在“设置 → 外观风格”选择 Windows 或 Google。网站与文件夹页面的按钮可切换常用/最近，选择会保存。
5. 在“设置 → 界面语言”选择跟随系统、简体中文或 English，无需重启；旧配置升级后默认跟随系统。

从 preview.24 开始，安装版在启动联网时及后续定时检查 GitHub 新版，在“设置”和升级按钮显示红点。“版本与升级”位于设置顶部，升级页显示当前版本、目标版本、更新说明及下载进度。**默认勾选自动升级**，旧配置也采用此默认值：后台下载并校验，菜单已收起、没有设置或截图窗口、当前 Windows 会话空闲一分钟后安装。取消勾选则只提醒，手动下载与安装；选择立即保存。安装显示进度，保留个人入口和设置，不重启 Windows、不强制关闭其他软件。仅接受 `morrowfactory/istart` Releases；预览版可跟随更高预览或正式版，正式版只接收正式版。开发和测试运行不启动后台升级或执行安装器。详见[升级与验证](UPDATES.md)。

安装包目前未签名。升级保留原有入口、记录和有效设置；旧分类数据保留，但不再显示分类编辑界面。隐藏入口不会卸载软件、移动原文件或删除浏览器历史。

## 原生菜单与退出

- 底部“Windows 原生菜单”：临时打开系统菜单。
- 设置中取消“使用自定义开始菜单”：停用接入，恢复默认原生模式。
- 右上角“×”：收起到后台，不创建托盘图标；快捷方式、任务栏图标或已接入的开始入口可重新打开。菜单里的“退出”才结束程序并释放接入。
- 上次异常退出时，普通启动恢复原生模式；明确的 --enable-menu 请求可重新启用，包括已有后台实例。正常注销/关机时先释放接入、清理标记并保留偏好。卸载默认保留个人配置。

账户与电源操作遵循系统能力和策略，注销、关机等需要确认；登录认证、Windows Hello 和安全桌面仍由 Windows 管理。

## 兼容性与已知限制

目标为 Windows 10/11 x64，已知版本可在识别到开始按钮后主动启用接管。跨版本验证仍在进行。

| 系统 | 当前验证范围 |
| --- | --- |
| Windows 11 25H2 x64，26200.9457 | 早期实机检查通过开始按钮、单按 Win、Win+R 和基本恢复，使用 UI Automation 定位 |
| Windows 11 26300 | preview.32 在一台电脑上验证了 Win 键和开始按钮。preview.35 临时版通过 Win 键和任务栏 iStart 图标打开后均能直接输入，系统开始按钮偶尔未取得前台。详见[焦点验证](FOREGROUND_VALIDATION.md) |
| Windows 10 19041–19045；Windows 11 22000、22621、22631、26100 | 允许用户主动启用兼容试用，成功定位按钮后才安装钩子；尚无对应系统实机验收 |
| 其他版本、定位失败或异常恢复 | 保持原生入口；不猜测开始按钮坐标 |

设置中的“导出开始菜单兼容诊断”保存版本策略、显示器数量、按钮数量/边界与识别方式，不包含软件列表、文件路径或网址，不上传数据。详细测试范围见[Windows 兼容说明](WINDOWS_COMPATIBILITY.md)。

Explorer 重启、多屏缩放、自动隐藏任务栏、长期稳定性，以及交互式安装取消/失败回退仍需进一步验证。运行时支持与应用实测需分别判断，参见 [.NET 官方系统矩阵](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md)。

## 本地数据与隐私

- 配置位于 `%LOCALAPPDATA%\iStart\library.json`，保留一份 `.bak`。卸载不主动删除个人入口和记录。
- 活动整理在本机进行，不上传软件列表、文件路径或浏览历史，不扫描全盘。升级器自动检查固定公开 GitHub 仓库，可在设置关闭自动下载。这些请求不发送本机活动数据。
- 软件排序参考 Windows 累计应用切换与 iStart 打开记录；目录排序参考打开次数及近期文件活动，均不是完整系统频率或精确月统计。
- 网站只读取 Chrome/Edge 保留的有限历史，不读取 Cookie、密码、网页内容或无痕会话；同域名合并后打开网站根地址。
- 设置可关闭外部文件/文件夹活动或浏览器历史读取。“清除 iStart 记录”不会清除外部历史。
- 浏览器历史快照仅在本机临时使用，正常读取后清理；不可读、部分失败或超时会提示。
- 升级下载缓存在 `%LOCALAPPDATA%\iStart\Updates`；取消或失败清理本次下载。成功后清理超过 7 天的旧更新缓存，至少保留最近两次下载，不清理个人数据。
- `runtime.log` 记录运行与恢复诊断，不记录按键、网址或文件内容；超过 64 KiB 轮转，只保留一份旧日志。

## 本地开发目录

本机项目主目录为 `E:\workspace\istart`。开发工具放在 `.istart-tools/`，虚拟机与私有测试资料放在 `.istart-testlab/`，设计预览放在 `artifacts/design-previews/`；三者均被 Git 忽略，不进入发布资产。开发命令从项目根目录执行，生成文件写入 `artifacts/`。

原来位于工作区旁的工具、测试目录与原设计预览目录保留兼容目录联接，实际文件均在项目内，不占用两份空间。已安装程序和 `%LOCALAPPDATA%\iStart` 仍使用原有位置。

本机发布文件只保留最新 **5 个已发布版本**，每版在 `artifacts/releases/<version>/` 保存一套经过校验的正式安装包、SHA256 和来源清单。确认保留副本有效后，清理过期或重复的本地/QA 安装包及旧测试运行库。源码/Git 历史、开发工具、虚拟机基线、个人恢复备份和必要验收记录不受这个版本数量限制；GitHub 公开 Release 的保留策略不变。

## 构建与验证

需要 Windows、.NET 10 SDK；构建安装包另需 Inno Setup 7.1.0。

```powershell
dotnet run --project src/IStart.App/IStart.App.csproj
./scripts/Test-Prototype.ps1
./scripts/Publish-Preview.ps1
./scripts/Build-Installer.ps1 -Compiler 'C:\path\ISCC.exe' -SkipPublish
./scripts/Build-Installer.ps1 -Compiler 'C:\path\ISCC.exe' -SkipPublish -TestInstall
$version = ([xml](Get-Content ./src/IStart.App/IStart.App.csproj -Raw)).Project.PropertyGroup.Version
./scripts/Test-Installer.ps1 -Package "$PWD\artifacts\setup\iStart-QA-Setup-$version.exe" -Output "$PWD\artifacts\install-test"
```

安装包及 SHA256 输出到 `artifacts/setup/`。QA 安装器使用隔离身份；验证输出目录必须位于 `artifacts/` 且尚不存在。

`0.2.0-preview.23` 保留自包含运行环境、中英文资源及原有功能，只发布当前支持的框架语言资源，不分发 PDB 调试符号，安装器使用 `lzma2/ultra64` 固实压缩。重新打包先清理限定的发布输出目录，防止旧语言资源混入；CI 另运行自包含程序回归。体积对比与边界见[安装包优化](PACKAGE_SIZE.md)。

`--probe-system <目录>` 只读检查驱动器、控制面板项目数量和 GitHub 可升级版本，不启动系统项目或安装器。

`--ui-test <目录>` 使用独立配置验收界面，不修改真实开机启动；`--probe-activity <目录>` 只输出活动来源数量。`--input-test <目录>` 会操作原生菜单/运行窗口并结束它自己启动的测试子进程，仅在空闲交互桌面手动执行，不纳入 CI。

GitHub CI 验证构建、核心行为、布局及隔离安装/覆盖/卸载，临时产物保留 7 天。公开安装包通过[发布流程](GITHUB_RELEASE.md)使用最新 main 的已验证 CI 产物，核对来源 SHA 和哈希后发布；不包含个人配置或历史。

Win10 桌面兼容测试使用独立虚拟机，运行 `scripts/Test-WindowsVm.ps1`；宿主机可用 `-PreflightOnly` 只读预检。环境隔离、安装包校验和人工验收矩阵见 [Windows 测试环境](WINDOWS_TEST_LAB.md)。脚本与环境准备不代表 Win10 验收通过。

Inno Setup 7 有商业使用许可要求，商业发行前需取得适用授权，参见 [Inno 许可](https://jrsoftware.org/isorder.php)。项目未复制 Open-Shell 代码。

## 项目文档

GitHub 默认文档为英文，完整中文版本单独位于 `docs/zh-CN/`。每页顶部可切换 English / 简体中文，文件和目录使用英文名称或语言代码。查看[完整文档目录](INDEX.md)。

- [架构](ARCHITECTURE.md)：模块、存储、活动来源和恢复边界。
- [愿景](VISION.md)：产品方向、体验与隐私原则。
- [执行计划](EXECUTION_PLAN.md)：阶段进展和待完成验收。
- [活动视图](ACTIVITY_VIEWS.md)：软件、目录、网站的排序、字段与读取限制。
- [统一图标](BRAND_ICON.md)：Figma 来源和资源维护。
- [窗口与焦点验证](FOREGROUND_VALIDATION.md)：置前、定位与直接输入。
- [当前系统实机验收](CURRENT_SYSTEM_VALIDATION.md)：历史实测范围与未执行项。
- [我的电脑与升级验证](COMPUTER_UPDATE_VALIDATION.md)：系统项目、更新来源与已测范围。
- [界面语言](LOCALIZATION.md)：系统语言回退、切换与验证边界。
- [GitHub 发布](GITHUB_RELEASE.md)：版本来源、完整性校验与回退。
