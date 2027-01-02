# 更新日志

本项目的版本与 [GitHub Releases](https://github.com/OSSKn4w7/dsh-launcher/releases) 一一对应，Release 附件固定为 `DSH-Launcher.exe`（.NET 8 WPF 自包含单文件，win-x64）。

## v3.0.2 — 2027-01-02

[Release v3.0.2](https://github.com/OSSKn4w7/dsh-launcher/releases/tag/v3.0.2)

- 默认工作区按实例隔离：Web profile 启动时通过 `--patch`（位于 `--no-open` 之前）注入 `workspace-controller.documentsDirectory=<实例 workspace>`，DSH 默认工作区落到 `<实例目录>\workspace\deepseek-harness\default-workspace`，不再共用全局 `Documents\deepseek-harness\default-workspace`。
- 旧实例自动迁移：DSH 未运行且启动实例时，自动将 `home\storages\workspace.json` 中指向旧全局默认工作区的 resource 路径改到实例隔离目录并创建目录；迁移结果与告警同时写入界面日志与 `launcher\logs\launcher_*.log`。
- 任务管理页：安装 / 删除 DSH 版本进入独立任务管理页，显示实时进度、速度与剩余文件数，支持取消与完成 / 取消 / 失败提示（承接 v3.0.1 之后的本地提交）。
- 任务进度精确化：区分「解析依赖」与「下载程序包」阶段，剩余文件只减不增，速度只统计程序包下载字节。
- 版本号 3.0.2。

**附件**：`DSH-Launcher.exe` — 71,887,909 字节，SHA-256 `E76AF4E409B18A840D0F9D5FB53BF3F64DDC1BDBD02C2B9B43E9EB33A9D3F62D`

## v3.0.1 — 2027-01-02

[Release v3.0.1](https://github.com/OSSKn4w7/dsh-launcher/releases/tag/v3.0.1)

- 修复返回导航：版本设置现在记住来源页——从启动页侧栏「版本设置」进入，返回箭头直接回启动页（不再先跳到版本选择）；从版本选择行尾 ⚙ 进入的，返回才回版本选择，再返回回启动页。
- 布局对齐 PCL：左侧实例面板（实例详情、启动/停止、版本选择、版本设置入口）只在启动页显示；下载 / 设置 / 更多 三页整页铺满，不再带启动侧栏，各自使用本页的左侧类别栏（下载：版本分类；设置：网络 / 外观 / 其他；更多：百宝箱 / 关于）。
- 下载页重排为「左侧版本分类栏 + 右侧版本卡片列表」，顶部版本名称输入与刷新列表保留。
- 版本号 3.0.1。

**附件**：`DSH-Launcher.exe` — 71,879,394 字节，SHA-256 `F3F68603E668B873FE40DEE3BD516D178784B1F2E9081C075E0EDEEFFA849445`
## v3.0.0 — 2027-01-02

[Release v3.0.0](https://github.com/OSSKn4w7/dsh-launcher/releases/tag/v3.0.0)

- **界面重排**：
  - 顶栏精简为 **启动 / 下载 / 设置 / 更多** 四项；版本选择与版本设置改为从启动页进入的子页面，子页面自带返回按钮与标题。
  - 启动页：左侧 300px 实例面板（DS 头像、实例名、运行状态与 PID、启动/停止大按钮、等宽「版本选择 / 版本设置」按钮）；右侧上方实时运行日志，下方隔离终端（原独立的日志页、终端页并入）。
  - 版本选择页：搜索框、重新识别、空态提示；版本卡片行（图标、名称、DSH 版本与运行状态、目录、★ 收藏、行尾 ⚙ 进入版本设置）；单击一行设为当前版本并回到启动页；移除新建 / 导入 / 复制按钮。
  - 版本设置：标题「← 版本设置 - 实例名」，五个子页 **概览 / 设置 / 修改 / Mod 管理 / 导出**。设置子页管理当前实例的 Profile / 端口 / 额外参数 / 自动打开并写回 `instances.json`；修改子页负责版本名、描述、收藏、DSH 版本安装与切换、删除版本；Mod 管理即原插件管理与插件市场；导出子页可导出启动脚本（.bat）、实例信息（.json）并打开导出目录。
  - 设置：拆为 **网络 / 外观 / 其他**——网络（代理保存）、外观（显示模式与设计风格）、其他（关闭时停止、启动器目录、检查 DSH 版本）。
  - 更多：拆为 **百宝箱 / 关于** 两项子导航。
- **设计风格系统（原创实现）**：
  - 11 套设计风格：Apple 液态玻璃、Microsoft Mica 云母、Google Material You、GitHub Primer、Discord Blurple、Notion 纸白极简、Linear 靛蓝、Vercel Geist 黑白、Spotify 黑胶绿、Raycast 磨砂、Microsoft 经典窗口；每套含浅色 / 深色两版配色。
  - 每套风格自带形状语言：卡片 / 控件 / 输入框 / 胶囊 / 窗口圆角、卡片内边距、阴影模糊度与透明度、边框强度、小节标题字号、字体族、窗口外轮廓圆角——切换风格时全部联动。
  - 显示模式三种：**自动**（跟随 Windows 应用深色 / 浅色设置，监听系统变更实时切换，并每秒兜底检测）、**浅色**、**深色**。
  - 外观页重做为风格画廊（11 张 150×96 预览卡，显示色带 + 圆角控件块 + 胶囊示意图，点选即应用并自动保存）；配置键 `UiLauncherTheme` / `UiAppearance` / `UiBackgroundGradient`。
  - 深色模式可读性：深炭色强调（Notion / Geist / 经典窗口）在深色底上自适应提亮至对比度 ≥ 3.2；新增 `OnAccentColor` 自动为强调色底选用白色或深色文字。
- **动效与窗口**：
  - 新增页面动画引擎 `PclAni.cs`：页面进入逐控件错峰（+25ms）淡入与位移动画（OutFluent / OutBack 收尾），退场淡出并折叠（+15ms 错峰）。
  - 修复动画属性索引错位导致切换页面后内容不可见、导航点了不切页的问题；左侧「版本设置」按钮直接进入当前实例的版本设置。
  - 窗口外轮廓圆角随风格变化，阴影更柔和；窗口尺寸变化时实时更新裁剪区域。
- **其它**：版本号 3.0.0；示例配置补全外观字段与实例字段；`.gitignore` 增加 `*.exe.*`、`launcher/publish*/`、`docs/`。

**附件**：`DSH-Launcher.exe` — 71,879,358 字节，SHA-256 `C01DD7E3FEE0ED1CB42E9D741E4A3B87843C9BBB2438D92C8AD0C5C421BC2B91`
## v2.6.0 — 2027-01-02

[Release v2.6.0](https://github.com/OSSKn4w7/dsh-launcher/releases/tag/v2.6.0)

- **PCL2 风格 UI 重构**：
  - 版本选择页：蓝色「← 版本选择」子页面头部（隐藏主导航与主侧栏，全宽显示）；左侧白色文件夹列表（当前文件夹蓝色左指示条）；右侧浅蓝背景卡片（收藏夹高亮蓝边卡片 + 版本列表卡片，DS 图标行与路径副标题，支持选择、收藏显示、运行中标记与版本设置入口）。
  - 版本设置页：蓝色「← 版本设置 - 版本名」子页面头部；左侧白色子导航「概览 / 设置 / 路径 / 高级」带蓝色左指示条；右侧卡片包含版本概览、个性化（图标/分类下拉、修改版本名、收藏、打开版本文件夹）、快捷方式（版本文件夹 / DSH_HOME / 工作区 / 日志目录）、DSH 版本管理、路径与启动命令预览、环境自检、高级管理（删除版本）。
  - 启动器设置页：左侧白色子导航「启动 / 网络 / 其他」；右侧卡片式「启动选项」（Profile / 监听端口 / 额外参数 / 自动打开）、网络代理、其他设置；输入框与下拉框统一 PCL 风格蓝色描边圆角样式。
  - 子页面与主页面切换沿用 PCL 卡片错峰淡入/横滑动画；子页面返回按钮在版本设置与版本选择之间、版本选择与首页之间平滑返回。
- 版本号 2.6.0。

**附件**：`DSH-Launcher.exe` — 71,859,702 字节，SHA-256 `48075B1FB1D177B897CF94D6A1F28C8536E82285C3791EEBCAD2F3BFD64FF89C`

## v2.5.2 — 2027-01-02

[Release v2.5.2](https://github.com/OSSKn4w7/dsh-launcher/releases/tag/v2.5.2)

- 下载页对齐 PCL 交互：
  - 点击版本行不再直接安装，先弹出 PCL 风格「输入版本名称」应用内弹窗（蓝色标题 + 输入框 + 确定/取消，默认名称为 `dsh <版本>`，支持 Enter 确认 / Esc 取消），确认后才创建独立版本目录并安装；
  - 版本设置页「新建独立版本」同样先弹出「输入版本名称」窗口；
  - 「最新版本」卡片增加高亮蓝边框与浅蓝底，接近 PCL 下载页样式。
- 修复删除版本时启动器卡死（未响应）：版本目录包含完整 `dsh\node_modules`，原实现在 UI 线程同步 `Directory.Delete` 导致界面冻结；现改为后台线程递归删除（清除只读属性 + 3 次重试），删除期间记录日志并阻止其他操作。
- 版本号 2.5.2。

**附件**：`DSH-Launcher.exe` — 71,858,214 字节，SHA-256 `2EA7AC409A7BC06D7CE46381A86614580BDCEE30311C9199E3EF47B223483358`

## v2.5.1 — 2027-01-02

[Release v2.5.1](https://github.com/OSSKn4w7/dsh-launcher/releases/tag/v2.5.1)

- 修复下载页仍可能显示「获取版本列表失败」的问题：根因是 .NET `SocketsHttpHandler` 直连时优先尝试不可达的 IPv6 地址并耗尽连接超时（实测直连 8 秒超时，而同一网络下代理/curl 均正常）。
- 新增 `CreateIpv4FirstHandler()`：显式按 IPv4 → IPv6 顺序逐地址连接，每个地址最多 4 秒；版本列表下载、插件更新检查、插件包下载均改用该处理器。
- 实测同一环境直连镜像源 236ms 返回、经代理 73ms 返回（修复前 8 秒超时失败）。
- 版本号 2.5.1。

**附件**：`DSH-Launcher.exe` — 71,856,940 字节，SHA-256 `8BC9CD3E96D4007359586D23B313ABD70A9A31D2279814671CC531E9EC5667F3`

## v2.5.0 — 2027-01-02

[Release v2.5.0](https://github.com/OSSKn4w7/dsh-launcher/releases/tag/v2.5.0)

- **PCL2 风格自包含版本目录**：每个 DSH 版本是 `versions\<id>\` 下的独立完整目录，包含 `dsh\`（独立 DSH 程序）、`home\`（DSH_HOME）、`workspace\`（工作区）与 `version.json`（版本元数据）；删除版本会删除整个版本目录，版本之间互不影响。默认实例保留在程序根目录（`app\` / `home\` / `workspace\`）。
- **版本管理页**：导航「版本」与左侧「版本管理 / 版本设置」；版本列表支持切换、重命名、收藏、启动/停止/重启、删除；版本管理卡片支持切换已安装程序或输入版本号新建独立版本（安装到新的 `versions\<id>\dsh\`）。
- **下载页**：点击任意 npm 版本即可创建独立完整版本目录（新的 `versions\<id>\`）；「已安装」列表列出所有已有版本目录与默认实例，点击即可切换。支持扫描 `versions\*\version.json` 自动恢复版本注册。
- **修复下载页长时间停在「正在获取版本列表」**：版本列表改为官方源与镜像源并行请求，每个路由对连接、响应头和正文读取均设置超时（连接 8 秒 / 请求 15 秒），并支持系统代理与直连回退。
- 版本号 2.5.0。

**附件**：`DSH-Launcher.exe` — 71,855,709 字节，SHA-256 `6C10835402C2D9DD213B3BF0CB63FBF69F2A0D69833DEE76F450B398B4A8C961`

## v2.4.0 — 2027-01-01

[Release v2.4.0](https://github.com/OSSKn4w7/dsh-launcher/releases/tag/v2.4.0)

- 内置操作约定插件 `dsh-operating-contract` 改为**自动安装/更新**：启动器启动、切换实例、新建实例（以及首次自动安装 dsh 完成）时自动检查当前实例 profile，缺失或内容有变化时自动安装，已是最新时静默跳过，无需在工具页手动点击。
- 工具页按钮保留为手动「重新安装/更新操作约定插件」，并在卡片文案中说明插件会自动安装。
- 自动安装期间会阻止切换/新建实例及其他插件操作，避免操作并发冲突。
- `README.md`、`使用说明.txt` 已说明自动安装行为。
- 版本号 2.4.0。

**附件**：`DSH-Launcher.exe` — 71,853,867 字节，SHA-256 `A48597B448795A9787611129B41152B20E8DCCD3DC2D4FCC996FEADA9E7C8DF5`

## v2.3.0 — 2027-01-01

[Release v2.3.0](https://github.com/OSSKn4w7/dsh-launcher/releases/tag/v2.3.0)

- 面向公众使用，全面重写启动器界面与提示文案：移除所有特定环境、历史版本与本机路径相关表述。
- 统一使用「多个相互隔离的 DSH 实例」表述：每个实例拥有独立的 `DSH_HOME`、工作区与绑定的 dsh 版本，可分别登录账号、安装插件和保存会话。
- 环境自检改为通用的 DSH 环境检查（入口与版本、独立 `DSH_HOME`、工作区分类目录、启动器配置），不再包含特定历史检查项。
- 移除界面与下载逻辑中写死的本机代理端口；代理改为在「设置」页手动填写（如 `http://127.0.0.1:7890`）。
- 操作约定插件文案同步更新，默认数据目录表述改为通用的 `~/.dsh`。
- 版本号 2.3.0。

**附件**：`DSH-Launcher.exe` — 71,852,927 字节，SHA-256 `ECA0435C121BF37B33852CADC606C67B995DF6DB3718C0A724E4D8C97A5C6844`

## v2.2.0 — 2027-01-01

[Release v2.2.0](https://github.com/OSSKn4w7/dsh-launcher/releases/tag/v2.2.0)

- 修复选择 `tui` 无法启动：当前 `@deepseek-ai/dsh@0.4.0-rc.2` 已无 `tui` profile 模板，启动器原先的 `tui`/`headless` 选项属于旧版遗留。
- 启动器只保留 **web** 启动模式：移除左侧栏 tui/headless 胶囊；设置页启动模式下拉仅保留禁用的 `web` 项并显示说明。
- `headless` 是一次性命令行任务模式（`dsh --profile headless "<任务>"`，无网页/无端口/执行后退出），说明改为提示在「终端」页手动执行。
- 旧 `config.json` / `instances.json` 中残留的 `tui`/`headless` 在加载、保存时一律归一化为 `web`，避免启动报错。
- 版本号 2.2.0。

**附件**：`DSH-Launcher.exe` — 71,853,683 字节，SHA-256 `DC68A74678A11B69C4CAEFAC22A845AAE0D43E35454B917EE6E869715E5BAF10`

## v2.1.0 — 2027-01-01

[Release v2.1.0](https://github.com/OSSKn4w7/dsh-launcher/releases/tag/v2.1.0)

- 操作约定注入从「修改预设 YAML」改为 DSH 插件 `dsh-operating-contract`（源码见 [`plugins/dsh-operating-contract/`](plugins/dsh-operating-contract/)）：
  - 每个会话第一轮的第一步通过 `agent/pre-step` 注入「操作约定 v2」，界面显示为「上下文注入 · operating-contract」；
  - 跳过子代理会话，按来源去重，不修改 `app\` 或 `versions\` 下的任何预设文件。
- 启动器工具页卡片改为「操作约定插件（上下文注入）」，按钮「安装/更新操作约定插件到当前实例」：把内嵌插件文件写入当前实例 `workspace\files\plugins\dsh-operating-contract\`，并在隔离环境执行 `dsh plugin --profile <profile> add --force file:<dir>`。
- 启动器版本号 2.1.0；保留启动器重开/重启后接管本目录 DSH 并恢复网页地址的能力。

**附件**：`DSH-Launcher.exe` — 71,853,635 字节，SHA-256 `80120D145072AC3801189570F70E9BF613766FE72CF4413776EF9096D88C29DF`

## v2.0.1 — 2027-01-01

[Release v2.0.1](https://github.com/OSSKn4w7/dsh-launcher/releases/tag/v2.0.1)

- 预设提示词注入 v2：为所有已安装 DSH 的含工具默认预设追加「操作约定 v2」（实例边界、插件安装仅限当前实例）。
- 启动器关闭/重启后重新打开时自动接管本目录仍在运行的 DSH，恢复「运行中」状态、PID、端口和带 token 的网页地址（运行状态文件 `launcher\running-<实例>.json`，仅匹配本目录）。
- 许可证改为 **The No Anthropic License v1.0**（MIT 原文 + EXCLUDED PARTIES 条款）。

**附件**：`DSH-Launcher.exe` — 71,852,288 字节，SHA-256 `26F9DD9702422AE8920C34B8B4B964B3D006127E2AE2987397D9E491E2BD763A`

## v2.0.0 — 2027-01-01

[Release v2.0.0](https://github.com/OSSKn4w7/dsh-launcher/releases/tag/v2.0.0)

- 首个公开版本：DSH Launcher NEO 2.0.0。
- 多实例管理（独立 `home` / `workspace` / profile / 端口 / 绑定版本）、版本隔离（`app\` 与 `versions\<版本>\`）、PCL 式下载页新建实例。
- PCL2 风格界面与完整动效（圆角窗口、卡片错峰淡入、按钮缩放回弹、胶囊导航）。
- 隔离终端、实时日志、插件管理与内置插件市场、环境自检。
- 单 EXE 任意目录模式：首次运行自动初始化目录并在缺少 dsh 时通过 npm 安装 `@deepseek-ai/dsh@latest`；受保护目录拒绝、非空目录询问保留或清空。
- 首次启动桌面快捷方式询问（应用内弹窗，仅询问一次）。
- 原创代码绘制图标（`launcher/tools/make_icon.py`，7 层 ICO）。
- 许可证：The No Anthropic License v1.0。
