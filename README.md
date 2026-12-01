# 原神数据分析

> 作者：半糖西西　·　QQ 群：551291779

一个软件，两类游戏：**原神**（祈愿记录 + 角色 / 武器 / 圣遗物）与**崩坏：星穹铁道**（跃迁记录 / 卡池分析 / 历史卡池）。
目录结构沿用旧版「原神抽卡数据导出」：一个 exe + `data` 数据文件夹 + `cache` 缓存文件夹，双击即用。
默认以管理员身份启动，窗口按屏幕工作区自适应。

![祈愿记录](docs/records.png)

![星铁历史卡池](docs/hsr-main.png)

![圣遗物评分](docs/artifacts.png)

![角色](docs/characters.png)

## 交付物

```
dist\原神数据分析\
├─ 原神数据分析.exe      ← 双击运行（单文件，自带 .NET 运行时，约 76 MB）
├─ data\                 ← 账号数据（首次运行自动创建/迁移）
│  ├─ accounts\          祈愿记录，每 UID 一个 JSON
│  ├─ good\              角色/武器/圣遗物（GOOD/Leyline），每 UID 一个文件夹
│  ├─ hsr\warp.json      星铁跃迁记录
│  └─ backup\            写入前自动备份
├─ cache\                ← 图标等缓存，可随时删除
├─ settings.json         ← 上次账号、导出格式（运行后生成）
└─ 使用说明.txt
```

首次运行会把旧版存在 `%APPDATA%\原神抽卡数据导出\data` 的数据自动迁移过来。
程序放在不可写目录（如 Program Files）时，自动改用 `%APPDATA%\原神数据分析`。

## 功能

### 祈愿
- **导入**：UIGF v4 / v2 / v3、旧版 `gacha-list-*.json`、本工具简洁 JSON。
- **读取最新**：从本机原神 webCaches 取 authkey，直连官方接口**增量**读取：
  按池从最新往回翻，遇到本地已有记录就停；没有新抽卡时几秒完成。
- **导出**：UIGF v4（默认）、UIGF v2、简洁 JSON、旧版 gacha-list。
- **分析**：每池抽数/概率/平均、垫抽与保底进度、大保底、50/50、捕获明光、五星出货分布、卡池历史。

### 星铁（崩坏：星穹铁道）
- **账号下拉框**：原神账号与星铁账号分成两个下拉框，分别放在「页面」和「崩坏：星穹铁道」上方；
  选中原神账号加载祈愿记录，选中星铁账号切到卡池记录页。
- **导入 / 导出**：星铁账号下面有「导入 JSON」「导出」（gacha-list，与 StarRailWarpExport 互通），
  也可以到卡池记录页用「导入记录」。
- **读取最新**：从星铁 webCaches 取 authkey，按池增量读取 `getGachaLog`。
- **卡池记录 / 卡池分析 / 历史卡池**：历史卡池按版本显示卡池名和 UP，例如
  `4.7 上半 · 愚戏众星`、`UP：星神★阿哈`；旧记录没有 `gacha_id` 时按时间窗口归期。

### 角色 / 武器 / 圣遗物

- **导入 GOOD / Leyline**：角色（等级/命座/天赋/武器）、武器（等级/精炼/装备角色）、圣遗物一次带入。
- **手动录入**：单件圣遗物填主词条/副词条，立即算分。
- **圣遗物评分**：
  - 双爆分 = 暴击率 × 2 + 暴击伤害（副属性）
  - 有效词条 = Σ(数值 ÷ 单条平均值)
  - 评分 = Σ(词条 × 权重) ÷ 9 × 100（S≥80、A≥60、B≥40、C≥25）
  - 权重模板：输出 / 精通 / 生命 / 防御 / 充能 / 治疗，可按角色单独保存

### 数据位置
- 账号：`data\accounts\<uid>.json`
- 角色/武器/圣遗物：`data\good\<uid>\latest.json`（带 history）
- 备份：`data\backup\`（最近 20 份）

## 更新日志

### v0.2.0（2026-12-01）
- 星铁：卡池记录 / 卡池分析 / 历史卡池改为三个独立页面；
  历史卡池显示「版本 + 池名 + UP」，不再出现 `卡池 2135` 这类占位
- 星铁：新增账号下拉框与「导入 JSON / 导出」，支持 gacha-list（新旧）、SRGF、UIGF v4
- 账号拆成「原神账号」「崩铁账号」两个独立下拉框
- 修复星铁五星垫抽恒显示「第 0 抽」
- 使用说明、README 补星铁内容

## 关于自动同步 / 抓包

本工具不修改游戏文件、不向游戏发送数据，也不在本进程里抓包：
- 祈愿通过官方祈愿历史接口读取（authkey 由本机 webCaches 提供）；
- 角色/武器/圣遗物通过导入 GOOD / Leyline 文件或手动录入。

## 「读取最新」细节

- 安装位置优先读注册表 `HKCU\Software\miHoYo\HYP\<版本>\hk4e_cn\GameInstallPath`，其次常见路径与各盘扫描。
- authkey 读 `<安装目录>\YuanShen_Data\webCaches\<版本>\Cache\Cache_Data\data_2`，保留原始百分号编码。
- authkey 约 7 天过期；过期时在游戏里重新打开一次「祈愿 → 历史记录」再读取。
- 接口限流（-110/101）会自动退避重试；请求不走系统代理。


## English

**Genshin Data Analyzer** — a portable WPF app for Genshin Impact wish history and account data.

- **Wishes**: import/export UIGF v4 / v2 / v3 and legacy `gacha-list` JSON; incremental fetch from the official wish-history API (only pulls new records).
- **Characters / weapons / artifacts**: import GOOD / Leyline files; artifacts can also be entered manually.
- **Artifact scoring**: crit value + effective rolls + a 0–100 score, with per-character weight presets.
- **Quality of life**: minimize to tray, close prompt with "remember my choice", window fits above the taskbar.

Download the installer or the portable zip from [Releases](https://github.com/yurichina/genshin-data-analyzer/releases).
Author: 半糖西西 · QQ group: 551291779.

Unofficial fan-made tool, not affiliated with HoYoverse / COGNOSPHERE. Use at your own risk.
## 安装版

双击 `原神数据分析-安装程序-v0.2.0.exe`：

- 默认装到 `%LOCALAPPDATA%\Programs\原神数据分析`（可在界面里改）；
- 自动创建桌面 / 开始菜单快捷方式，并写入程序列表（可在 Windows 设置里卸载）；
- 安装目录里有 `卸载.cmd`，也可以直接运行它卸载；
- 安装程序自带 .NET 运行时，约 139 MB，不需要额外环境。

## 打包

```powershell
# 生成纯净版 zip、源码 zip、安装程序到桌面（或 -OutputDir 指定目录）
pwsh -File tools\package.ps1 -OutputDir $env:USERPROFILE\Desktop -Version 0.2.0
```

## 构建

```powershell
# 单文件 WPF 版（.NET 10 SDK）
dotnet publish src\Wish.App -c Release -o dist\原神数据分析

# 无界面核心（调试/脚本）
dotnet publish src\Wish.Cli -c Release -o dist\cli
```

自检：

```powershell
dist\原神数据分析\原神数据分析.exe --selftest
dist\原神数据分析\原神数据分析.exe --dialog-test
```

### 更新游戏数据

`src/Wish.Core/game.json` 由 `tools/gen_game_data.py` 从
[Snap.Metadata](https://github.com/SnapHutaoRemasteringProject/Snap.Metadata) 生成（当前 commit `5acafba`），
包含角色/武器/卡池/圣遗物套装。

`src/Wish.Core/hsr-banners.json` 由 `tools/gen_hsr_banners.py` 生成：
版本/半场/时间与 UP 来自 StarRail-plugin 的 `poolData.js`（miao 的 `poolDetailSr`），
`gacha_id → 池名/UP` 来自 [DimbreathBot/TurnBasedGameData](https://github.com/DimbreathBot/TurnBasedGameData)
的 `GachaBasicInfo` / TextMap / AvatarConfig / EquipmentConfig。新版本卡池变动后重跑：

```powershell
python tools\gen_hsr_banners.py
```

## 目录

```
src/Wish.Core/     共享核心：祈愿/圣遗物模型、评分、UIGF/GOOD 解析、缓存与接口、存储
src/Wish.App/      WPF 界面（发布程序）
src/Wish.Cli/      无界面核心 wishcli
src/Wish.Setup/    安装程序（内嵌纯净版 payload.zip）
tools/             数据生成、图标下载、旧格式转换
docs/              截图
dist/              发布产物
```

## 致谢与许可

- 祈愿数据模型与保底算法参考了开源社区公开的实现。
- 抓包与协议解码能力来自 [Teyvat.me Capture](https://github.com/tawan475/teyvat.me-capture)（MIT）。
- 游戏数据来自 [Snap.Metadata](https://github.com/SnapHutaoRemasteringProject/Snap.Metadata)，图标来自 [Enka.Network](https://enka.network)。
- 星铁卡池时间线与 UP 来自 [StarRail-plugin](https://github.com/TsukinaKasumi/StarRail-plugin)（miao-plugin 的 `poolDetailSr`），
  `gacha_id` 映射来自 [DimbreathBot/TurnBasedGameData](https://github.com/DimbreathBot/TurnBasedGameData)。
- UIGF 格式规范见 [uigf.org](https://uigf.org)。

非官方爱好者项目，与米哈游 / COGNOSPHERE 无关；不修改游戏文件、不向游戏发送数据。使用风险自负。
