using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Core.Resources;
using AwithGameFrame.Gameplay.Audio;
using AwithGameFrame.Godot;
using BBads.Application;
using BBads.Application.Configuration;
using BBads.Application.Session;
using BBads.Domain;
using Godot;

public partial class Main : GameHostNode
{
    private BBadsContent content;
    private BBadsCampaignSession campaign;
    private BBadsBattle battle;
    private BattleView view;
    private Control rootUi;
    private TextureRect backdrop;
    private ColorRect backdropScrim;
    private Control shopRoot;
    private HBoxContainer actions;
    private PvpView pvp;
    private Label headerTitle;
    private Label headerMeta;
    private Label statusBanner;
    private Button start;
    private Button focus;
    private Button pause;
    private Button speedBtn;
    private AudioService audio;
    private AudioHandle cue;
    private string nextCue;
    private Task cueUpdate = Task.CompletedTask;
    private Task pendingSave = Task.CompletedTask;
    private string savePath;
    private bool transitioning;
    private bool silentCapture;
    private bool paused;
    private bool freezeForCapture;
    private bool buyToReserve;
    private int speed = 1;
    private double accumulator;

    protected override void ConfigureHost(GameHost host)
    {
        var resources = new ResourceStore(new GodotResourceLoader(), host.Dispatcher);
        audio = new AudioService(resources, new GodotAudioBackend(this), maxConcurrent: 1);
        audio.SetBusVolume("sfx", Mathf.DbToLinear(-10f));
        host.AddModule(new ResourceModule(resources));
        host.AddModule(new AudioModule(audio));
        host.AddModule(new BBadsModule());
        host.AddModule(new SaveDrain(() => pendingSave));
    }

    protected override async Task OnStartedAsync()
    {
        content = BBadsContent.Load();
        string[] arguments = OS.GetCmdlineUserArgs();
        bool smoke = arguments.Contains("--bbads-smoke", StringComparer.Ordinal);
        bool pvpSmoke = arguments.Contains("--bbads-pvp-smoke", StringComparer.Ordinal);
        bool onlineSmoke = arguments.Contains("--bbads-online-smoke", StringComparer.Ordinal);
        const string capturePrefix = "--capture-frames=";
        string captureDir = arguments.FirstOrDefault(v => v.StartsWith(capturePrefix, StringComparison.Ordinal))?.Substring(capturePrefix.Length);
        silentCapture = !string.IsNullOrWhiteSpace(captureDir);

        savePath = smoke || pvpSmoke || onlineSmoke || silentCapture ? Path.Combine(Path.GetTempPath(), "awith-bbads-smoke-" + Guid.NewGuid().ToString("N")) :
            ProjectSettings.GlobalizePath("user://campaign");
        campaign = await BBadsCampaignSession.LoadAsync(savePath, Host.Context.LifetimeToken);
        if (!campaign.HasActiveRun) campaign.StartRun();

        BuildUi();
        ShowShop();

        if (silentCapture)
        {
            await RunVisualCaptureAsync(captureDir);
            return;
        }
        if (smoke) await RunSmokeAsync();
        if (pvpSmoke)
        {
            ShowPvp();
            string summary = pvp.RunLocalSmoke();
            await CompleteSmokeAsync("BBADS_GODOT_PVP_SMOKE_PASSED " + summary);
        }
        if (onlineSmoke)
        {
            const string prefix = "--bbads-server=";
            string endpoint = arguments.FirstOrDefault(value => value.StartsWith(prefix, StringComparison.Ordinal))?.Substring(prefix.Length)
                ?? "http://127.0.0.1:17851";
            ShowPvp();
            string summary = await pvp.RunOnlineSmokeAsync(endpoint);
            await CompleteSmokeAsync("BBADS_GODOT_ONLINE_SMOKE_PASSED " + summary);
        }
    }

    private void BuildUi()
    {
        rootUi = new Control
        {
            Position = Vector2.Zero,
            Size = new Vector2(1280, 720),
            Theme = BBadsTheme.CreateTheme()
        };
        AddChild(rootUi);

        backdrop = new TextureRect
        {
            Position = Vector2.Zero,
            Size = new Vector2(1280, 720),
            Texture = BBadsTheme.LoadTexture("res://art/flagship/shop_backdrop.png"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        rootUi.AddChild(backdrop);

        backdropScrim = new ColorRect
        {
            Position = Vector2.Zero,
            Size = new Vector2(1280, 720),
            Color = new Color(0.06f, 0.04f, 0.08f, 0.48f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        rootUi.AddChild(backdropScrim);

        var outer = new VBoxContainer
        {
            Position = new Vector2(16, 10),
            Size = new Vector2(1248, 700)
        };
        outer.AddThemeConstantOverride("separation", 8);
        rootUi.AddChild(outer);

        // Top ornate brass header bar
        var headerPanel = new PanelContainer { CustomMinimumSize = new Vector2(1248, 46) };
        headerPanel.AddThemeStyleboxOverride("panel", BBadsTheme.MakeBox(new Color(0.09f, 0.07f, 0.12f, 0.92f), BBadsTheme.Brass, 10, 2, 14, 6));
        outer.AddChild(headerPanel);

        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", 14);
        headerPanel.AddChild(headerRow);

        headerTitle = new Label
        {
            Text = "BBADS  ·  HARBOR BASTION",
            VerticalAlignment = VerticalAlignment.Center
        };
        headerTitle.AddThemeFontSizeOverride("font_size", 18);
        headerTitle.AddThemeColorOverride("font_color", BBadsTheme.BrassBright);
        headerRow.AddChild(headerTitle);

        headerMeta = new Label
        {
            Text = "",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        headerMeta.AddThemeFontSizeOverride("font_size", 15);
        headerMeta.AddThemeColorOverride("font_color", BBadsTheme.Ink);
        headerRow.AddChild(headerMeta);

        actions = new HBoxContainer { Visible = false, Alignment = BoxContainer.AlignmentMode.End };
        actions.AddThemeConstantOverride("separation", 6);
        headerRow.AddChild(actions);

        start = AddButton(actions, "Start Waves", () => battle.Start(!battle.Backpack.HasConnectedCat));
        BBadsTheme.StyleActionButton(start, BBadsTheme.Emerald, BBadsTheme.EmeraldBright, Colors.White, 13);
        pause = AddButton(actions, "Pause", TogglePause);
        speedBtn = AddButton(actions, "1×", () =>
        {
            speed = speed == 1 ? 2 : 1;
            speedBtn.Text = $"{speed}×";
        });
        focus = AddButton(actions, "Focus Boss", () => battle.FocusBoss = !battle.FocusBoss);
        AddButton(actions, "Restart", () => _ = ReturnOrRestartAsync(true));
        Button backShop = AddButton(actions, "Shop", () => _ = ReturnOrRestartAsync(false));
        BBadsTheme.StyleActionButton(backShop, new Color("3b2b20"), BBadsTheme.Brass, BBadsTheme.BrassBright, 13);

        // Shop content container
        shopRoot = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(1248, 642),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        shopRoot.AddThemeConstantOverride("separation", 8);
        outer.AddChild(shopRoot);

        // Battle canvas
        view = new BattleView
        {
            Visible = false,
            CustomMinimumSize = new Vector2(1248, 642),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        view.Cue += PlayCue;
        outer.AddChild(view);

        // PvP screen
        pvp = new PvpView
        {
            Visible = false,
            CustomMinimumSize = new Vector2(1248, 642),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        pvp.Left += ShowShop;
        outer.AddChild(pvp);
    }

    private static Button AddButton(Control parent, string text, Action action)
    {
        var button = new Button { Text = text };
        button.Pressed += action;
        parent.AddChild(button);
        return button;
    }

    private void ShowShop()
    {
        battle?.Dispose();
        battle = null;
        view.Visible = false;
        pvp.Visible = false;
        actions.Visible = false;
        shopRoot.Visible = true;
        backdrop.Texture = BBadsTheme.LoadTexture("res://art/flagship/shop_backdrop.png");
        backdropScrim.Color = new Color(0.06f, 0.04f, 0.08f, 0.45f);
        if (!campaign.HasActiveRun) campaign.StartRun();
        RefreshShop();
    }

    private void RefreshShop(string message = "")
    {
        foreach (Node node in shopRoot.GetChildren())
        {
            shopRoot.RemoveChild(node);
            node.QueueFree();
        }

        BBadsStageDefinition stage = campaign.CurrentStage;
        headerTitle.Text = $"BBADS  ·  {stage.ChapterName.ToUpperInvariant()}";
        headerMeta.Text = $"Stage {stage.StageNumber}: {stage.StageTitle}    ·    {campaign.Gold} Gold    ·    {campaign.AvailableStars} ★    ·    Bag {campaign.UsedBagSlots}/{campaign.BagCapacity}";

        // Top tactical sub-bar: stage selector, counter hint, synergy goal, mode buttons
        var subBarPanel = new PanelContainer();
        subBarPanel.AddThemeStyleboxOverride("panel", BBadsTheme.MakeBox(new Color(0.11f, 0.09f, 0.14f, 0.88f), BBadsTheme.BrassDim, 9, 1, 12, 6));
        shopRoot.AddChild(subBarPanel);

        var subBar = new HBoxContainer();
        subBar.AddThemeConstantOverride("separation", 10);
        subBarPanel.AddChild(subBar);

        var stages = new OptionButton { CustomMinimumSize = new Vector2(168, 32) };
        for (int i = 1; i <= campaign.HighestUnlockedStage; i++)
            stages.AddItem($"Stage {i}  ·  {campaign.GetStageStars(i)}★", i);
        stages.Select(Math.Min(campaign.CurrentStageNumber, campaign.HighestUnlockedStage) - 1);
        stages.ItemSelected += index => { campaign.TrySelectStage((int)index + 1, out string reason); Changed(reason); };
        subBar.AddChild(stages);

        var hintLabel = new Label
        {
            Text = $"{BBadsCampaignRules.GetStageCounterHint(stage)}  ·  {campaign.FormatNextSynergyGoal()}",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true
        };
        hintLabel.AddThemeFontSizeOverride("font_size", 12);
        hintLabel.AddThemeColorOverride("font_color", new Color("dfd0b8"));
        subBar.AddChild(hintLabel);

        Button pvpBtn = AddButton(subBar, "Backpack Duel", ShowPvp);
        BBadsTheme.StyleActionButton(pvpBtn, new Color("253548"), new Color("5698c9"), Colors.White, 13);
        Button freeBtn = AddButton(subBar, "Free Battle", () => Deploy(true, false));
        BBadsTheme.StyleActionButton(freeBtn, new Color("2a2538"), new Color("7c6ba8"), BBadsTheme.Ink, 13);
        AddButton(subBar, "New Run", () => { campaign.StartRun(); Changed("Started a fresh expedition."); });

        // Main 2-column merchant workspace
        var columns = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 12);
        shopRoot.AddChild(columns);

        // LEFT COLUMN: Merchant Offers + Command Dock
        var leftCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 2.05f };
        leftCol.AddThemeConstantOverride("separation", 10);
        columns.AddChild(leftCol);

        var offersPanel = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        offersPanel.AddThemeStyleboxOverride("panel", BBadsTheme.MakeBox(new Color(0.09f, 0.07f, 0.11f, 0.84f), BBadsTheme.BrassDim, 12, 1, 14, 12));
        leftCol.AddChild(offersPanel);

        var offersShell = new VBoxContainer();
        offersShell.AddThemeConstantOverride("separation", 10);
        offersPanel.AddChild(offersShell);

        var merchantHeader = new HBoxContainer();
        offersShell.AddChild(merchantHeader);
        var merchantTitle = new Label
        {
            Text = $"HARBOR MERCHANT  ·  TIER {campaign.Shop.ShopLevel} CRATES",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        merchantTitle.AddThemeFontSizeOverride("font_size", 15);
        merchantTitle.AddThemeColorOverride("font_color", BBadsTheme.BrassBright);
        merchantHeader.AddChild(merchantTitle);

        var reserveToggle = new CheckButton { Text = "Buy to Reserve", ButtonPressed = buyToReserve };
        reserveToggle.Toggled += selected => buyToReserve = selected;
        merchantHeader.AddChild(reserveToggle);

        var offersRow = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        offersRow.AddThemeConstantOverride("separation", 10);
        offersShell.AddChild(offersRow);

        foreach (BBadsShopOffer offer in campaign.Shop.Offers)
        {
            BBadsShopItemDefinition item = BBadsCampaignRules.GetShopItem(offer.ItemId);
            Color rarityCol = BBadsTheme.RarityColor(item.Rarity);

            var cardPanel = new PanelContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill
            };
            cardPanel.AddThemeStyleboxOverride("panel", BBadsTheme.MakeBox(
                offer.IsPurchased ? new Color(0.09f, 0.08f, 0.10f, 0.65f) : new Color(0.14f, 0.11f, 0.17f, 0.96f),
                offer.IsPurchased ? new Color(0.30f, 0.27f, 0.30f, 0.6f) : rarityCol,
                11, offer.IsPurchased ? 1 : 2, 10, 10));
            offersRow.AddChild(cardPanel);

            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 6);
            cardPanel.AddChild(card);

            // Rarity + Cost strip
            var topStrip = new HBoxContainer();
            card.AddChild(topStrip);
            var rarityLbl = new Label { Text = BBadsTheme.RarityLabel(item.Rarity), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            rarityLbl.AddThemeFontSizeOverride("font_size", 11);
            rarityLbl.AddThemeColorOverride("font_color", rarityCol);
            topStrip.AddChild(rarityLbl);

            var costLbl = new Label { Text = $"{offer.Cost}g" };
            costLbl.AddThemeFontSizeOverride("font_size", 13);
            costLbl.AddThemeColorOverride("font_color", BBadsTheme.BrassBright);
            topStrip.AddChild(costLbl);

            // Illustrated item artwork frame
            var artFrame = new PanelContainer { CustomMinimumSize = new Vector2(0, 128), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
            artFrame.AddThemeStyleboxOverride("panel", BBadsTheme.MakeBox(new Color(0.07f, 0.06f, 0.09f, 0.92f), rarityCol.Darkened(0.45f), 8, 1, 6, 6));
            card.AddChild(artFrame);

            var artRect = new TextureRect
            {
                Texture = BBadsTheme.GetShopItemIcon(item.Id),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                Modulate = offer.IsPurchased ? new Color(0.45f, 0.45f, 0.45f, 0.5f) : Colors.White
            };
            artFrame.AddChild(artRect);

            // Name
            var nameLbl = new Label
            {
                Text = item.DisplayName,
                HorizontalAlignment = HorizontalAlignment.Center,
                ClipText = true
            };
            nameLbl.AddThemeFontSizeOverride("font_size", 15);
            nameLbl.AddThemeColorOverride("font_color", Colors.White);
            card.AddChild(nameLbl);

            // Synergy tags
            var synRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            synRow.AddThemeConstantOverride("separation", 5);
            card.AddChild(synRow);
            AddSynergyPill(synRow, item.PrimarySynergy);
            if (item.SecondarySynergy.HasValue) AddSynergyPill(synRow, item.SecondarySynergy.Value);

            // Compact stat line
            var stats = new List<string>();
            if (item.BaseAttackBonus > 0) stats.Add($"ATK+{item.BaseAttackBonus:0}");
            if (item.BaseHealthBonus > 0) stats.Add($"HP+{item.BaseHealthBonus:0}");
            if (item.BaseChargeBonus > 0) stats.Add($"CHG+{item.BaseChargeBonus * 100:0}%");
            if (item.BaseArmorBonus > 0) stats.Add($"ARM+{item.BaseArmorBonus:0}");
            var statLbl = new Label
            {
                Text = string.Join(" · ", stats.Take(3)),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            statLbl.AddThemeFontSizeOverride("font_size", 12);
            statLbl.AddThemeColorOverride("font_color", BBadsTheme.Muted);
            card.AddChild(statLbl);

            // Buy + Lock buttons
            var btnRow = new HBoxContainer();
            btnRow.AddThemeConstantOverride("separation", 6);
            card.AddChild(btnRow);

            Button buyBtn = AddButton(btnRow, offer.IsPurchased ? "SOLD" : $"Buy {offer.Cost}g", () =>
            {
                bool bought = campaign.TryBuyOffer(offer.SlotIndex, buyToReserve, out _, out string result);
                PlayCue(bought ? "shop_buy" : "ui_cancel");
                Changed(result);
            });
            buyBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            buyBtn.Disabled = offer.IsPurchased;
            if (!offer.IsPurchased)
                BBadsTheme.StyleActionButton(buyBtn, new Color("6e4d18"), BBadsTheme.BrassBright, Colors.White, 13);

            Button lockBtn = AddButton(btnRow, offer.IsLocked ? "★" : "Lock", () =>
            {
                campaign.TryToggleShopLock(offer.SlotIndex);
                Changed();
            });
            lockBtn.Disabled = offer.IsPurchased;
            if (offer.IsLocked)
                BBadsTheme.StyleActionButton(lockBtn, new Color("5a3324"), BBadsTheme.Brass, BBadsTheme.BrassBright, 12);
        }

        // Bottom Merchant & Deploy Dock
        var dockPanel = new PanelContainer { CustomMinimumSize = new Vector2(0, 74) };
        dockPanel.AddThemeStyleboxOverride("panel", BBadsTheme.MakeBox(new Color(0.10f, 0.08f, 0.13f, 0.94f), BBadsTheme.Brass, 11, 2, 12, 10));
        leftCol.AddChild(dockPanel);

        var dockRow = new HBoxContainer();
        dockRow.AddThemeConstantOverride("separation", 8);
        dockPanel.AddChild(dockRow);

        Button starterBtn = AddButton(dockRow, campaign.HasClaimedWelcomeCrate ? "Starter Claimed" : "★ Claim Starter", () =>
        {
            campaign.TryClaimWelcomeCrate(out _, out string result);
            PlayCue("synergy_unlock");
            Changed(result);
        });
        starterBtn.Disabled = campaign.HasClaimedWelcomeCrate;
        if (!campaign.HasClaimedWelcomeCrate)
            BBadsTheme.StyleActionButton(starterBtn, new Color("8c5d14"), BBadsTheme.BrassBright, Colors.White, 14);

        Button rerollBtn = AddButton(dockRow, $"Reroll ({campaign.GetCurrentRefreshCost()}g)", () =>
        {
            bool refreshed = campaign.TryRefreshShop(out string reason);
            PlayCue(refreshed ? "shop_reroll" : "ui_cancel");
            Changed(reason);
        });
        BBadsTheme.StyleActionButton(rerollBtn, new Color("273142"), new Color("6694c2"), Colors.White, 13);

        AddButton(dockRow, $"Expand ({campaign.GetCurrentExpandBagCost()}g)", () =>
        {
            campaign.TryExpandBag(out string reason);
            Changed(reason);
        });
        AddButton(dockRow, "Merge", () => { campaign.AutoMergeAll(); Changed("Merged matching gear."); });

        var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        dockRow.AddChild(spacer);

        if (campaign.CurrentStageNumber == 1)
        {
            Button arrangeBtn = AddButton(dockRow, "Arrange Pair", () => Deploy(false, true));
            BBadsTheme.StyleActionButton(arrangeBtn, new Color("294754"), BBadsTheme.Mint, Colors.White, 14);
        }

        Button deployBtn = AddButton(dockRow, $"⚔ DEPLOY STAGE {stage.StageNumber}", () => Deploy(false, false));
        deployBtn.CustomMinimumSize = new Vector2(198, 46);
        BBadsTheme.StyleActionButton(deployBtn, BBadsTheme.Emerald, BBadsTheme.EmeraldBright, Colors.White, 16);

        // RIGHT COLUMN: Satchel Inventory + Harbor Talents
        var rightCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1.0f };
        rightCol.AddThemeConstantOverride("separation", 10);
        columns.AddChild(rightCol);

        // Satchel Panel
        var bagPanel = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1.25f };
        bagPanel.AddThemeStyleboxOverride("panel", BBadsTheme.MakeBox(new Color(0.10f, 0.08f, 0.12f, 0.90f), BBadsTheme.BrassDim, 11, 1, 12, 10));
        rightCol.AddChild(bagPanel);

        var bagBox = new VBoxContainer();
        bagBox.AddThemeConstantOverride("separation", 7);
        bagPanel.AddChild(bagBox);

        var bagTop = new HBoxContainer();
        bagBox.AddChild(bagTop);
        var bagLbl = new Label
        {
            Text = $"SATCHEL {campaign.UsedBagSlots}/{campaign.BagCapacity}  ·  RES {campaign.UsedReserveSlots}",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        bagLbl.AddThemeFontSizeOverride("font_size", 14);
        bagLbl.AddThemeColorOverride("font_color", BBadsTheme.BrassBright);
        bagTop.AddChild(bagLbl);
        AddButton(bagTop, "Place", () => { campaign.AutoPlaceReserveToBag(); Changed(); });
        AddButton(bagTop, "Sell Res", () => { campaign.TrySellAllReserve(out _, out _); Changed(); });

        var invScroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        bagBox.AddChild(invScroll);
        var invGrid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        invGrid.AddThemeConstantOverride("h_separation", 6);
        invGrid.AddThemeConstantOverride("v_separation", 6);
        invScroll.AddChild(invGrid);

        if (campaign.Inventory.Count == 0)
        {
            var emptyLbl = new Label { Text = "Claim Starter Crate or buy crates from the Harbor Merchant." };
            emptyLbl.AutowrapMode = TextServer.AutowrapMode.Word;
            emptyLbl.AddThemeFontSizeOverride("font_size", 13);
            emptyLbl.AddThemeColorOverride("font_color", BBadsTheme.Muted);
            invGrid.AddChild(emptyLbl);
        }
        else
        {
            foreach (BBadsOwnedItem owned in campaign.Inventory)
            {
                BBadsShopItemDefinition def = BBadsCampaignRules.GetShopItem(owned.ItemId);
                Button itemBtn = new Button
                {
                    Text = $"{def.DisplayName} +{owned.EvolutionTier}{(owned.InReserve ? " [R]" : "")}",
                    Icon = BBadsTheme.GetShopItemIcon(owned.ItemId),
                    ExpandIcon = true,
                    Alignment = HorizontalAlignment.Left,
                    CustomMinimumSize = new Vector2(0, 38),
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                    TooltipText = "Click to sell this item"
                };
                itemBtn.AddThemeFontSizeOverride("font_size", 12);
                itemBtn.AddThemeStyleboxOverride("normal", BBadsTheme.MakeBox(new Color("1c1623"), BBadsTheme.RarityColor(def.Rarity).Darkened(0.25f), 7, 1, 6, 4));
                itemBtn.Pressed += () => { campaign.TrySellItem(owned.InstanceId, out _, out string reason); Changed(reason); };
                invGrid.AddChild(itemBtn);
            }
        }

        // Harbor Talents Panel
        var talentPanel = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1.0f };
        talentPanel.AddThemeStyleboxOverride("panel", BBadsTheme.MakeBox(new Color(0.10f, 0.08f, 0.12f, 0.90f), BBadsTheme.BrassDim, 11, 1, 12, 10));
        rightCol.AddChild(talentPanel);

        var talentBox = new VBoxContainer();
        talentBox.AddThemeConstantOverride("separation", 6);
        talentPanel.AddChild(talentBox);

        var talentTitle = new Label { Text = $"HARBOR TALENTS  ·  {campaign.AvailableStars} ★ AVAILABLE" };
        talentTitle.AddThemeFontSizeOverride("font_size", 14);
        talentTitle.AddThemeColorOverride("font_color", BBadsTheme.BrassBright);
        talentBox.AddChild(talentTitle);

        var talentGrid = new GridContainer { Columns = 2, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        talentGrid.AddThemeConstantOverride("h_separation", 6);
        talentGrid.AddThemeConstantOverride("v_separation", 6);
        talentBox.AddChild(talentGrid);

        foreach (BBadsTalentKind kind in Enum.GetValues<BBadsTalentKind>())
        {
            int rank = campaign.GetTalentRank(kind);
            var talent = BBadsCampaignRules.GetTalentDefinition(kind);
            int cost = BBadsCampaignRules.GetNextTalentCost(kind, rank);
            Button tBtn = AddButton(talentGrid, $"{talent.DisplayName}\nLv.{rank}  ·  {cost}★", () =>
            {
                campaign.TryUpgradeTalent(kind, out string reason);
                Changed(reason);
            });
            tBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            tBtn.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            tBtn.AddThemeFontSizeOverride("font_size", 12);
            if (campaign.AvailableStars >= cost)
                BBadsTheme.StyleActionButton(tBtn, new Color("2f2518"), BBadsTheme.Brass, BBadsTheme.BrassBright, 12);
        }

        // Bottom toast status line
        statusBanner = new Label
        {
            Text = string.IsNullOrWhiteSpace(message) ? "Tip: Pair Tide Fish adjacent to Cat units in battle to rapidly charge summons." : message,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        statusBanner.AddThemeFontSizeOverride("font_size", 13);
        statusBanner.AddThemeColorOverride("font_color", new Color("c9d7db"));
        shopRoot.AddChild(statusBanner);
    }

    private static void AddSynergyPill(Control parent, BBadsSynergyTag tag)
    {
        Color col = BBadsTheme.SynergyColor(tag);
        var pill = new PanelContainer();
        pill.AddThemeStyleboxOverride("panel", BBadsTheme.MakeBox(col.Darkened(0.72f), col, 6, 1, 7, 2));
        var lbl = new Label { Text = BBadsTheme.SynergyShort(tag) };
        lbl.AddThemeFontSizeOverride("font_size", 11);
        lbl.AddThemeColorOverride("font_color", col.Lightened(0.25f));
        pill.AddChild(lbl);
        parent.AddChild(pill);
    }

    private void Changed(string message = "")
    {
        pendingSave = campaign.SaveAfterAsync(pendingSave);
        RefreshShop(message);
    }

    private void Deploy(bool free, bool arrange)
    {
        battle?.Dispose();
        if (!free) pendingSave = campaign.SaveAfterAsync(pendingSave);
        battle = new BBadsBattle(content, free ? null : campaign, arrange);
        view.SetBattle(battle);
        shopRoot.Visible = false;
        pvp.Visible = false;
        actions.Visible = true;
        view.Visible = true;
        backdropScrim.Color = new Color(0.05f, 0.08f, 0.11f, 0.92f);
        speed = 1;
        speedBtn.Text = "1×";
        paused = false;
        accumulator = 0;
    }

    private async Task ReturnOrRestartAsync(bool restart)
    {
        if (transitioning || battle == null) return;
        transitioning = true;
        try
        {
            bool free = battle.Stage == null;
            bool arrange = battle.IsArranging;
            if (!free && battle.Result == BattleResult.Running && !campaign.InIntermission)
            {
                await pendingSave;
                campaign = await BBadsCampaignSession.LoadAsync(savePath, Host.Context.LifetimeToken);
            }
            if (restart && (free || battle.Result == BattleResult.Running)) Deploy(free, arrange);
            else ShowShop();
        }
        catch (OperationCanceledException) when (Host.Context.LifetimeToken.IsCancellationRequested) { }
        catch (Exception error) { GD.PushError(error.ToString()); }
        finally { transitioning = false; }
    }

    private void TogglePause() => paused = !paused;

    private void PlayCue(string key)
    {
        if (silentCapture) return;
        nextCue = key;
        if (cueUpdate.IsCompleted) cueUpdate = UpdateCueAsync(Host.Context.LifetimeToken);
    }

    private async Task UpdateCueAsync(CancellationToken token)
    {
        try
        {
            while (nextCue != null)
            {
                AudioHandle previous = cue;
                cue = null;
                if (previous != null) await previous.StopAsync();
                token.ThrowIfCancellationRequested();
                string key = nextCue;
                nextCue = null;
                cue = await audio.PlayAsync(new AudioRequest($"res://art/audio/{key}.wav"), token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) { GD.PushError(error.ToString()); }
    }

    private void ShowPvp()
    {
        headerTitle.Text = "BBADS  ·  BACKPACK DUEL";
        headerMeta.Text = "Head-to-Head Satchel Arena";
        shopRoot.Visible = false;
        view.Visible = false;
        actions.Visible = false;
        pvp.Visible = true;
    }

    public override void _Process(double delta)
    {
        base._Process(delta);
        if (battle == null || transitioning || Host.State != GameHostState.Running) return;
        if (!paused && !freezeForCapture && !battle.IsArranging && battle.Result == BattleResult.Running)
        {
            accumulator += Math.Min(delta, 0.2) * speed;
            while (accumulator >= 1.0 / 60)
            {
                battle.Tick(1f / 60);
                accumulator -= 1.0 / 60;
            }
            if (battle.Result != BattleResult.Running && battle.Stage != null)
            {
                pendingSave = campaign.SaveAfterAsync(pendingSave);
                PlayCue(battle.Result == BattleResult.Victory ? "victory_fanfare" : "ui_cancel");
            }
        }
        start.Visible = battle.IsArranging;
        start.Text = battle.Backpack.HasConnectedCat ? "Start Waves" : "Skip Layout";
        pause.Text = paused ? "Resume" : "Pause";
        focus.Visible = battle.Stage?.IsBossStage == true;
        focus.Text = battle.FocusBoss ? "Release Boss" : "Focus Boss";
        string reward = battle.Result == BattleResult.Victory && battle.Stage != null ? $" · {campaign.GetStageStars(battle.Stage.StageNumber)}★" : "";
        headerTitle.Text = battle.Stage != null ? $"STAGE {battle.Stage.StageNumber}  ·  {battle.Stage.StageTitle.ToUpperInvariant()}" : "FREE BATTLE";
        headerMeta.Text = battle.Result != BattleResult.Running
            ? $"{battle.Result}{reward}   ·   Open Shop to continue"
            : battle.IsArranging
                ? "Drag a Fish beside a Cat in your leather satchel to charge summons, then Start Waves"
                : $"Base Hull {battle.Hull:0}/{battle.MaxHull:0}   ·   Wave {battle.Elapsed:0.0}/{battle.Duration:0}s   ·   Defenders {battle.FriendlySpawns}";
        view.AdvanceVisuals((float)delta);
        view.QueueRedraw();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (battle != null && input.IsActionPressed("ui_cancel")) TogglePause();
    }

    public override void _ExitTree()
    {
        battle?.Dispose();
        base._ExitTree();
    }

    private async Task WaitFramesAsync(int frames)
    {
        for (int i = 0; i < frames; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task RunVisualCaptureAsync(string directory)
    {
        Directory.CreateDirectory(directory);
        // Populate shop with starter crate + refresh so satchel & offers look rich
        campaign.TryClaimWelcomeCrate(out _, out _);
        RefreshShop("Starter Crate claimed! Drag units in battle to trigger Tide Charge.");
        await WaitFramesAsync(5);

        string shopPng = Path.Combine(directory, "bbads-shop-1280x720.png");
        GetViewport().GetTexture().GetImage().SavePng(shopPng);

        // Deploy Stage 1, connect Fish + Cat in leather satchel, advance into lively mid-combat
        Deploy(false, true);
        BattleCard fish = battle.Backpack.Cards.First(card => card.Item.Type == BBadsItemType.Fish);
        BattleCard cat = battle.Backpack.Cards.First(card => card.Item.Type == BBadsItemType.Cat);
        view.DropForSmoke(fish, new GridCell(2, 2));
        view.DropForSmoke(cat, new GridCell(3, 1));
        battle.Start();

        // Advance until defenders, invaders, and active combat/projectiles/hits are visible
        for (int step = 0; step < 1600 && battle.Result == BattleResult.Running; step++)
        {
            battle.Tick(1f / 60f);
            view.AdvanceVisuals(1f / 60f);
            bool hasFriendly = battle.Units.Any(u => u.Definition.Camp == BBadsUnitCamp.Player);
            bool hasEnemy = battle.Units.Any(u => u.Definition.Camp == BBadsUnitCamp.Enemy);
            bool hasShot = battle.Shots.Any(s => s.IsVisible);
            bool hasWounded = battle.Units.Any(u => u.Health < u.MaxHealth * 0.98f);
            if (step > 300 && hasFriendly && hasEnemy && (hasShot || hasWounded))
                break;
        }
        freezeForCapture = true;
        view.QueueRedraw();
        await WaitFramesAsync(4);

        string battlePng = Path.Combine(directory, "bbads-battle-1280x720.png");
        GetViewport().GetTexture().GetImage().SavePng(battlePng);

        await ShutdownAsync();
        GD.Print($"BBADS_VISUAL_CAPTURE_PASSED shop={shopPng} battle={battlePng}");
        GetTree().Quit();
    }

    private async Task RunSmokeAsync()
    {
        if (!campaign.TryClaimWelcomeCrate(out _, out string reason)) throw new InvalidOperationException(reason);
        Deploy(false, true);
        BattleCard fish = battle.Backpack.Cards.First(card => card.Item.Type == BBadsItemType.Fish);
        BattleCard cat = battle.Backpack.Cards.First(card => card.Item.Type == BBadsItemType.Cat);
        view.DropForSmoke(fish, new GridCell(3, 2));
        view.DropForSmoke(cat, new GridCell(4, 1));
        if (!battle.Backpack.HasConnectedCat) throw new InvalidOperationException("The Godot drag path did not connect the opening fish and cat.");
        battle.Start();
        for (int i = 0; i < 3700 && battle.Result == BattleResult.Running; i++) battle.Tick(1f / 60);
        if (battle.Result != BattleResult.Victory || battle.FriendlySpawns == 0 || battle.EnemySpawns != 4 || campaign.GetStageStars(1) == 0)
            throw new InvalidOperationException($"Stage 1 did not clear: {battle.Result}, spawned friendly {battle.FriendlySpawns} and enemies {battle.EnemySpawns}.");
        await campaign.SaveAfterAsync(pendingSave);
        BBadsCampaignSession reopened = await BBadsCampaignSession.LoadAsync(savePath);
        if (reopened.CurrentStageNumber != 2 || reopened.GetStageStars(1) == 0 || !reopened.InIntermission)
            throw new InvalidOperationException("Stage 1 progress did not survive reopening the save.");
        await CompleteSmokeAsync($"BBADS_GODOT_SMOKE_PASSED stage=1 enemies={battle.EnemySpawns} summons={battle.FriendlySpawns} stars={reopened.GetStageStars(1)} reopened={reopened.CurrentStageNumber}");
    }

    private async Task CompleteSmokeAsync(string result)
    {
        PlayCue("victory_fanfare");
        await cueUpdate;
        var tree = GetTree();
        var player = GetChildren().OfType<AudioStreamPlayer>().Single();
        var stream = player.Stream;
        ulong deadline = Godot.Time.GetTicksMsec() + 1500;
        while (player.GetPlaybackPosition() <= 0 && Godot.Time.GetTicksMsec() < deadline)
            await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        if (!player.Playing || player.GetPlaybackPosition() <= 0)
            throw new InvalidOperationException("Godot did not start the BBads victory cue.");

        await ShutdownAsync();
        if (audio.ActiveCount != 0 || GodotObject.IsInstanceValid(player) || GodotObject.IsInstanceValid(stream))
            throw new InvalidOperationException("BBads audio resources survived host shutdown.");
        GD.Print(result + " audio=played-and-drained");
        tree.Quit();
    }

    private sealed class SaveDrain : GameModule
    {
        private readonly Func<Task> save;

        public SaveDrain(Func<Task> save) => this.save = save;

        public override string Id => "BBads.save-drain";

        public override Task StopAsync(GameContext context, CancellationToken cancellationToken) => save();
    }
}
