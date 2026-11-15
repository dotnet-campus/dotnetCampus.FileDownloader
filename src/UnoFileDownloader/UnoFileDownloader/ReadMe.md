# UnoFileDownloader

基于 Uno Platform 的跨平台文件下载应用，下载核心复用 `dotnetCampus.FileDownloader`。

## 开发环境

- .NET 10 SDK。
- 支持 .NET 10 / WinUI 的 Visual Studio 和 Uno Platform 扩展；Windows 目标使用 Visual Studio MSBuild 构建。
- Linux / macOS 使用 Desktop 目标，并安装 Uno 官方文档要求的系统依赖。

请打开上级目录的 `UnoFileDownloader.sln`，而不是仓库根目录的解决方案（后者不包含 Uno 应用）。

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

已通过 Debug Desktop 和 Windows x64 构建。Windows 构建仍存在 SDK 配套开发工具的 SkiaSharp 版本冲突、主题 `ColorOverrideSource` 弃用和 AnyCPU 默认发布配置缺失警告；构建通过不代表这些警告已消除。

尚未验证各操作系统上的 UI 启动、导航、新建下载、进度更新、下载记录恢复及打包发布。发布前需完成相应平台的运行回归。

## 官方文档

- [Uno SDK 与依赖管理](https://aka.platform.uno/using-uno-sdk)
- [Uno 7 迁移指南](https://platform.uno/docs/articles/migrating-to-uno-7.html)
- [开发环境配置](https://aka.platform.uno/get-started)
