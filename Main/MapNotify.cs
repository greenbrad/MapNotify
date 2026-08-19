using ExileCore;
using ExileCore.PoEMemory.Components;
using ExileCore.PoEMemory.Elements;
using ExileCore.PoEMemory.Elements.InventoryElements;
using ExileCore.PoEMemory.MemoryObjects;
using ExileCore.Shared.Cache;
using ExileCore.Shared.Enums;
using ExileCore.Shared.Helpers;
using ImGuiNET;
using SharpDX;
using System;
using System.Collections.Generic;
using System.Linq;
using nuVector2 = System.Numerics.Vector2;
using nuVector4 = System.Numerics.Vector4;

namespace MapNotify;

public partial class MapNotify : BaseSettingsPlugin<MapNotifySettings>
{
    private RectangleF windowArea;
    private static GameController gameController;
    private static IngameState ingameState;
    public static Dictionary<string, StyledText> WarningDictionary;
    public static Dictionary<string, StyledText> BadModsDictionary;
    public static MapNotifySettings PluginSettings;
    private static string searchFilter = string.Empty;
    private static int lastSearchMatchCount;
    private CachedValue<List<NormalInventoryItem>> _inventoryItems;
    private CachedValue<(int stashIndex, List<NormalInventoryItem>)> _stashItems;

    public MapNotify()
    {
    }

    private List<NormalInventoryItem> GetInventoryItems()
    {
        var result = new List<NormalInventoryItem>();
		if (ingameState?.IngameUi?.InventoryPanel?.IsVisible == true)
		{
			var playerInv = ingameState.IngameUi.InventoryPanel[InventoryIndex.PlayerInventory];
			var visible = playerInv?.VisibleInventoryItems;
			if (visible != null && visible.Count > 0)
			{
				foreach (var it in visible)
				{
					if (it?.Item != null)
					{
						var baseType = gameController.Files.BaseItemTypes.Translate(it.Item.Path);
						var classID = baseType?.ClassName ?? string.Empty;
						if (classID.Contains("Map") || it.Item.Path.Contains("Map"))
							result.Add(it);
					}
				}
			}
		}
        return result;
    }

    private (int stashIndex, List<NormalInventoryItem>) GetStashItems()
    {
        var result = new List<NormalInventoryItem>();
        var stashIndex = -1;
		if (ingameState?.IngameUi?.StashElement?.IsVisible == true &&
			ingameState.IngameUi.StashElement.VisibleStash != null)
		{
			stashIndex = ingameState.IngameUi.StashElement.IndexVisibleStash;

			var visibleInv = ingameState.IngameUi.StashElement.VisibleStash.VisibleInventoryItems;
			if (visibleInv != null && visibleInv.Count > 0)
			{
				foreach (var it in visibleInv)
				{
					if (it?.Item != null)
					{
						var baseType = gameController.Files.BaseItemTypes.Translate(it.Item.Path);
						var classID = baseType?.ClassName ?? string.Empty;
						if (classID.Contains("Map") || it.Item.Path.Contains("Map"))
							result.Add(it);
					}
				}
			}
		}
        return (stashIndex, result);
    }

    public override bool Initialise()
    {
        base.Initialise();
        Name = "Map Mod Notifications";
        windowArea = GameController.Window.GetWindowRectangle();
        WarningDictionary = LoadConfigs();
        BadModsDictionary = LoadConfigBadMod();
        gameController = GameController;
        ingameState = gameController.IngameState;
        PluginSettings = Settings;
        _inventoryItems = new TimeCache<List<NormalInventoryItem>>(GetInventoryItems, Settings.InventoryCacheInterval);
        _stashItems = new TimeCache<(int stashIndex, List<NormalInventoryItem>)>(GetStashItems, Settings.StashCacheInterval);
        return true;
    }

    public static nuVector2 boxSize;
    public static float maxSize;
    public static float rowSize;
    public static int lastCol;

    public nuVector4? GetObjectiveColor(ObjectiveType rarity)
    {
        switch (rarity)
        {
            case ObjectiveType.None:
                goto default;
            case ObjectiveType.ElderGuardian:
                if (Settings.ElderGuardianBorder)
                    return Settings.ElderGuardian;

                goto default;
            case ObjectiveType.ShaperGuardian:
                if (Settings.ShaperGuardianBorder)
                    return Settings.ShaperGuardian;

                goto default;
            case ObjectiveType.Harvest:
                if (Settings.HarvestBorder)
                    return Settings.Harvest;

                goto default;
            case ObjectiveType.Delirium:
                if (Settings.DeliriumBorder)
                    return Settings.Delirium;

                goto default;
            case ObjectiveType.Blighted:
                if (Settings.BlightedBorder)
                    return Settings.Blighted;

                goto default;
            case ObjectiveType.Metamorph:
                if (Settings.MetamorphBorder)
                    return Settings.Metamorph;

                goto default;
            case ObjectiveType.Legion:
                if (Settings.LegionBorder)
                    return Settings.Legion;

                goto default;
            case ObjectiveType.BlightEncounter:
                if (Settings.BlightEncounterBorder)
                    return Settings.BlightEncounter;

                goto default;
            default:
                return null;
        }
    }


    public void RenderItem(NormalInventoryItem Item, Entity Entity, bool isInventory = false, int mapNum = 0)
    {
        var entity = Entity;
        var item = Item;
        if (entity.Address != 0 && entity.IsValid)
        {
            // Base and Class ID
            var baseType = gameController.Files.BaseItemTypes.Translate(entity.Path);
            var classID = baseType.ClassName ?? string.Empty;
            // Not map, heist or watchstone or normal rarity heist
            if (!classID.Contains("Map") && !classID.Equals(string.Empty) &&
                !entity.Path.Contains("BreachFragment") &&
                !entity.Path.Contains("CurrencyElderFragment") &&
                !entity.Path.Contains("ShaperFragment") &&
                !entity.Path.Contains("VaalFragment2_") &&
                !classID.Contains("HeistContract") && !classID.Contains("HeistBlueprint") &&
                !classID.Contains("AtlasRegionUpgradeItem") &&
                !entity.Path.Contains("MavenMap") ||
                (classID.Contains("HeistContract") || classID.Contains("HeistBlueprint")) && entity.GetComponent<Mods>()?.ItemRarity == ItemRarity.Normal) return;

            if (!Settings.ShowForHeist && (classID.Contains("HeistContract") || classID.Contains("HeistBlueprint"))) return;
            if (!Settings.ShowForWatchstones && classID.Contains("AtlasRegionUpgradeItem")) return;
            if (!Settings.ShowForInvitations && (classID.Contains("MavenMap") || classID.Contains("MiscMapItem"))) return;

            // Evaluate
            var ItemDetails = Entity.GetHudComponent<ItemDetails>();
            if (ItemDetails == null)
            {
                ItemDetails = new ItemDetails(Item, Entity);
                Entity.SetHudComponent(ItemDetails);
            }
            if (Settings.AlwaysShowTooltip || ItemDetails.ActiveWarnings.Count > 0)
            {
                // get alerts, watchstones and heists with no warned mods have no name to show
                if ((classID.Contains("AtlasRegionUpgradeItem") ||
                     classID.Contains("HeistContract") ||
                     classID.Contains("HeistBlueprint")) &&
                    ItemDetails.ActiveWarnings.Count == 0) return;
                // Get mouse position
                var boxOrigin = new nuVector2(MouseLite.GetCursorPositionVector().X + 25, MouseLite.GetCursorPositionVector().Y);

                // Pad vertically as well if using ninja pricer tooltip
                if (Settings.PadForNinjaPricer && ItemDetails.NeedsPadding)
                    boxOrigin = new nuVector2(MouseLite.GetCursorPositionVector().X + 25, MouseLite.GetCursorPositionVector().Y + 56);
                // Pad vertically as well if using ninja pricer tooltip 2nd padding
                if (Settings.PadForNinjaPricer2 && ItemDetails.NeedsPadding)
                    boxOrigin = new nuVector2(MouseLite.GetCursorPositionVector().X + 25, MouseLite.GetCursorPositionVector().Y + 114);
                // Personal pricer
                if (Settings.PadForAltPricer && ItemDetails.NeedsPadding)
                    boxOrigin = new nuVector2(MouseLite.GetCursorPositionVector().X + 25, MouseLite.GetCursorPositionVector().Y + 30);

                // Parsing inventory, don't use boxOrigin
                if (isInventory)
                {
                    // wrap on fourth
                    if (mapNum < lastCol) //((float)mapNum % (float)4 == (float)0)
                    {
                        boxSize = new nuVector2(0, 0);
                        rowSize += maxSize + 2;
                        maxSize = 0;
                    }
                    var framePos = ingameState.UIHover.Parent.GetClientRect().TopRight;
                    framePos.X += 10 + boxSize.X;
                    framePos.Y -= 200;
                    boxOrigin = new nuVector2(framePos.X, framePos.Y + rowSize);

                }

                // ---------- build card content (LootLens minimal style) ----------
                var white = new nuVector4(1f, 1f, 1f, 1f);
                var red = new nuVector4(1f, 0f, 0f, 1f);
                var mavenPurple = new nuVector4(0.9f, 0f, 0.77f, 1f);
                var bossDone = new nuVector4(0f, 1f, 0f, 1f);
                var bossPending = new nuVector4(1f, 0.8f, 0.8f, 1f);

                string headerText = null;
                var headerColor = ItemDetails.ItemColor;
                var subParts = new List<(string Text, nuVector4 Color)>();
                var rows = new List<(string Text, nuVector4 Color, bool Accent)>();

                var isHeistOrStone = classID.Contains("HeistContract") || classID.Contains("HeistBlueprint") || classID.Contains("AtlasRegionUpgradeItem");
                var isMavenItem = classID.Contains("QuestItem") || classID.Contains("MiscMapItem") || classID.Contains("MapFragment");

                if (!isHeistOrStone && !isMavenItem && (isInventory || Settings.ShowMapName))
                {
                    // map only stuff, zana always needs to show name for ease
                    headerText = ItemDetails.MapName;
                    if (!ItemDetails.LacksCompletion && Settings.ShowCompletion)
                    {
                        if (!ItemDetails.Completed)
                        {
                            subParts.Add(("C", red));
                            subParts.Add(("B", red));
                        }
                        else if (!ItemDetails.Bonus)
                            subParts.Add(("B", red));
                        if (ItemDetails.MavenDetails.MavenCompletion)
                            subParts.Add(("Witnessed", mavenPurple));
                        if (ItemDetails.MavenDetails.MavenUncharted)
                            subParts.Add(("Uncharted", new nuVector4(0.0f, 0.9f, 0.77f, 1f)));
                    }
                    if (ItemDetails.Bricked)
                        subParts.Add(("BRICKED", red));
                    if (Settings.ShowMapRegion)
                    {
                        var regionColor = white;
                        if (Settings.TargetRegions && CheckRegionTarget(ItemDetails.MapRegion))
                            regionColor = new nuVector4(1f, 0f, 1f, 1f);
                        subParts.Add((ItemDetails.MapRegion, regionColor));
                    }
                }

                // Maven boss list
                if (isMavenItem)
                {
                    headerText = ItemDetails.MapName;
                    headerColor = mavenPurple;
                    if (!Settings.NonUnchartedList && !Entity.Path.Contains("MavenMapVoid") && !Entity.Path.Contains("MapFragment"))
                        rows.Add(($"{ItemDetails.MavenDetails.MavenBosses.Count} Bosses Witnessed", bossDone, false));
                    else
                        foreach (var boss in ItemDetails.MavenDetails.MavenBosses)
                            rows.Add((boss.Boss, boss.Complete ? bossDone : bossPending, false));
                }
                else if (ItemDetails.MavenDetails.MavenRegion != string.Empty && Input.GetKeyState(System.Windows.Forms.Keys.Menu))
                    foreach (var boss in ItemDetails.MavenDetails.MavenBosses)
                        rows.Add((boss.Boss, boss.Complete ? bossDone : bossPending, false));

                // Zana Mod
                if (isInventory)
                {
                    var zCol = GetObjectiveColor(ItemDetails.ZanaMissionType);
                    var zanaText = ItemDetails.ZanaMod?.Text ?? "Zana Mod was null!";
                    if (zCol.HasValue)
                        rows.Add((zanaText, Settings.StyleTextForBorder ? zCol.Value : Settings.DefaultBorderTextColor, false));
                    else
                        rows.Add((zanaText, new nuVector4(0.9f, 0.85f, 0.65f, 1f), false));
                }

                // Quantity and Packsize for maps
                if (!isHeistOrStone)
                {
                    var qCol = white;
                    if (Settings.ColorQuantityPercent)
                        qCol = ItemDetails.Quantity < Settings.ColorQuantity
                            ? new nuVector4(1f, 0.4f, 0.4f, 1f)
                            : new nuVector4(0.4f, 1f, 0.4f, 1f);
                    if (Settings.ShowQuantityPercent && ItemDetails.Quantity != 0 && Settings.ShowPackSizePercent && ItemDetails.PackSize != 0)
                        rows.Add(($"{ItemDetails.Quantity}% Quant · {ItemDetails.PackSize}% Pack Size", qCol, false));
                    else if (Settings.ShowQuantityPercent && ItemDetails.Quantity != 0)
                        rows.Add(($"{ItemDetails.Quantity}% Quantity", qCol, false));
                    else if (Settings.ShowPackSizePercent && ItemDetails.PackSize != 0)
                        rows.Add(($"{ItemDetails.PackSize}% Pack Size", white, false));
                }

                // Count Mods
                if (Settings.ShowModCount && ItemDetails.ModCount != 0 && !classID.Contains("AtlasRegionUpgradeItem"))
                {
                    var corrupted = entity.GetComponent<Base>().isCorrupted;
                    var shownCount = isInventory ? ItemDetails.ModCount - 1 : ItemDetails.ModCount;
                    rows.Add((corrupted ? $"{shownCount} Mods, Corrupted" : $"{shownCount} Mods", corrupted ? red : white, false));
                }

                // Mod StyledTexts, separated from the info rows by a muted line
                var separatorIndex = -1;
                if (Settings.ShowModWarnings && ItemDetails.ActiveWarnings.Count > 0)
                {
                    if (Settings.HorizontalLines && !isHeistOrStone && rows.Count > 0 &&
                        (Settings.ShowLineForZanaMaps && isInventory || !isInventory))
                        separatorIndex = rows.Count;
                    foreach (var styled in ItemDetails.ActiveWarnings.OrderBy(x => x.Color.ToString()).ToList())
                        rows.Add((styled.Text, SharpToNu(styled.Color), true));
                }

                if (headerText == null && subParts.Count == 0 && rows.Count == 0) return;

                // ---------- layout ----------
                var font = ImGui.GetFont();
                var baseFontSize = ImGui.GetFontSize();
                var uiScale = Settings.TooltipScale.Value / 100f;
                var pad = 10f * uiScale;
                var headerScale = 1.02f * uiScale;
                var subScale = 0.70f * uiScale;
                var rowScale = 0.79f * uiScale;
                var rowHeight = baseFontSize * rowScale + 7f * uiScale;

                var width = 150f * uiScale;
                if (headerText != null)
                    width = Math.Max(width, ImGui.CalcTextSize(headerText).X * headerScale + pad * 2);
                if (subParts.Count > 0)
                {
                    var subWidth = 0f;
                    foreach (var part in subParts)
                        subWidth += ImGui.CalcTextSize(part.Text).X * subScale + 8f * uiScale;
                    width = Math.Max(width, subWidth + pad * 2);
                }
                foreach (var row in rows)
                    width = Math.Max(width, ImGui.CalcTextSize(row.Text).X * rowScale + pad * 2 + (row.Accent ? 8f * uiScale : 0f));
                width = Math.Min(width, 420f * uiScale);

                var headerHeight = 0f;
                if (headerText != null)
                    headerHeight = baseFontSize * headerScale + 6f * uiScale + (subParts.Count > 0 ? baseFontSize * subScale + 6f * uiScale : 0f);
                var height = 6f * uiScale + headerHeight + rows.Count * rowHeight + (separatorIndex >= 0 ? 7f * uiScale : 0f) + 6f * uiScale;

                // padding when parsing an inventory
                if (isInventory)
                {
                    boxSize.X += width + 2;
                    if (maxSize < height)
                        maxSize = height;
                    lastCol = mapNum;
                }

                // Detect and adjust for edges
                var origin = boxOrigin;
                if (origin.X + width > windowArea.Width)
                    origin = new nuVector2(boxOrigin.X - (boxOrigin.X + width - windowArea.Width) - 4, boxOrigin.Y + 24);

                // card border colour: bricked, zana objective or completion state
                nuVector4? borderCol = null;
                if (ItemDetails.Bricked || classID.Contains("Map") && (isInventory || Settings.AlwaysShowCompletionBorder))
                {
                    var bcol = GetObjectiveColor(ItemDetails.ZanaMissionType);
                    if (ItemDetails.Bricked)
                        borderCol = Settings.Bricked;
                    else if (ItemDetails.ZanaMissionType != ObjectiveType.None && bcol.HasValue)
                        borderCol = bcol.Value;
                    else if (Settings.CompletionBorder && !ItemDetails.Completed)
                        borderCol = Settings.Incomplete;
                    else if (Settings.CompletionBorder && !ItemDetails.Bonus)
                        borderCol = Settings.BonusIncomplete;
                    else if (Settings.CompletionBorder && !ItemDetails.Awakened)
                        borderCol = Settings.AwakenedIncomplete;
                    else if (isInventory)
                        borderCol = new nuVector4(0.29f, 0.29f, 0.29f, 1f);
                }

                // ---------- draw the card ----------
                var draw = ImGui.GetForegroundDrawList();
                var topLeft = origin;
                var bottomRight = new nuVector2(origin.X + width, origin.Y + height);
                const float rounding = 7f;
                draw.AddRectFilled(topLeft + new nuVector2(3f, 4f), bottomRight + new nuVector2(3f, 4f), ColorToUint(new nuVector4(0f, 0f, 0f, 0.53f)), rounding);
                draw.AddRectFilled(topLeft, bottomRight, ColorToUint(new nuVector4(0f, 0f, 0f, 0.93f)), rounding);
                if (borderCol.HasValue)
                    draw.AddRect(topLeft, bottomRight, ColorToUint(borderCol.Value), rounding, ImDrawFlags.None, Settings.BorderThickness.Value);

                draw.PushClipRect(topLeft + new nuVector2(1f, 1f), bottomRight - new nuVector2(1f, 1f), true);
                var cy = origin.Y + 6f * uiScale;
                if (headerText != null)
                {
                    draw.AddText(font, baseFontSize * headerScale, new nuVector2(origin.X + pad, cy), ColorToUint(headerColor), headerText);
                    cy += baseFontSize * headerScale + 6f * uiScale;
                    if (subParts.Count > 0)
                    {
                        var sx = origin.X + pad;
                        foreach (var part in subParts)
                        {
                            draw.AddText(font, baseFontSize * subScale, new nuVector2(sx, cy), ColorToUint(part.Color), part.Text);
                            sx += ImGui.CalcTextSize(part.Text).X * subScale + 8f * uiScale;
                        }
                        cy += baseFontSize * subScale + 6f * uiScale;
                    }
                }

                for (var i = 0; i < rows.Count; i++)
                {
                    if (i == separatorIndex)
                    {
                        draw.AddLine(new nuVector2(origin.X + pad, cy + 3f), new nuVector2(bottomRight.X - pad, cy + 3f), ColorToUint(new nuVector4(0.25f, 0.27f, 0.30f, 0.63f)), 1f);
                        cy += 7f * uiScale;
                    }
                    var row = rows[i];
                    var textX = origin.X + pad;
                    if (row.Accent)
                    {
                        // coloured accent bar in front of warning rows, like LootLens mod rows
                        draw.AddRectFilled(new nuVector2(textX, cy + 2f), new nuVector2(textX + 2f, cy + rowHeight - 2f), ColorToUint(row.Color), 1f);
                        textX += 8f * uiScale;
                    }
                    draw.AddText(font, baseFontSize * rowScale, new nuVector2(textX, cy + 2f), ColorToUint(row.Color), row.Text);
                    cy += rowHeight;
                }
                draw.PopClipRect();
            }
        }
    }

    private static bool ItemMatchesSearch(ItemDetails itemDetails, Entity entity, out List<StyledText> matchedMods)
    {
        matchedMods = new List<StyledText>();
        var filters = new List<string>();
        if (!string.IsNullOrWhiteSpace(searchFilter)) filters.Add(searchFilter.Trim());
        var saved = PluginSettings?.SavedSearchFilters;
        if (saved != null)
            foreach (var f in saved)
                if (!string.IsNullOrWhiteSpace(f))
                    filters.Add(f.Trim());
        if (filters.Count == 0) return false;

        var matched = false;
        var baseName = entity?.GetComponent<Base>()?.Name;
        var itemMods = entity?.GetComponent<Mods>()?.ItemMods;
        var styledMods = (itemDetails.ActiveWarnings ?? new List<StyledText>())
            .Concat(itemDetails.ActiveBadMods ?? new List<StyledText>());
        foreach (var filter in filters)
        {
            bool Has(string text) => !string.IsNullOrEmpty(text) && text.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;

            if (Has(itemDetails.MapName) || Has(baseName))
                matched = true;

            foreach (var styled in styledMods)
                if (Has(styled.Text))
                {
                    matched = true;
                    if (!matchedMods.Any(x => x.Text == styled.Text))
                        matchedMods.Add(styled);
                }

            if (itemMods == null) continue;
            foreach (var mod in itemMods)
            {
                if (!Has(mod.RawName)) continue;
                matched = true;
                // prefer the friendly warning text/colour for the label if one is configured
                var display = WarningDictionary.FirstOrDefault(w => mod.RawName.Contains(w.Key)).Value
                              ?? new StyledText { Text = mod.RawName, Color = new Vector4(1f, 1f, 1f, 1f) };
                if (!matchedMods.Any(x => x.Text == display.Text))
                    matchedMods.Add(display);
            }
        }
        return matched;
    }

    private void DrawSearchMatchLabels(RectangleF itemRect, List<StyledText> matchedMods)
    {
        if (matchedMods.Count == 0) return;
        var totalHeight = 0f;
        var sizes = new nuVector2[matchedMods.Count];
        for (var i = 0; i < matchedMods.Count; i++)
        {
            sizes[i] = Graphics.MeasureText(matchedMods[i].Text);
            totalHeight += sizes[i].Y;
        }

        var y = Math.Max(itemRect.Top - totalHeight - 2f, 0f);
        for (var i = 0; i < matchedMods.Count; i++)
        {
            var size = sizes[i];
            var pos = new nuVector2(itemRect.Center.X - size.X / 2f, y);
            Graphics.DrawBox(pos - new nuVector2(2f, 0f), pos + new nuVector2(size.X + 2f, size.Y), new Color(0f, 0f, 0f, 0.85f));
            var c = matchedMods[i].Color;
            Graphics.DrawText(matchedMods[i].Text, pos, new Color(c.X, c.Y, c.Z, c.W));
            y += size.Y;
        }
    }

    private void DrawInventorySearch()
    {
        if (!Settings.ShowInventorySearch) return;
        var playerInv = ingameState.IngameUi.InventoryPanel[InventoryIndex.PlayerInventory];
        if (playerInv == null) return;
        Settings.SavedSearchFilters ??= new List<string>();
        var invRect = playerInv.GetClientRect();

        // default position above the inventory grid; the window is movable, drag any empty spot
        if (Settings.SearchBoxX <= 0f && Settings.SearchBoxY <= 0f)
        {
            Settings.SearchBoxX = invRect.X;
            Settings.SearchBoxY = Math.Max(invRect.Y - 70f, 0f);
        }
        ImGui.SetNextWindowPos(new nuVector2(Settings.SearchBoxX, Settings.SearchBoxY), ImGuiCond.FirstUseEver);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, 0xFF3F3F3F);
        if (ImGui.Begin("##MapNotifySearch",
                ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoScrollbar |
                ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoSavedSettings |
                ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoFocusOnAppearing))
        {
            var winPos = ImGui.GetWindowPos();
            Settings.SearchBoxX = winPos.X;
            Settings.SearchBoxY = winPos.Y;

            ImGui.TextDisabled("::");
            ImGui.SameLine();
            ImGui.SetNextItemWidth(180f);
            if (ImGui.InputTextWithHint("##MapNotifySearchInput", "search maps... (Enter saves)", ref searchFilter, 64,
                    ImGuiInputTextFlags.EnterReturnsTrue))
            {
                var trimmed = searchFilter.Trim();
                if (trimmed.Length > 0 &&
                    !Settings.SavedSearchFilters.Any(x => x.Equals(trimmed, StringComparison.OrdinalIgnoreCase)))
                    Settings.SavedSearchFilters.Add(trimmed);
                searchFilter = string.Empty;
                ImGui.SetKeyboardFocusHere(-1);
            }
            if (!string.IsNullOrWhiteSpace(searchFilter) || Settings.SavedSearchFilters.Count > 0)
            {
                ImGui.SameLine();
                ImGui.TextColored(Settings.SearchHighlight, $"{lastSearchMatchCount} found");
            }

            if (Settings.SavedSearchFilters.Count > 0)
            {
                var removeIndex = -1;
                if (Settings.SavedSearchFilters.Count > 2)
                {
                    // more than 2 saved filters: collapse them into a popout so the bar stays compact
                    if (ImGui.SmallButton($"Filters ({Settings.SavedSearchFilters.Count})##MapNotifyFilterList"))
                        ImGui.OpenPopup("MapNotifyFilterPopup");
                    ImGui.SameLine();
                    if (ImGui.SmallButton("Clear All##MapNotifyFilterClearAll"))
                    {
                        Settings.SavedSearchFilters.Clear();
                        searchFilter = string.Empty;
                    }
                    if (ImGui.BeginPopup("MapNotifyFilterPopup"))
                    {
                        // one filter per line, click to remove it
                        for (var i = 0; i < Settings.SavedSearchFilters.Count; i++)
                            if (ImGui.SmallButton($"{Settings.SavedSearchFilters[i]} x##MapNotifyFilter{i}"))
                                removeIndex = i;
                        ImGui.EndPopup();
                    }
                }
                else
                {
                    // one small button per saved filter, click to remove it
                    for (var i = 0; i < Settings.SavedSearchFilters.Count; i++)
                    {
                        if (i > 0) ImGui.SameLine();
                        if (ImGui.SmallButton($"{Settings.SavedSearchFilters[i]} x##MapNotifyFilter{i}"))
                            removeIndex = i;
                    }
                    ImGui.SameLine();
                    if (ImGui.SmallButton("Clear All##MapNotifyFilterClearAll"))
                    {
                        Settings.SavedSearchFilters.Clear();
                        searchFilter = string.Empty;
                    }
                }
                if (removeIndex >= 0 && removeIndex < Settings.SavedSearchFilters.Count)
                    Settings.SavedSearchFilters.RemoveAt(removeIndex);
            }
        }
        ImGui.End();
        ImGui.PopStyleColor();
    }

    public override void Render()
    {
        var searchMatches = 0;
        if (ingameState.IngameUi.Atlas.IsVisible)
            AtlasRender();

        var uiHover = ingameState.UIHover;
        if (ingameState.UIHover?.IsVisible ?? false)
        {
            var itemType = uiHover.AsObject<HoverItemIcon>()?.ToolTipType;
            // render hovered item
            if (itemType != null && itemType != ToolTipType.ItemInChat && itemType != ToolTipType.None)
            {
                var hoverItem = uiHover.AsObject<NormalInventoryItem>();
                if (hoverItem.Item?.Path != null/* && (hoverItem.Tooltip?.IsValid ?? false)*/) // TODO Reenable check when condition is fixed
                    RenderItem(hoverItem, hoverItem.Item);
            }
            // render NPC inventory if relevant
            else if (Settings.ShowForZanaMaps && itemType is ToolTipType.None)
            {
                var npcInv = ingameState.ServerData.NPCInventories;
                if (npcInv == null || npcInv.Count == 0) return;
                foreach (var inv in npcInv)
                    if (uiHover.Parent.ChildCount == inv.Inventory.InventorySlotItems.Count)
                    {
                        boxSize = new nuVector2(0f, 0f);
                        maxSize = 0;
                        rowSize = 0;
                        lastCol = 0;
                        foreach (var item in inv.Inventory.InventorySlotItems.OrderBy(x => x.PosY).ThenBy(x => x.PosX))
                        {
                            RenderItem(null, item.Item, true, (int)item.PosY);
                        }
                    }
            }
        }

        if (ingameState.IngameUi.InventoryPanel.IsVisible)
        {
            DrawInventorySearch();
            foreach (var item in _inventoryItems.Value)
            {
                var baseType = gameController.Files.BaseItemTypes.Translate(item.Item.Path);
                var classID = baseType?.ClassName ?? string.Empty;
                if (!classID.Contains("Map") && !item.Item.Path.Contains("Map"))
                    continue;

                var rect = item.GetClientRectCache;
                double deflatePercent = Settings.BorderDeflation;
                var deflateWidth = (int)(rect.Width * (deflatePercent / 100.0));
                var deflateHeight = (int)(rect.Height * (deflatePercent / 100.0));
                rect.Inflate(-deflateWidth, -deflateHeight);

                // Get the item's details component or create a new one if it doesn't exist
                var itemDetails = item.Item.GetHudComponent<ItemDetails>() ?? new ItemDetails(item, item.Item);
                item.Item.SetHudComponent(itemDetails);

                // Bricked maps always draw red, never the green warnings border
                if (Settings.BoxForBricked && itemDetails.Bricked)
                {
                    if (Settings.MapBorderStyle)
                        Graphics.DrawBox(rect, Settings.Bricked.ToSharpColor(), Settings.BorderThicknessMap);
                    else
                        Graphics.DrawFrame(rect, Settings.Bricked.ToSharpColor(), Settings.BorderThicknessMap);
                }
                else
                {
                    // Checking if we have Warning Setting or Bad Mods
                    if (Settings.BoxForMapWarnings)
                    {
                        // green border only for non-bricked maps at or above the warn-below quantity percentage
                        if (!itemDetails.Bricked && itemDetails.Quantity >= Settings.ColorQuantity &&
                            itemDetails.ModCount > 0 && item.Item.GetComponent<Mods>()?.ItemMods
                                .Where(x => !x.Group.Contains("MapAtlasInfluence"))
                                .Any(mod => WarningDictionary.Any(warning => mod.RawName.Contains(warning.Key))) == true)
                        {
                            if (Settings.MapBorderStyle)
                                Graphics.DrawBox(rect, Settings.MapBorderWarnings.ToSharpColor(), Settings.BorderThicknessMap);
                            else
                                Graphics.DrawFrame(rect, Settings.MapBorderWarnings.ToSharpColor(), Settings.BorderThicknessMap);
                        }
                    }

                    if (Settings.BoxForMapBadWarnings)
                    {
                        // Check if the item has certain bad mods
                        if (itemDetails.ModCount > 0 && item.Item.GetComponent<Mods>()?.ItemMods
                                .Where(x => !x.Group.Contains("MapAtlasInfluence"))
                                .Any(mod => BadModsDictionary.Any(bad => mod.RawName.Contains(bad.Key))) == true)
                        {
                            if (Settings.MapBorderStyle)
                                Graphics.DrawBox(rect, Settings.MapBorderBad.ToSharpColor(), Settings.BorderThicknessMap);
                            else
                                Graphics.DrawFrame(rect, Settings.MapBorderBad.ToSharpColor(), Settings.BorderThicknessMap);
                        }
                    }
                }

                // Highlight maps matching the search filters and label the matching mods
                if (ItemMatchesSearch(itemDetails, item.Item, out var matchedMods))
                {
                    searchMatches++;
                    var fullRect = item.GetClientRectCache;
                    Graphics.DrawFrame(fullRect, Settings.SearchHighlight.ToSharpColor(), Settings.BorderThicknessMap);
                    DrawSearchMatchLabels(fullRect, matchedMods);
                }
            }
        }

        // Check if the stash interface is visible and there is a visible stash present
        if (ingameState.IngameUi.StashElement.IsVisible && ingameState.IngameUi.StashElement.VisibleStash != null && ingameState.IngameUi.StashElement.IndexVisibleStash == _stashItems.Value.stashIndex)
        {
            // Iterate through each item in the visible stash's inventory
            foreach (var item in _stashItems.Value.Item2)
            {
                // Skip the item if it doesn't have a "Map" component
                var baseType = gameController.Files.BaseItemTypes.Translate(item.Item.Path);
                var classID = baseType?.ClassName ?? string.Empty;
                if (!classID.Contains("Map") && !item.Item.Path.Contains("Map"))
                    continue;

                // Assuming `item.GetClientRectCache` returns a Rectangle object.
                var rect = item.GetClientRectCache;

                // Percentage by which to deflate (e.g., 5%).
                double deflatePercent = Settings.BorderDeflation;

                // Calculate the deflate values based on the current size.
                var deflateWidth = (int)(rect.Width * (deflatePercent / 100.0));
                var deflateHeight = (int)(rect.Height * (deflatePercent / 100.0));

                // Use negative values to deflate the rectangle.
                rect.Inflate(-deflateWidth, -deflateHeight);

                // Get the item's details component or create a new one if it doesn't exist
                var itemDetails = item.Item.GetHudComponent<ItemDetails>() ?? new ItemDetails(item, item.Item);
                item.Item.SetHudComponent(itemDetails);

                // Bricked maps always draw red, never the green warnings border
                if (Settings.BoxForBricked && itemDetails.Bricked)
                {
                    if (Settings.MapBorderStyle)
                        Graphics.DrawBox(rect, Settings.Bricked.ToSharpColor(), Settings.BorderThicknessMap);
                    else
                        Graphics.DrawFrame(rect, Settings.Bricked.ToSharpColor(), Settings.BorderThicknessMap);
                }
                else
                {
                    // Checking if we have Warning Setting or Bad Mods
                    if (Settings.BoxForMapWarnings)
                    {
                        // green border only for non-bricked maps at or above the warn-below quantity percentage
                        if (!itemDetails.Bricked && itemDetails.Quantity >= Settings.ColorQuantity &&
                            itemDetails.ModCount > 0 && item.Item.GetComponent<Mods>()?.ItemMods
                                .Where(x => !x.Group.Contains("MapAtlasInfluence"))
                                .Any(mod => WarningDictionary.Any(warning => mod.RawName.Contains(warning.Key))) == true)
                        {
                            if (Settings.MapBorderStyle)
                                Graphics.DrawBox(rect, Settings.MapBorderWarnings.ToSharpColor(), Settings.BorderThicknessMap);
                            else
                                Graphics.DrawFrame(rect, Settings.MapBorderWarnings.ToSharpColor(), Settings.BorderThicknessMap);
                        }
                    }

                    if (Settings.BoxForMapBadWarnings)
                    {
                        // Check if the item has certain bad mods
                        if (itemDetails.ModCount > 0 && item.Item.GetComponent<Mods>()?.ItemMods
                                .Where(x => !x.Group.Contains("MapAtlasInfluence"))
                                .Any(mod => BadModsDictionary.Any(bad => mod.RawName.Contains(bad.Key))) == true)
                        {
                            if (Settings.MapBorderStyle)
                                Graphics.DrawBox(rect, Settings.MapBorderBad.ToSharpColor(), Settings.BorderThicknessMap);
                            else
                                Graphics.DrawFrame(rect, Settings.MapBorderBad.ToSharpColor(), Settings.BorderThicknessMap);
                        }
                    }
                }

                // Highlight maps matching the search filters (mod labels are only drawn for inventory maps)
                if (ItemMatchesSearch(itemDetails, item.Item, out _))
                {
                    searchMatches++;
                    Graphics.DrawFrame(item.GetClientRectCache, Settings.SearchHighlight.ToSharpColor(), Settings.BorderThicknessMap);
                }
            }
        }

        lastSearchMatchCount = searchMatches;
    }
}
