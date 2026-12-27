using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.GameData.Locations;
using StardewValley.GameData.Objects;
using StardewValley.Menus;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using StardewValley.TokenizableStrings;

namespace CropInsight;

/// <summary>CropInsight entry point. / CropInsight 模组入口。</summary>
internal sealed partial class ModEntry : Mod
{
    private const int PanelWidth = 280;
    private static int HeaderHeight => Math.Max(34, Game1.smallFont.LineSpacing + 10);
    private const float FishIconScale = 0.45f;

    private const int MaximumVisibleFish = 5;
    private const int FishCategory = -4;
    private const int FruitCategory = -79;
    private const int VegetableCategory = -75;
    private const int ForageCategory = -81;
    private static readonly HashSet<string> IgnoredFishQueryKeys = new(StringComparer.OrdinalIgnoreCase) { "TIME" };
    private static readonly Color PanelTextColor = new(58, 43, 29);
    private static readonly Color PanelSecondaryTextColor = new(92, 76, 58);
    private static readonly Color PanelAccentColor = new(132, 82, 22);

    private ModConfig config = new();
    private List<FishTip> fishTips = new();
    private int fishScrollOffset;
    private int visibleFishRows = 1;
    private bool fishTipsLoaded;
    private Rectangle panelBounds;

    /// <summary>Registers HUD and input handlers. / 注册 HUD 与输入事件处理器。</summary>
    public override void Entry(IModHelper helper)
    {
        this.config = helper.ReadConfig<ModConfig>();
        helper.Events.Display.RenderedHud += this.OnRenderedHud;
        helper.Events.Input.ButtonPressed += this.OnButtonPressed;
        helper.Events.Input.MouseWheelScrolled += this.OnMouseWheelScrolled;
        helper.Events.GameLoop.SaveLoaded += (_, _) => this.RefreshFishTips();
        helper.Events.GameLoop.DayStarted += (_, _) => this.RefreshFishTips();
        this.Monitor.Log("CropInsight loaded successfully.", LogLevel.Info);
    }

    /// <summary>Draws the briefing and hover tooltips. / 绘制天气简报和悬停提示。</summary>
    private void OnRenderedHud(object? sender, RenderedHudEventArgs e)
    {
        if (!Context.IsWorldReady || Game1.activeClickableMenu is not null)
            return;
        if (!this.fishTipsLoaded)
            this.RefreshFishTips();

        this.DrawDailyBriefing(e.SpriteBatch);
        this.DrawCropTooltip(e.SpriteBatch);
        this.DrawProcessingTooltip(e.SpriteBatch);
    }

    /// <summary>Shows crop details on hover. / 悬停作物时显示详细信息。</summary>
    private void DrawCropTooltip(SpriteBatch spriteBatch)
    {
        Vector2 tile = this.Helper.Input.GetCursorPosition().Tile;
        GameLocation location = Game1.currentLocation;
        location.terrainFeatures.TryGetValue(tile, out var feature);
        Crop? crop = (feature as HoeDirt)?.crop;
        if (crop is null && location.Objects.TryGetValue(tile, out var obj) && obj is IndoorPot pot)
            crop = pot.hoeDirt.Value.crop;
        if (crop is null)
            return;

        var cropData = crop.GetData();
        string? wildSeedId = crop.whichForageCrop.Value is "495" or "496" or "497" or "498" ? crop.whichForageCrop.Value : null;
        string? harvestId = crop.forageCrop.Value
            ? crop.whichForageCrop.Value switch { Crop.forageCrop_springOnionID => "399", Crop.forageCrop_gingerID => "829", _ => null }
            : cropData?.HarvestItemId ?? crop.indexOfHarvest.Value;
        string? nameId = wildSeedId ?? harvestId;
        string cropName = ItemRegistry.GetData(nameId)?.DisplayName ?? this.Helper.Translation.Get("crop.unknown");
        if (crop.dead.Value)
        {
            IClickableMenu.drawHoverText(spriteBatch, $"{cropName}{Environment.NewLine}{this.Helper.Translation.Get("tooltip.withered")}", Game1.smallFont);
            return;
        }

        IReadOnlyList<int>? dataPhases = cropData?.DaysInPhase;
        int cycleDays = dataPhases?.Where(days => days > 0).Sum()
            ?? crop.phaseDays.Take(Math.Max(0, crop.phaseDays.Count - 1)).Where(days => days > 0).Sum();
        int regrowDays = cropData?.RegrowDays ?? -1;
        int? daysLeft = GetDaysUntilHarvest(crop);
        string? status = daysLeft switch
        {
            null => null,
            0 => this.Helper.Translation.Get("tooltip.ready").ToString(),
            _ when crop.fullyGrown.Value => this.Helper.Translation.Get("tooltip.regrowing", new { days = daysLeft.Value }).ToString(),
            _ => this.Helper.Translation.Get(daysLeft == 1 ? "tooltip.days-left-one" : "tooltip.days-left", new { days = daysLeft.Value }).ToString()
        };
        string? cycle = cycleDays > 0
            ? this.Helper.Translation.Get(regrowDays > 0 ? "tooltip.cycle-regrow" : "tooltip.cycle", new { days = cycleDays, regrow = regrowDays }).ToString()
            : null;
        string recommendation = wildSeedId is not null
            ? this.Helper.Translation.Get("processing.wild-seeds")
            : this.GetProcessingRecommendation(harvestId);
        string processing = this.Helper.Translation.Get("tooltip.processing", new { recommendation });
        int textWidth = Math.Clamp(Game1.uiViewport.Width - 64, 80, 390);
        string text = string.Join("\n", new[] { status, cropName, cycle, processing }
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(line => Game1.parseText(line, Game1.smallFont, textWidth)));
        IClickableMenu.drawHoverText(spriteBatch, text, Game1.smallFont);
    }

    /// <summary>Counts growth nights from the planted crop's adjusted phases. / 按种下后实际调整的各阶段计算还需生长的夜晚数。</summary>
    internal static int? GetDaysUntilHarvest(Crop crop)
    {
        if (crop.dead.Value)
            return null;
        if (crop.forageCrop.Value)
            return 0;

        // The last phase represents the harvestable sprite and has no growth duration. / 最后一阶段是可收获的外观，不计入生长天数。
        int finalPhase = crop.phaseDays.Count - 1;
        if (finalPhase < 0)
            return null;
        int currentPhase = Math.Max(0, crop.currentPhase.Value);
        int phaseProgress = Math.Max(0, crop.dayOfCurrentPhase.Value);
        if (currentPhase >= finalPhase)
            return crop.fullyGrown.Value ? phaseProgress : 0;

        // Even if fertilizer shortened the current phase below its age, it advances on the next growth night. / 即使肥料缩短了当前阶段，也要到下一个生长夜才会进入下一阶段。
        int days = Math.Max(1, crop.phaseDays[currentPhase] - phaseProgress);
        for (int phase = currentPhase + 1; phase < finalPhase; phase++)
            days += Math.Max(0, crop.phaseDays[phase]);
        return days;
    }

    private string GetProcessingRecommendation(string? harvestItemId)
    {
        var parsed = ItemRegistry.GetData(harvestItemId);
        string key = parsed?.RawData is ObjectData item
            ? GetProcessingKey(parsed.ItemId, item)
            : "processing.unknown";
        return this.Helper.Translation.Get(key);
    }

    /// <summary>Compares base sale value per crop for common recipes, with separate tips for bulk batches. / 按每份作物比较常用配方的基础售价，并单独提示批量做法。</summary>
    internal static string GetProcessingKey(string itemId, ObjectData item)
    {
        string? special = itemId switch
        {
            "304" => "processing.hops",
            "262" => "processing.wheat",
            "433" => "processing.coffee",
            "815" => "processing.tea",
            "271" => "processing.rice",
            "284" => "processing.beet",
            "417" => "processing.sweet-gem-berry",
            "421" => "processing.sunflower",
            "270" => "processing.corn",
            "398" => "processing.grape",
            "889" => "processing.qi-fruit",
            "771" => "processing.fiber",
            _ => null
        };
        if (special is not null)
            return special;

        if (item.Category == FruitCategory)
        {
            bool bulk = itemId is "258" or "282" or "410";
            bool wine = 3L * item.Price > 2L * item.Price + 50;
            return wine
                ? (bulk ? "processing.fruit-wine-bulk" : "processing.fruit-wine")
                : (bulk ? "processing.fruit-preserves-bulk" : "processing.fruit-preserves");
        }

        if (item.Category == VegetableCategory || item.Category == ForageCategory && item.Edibility >= 1)
        {
            if (item.ContextTags?.Contains("edible_mushroom") == true)
                return "processing.mushroom";
            return 9L * item.Price / 4 > 2L * item.Price + 50
                ? "processing.vegetable-juice"
                : "processing.vegetable-pickles";
        }

        return itemId is "591" or "597" or "376" or "593" or "595"
            ? "processing.flower-honey"
            : "processing.sell";
    }

    /// <summary>Builds today's schedule from game data. / 根据游戏数据生成今日鱼讯。</summary>
    private void RefreshFishTips()
    {
        if (!Context.IsWorldReady)
            return;
        try
        {
            var fishData = this.Helper.GameContent.Load<Dictionary<string, string>>("Data/Fish");
            var locations = this.Helper.GameContent.Load<Dictionary<string, LocationData>>("Data/Locations");
            var candidates = new List<FishCatch>();
            locations.TryGetValue("Default", out LocationData? defaults);
            IEnumerable<SpawnFishData> globalFish = defaults?.Fish ?? Enumerable.Empty<SpawnFishData>();

            foreach (var (locationKey, locationData) in locations)
            {
                // Filter event locations before listing their fish. / 先按活动开放时间筛选地点，再显示鱼讯。
                // The Night Market submarine is open only on Winter 15–17. / 夜市潜水艇仅在冬季15日至17日开放。
                if (locationKey.Equals("Submarine", StringComparison.OrdinalIgnoreCase)
                    && (!Game1.currentSeason.Equals("winter", StringComparison.OrdinalIgnoreCase) || Game1.dayOfMonth is < 15 or > 17))
                    continue;
                if (locationKey.Equals("Default", StringComparison.OrdinalIgnoreCase) || locationKey.Equals("Temp", StringComparison.OrdinalIgnoreCase) || locationData.Fish is null)
                    continue;
                string locationName = GetLocationDisplayName(locationKey, locationData);
                GameLocation? fishLocation = Game1.getLocationFromName(locationKey);
                bool rainy = fishLocation?.IsRainingHere() ?? Game1.isRaining;
                Season season = fishLocation?.GetSeason() ?? Game1.season;
                foreach (SpawnFishData spawn in globalFish.Concat(locationData.Fish))
                {
                    if (spawn is null || string.IsNullOrWhiteSpace(spawn.ItemId) || spawn.Chance <= 0 || spawn.RequireMagicBait)
                        continue;
                    if (spawn.Season.HasValue && spawn.Season.Value != season)
                        continue;
                    if (spawn.MinFishingLevel > Game1.player.FishingLevel)
                        continue;

                    string itemId = spawn.ItemId;
                    string fishId = itemId.StartsWith("(O)", StringComparison.OrdinalIgnoreCase) ? itemId[3..] : itemId;
                    if (!fishData.TryGetValue(fishId, out string? rawData) && !fishData.TryGetValue(itemId, out rawData))
                        continue;

                    if (!string.IsNullOrWhiteSpace(spawn.Condition))
                    {
                        GameLocation checkLocation = fishLocation ?? Game1.currentLocation;
                        if (!GameStateQuery.CheckConditions(spawn.Condition, checkLocation, Game1.player, null, null, null, IgnoredFishQueryKeys))
                            continue;
                    }

                    List<(int Start, int End)> ranges = GetSpawnFishTimeRanges(rawData, spawn.IgnoreFishDataRequirements, rainy, Game1.player.FishingLevel);
                    // Limit submarine fishing to Night Market hours. / 潜水艇鱼讯限制在夜市开放时段内。
                    if (locationKey.Equals("Submarine", StringComparison.OrdinalIgnoreCase))
                    {
                        ranges = ranges
                            .Select(range => (Start: Math.Max(range.Start, 1700), End: Math.Min(range.End, 2300)))
                            .Where(range => range.End > range.Start)
                            .ToList();
                    }
                    if (ranges.Count == 0)
                        continue;
                    string qualifiedId = $"(O){fishId}";
                    if (spawn.CatchLimit >= 0 && Game1.player.fishCaught.TryGetValue(qualifiedId, out int[] caught)
                        && caught.Length > 0 && caught[0] >= spawn.CatchLimit)
                        continue;
                    string areaName = GetFishAreaDisplayName(locationData, spawn);
                    string fullLocation = string.IsNullOrWhiteSpace(areaName) ? locationName : $"{locationName} - {areaName}";
                    AddFishCatch(candidates, fishId, locationKey, fullLocation, ranges);
                }
            }

            // These catches are supplied by MineShaft.getFish, outside Data/Locations. / 这些鱼来自 MineShaft.getFish 的单独逻辑。
            foreach ((string fishId, int floor) in new[] { ("158", 20), ("161", 60), ("162", 100) })
            {
                if (fishData.ContainsKey(fishId))
                {
                    string floorName = this.Helper.Translation.Get("fish.mine-floor", new { floor });
                    AddFishCatch(candidates, fishId, "UndergroundMine", floorName, new[] { (600, 2600) });
                }
            }

            this.fishTips = candidates
                .GroupBy(entry => entry.FishId, StringComparer.Ordinal)
                .Select(group =>
                {
                    FishCatch first = group.First();
                    List<FishLocationTip> fishLocations = group
                        .GroupBy(entry => (entry.RegionKey, entry.Location))
                        .Select(locationGroup => new FishLocationTip(
                            locationGroup.Key.Location,
                            string.Join(", ", MergeFishTimeRanges(locationGroup.Select(entry => (entry.StartTime, entry.EndTime)))
                                .Select(range => this.FormatTimeRange(range.Start, range.End))),
                            locationGroup.Min(entry => entry.StartTime),
                            locationGroup.Key.RegionKey,
                            locationGroup.Min(entry => entry.RegionOrder)))
                        .OrderBy(location => location.RegionOrder)
                        .ThenBy(location => location.Location, StringComparer.CurrentCulture)
                        .ToList();
                    FishLocationTip firstLocation = fishLocations[0];
                    return new FishTip(first.Name, group.Min(entry => entry.StartTime), first.FishItem, firstLocation.RegionKey, firstLocation.RegionOrder, fishLocations);
                })
                .OrderBy(entry => entry.RegionOrder)
                .ThenBy(entry => entry.StartTime)
                .ThenBy(entry => entry.Name, StringComparer.CurrentCulture)
                .ToList();
            this.fishScrollOffset = 0;
            this.fishTipsLoaded = true;
        }
        catch (Exception ex)
        {
            this.fishTips.Clear();
            this.fishScrollOffset = 0;
            this.fishTipsLoaded = true;
            this.Monitor.Log($"Couldn't build today's fish list from game data: {ex.Message}", LogLevel.Warn);
        }
    }

    private static void AddFishCatch(
        List<FishCatch> candidates,
        string fishId,
        string locationKey,
        string locationName,
        IEnumerable<(int Start, int End)> ranges)
    {
        StardewValley.Object fishItem;
        try
        {
            if (ItemRegistry.Create($"(O){fishId}") is not StardewValley.Object created || created.Category != FishCategory)
                return;
            fishItem = created;
        }
        catch
        {
            return;
        }

        (string regionKey, int regionOrder) = GetFishingRegion(locationKey);
        foreach ((int start, int end) in ranges)
            candidates.Add(new FishCatch(fishId, fishItem.DisplayName, locationName, start, end, fishItem, regionKey, regionOrder));
    }

    /// <summary>Draws the collapsible briefing. / 绘制可折叠的每日简报。</summary>
    private void DrawDailyBriefing(SpriteBatch spriteBatch)
    {
        Rectangle anchor = this.GetPanelAnchorBounds();
        int width = anchor.Width;
        int x = anchor.X;
        int y = anchor.Y;
        int lineSpacing = Game1.smallFont.LineSpacing;
        string weatherKey = this.GetWeatherKey();

        if (this.config.BriefingCollapsed)
        {
            this.panelBounds = new Rectangle(x, y, width, HeaderHeight);
            DrawPanel(spriteBatch, this.panelBounds);
            this.DrawHeader(spriteBatch, x, y, width);
            return;
        }

        string tip = this.Helper.Translation.Get($"weather.{weatherKey}.tip");
        string caution = this.Helper.Translation.Get($"weather.{weatherKey}.caution");
        float textWidth = width - 24;
        List<string> tipLines = WrapText(Game1.smallFont, tip, textWidth);
        List<string> cautionLines = WrapText(Game1.smallFont, caution, textWidth);
        int titleY = y + HeaderHeight + 4;
        int tipY = titleY + lineSpacing;
        int cautionY = tipY + tipLines.Count * lineSpacing + 2;
        int fishTitleY = cautionY + cautionLines.Count * lineSpacing + 4;
        int rowsY = fishTitleY + lineSpacing + 4;
        int availableFishHeight = Math.Max(1, Game1.uiViewport.Height - rowsY - lineSpacing - 24);
        var visibleFish = new List<(int Index, bool ShowRegion, int Height)>();
        int fishContentHeight = 0;

        if (this.fishTips.Count == 0)
        {
            this.visibleFishRows = 1;
            fishContentHeight = lineSpacing + 8;
        }
        else
        {
            string? previousRegion = null;
            for (int index = this.fishScrollOffset; index < this.fishTips.Count && visibleFish.Count < MaximumVisibleFish; index++)
            {
                FishTip fish = this.fishTips[index];
                bool showRegion = visibleFish.Count == 0 || !string.Equals(fish.RegionKey, previousRegion, StringComparison.Ordinal);
                int cardHeight = GetFishCardHeight(fish, lineSpacing, showRegion, textWidth);
                if (visibleFish.Count > 0 && fishContentHeight + cardHeight > availableFishHeight)
                    break;

                visibleFish.Add((index, showRegion, cardHeight));
                fishContentHeight += cardHeight;
                previousRegion = fish.RegionKey;
            }
            this.visibleFishRows = Math.Max(1, visibleFish.Count);
        }

        int height = rowsY - y + fishContentHeight + lineSpacing + 8;
        this.panelBounds = new Rectangle(x, y, width, height);
        DrawPanel(spriteBatch, this.panelBounds);
        this.DrawHeader(spriteBatch, x, y, width);
        DrawText(spriteBatch, this.Helper.Translation.Get($"weather.{weatherKey}.title"), x + 12, titleY, textWidth, PanelAccentColor);
        DrawLines(spriteBatch, tipLines, x + 12, tipY, textWidth, PanelTextColor);
        DrawLines(spriteBatch, cautionLines, x + 12, cautionY, textWidth, PanelSecondaryTextColor);
        DrawText(spriteBatch, this.Helper.Translation.Get("fish.title"), x + 12, fishTitleY, textWidth, PanelAccentColor);

        if (this.fishTips.Count == 0)
        {
            DrawText(spriteBatch, this.Helper.Translation.Get("fish.none"), x + 12, rowsY + 4, textWidth, PanelSecondaryTextColor);
            return;
        }

        int cursorY = rowsY;
        foreach ((int index, bool showRegion, int _) in visibleFish)
        {
            FishTip entry = this.fishTips[index];
            if (showRegion)
            {
                DrawText(spriteBatch, this.Helper.Translation.Get($"fish.region.{entry.RegionKey}"), x + 12, cursorY, textWidth, PanelAccentColor);
                cursorY += lineSpacing + 4;
            }
            else
                DrawRule(spriteBatch, x + 10, cursorY, width - 20, Color.Gray * 0.45f);

            float iconSize = Game1.tileSize * FishIconScale;
            int fishTitleHeight = Math.Max(lineSpacing, (int)Math.Ceiling(iconSize)) + 6;
            float fishNameWidth = Math.Max(30, textWidth - iconSize - 12);
            string fishName = FitText(entry.Name, fishNameWidth);
            DrawText(spriteBatch, fishName, x + 12, cursorY + 2, fishNameWidth, PanelTextColor);

            float iconX = x + 12 + Game1.smallFont.MeasureString(fishName).X + 3;
            float iconY = cursorY + 2 + (fishTitleHeight - 6 - iconSize) / 2f;
            float menuCenteringOffset = (1f - FishIconScale) * Game1.tileSize / 2f;
            entry.FishItem.drawInMenu(
                spriteBatch,
                new Vector2(iconX - menuCenteringOffset, iconY - menuCenteringOffset),
                FishIconScale,
                1f,
                0.9f,
                StackDrawType.Hide,
                Color.White,
                false);
            cursorY += fishTitleHeight + 2;

            foreach (FishLocationTip location in entry.Locations)
            {
                float timeWidth = Game1.smallFont.MeasureString(location.Time).X;
                float locationWidth = Math.Max(30, textWidth - timeWidth - 12);
                List<string> locationLines = WrapText(Game1.smallFont, location.Location, locationWidth);
                if (locationLines.Count > 2)
                {
                    locationLines = locationLines.Take(2).ToList();
                    locationLines[1] = FitText(locationLines[1] + "…", locationWidth);
                }
                DrawLines(spriteBatch, locationLines, x + 18, cursorY, locationWidth, PanelSecondaryTextColor);
                DrawText(spriteBatch, location.Time, (int)(x + 12 + textWidth - timeWidth), cursorY, timeWidth + 2, PanelTextColor);
                cursorY += Math.Max(1, locationLines.Count) * lineSpacing + 2;
            }
            cursorY += 4;
        }

        int endIndex = Math.Min(this.fishTips.Count, this.fishScrollOffset + visibleFish.Count);
        string footer = this.Helper.Translation.Get("fish.scroll", new { first = this.fishScrollOffset + 1, last = endIndex, total = this.fishTips.Count });
        DrawText(spriteBatch, footer, x + 12, y + height - lineSpacing - 4, textWidth, PanelSecondaryTextColor);
    }

    /// <summary>Calculates a fish card's height. / 计算鱼类卡片所需高度。</summary>
    private static int GetFishCardHeight(FishTip fish, int lineSpacing, bool showRegion, float textWidth)
    {
        int regionHeight = showRegion ? lineSpacing + 4 : 0;
        int titleHeight = Math.Max(lineSpacing, (int)Math.Ceiling(Game1.tileSize * FishIconScale)) + 6;
        int locationsHeight = fish.Locations.Sum(location =>
        {
            float timeWidth = Game1.smallFont.MeasureString(location.Time).X;
            float locationWidth = Math.Max(30, textWidth - timeWidth - 12);
            int lineCount = Math.Min(2, Math.Max(1, WrapText(Game1.smallFont, location.Location, locationWidth).Count));
            return lineCount * lineSpacing + 2;
        });
        return regionHeight + titleHeight + 2 + locationsHeight + 4;
    }

    /// <summary>Draws the title and collapse control. / 绘制标题与折叠按钮。</summary>
    private void DrawHeader(SpriteBatch batch, int x, int y, int width)
    {
        DrawText(batch, this.Helper.Translation.Get("briefing.title"), x + 12, y + 8, width - 56, PanelTextColor);
        DrawText(batch, this.config.BriefingCollapsed ? "[+]" : "[-]", x + width - 42, y + 8, 30, PanelAccentColor);
        DrawRule(batch, x + 8, y + HeaderHeight - 1, width - 16, Color.SandyBrown * 0.8f);
    }

    /// <summary>Draws a panel background. / 绘制面板背景。</summary>
    private static void DrawPanel(SpriteBatch batch, Rectangle bounds)
    {
        IClickableMenu.drawTextureBox(batch, Game1.menuTexture, new Rectangle(0, 256, 60, 60), bounds.X, bounds.Y, bounds.Width, bounds.Height, Color.White, 1f, false);
    }

    /// <summary>Draws a separator. / 绘制分隔线。</summary>
    private static void DrawRule(SpriteBatch batch, int x, int y, int width, Color color)
    {
        batch.Draw(Game1.staminaRect, new Rectangle(x, y, width, 1), color);
    }
    /// <summary>Draws text within the panel width. / 将文本限制在面板宽度内。</summary>
    private static string FitText(string text, float maxWidth)
    {
        string fitted = text;
        while (fitted.Length > 1 && Game1.smallFont.MeasureString(fitted).X > maxWidth)
            fitted = fitted[..^1];
        return fitted.Length == text.Length ? fitted : fitted.TrimEnd() + "...";
    }
    private static void DrawText(SpriteBatch batch, string text, int x, int y, float maxWidth, Color color)
    {
        SpriteFont font = Game1.smallFont;
        string fitted = text;
        const string ellipsis = "…";
        if (font.MeasureString(fitted).X > maxWidth)
        {
            while (fitted.Length > 0 && font.MeasureString(fitted + ellipsis).X > maxWidth)
                fitted = fitted[..^1];
            fitted = fitted.TrimEnd() + ellipsis;
        }
        batch.DrawString(font, fitted, new Vector2(x, y), color);
    }

    /// <summary>Draws wrapped text. / 绘制自动换行的文本。</summary>
    private static void DrawLines(SpriteBatch batch, IReadOnlyList<string> lines, int x, int y, float maxWidth, Color color)
    {
        int lineSpacing = Game1.smallFont.LineSpacing;
        for (int index = 0; index < lines.Count; index++)
            DrawText(batch, lines[index], x, y + index * lineSpacing, maxWidth, color);
    }

    /// <summary>Wraps text to the available width. / 按可用宽度拆分文本。</summary>
    private static List<string> WrapText(SpriteFont font, string text, float maxWidth)
    {
        var lines = new List<string>();
        var current = new StringBuilder();
        foreach (char character in text)
        {
            if (character == '\n')
            {
                lines.Add(current.ToString());
                current.Clear();
                continue;
            }
            current.Append(character);
            if (current.Length > 1 && font.MeasureString(current.ToString()).X > maxWidth)
            {
                char overflow = current[^1];
                current.Length--;
                lines.Add(current.ToString());
                current.Clear();
                current.Append(overflow);
            }
        }
        if (current.Length > 0)
            lines.Add(current.ToString());
        return lines;
    }

    /// <summary>Toggles the panel on header click. / 点击标题栏切换面板折叠状态。</summary>
    private void OnButtonPressed(object? sender, ButtonPressedEventArgs e)
    {
        if (!Context.IsWorldReady || Game1.activeClickableMenu is not null || e.Button != SButton.MouseLeft)
            return;
        Rectangle header = this.GetHeaderBounds();
        Vector2 cursor = Utility.ModifyCoordinatesForUIScale(e.Cursor.ScreenPixels);
        if (!header.Contains((int)cursor.X, (int)cursor.Y))
            return;
        this.config.BriefingCollapsed = !this.config.BriefingCollapsed;
        this.Helper.WriteConfig(this.config);
        this.Helper.Input.Suppress(e.Button);
    }

    /// <summary>Scrolls the fish list over the panel. / 在面板上滚动鱼类列表。</summary>
    private void OnMouseWheelScrolled(object? sender, MouseWheelScrolledEventArgs e)
    {
        if (!Context.IsWorldReady || Game1.activeClickableMenu is not null || this.config.BriefingCollapsed)
            return;
        Rectangle panel = this.GetPanelBounds();
        Vector2 cursor = Utility.ModifyCoordinatesForUIScale(e.Position.ScreenPixels);
        if (!panel.Contains((int)cursor.X, (int)cursor.Y) || this.fishTips.Count <= this.visibleFishRows)
            return;
        this.fishScrollOffset = Math.Clamp(this.fishScrollOffset - Math.Sign(e.Delta), 0, Math.Max(0, this.fishTips.Count - this.visibleFishRows));
    }

    /// <summary>Returns panel header bounds. / 返回面板标题栏范围。</summary>
    private Rectangle GetPanelAnchorBounds()
    {
        DayTimeMoneyBox? hud = Game1.dayTimeMoneyBox;
        int width = hud is null
            ? Math.Min(PanelWidth, Game1.uiViewport.Width - 16)
            : Math.Min(PanelWidth, Math.Max(1, DayTimeMoneyBox.width));
        width = Math.Min(width, Math.Max(1, Game1.uiViewport.Width - 16));
        int x = hud is null
            ? Math.Max(8, Game1.uiViewport.Width - width - 8)
            : hud.xPositionOnScreen + DayTimeMoneyBox.width - width;
        int y = hud is null ? 174 : hud.yPositionOnScreen + DayTimeMoneyBox.height + 6;
        x = Math.Clamp(x, 8, Math.Max(8, Game1.uiViewport.Width - width - 8));
        y = Math.Clamp(y, 8, Math.Max(8, Game1.uiViewport.Height - HeaderHeight - 8));
        return new Rectangle(x, y, width, HeaderHeight);
    }

    private Rectangle GetHeaderBounds() => new(this.panelBounds.X, this.panelBounds.Y, this.panelBounds.Width, HeaderHeight);

    /// <summary>Returns expanded panel bounds. / 返回展开面板范围。</summary>
    private Rectangle GetPanelBounds() => this.panelBounds;

    /// <summary>Sorts fishing spots into broad regions. / 将钓鱼地点归入大区域。</summary>
    private static (string Key, int Order) GetFishingRegion(string locationKey)
    {
        if (locationKey.StartsWith("Island", StringComparison.OrdinalIgnoreCase))
            return ("ginger-island", 0);
        if (locationKey.Equals("Beach", StringComparison.OrdinalIgnoreCase)
            || locationKey.Equals("BeachNightMarket", StringComparison.OrdinalIgnoreCase)
            || locationKey.Equals("Submarine", StringComparison.OrdinalIgnoreCase)
            || locationKey.Contains("Ocean", StringComparison.OrdinalIgnoreCase))
            return ("ocean", 1);
        if (locationKey.Contains("Mountain", StringComparison.OrdinalIgnoreCase)
            || locationKey.Contains("Mine", StringComparison.OrdinalIgnoreCase)
            || locationKey.Contains("Railroad", StringComparison.OrdinalIgnoreCase)
            || locationKey.Contains("Summit", StringComparison.OrdinalIgnoreCase)
            || locationKey.Contains("Volcano", StringComparison.OrdinalIgnoreCase)
            || locationKey.Contains("Caldera", StringComparison.OrdinalIgnoreCase))
            return ("mountain", 2);
        if (locationKey.Contains("Town", StringComparison.OrdinalIgnoreCase)
            || locationKey.Equals("BusStop", StringComparison.OrdinalIgnoreCase)
            || locationKey.Contains("Sewer", StringComparison.OrdinalIgnoreCase))
            return ("town", 3);
        if (locationKey.Contains("Forest", StringComparison.OrdinalIgnoreCase)
            || locationKey.Contains("Backwoods", StringComparison.OrdinalIgnoreCase)
            || locationKey.Contains("Woods", StringComparison.OrdinalIgnoreCase)
            || locationKey.Contains("Farm", StringComparison.OrdinalIgnoreCase)
            || locationKey.Contains("Witch", StringComparison.OrdinalIgnoreCase))
            return ("forest", 4);
        if (locationKey.Contains("Desert", StringComparison.OrdinalIgnoreCase))
            return ("desert", 5);
        return ("other", 6);
    }
    /// <summary>Gets today's weather type. / 获取今日天气类型。</summary>
    private string GetWeatherKey()
    {
        if (Game1.isGreenRain) return "green";
        if (Game1.isLightning) return "storm";
        if (Game1.isRaining) return "rain";
        if (Game1.isSnowing) return "snow";
        return "sunny";
    }

    /// <summary>Resolves a translated location name. / 获取已汉化的地点名称。</summary>
    private string GetLocationDisplayName(string key, LocationData data)
    {
        string? translated = this.GetTranslationValue($"location.{key}");
        if (!string.IsNullOrWhiteSpace(translated))
            return translated;

        string value = string.IsNullOrWhiteSpace(data.DisplayName) ? key : data.DisplayName;
        return TokenParser.ParseText(value, null, null, Game1.player);
    }

    /// <summary>Gets a translated string when the current locale defines it. / 返回当前语言中已配置的译文。</summary>
    private string? GetTranslationValue(string key)
    {
        if (!this.Helper.Translation.ContainsKey(key))
            return null;
        Translation translation = this.Helper.Translation.Get(key);
        return translation.ToString();
    }

    /// <summary>Resolves a fish area name. / 获取鱼类区域名称。</summary>
    private string GetFishAreaDisplayName(LocationData location, SpawnFishData spawn)
    {
        if (string.IsNullOrWhiteSpace(spawn.FishAreaId))
            return string.Empty;

        string? translated = this.GetTranslationValue($"area.{spawn.FishAreaId}");
        if (!string.IsNullOrWhiteSpace(translated))
            return translated;

        if (!location.FishAreas.TryGetValue(spawn.FishAreaId, out var area) || string.IsNullOrWhiteSpace(area.DisplayName))
            return spawn.FishAreaId;
        return TokenParser.ParseText(area.DisplayName, null, null, Game1.player);
    }
    /// <summary>Applies the time, weather, and level rules of a rod catch. / 应用鱼竿钓获的时间、天气和等级条件。</summary>
    internal static List<(int Start, int End)> GetSpawnFishTimeRanges(string rawData, bool ignoreFishData, bool rainy, int fishingLevel)
    {
        string[] fields = rawData.Split('/');
        if (fields.Length <= 1 || fields[1].Equals("trap", StringComparison.OrdinalIgnoreCase))
            return new();
        if (ignoreFishData)
            return new() { (600, 2600) };
        if (fields.Length <= 7
            || fields[7].Equals("rainy", StringComparison.OrdinalIgnoreCase) && !rainy
            || fields[7].Equals("sunny", StringComparison.OrdinalIgnoreCase) && rainy)
            return new();
        if (fields.Length > 12 && int.TryParse(fields[12], out int minimumLevel) && fishingLevel < minimumLevel)
            return new();
        return ParseTimeRanges(fields[5]);
    }

    /// <summary>Joins overlapping windows for a fish at one location. / 将同一地点同种鱼的重叠时段合并。</summary>
    private static List<(int Start, int End)> MergeFishTimeRanges(IEnumerable<(int Start, int End)> ranges)
    {
        var merged = new List<(int Start, int End)>();
        foreach ((int start, int end) in ranges.OrderBy(range => range.Start))
        {
            if (merged.Count > 0 && start <= merged[^1].End)
                merged[^1] = (merged[^1].Start, Math.Max(merged[^1].End, end));
            else
                merged.Add((start, end));
        }
        return merged;
    }

    /// <summary>Parses fish time ranges. / 解析鱼类可出现的时间段。</summary>
    private static List<(int Start, int End)> ParseTimeRanges(string raw)
    {
        MatchCollection matches = Regex.Matches(raw, @"(?<!\d)\d{3,4}(?!\d)");
        var ranges = new List<(int Start, int End)>();
        for (int index = 0; index + 1 < matches.Count; index += 2)
        {
            if (!int.TryParse(matches[index].Value, out int start) || !int.TryParse(matches[index + 1].Value, out int end))
                continue;
            if (start / 100 > 26 || end / 100 > 26 || start % 100 >= 60 || end % 100 >= 60 || end <= start)
                continue;
            ranges.Add((start, end));
        }
        if (ranges.Count == 0 && string.IsNullOrWhiteSpace(raw))
            ranges.Add((600, 2600));
        return ranges;
    }

    /// <summary>Formats a fish time range. / 格式化鱼类出现时间段。</summary>
    private string FormatTimeRange(int start, int end)
    {
        string nextDay = this.Helper.Translation.Get("fish.next-day");
        return $"{FormatTime(start, nextDay)}-{FormatTime(end, nextDay)}";
    }

    /// <summary>Formats Stardew Valley time. / 格式化星露谷游戏时间。</summary>
    private static string FormatTime(int time, string nextDay)
    {
        int hour = time / 100;
        int minute = time % 100;
        return hour >= 24 ? $"{nextDay}{hour - 24:D2}:{minute:D2}" : $"{hour:D2}:{minute:D2}";
    }

    private sealed record FishCatch(string FishId, string Name, string Location, int StartTime, int EndTime, StardewValley.Object FishItem, string RegionKey, int RegionOrder);

    private sealed record FishLocationTip(string Location, string Time, int StartTime, string RegionKey, int RegionOrder);

    private sealed record FishTip(string Name, int StartTime, StardewValley.Object FishItem, string RegionKey, int RegionOrder, IReadOnlyList<FishLocationTip> Locations);

    /// <summary>Mod configuration. / Mod 配置。</summary>
    private sealed class ModConfig
    {
        /// <summary>Whether the briefing starts collapsed. / 设置每日简报是否默认折叠。</summary>
        public bool BriefingCollapsed { get; set; }
    }
}











