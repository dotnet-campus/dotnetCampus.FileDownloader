# UnoFileDownloader

基于 Uno Platform 的跨平台文件下载应用，下载核心复用 `dotnetCampus.FileDownloader`。

## 开发环境

- .NET 10 SDK。
- 支持 .NET 10 / WinUI 的 Visual Studio 和 Uno Platform 扩展；Windows 目标使用 Visual Studio MSBuild 构建。
- Linux / macOS 使用 Desktop 目标，并安装 Uno 官方文档要求的系统依赖。

请打开上级目录的 `UnoFileDownloader.slnx`，而不是仓库根目录的解决方案（后者不包含 Uno 应用）。

## 版本管理

`../global.json` 固定 Uno.Sdk **7.0.22**。Uno Extensions、Toolkit、Themes 和 C# Markup 的版本由 SDK 统一管理，不再覆盖为旧版依赖。

此 SDK 使用 Uno.WinUI 7.0.65、Uno Extensions 8.0.1、Toolkit 11.0.1 和 Themes 9.0.1；SDK 版本与 UI 包版本不必相同。

## 目标平台

- `net10.0-desktop`：Windows Win32、Linux X11 / Framebuffer 和 macOS。
- `net10.0-windows10.0.19041`：Windows App SDK。

本次升级保留原有平台范围和下载业务逻辑，不新增 Android、iOS 或 WebAssembly 目标，也不修改下载核心库的目标框架。

## 从旧版迁移

- 桌面入口迁移为 `UnoPlatformHostBuilder` 和 `UseWin32()`。
- 主页使用新版 MVUX 生成类型 `MainViewModel`。
- 调试工具初始化使用 `UseStudio()`。
- 单项目排除嵌套 `bin` / `obj`，防止旧多头项目生成文件进入编译。

## 验证状态

已通过以下 Debug 构建（RID 均为 `win-x64`）：Desktop 使用 `dotnet build`，Windows 使用 Visual Studio MSBuild；最终两次构建均为 0 警告、0 错误。

三个 Windows 警告的修复依据：

- **SkiaSharp 开发工具依赖冲突**：SDK 7.0.22 的本地 `ReadMe.md` 指定 SkiaSharp 4.156.0，但 Uno.UI.App.Mcp 2.0.3 的 NuGet 清单仍声明 4.151.1，开发工具程序集实际引用 4.156.0。Windows 目标显式引用 4.156.0（CPM 使用 `VersionOverride`），与 SDK 基准一致；保留 MCP、Hot Design 和 Studio 功能，不改变 Desktop 的 SDK 隐式依赖。
- **主题属性弃用**：将 `MaterialToolkitTheme.ColorOverrideSource` 迁移到 `MaterialToolkitTheme.Colors` 下的 `Uno.Themes.ThemeColors.OverrideSource`，继续加载原调色板，不改变颜色资源。
- **AnyCPU 发布配置缺失**：SDK 的 `Uno.SingleProject.WinAppSdk.targets` 在显式 RID 下可能先选择 `win-AnyCPU.pubxml`。Windows 目标按 `win-x64` / `win-x86` / `win-arm64` RID 选择已有配置，且仅在未显式指定 `PublishProfile` 时生效；通过 `AppDesignerFolder` 指向 `Platforms/Windows/Properties`，使 .NET SDK 能找到并真正导入配置，而非仅消除提示。未提供 RID 时仍由 Uno SDK 按宿主架构选择。

未新增警告抑制或禁用功能。首次构建重新编译下载核心 `net6.0` 时另有 25 个既有警告（第三方源码包的可空性、核心库的可空性、XML 注释和 `WebRequest` 弃用）；它们不属于本次三个警告的范围，最终增量构建的 0 警告不代表已修复这些问题。未执行 headless 测试，也未验证 x86 / ARM64、Release 构建。

尚未验证各操作系统上的 UI 启动、导航、新建下载、进度更新、下载记录恢复及打包发布。发布前需完成相应平台的运行回归。

## 官方文档

- [Uno SDK 与依赖管理](https://aka.platform.uno/using-uno-sdk)
- [Uno 7 迁移指南](https://platform.uno/docs/articles/migrating-to-uno-7.html)
- [开发环境配置](https://aka.platform.uno/get-started)
- [Material 主题与 Colors 属性](https://platform.uno/docs/articles/external/uno.themes/doc/material-getting-started.html)
- [Windows App SDK 发布](https://platform.uno/docs/articles/uno-publishing-windows.html)

发布配置的搜索规则同时核对了本机 .NET SDK 10.0.302 的 `Microsoft.NET.Sdk.ImportPublishProfile.targets`；版本选择及默认发布配置行为以安装的 Uno.Sdk 7.0.22 文件为准。
