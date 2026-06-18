# ClipBoard

一个 Windows 剪贴板管理工具。会自动抓取复制的文字和图片并保存在本地，可选择历史记录复制到 Windows 剪贴板中。

Win11 的 Fluent / Mica 风格，数据本地存储。

## 功能

- **自动记录** 文本和图片，剪贴板刷新后自动抓取并保存
- **按内容去重**，SHA256 比对
- **图片直接存成 PNG**，列表内缩略图预览，单张上限 10MB
- **工作区（Workspace）** 历史记录按工作区分类，互不干扰，可随时新建 / 重命名 / 删除 / 切换
- **搜索 + 时间筛选**
- **一键复制回剪贴板**
- **导出索引**，将一个工作区的记录导成 Markdown
- **全局快捷键** 唤起窗口（默认为空，可录制）
- **最小化到托盘**，关窗口默认收起到托盘，单实例运行
- **自动更新**，从 GitHub Releases 检查新版，支持断点续传

## 安装

[Releases](https://github.com/Rieide/ClipBoard/releases) ，单文件自包含，无需单独装 .NET Runtime。

> 第一次打开 Windows 可能会弹 SmartScreen 拦截，点「更多信息 → 仍要运行」即可。

## 怎么用

打开后开始监听，正常复制即可自动抓取，可在设置中关闭抓取。左边是工作区列表，右边是当前工作区的记录。

**工作区**：可以按用途自由创建。只有「激活」状态的工作区才会接收新的剪贴内容——切换激活在左侧列表选中后操作。
**查找历史**：列表上方搜索框选定时间范围，或输入关键字查找历史。
**快捷键**：组合键唤起窗口。
**暂停监听**：不想记录时，在设置中可以关闭监听。
**导出 / 打开目录**：每个工作区都能导出为 Markdown 索引，或者直接打开它在硬盘上的文件夹。

## 数据存储

位于程序目录下的 `data/` 文件夹：

```
data/
├─ clipboard.db              # 元数据
└─ workspaces/
   └─ <工作区名>/
      ├─ data.db             # 工作区的剪贴记录
      └─ images/             # 图片（PNG）
```

备份或者迁移到别的机器复制 `data/` 即可。
设置存储在同目录的 `settings.json`。

## 从源码构建

需要 .NET 10 SDK。

```powershell
dotnet run --project ClipBoard/ClipBoard.csproj

# 单文件导出
dotnet publish ClipBoard/ClipBoard.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```
## 技术栈

C# / .NET 10，
UI: Avalonia 11.3 + FluentAvalonia，
MVVM: CommunityToolkit.Mvvm
数据库: SQLite
