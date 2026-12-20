# MSTest headless UI 截图测试

## 运行

直接运行 `dotnet test src/UnoFileDownloader/UnoFileDownloader.HeadlessTests/UnoFileDownloader.HeadlessTests.csproj`。

项目已加入 `src/UnoFileDownloader/UnoFileDownloader.slnx`。测试入口是 `Program.cs` 内的公开 `SnapshotTests`，不再有 Main 或独立 EXE 入口。使用 MSTest.TestFramework/TestAdapter 3.10.4、Microsoft.NET.Test.Sdk 17.14.1，以支持 net10。原有仓库测试仍保持其 MSTest 2 配置。

这是由单元测试框架发现和运行的 **UI/runtime 集成 smoke test**，不是不依赖 UI 的纯单元测试。没有包装 EXE、spawn 子进程或依赖远程执行；headless 宿主就在 testhost 进程内运行。

## 真实应用与包兼容性

测试引用真实 UnoFileDownloader 项目，`SnapshotApp : App` 调用原始 OnLaunched，复用 App.xaml、主题、DI/MVUX、Shell、真实注册路由和真实页面。通过既有 protected MainWindow/Host 访问启动状态，没有修改生产代码，也没有复制 XAML 或构造假页面。

`Uno.WinUI.Runtime.Headless` 已从 7.0.29 升至 **7.0.65**，与应用使用的 Uno.WinUI 7.0.65 对齐。已读取 7.0.65 nuspec，其 net10.0 依赖明确为 Uno.WinUI.Runtime 7.0.65 和 Uno.WinUI 7.0.65；已通过包 API 工具验证 HeadlessHost 的 IDisposable。实际测试通过，未出现二进制兼容性错误。Uno.Sdk 保持 7.0.22。

官方参考：https://platform.uno/docs/articles/features/using-skia-headless.html 。该页旧包名不作为实际 NuGet 包名使用。

## 线程、生命周期和断言

- 一个非并行 MSTest 测试验证完整三页流程，避免在同一 testhost 多次启动 Uno Application 单例。
- 专用后台 UI 线程运行 HeadlessHost；Windows 上设置 STA。TaskCompletionSource 将 UI 线程中的异常（包括 MSTest 断言失败）传回 await 中的测试方法。
- 1280×800、scale 1；等待真实启动、页面 IsLoaded、正布局尺寸与非空 DataContext。
- 通过真实页面作用域 navigator 导航 NewTaskModel 和 AboutModel，等待目标页面进入视觉树。
- 导航后留出 700ms 过渡时间，再等待连续布局稳定。RenderTargetBitmap 抓取真实窗口，使用现有 SkiaSharp 依赖输出 PNG。
- 断言 1280×800、BGRA 字节数、不是全透明、PNG 至少 1000 字节；启动前后断言没有持久化下载任务文件。
- 60 秒取消预算、75 秒等待上限、MSTest 90 秒超时；finally 请求取消并等待 UI 线程最多 5 秒。
- UI 流程 finally 调用 Application.Exit，仅结束 headless 消息循环，然后 Dispose 宿主。已在本机实际验证它没有杀死 testhost；测试框架正常输出通过摘要。没有 Environment.Exit 或进程 watchdog。

## 数据与网络

真实下载列表存储在 AppContext.BaseDirectory。测试输出目录与生产安装目录分离；如测试输出目录已有 DownloadedFileList.json，测试直接失败，不读取或覆盖它。测试结束再次断言该文件不存在。项目有独立 ApplicationId。

不创建任务、不执行 StartDownload、不点击外部链接或打开文件按钮，因此测试流程不发起真实下载。每次截图写到独立 GUID 目录，保留历史结果。不提供操作系统级网络禁用，也不验证下载功能。

## 截图与实际结果

测试产物目录：

`src/UnoFileDownloader/UnoFileDownloader.HeadlessTests/bin/Debug/net10.0-desktop/TestResults/headless/<GUID>/`

文件为 `01-home.png`、`02-new-task.png`、`03-about.png` 和 `run.log`。路径同时输出到测试标准输出。

资源回归：先增加文本断言，仅设置 CurrentUICulture 后测试实际失败于 ApplicationName 资源为空，证明旧像素 smoke 会遗漏资源问题。修复后直接本机运行通过，最终 **总计 1，通过 1，失败 0，跳过 0**，退出码 0，编译输出无警告。

最终运行 GUID：`6f7ce632b7e44527a2691df55e2c8046`。

- 首页：1280×800，12484 bytes；真实 MainViewModel，空列表文本与真实资源一致且 Visible。
- 新建任务：1280×800，17500 bytes；真实 NewTaskViewModel，开始下载/取消按钮 Content 与非空资源值一致。
- 关于：1280×800，14375 bytes；真实 AboutViewModel，关闭按钮及绑定的应用名通过资源断言。

## 本地化缺失根因与修复

真实 XAML 使用 x:Uid；zh/Resources.resw 已包含所有上述文本。引用真实应用 DLL 不等于将其注册为 Uno 的资源查找程序集：测试入口是 testhost，派生 App 位于测试程序集。修复在真实 App.OnLaunched 之前调用官方 `ResourceLoader.AddLookupAssembly(typeof(App).Assembly)`，加载真实应用已打包的资源，不复制 resw、不直接给控件赋值、不硬编码中文替代。

截图固定 CurrentUICulture/PrimaryLanguageOverride 为 zh-CN、ResourceLoader.DefaultLanguage 为 zh；Uno 语言设置在退出时恢复。仅设置 .NET CurrentUICulture 不足以控制 Uno 的语言选择。ResourceLoader 的配置在宿主完成 Package 初始化后的 OnLaunched 内执行，不能在 Build/Run 前设置 DefaultLanguage，否则 ApplicationLanguages 初始化会因 Package.Id 未初始化而失败。

新增断言覆盖：ApplicationName 非空且不是 key、IStringLocalizer 与资源解析一致、首页空列表 Text/Visibility、下载/取消/关闭按钮 Content 与非空资源一致、关于页实际绑定 Run 包含解析的应用名。最终日志应用名为“下载器”。

另有生产资源缺口：en/Resources.resw 仅包含 ApplicationName（UnoFileDownloader-en），没有页面控件翻译；本次不冒称英文场景已覆盖，也没有扩大修改翻译。截图测试固定验证已有完整中文资源。

版本 0.0.0.0 来自 AboutModel 使用的 `typeof(App).Assembly.GetName().Version`，本次日志也确认是实际应用程序集版本，并非测试程序集版本。没有硬改显示值或扩大修改应用版本策略。

没有进行图像分析或视觉基线比较；文件及像素 smoke 断言通过不代表视觉设计已审阅。仅在当前 Windows 环境实际验证；其他平台和极端卡死路径未注入测试。已有发布目录中的旧 EXE 不是本项目当前测试入口，不应使用。
