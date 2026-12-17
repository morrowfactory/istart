[English](../MACOS.md) | [简体中文](MACOS.md)

# iStart 苹果电脑版

Mac 预览版使用 SwiftUI 和 AppKit，目标系统为 macOS 13 及以上。Apple 芯片和 Intel 电脑共用一个通用应用。Windows 版单独维护。

## 安装与使用

1. [下载 Mac 0.1.0-preview.1 通用安装包](https://github.com/morrowfactory/istart/releases/download/mac-v0.1.0-preview.1/iStart-Mac-0.1.0-preview.1-universal.dmg)。[Mac 独立发布页](https://github.com/morrowfactory/istart/releases/tag/mac-v0.1.0-preview.1) 提供校验文件和来源清单 `mac-release-manifest.json`。将校验文件与 DMG 放在同一目录，可运行 `shasum -a 256 -c iStart-Mac-*.dmg.sha256` 校验。
2. 打开 DMG，把 **iStart** 拖到「应用程序」，推出映像，再从「应用程序」启动。预览版使用本机临时签名，未使用 Developer ID 签名或通过 Apple 公证。首次打开可能收到安全提示，请核实来源并参阅 [Apple 指南](https://support.apple.com/zh-cn/guide/mac-help/mh40616/mac)。请保留系统安全保护。
3. 点击菜单栏的蓝色图标或按 **⌥ 空格** 打开。若该组合已被占用，会尝试 **⌃⌥ 空格**，底栏显示实际组合。按 Esc 清空搜索或收起菜单。点击底栏电源图标或按 ⌘Q 退出 iStart。
4. 用 ⌘1 至 ⌘5 切换入口，⌘F 聚焦搜索，方向键选择，回车打开。点击加号或从访达拖入项目。右键可以在访达显示、保存、移除或隐藏。移除和隐藏都保留原件。
5. ⌘, 打开设置，可选顶部或侧边导航、中英文、登录启动和活动来源。剪刀打开系统截屏工具，亦可按 ⇧⌘5。预览版没有移植 Windows 截屏标注器、开始菜单接管或自动更新。更新时退出应用并替换应用程序副本。

## 数据范围

- 软件来自系统和个人的应用程序目录及下一层文件夹。常用页显示运行中、记录过或主动添加的软件。可切换到全部软件。搜索会先匹配名称、路径和应用标识，再显示前 30 项。默认记录 iStart 运行期间的前台软件切换，可关闭。
- 最近文件来自添加或打开的文件，最多 100 项。可选用聚焦补充最近 30 天内桌面、下载和文稿目录中的使用记录。文件夹也会参考文件所在目录。受索引和访问权限限制，结果可能不全。
- 手动添加的网址保留完整地址。可选读取 Chrome 和 Edge 默认用户的 History 库，各最多 1000 条，按主机名归并到站点首页，最多显示 30 个网站。无痕窗口、密码和 Cookie 不在读取范围内。
- 两项外部历史默认关闭，结果只缓存在内存中。通过 iStart 打开的入口会成为本地使用记录。启动时刷新，距上次刷新超过 5 分钟时再次打开会更新，⌘R 可随时刷新。
- 配置和使用记录在 `~/Library/Application Support/iStart/library.json`，保留一份备份。清除使用记录保留手动添加的入口，不修改原文件或外部历史。iStart 不上传活动。卸载时退出并将应用移到废纸篓，个人配置保留。

## 构建与验收

在安装 Xcode 的 Mac 上从仓库根目录运行 `bash scripts/Build-Mac.sh` 和 `bash scripts/Test-Mac.sh`，输出在 `artifacts/macos/`。CI 用同一磁盘映像检查两个架构、来源提交、签名、启动和窗口，使用隔离资料库渲染窗口，临时产物保留 7 天。自动检查不覆盖真实用户的快捷键冲突、登录启动、隐私授权、外接屏幕与所有 macOS 版本。
