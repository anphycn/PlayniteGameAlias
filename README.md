---
title: Playnite Game Alias（游戏别名）
tags: [playnite, plugin, csharp, wpf, game-library]
---

# Playnite Game Alias（游戏别名）

[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

一个 [Playnite](https://github.com/JosefNemec/Playnite) 桌面模式插件：在**编辑游戏详情**界面增加"别名"字段；别名非空时，游戏列表与详情标题显示别名，留空则显示原名称。

插件**不修改游戏的原始名称**（`Game.Name`），别名独立存放在插件数据目录中。因此**下载游戏资料、搜索游戏、库更新等所有依赖原名的功能完全不受影响**，仍使用原名称。

## 功能特性

- 编辑游戏窗口"通用"页的"名称"下方注入"别名"输入行，点"保存"后生效
- 详情列表、网格、列表三种视图以及详情面板标题均"别名优先"显示
- 游戏右键菜单提供"设置别名…"快捷入口
- 别名以 JSON 独立存储（`ExtensionsData\<插件Id>\aliases.json`），不写入游戏数据库
- 清空别名即恢复原名称显示；删除游戏时自动清理对应别名
- 批量编辑游戏时别名字段自动禁用，避免误覆盖

## 截图

| 列表显示别名 | 编辑界面别名字段 | 资料下载仍用原名 |
| --- | --- | --- |
| ![列表显示别名](docs/screenshots/list-alias.png) | ![编辑界面别名字段](docs/screenshots/edit-alias.png) | ![资料下载搜索原名称](docs/screenshots/metadata-search.png) |

左：列表与详情标题显示别名"双人成行"；中：编辑窗口"名称"下方的"别名"行；右：已设置别名时，IGDB 资料下载的搜索词仍为原名称 `It Takes Two`。

## 运行环境

- Playnite 10.x（SDK 6.x），**桌面模式**、**默认主题**
- Windows 10 / 11，.NET Framework 4.6.2 及以上（Playnite 自带运行环境）

## 安装方法

### 方式一：安装包（推荐）

1. 从 [Releases](../../releases) 下载 `GameAlias_x.x.x.pext`（若尚未发布安装包，请用方式二自行构建）
2. 将 `.pext` 文件拖入 Playnite 主窗口，确认安装
3. 重启 Playnite

### 方式二：源码构建后手动安装

1. 按下方"从源码构建"生成插件目录
2. 将 `dist\GameAlias` 整个文件夹复制到 Playnite 的扩展目录：
   - 便携版：`<Playnite 安装目录>\Extensions\`
   - 安装版：`%AppData%\Playnite\Extensions\`
3. 重启 Playnite

## 使用步骤

1. 选中游戏，按 `F3`（或右键 → 编辑）打开编辑游戏详情窗口
2. 在"通用"页"名称"下方的**别名**行输入别名（例如把 `It Takes Two` 显示为 `双人成行`）
3. 点击**保存**，游戏列表与详情标题立即显示别名
4. 想恢复原名称：清空别名行后再点**保存**
5. 也可以右键游戏 → **设置别名…**，在弹窗中快速修改

> [!NOTE]
> 别名只影响显示。下载资料数据、搜索游戏、排序、分组、筛选等功能始终使用游戏的原始名称，行为与安装插件前一致。

## 从源码构建

无需安装 Visual Studio 或 .NET SDK，脚本使用 Windows 自带的 .NET Framework C# 编译器（`csc.exe`），并直接引用 Playnite 安装目录中的 `Playnite.SDK.dll`：

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1 -PlaynitePath "D:\Games\Playnite"
```

- `-PlaynitePath` 可省略，脚本会按常见位置自动探测 Playnite 安装目录
- 产物：`dist\GameAlias\`（扩展目录，含 `GameAlias.dll`、`extension.yaml`、`icon.png`）与 `GameAlias_1.0.0.pext` 安装包

## 工作原理

```mermaid
graph LR
  A[编辑窗口注入别名输入行] --> B[aliases.json 独立存储]
  B --> C[视图名称绑定替换为别名优先转换器]
  D[Game.Name 保持不动] --> E[资料下载 / 搜索 / 库更新仍用原名]
```

- **存储**：别名保存在 `GetPluginUserDataPath()\aliases.json`（游戏 Id → 别名），与游戏数据库完全解耦
- **显示**：插件定时扫描主窗口视觉树，把绑定 `DisplayName` 的游戏名称文本替换为"别名优先"的转换器绑定（别名为空时回退 `Game.Name`），覆盖三种视图与详情标题
- **编辑**：检测到编辑窗口打开后，在"名称"行后插入别名行；窗口以"保存"关闭（`DialogResult == true`）时写入别名
- **清理**：监听游戏删除事件，自动移除已删除游戏的别名

## 已知限制

> [!WARNING]
> 编辑窗口的别名行是运行时注入的（Playnite SDK 未提供编辑页官方扩展点）。若 Playnite 大版本更新改动了编辑窗口结构，可能需要适配 `GameAlias.cs` 中的 `InjectAliasField` 方法。

- 仅支持桌面模式与默认主题；第三方主题若改写了名称绑定，可能无法覆盖
- 批量编辑多个游戏时别名字段禁用
- 修改别名后需点击"保存"才会生效
- 列表排序、分组、筛选仍按原名称进行（这是"不改动其他功能"的设计取舍）

## 目录结构

```
├── src/
│   ├── GameAlias.cs        # 插件全部源码（C# 5 语法，兼容系统自带 csc）
│   ├── extension.yaml      # Playnite 扩展清单
│   └── icon.png            # 插件图标
├── docs/screenshots/       # README 截图
├── build.ps1               # 一键构建 + 打包 .pext
└── LICENSE                 # MIT
```

## 许可证

[MIT](LICENSE)