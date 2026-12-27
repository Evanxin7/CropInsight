# CropInsight

## v0.1.4 / 版本 0.1.4

Fixed the Simplified Chinese Freshwater label for Ginger Island West and added three English location labels. Gameplay is unchanged.

修复姜岛西部鱼讯面板中 Freshwater 未翻译的问题，中文显示为“姜岛西部 - 淡水”；补齐三个英文地点名称。游戏逻辑不变。

[Download v0.1.4 / 下载 0.1.4](https://github.com/Evanxin7/CropInsight/releases/tag/v0.1.4)

**CropInsight** is a Stardew Valley SMAPI mod that puts crop status, daily weather tips, and fishing information in a compact HUD panel.

> Check your crops at a glance, plan around today's weather, and find today's fish without leaving the farm.

## Features

- **Crop status:** Hover over a crop planted in soil or a garden pot to see its remaining growth days, base growth cycle, and suggested use. The countdown uses the crop's actual progress and assumes it can grow each night.
- **Processing status:** Hover over a loaded keg, preserves jar, dehydrator, or other supported processor to see the product's name and time left in game hours, or whether it is ready to collect.
- **Daily weather briefing:** View tips and cautions for sunny, rainy, stormy, snowy, and green-rain days. Green-rain guidance includes collecting moss and planting trees; saplings have about a 50% chance to grow into mature trees the next day.
- **Today's fish:** The list uses the current game's fish data and filters by season, weather, fishing level, and location conditions. Each fish is shown once with its icon, fishing times, and every known available location. Long location names wrap to two lines.
- **Region grouping:** Fish are ordered by region, with Ginger Island locations grouped together. Long lists can be scrolled.
- **Collapsible panel:** The briefing appears below the money display in the top-right HUD. Click its header to collapse or expand it.
- **Languages:** English and Simplified Chinese.

Processing suggestions compare common single-step recipes by base sale value per input crop. Quality, professions, and machine time aren't part of that comparison. Special crops can show other useful options, such as drying berries in batches or keeping an eligible mature flower near a Bee House. Seasonal wild seeds show their possible harvest type; the exact forage isn't guaranteed.

## Controls

- Hover over a planted crop or a loaded processor to see its status.
- Click the daily briefing header to collapse or expand it.
- Scroll over the expanded panel to browse more fish.

## Requirements

- Stardew Valley 1.6.15 (tested).
- SMAPI 4.2.1 or later.
- No additional mods are required.

This mod displays information in the local HUD and does not intentionally change crop data or save progression. Multiplayer has not been specifically tested; each player who wants the HUD should install the mod locally.

## Installation

1. Install SMAPI.
2. Download and extract the release archive.
3. Put the **CropInsight** folder into the game's **Mods** folder.
4. Make sure the installed path contains `Mods/CropInsight/manifest.json`.

## Notes

Fishing sub-area names use the mod's translations when available; long names wrap to two lines in the panel.

## Build from source

The project targets .NET 6 and uses `Pathoschild.Stardew.ModBuildConfig`.

```powershell
dotnet build .\CropInsight.csproj -c Release
```

To create a release ZIP without deploying it into your game installation:

```powershell
dotnet build .\CropInsight.csproj -c Release -p:EnableModZip=true -p:EnableModDeploy=false
```

## 中文介绍

CropInsight 是一款星露谷物语 SMAPI Mod，将作物状态、每日天气建议和今日鱼讯集中显示在游戏 HUD 中。

### 功能

- **作物状态：** 鼠标悬停在地里或花盆中的作物上，可查看剩余成熟天数、基础生长周期和处理建议。倒计时按当前生长进度计算，假设之后每晚都满足生长条件。
- **加工状态：** 悬停在装有原料的小桶、罐头瓶、烘干机等支持的设备上，可查看成品名和剩余加工时间，精确到游戏内小时。加工完成后会提示可收取。
- **每日天气简报：** 查看晴天、雨天、雷雨、雪天和绿雨的建议与注意事项。绿雨提示包括采集苔藓和种树，树苗第二天约有 50% 几率长成大树。
- **今日鱼讯：** 根据当前游戏中的季节、天气、钓鱼等级和地点条件筛选鱼类。同一种鱼只显示一次，并列出鱼图标、可钓时间和所有已知钓点；过长地点名称会自动换成两行显示。
- **区域排序：** 鱼类按区域分组，姜岛鱼类集中排列；较长的列表可以滚动查看。
- **可收起面板：** 面板位于右上角金额栏下方，点击标题即可收起或展开。
- **中英文：** 提供英文和简体中文文本。

### 使用与需求

将鼠标悬停在作物或已装料的加工设备上查看详情。点击天气鱼讯面板标题可收起或展开，在展开的面板上滚动可浏览更多鱼类。

已在 Stardew Valley 1.6.15 和 SMAPI 4.2.1 上验证，需要 SMAPI 4.2.1 或更高版本，不需要其他 Mod。Mod 在本地 HUD 显示信息，不会主动修改作物数据或存档进度。联机尚未专项测试；想看到面板的玩家需要在自己的客户端安装。

### 安装

1. 安装 SMAPI。
2. 下载并解压发布包。
3. 将 **CropInsight** 文件夹放入游戏的 **Mods** 文件夹。
4. 确认路径为 `Mods/CropInsight/manifest.json`。

鱼类子区域名称优先使用模组译文，过长时最多分两行显示。

建议以每份普通品质作物经过一道加工后的基础售价为准。浆果会另外提示批量加工，适合产花蜜的花卉会提醒把成熟花朵留在蜂房附近。四季野种子长成的采集物不固定，提示会让玩家按实际收获物决定用途。

## 中文宣传语

**少查攻略，多看一眼就出发。** CropInsight 帮你确认作物状态、了解今日天气，并把可钓鱼类按鱼种、地点、时间和区域整理在金额栏下方。想看时展开，需要空间时收起，让每天的种植与钓鱼安排更顺手。

## Development

Evanxin7 designed the features, adjusted the implementation and tested the mod. OpenAI Codex generated most of the code.

本项目由 Evanxin7 设计功能、调整实现并测试，主要代码由 OpenAI Codex 生成。
