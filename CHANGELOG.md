# ClipBoard 版本说明

## v0.1.3

发布日期：2026-05-07

### 新增

- **多语言支持**：8 种语言界面，设置页下拉菜单即时切换，无需重启
  - 中文（zh-CN）、English（en-US）、日本語（ja-JP）、Deutsch（de-DE）
  - Italiano（it-IT）、Français（fr-FR）、Español（es-ES）、Русский（ru-RU）
- 基于 JSON 键值对的本地化系统，新增语言仅需在 `localization/` 下放置 `*.json` 文件即可自动发现
- `LocExtension` 标记扩展：XAML 中 `{loc:Loc Key=workspace.title}` 语法，语言切换时全 UI 即时刷新

### 架构

- `LocalizationService`：单例 Singleton，JSON 加载 → `Dictionary<string, string>` 索引器，`INotifyPropertyChanged` 驱动全 UI 刷新
- `LocExtension`：Avalonia `MarkupExtension`，弱引用订阅语言变更事件，绕过编译绑定限制实现运行时 XAML 字符串替换
- `LanguageOption` DTO：驱动设置页 ComboBox 语言列表

### 变更

- 全部用户可见字符串从硬编码中文迁移至本地化系统（~45 处 C# 代码 + ~40 处 XAML 绑定）
- 设置面板新增"语言"下拉框卡片
- 托盘菜单（NativeMenu）标题程序化本地化，跟随语言切换更新
- 更新状态文本支持语言切换重翻译（`SetUpdateStatus` 键追踪机制）

---

## v0.1.2

发布日期：2026-04-30

### 新增

- 图片条目缩略图预览：卡片内直接渲染图片（最大 240×120），不再显示路径文本
- 缩略图通过 Skia `Bitmap.DecodeToWidth(240)` 解码阶段降采样生成，后台线程加载，避免阻塞列表
- 内存 LRU 缓存（容量 200）：切换工作区 / 排序时复用已解码缩略图，删除条目时同步失效

---

## v0.1.1

发布日期：2026-04-26

### 变更

- 两栏分隔线改为常驻 1px 细线（`DividerBrush`），不再在 hover / 拖动时变粗或着色，靠近时鼠标变为 `SizeWestEast` 提示可拖拽，对齐 Win11 资源管理器交互
- 已知问题：暂时无法启用 IL Trim 发布，启用后会导致 `settings.json` 反序列化失效（设置持久化与变更联动失灵），后续版本修复

---

## v0.1.0

发布日期：2026-04-26

### 新增

- 自动更新闭环：HTTP Range 断点续传下载至 `data/update_pending.exe`，支持暂停 / 继续 / 重启续传；下载完成后弹窗确认安装，临时 `.bat` 等待主进程退出后替换 exe 并重启
- 设置卡新增进度条 + 大小提示 + 下载/暂停/继续/安装/下载页按钮

### 变更

- 侧边栏与主内容区背景改为透明，统一使用 Mica 效果，避免 Win11 中重复着色
- 工作区列表点击时自动退出设置视图（修复点击当前选中项不触发 `SelectionChanged` 时无法回到预览的问题）
- 版本号迁移到 SemVer 主线（0.0.x-beta → 0.1.0）

---

## v0.0.4-beta

发布日期：2026-04-26

### 新增

- 自动更新检查（提示式）：启动时静默查询 GitHub Releases 最新版本；设置页"更新"卡片显示当前版本 / 最新版本 / 状态，提供"立即检查"和"前往下载页"按钮
- 设置面板：齿轮按钮从 Flyout 改为切换主显示区，进入设置时清空预览区展示设置卡片，选中工作区或捕获新剪贴自动退回
- 应用图标更换为 `Assets/clipboard.ico`

### 变更

- 设置项 `AutoCheckUpdate` 持久化到 `settings.json`（默认开启）
- 设置卡片采用统一 `Border.settings-card` 样式，便于后续新增配置项

---

## v0.0.3-beta

发布日期：2026-04-26

### 新增

- 预览区入场动画：新条目 / 工作区切换 / 排序切换时卡片淡入并轻微上滑，匹配 Win11 列表交互
- 复制图片时同时写入 CF_DIBV5 与注册的 PNG 格式，覆盖 Word / PowerPoint / Paint / QQ / 浏览器 / 图像编辑器等绝大多数应用

### 修复

- 图片保存损坏：放弃手写的 DIB → PNG 编码（Adler32 / CRC / IHDR / IDAT 等），改由 Avalonia / Skia 解码 BMP 后再编码 PNG，确保产物为标准 PNG 文件
- 复制图片到剪贴板后无法在主流应用粘贴的问题（原仅注册了 "PNG" 私有格式）
- 删除图片条目时只移除数据库行、不清理本地文件
- 删除最后一个工作区后预览区残留旧条目
- 工作区列表下方分隔线偏粗、与 Win11 原生外观割裂

### 变更

- 前端整体重构为 Win11 Fluent 2 风格：引入 FluentAvalonia（AppWindow + Mica + ContentDialog + FontIcon），全部颜色迁移至 ThemeDictionaries Light/Dark token
- 标题栏改用系统原生标题栏与系统按钮，移除自绘的最小化 / 关闭按钮与拖拽逻辑
- 监听 / 夜间模式两个开关从标题栏迁出，集中到工具栏右侧设置 Flyout（标题 + 副标题 + 默认 ToggleSwitch）
- 输入与确认弹窗改用 ContentDialog，自动跟随主题
- 文件归位：`ClipBoard/ClipBoard/Services/SettingsService.cs` → `ClipBoard/Services/SettingsService.cs`，删除多余嵌套目录

---

## v0.0.2-beta

发布日期：2026-04-26

### 新增

- 标题栏添加最小化按钮
- 标题栏支持拖拽移动窗口
- 剪贴内容预览区域：圆角卡片式展示，支持 Copy/Del 操作
- 工具栏排序按钮（从新到旧 / 从旧到新）
- iOS 风格 ToggleSwitch 开关（监听 / 夜间模式）
- 日间/夜间主题持久化（settings.json）
- 监听状态持久化

### 修复

- 剪贴卡片内布局溢出问题，改用三列 Grid 约束
- 新剪贴内容进入后工作区选中状态丢失问题
- SQLite Int64 类型转换异常
- 排序文字初始化显示错误

### 变更

- 数据存储路径从 `~/.clipboard/` 改为程序目录下 `data/`
- 每个 workspace 独立 `data.db` 文件，提升迁移能力
- 图片复制改用 Win32 API 注册 PNG 格式直接写入剪贴板
- PNG 生成使用 zlib 压缩，符合 PNG 标准

---

## v0.0.1-beta

发布日期：2026-04-26

### 初始发布

**核心功能：**

- 剪贴板实时监听（文本 + 图片），500ms 轮询间隔
- SHA256 内容去重，避免重复记录
- 图片自动捕获（DIB → PNG 转换），10MB 大小上限
- 工作区（Workspace）管理：新建、重命名、删除、激活
- 剪贴记录 SQLite 持久化存储
- 导出工作区索引为 Markdown 文件
- 打开工作区目录

**界面：**

- VS Code 风格现代平面设计
- 蓝白色（日间）/ 深灰色（夜间）主题切换
- Acrylic 磨砂半透明效果
- 圆角卡片 UI
- 两栏布局：工作区列表 | 剪贴内容预览区
- 可拖拽分隔线调整列宽（有最小/最大限制）
- 自定义标题栏 + 状态栏

**技术栈：**

- C# + Avalonia UI 11.3
- MVVM 架构（CommunityToolkit.Mvvm）
- SQLite（Microsoft.Data.Sqlite）
- Win32 API 剪贴板操作
- 单文件自包含发布（~98MB）
