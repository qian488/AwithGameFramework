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
using Godot;
using TrunkDuel.Application;
using TrunkDuel.Application.TrunkDuel;
using TrunkDuel.Domain.TrunkDuel;

public sealed partial class DuelRoot : GameHostNode
{
    private enum Route { Practice, Campaign, Trial, FirstMatch, Online, Replay, Coop, Realm }
    private const double TickSeconds = 1d / DuelSession.TicksPerSecond;
    private const int MaxCues = 4;
    private readonly List<Button> routeButtons = new();
    private AudioService audio;
    private (int Source, int Target)? queuedMove;
    private DuelRules layout;
    private DuelSession match;
    private DuelTutorialSession tutorial;
    private DuelTrialSession trials;
    private TrunkDuelCampaignSession campaign;
    private TrunkDuelCampaignBattle campaignBattle;
    private Route route;
    private Task pending = Task.CompletedTask;
    private double elapsed;
    private int speed = 1;
    private int selection = -1;
    private int confirmedSell = -1;
    private uint seed = 2;
    private bool closing;
    private string saveRoot;
    private int serverPort;
    private VBoxContainer sidebar;
    private HBoxContainer blessings;
    private Label heading;
    private Label status;
    private Label feedback;
    private Button summon;
    private Button ready;
    private Button sell;
    private Button restart;
    private Button speedButton;
    private DuelArena arena;
    private PanelContainer overviewStage;
    private bool silentCapture;

    private CancellationToken Lifetime => Host.Context.LifetimeToken;
    private bool IsBusy => !pending.IsCompleted;

    protected override void ConfigureHost(GameHost host)
    {
        var resources = new ResourceStore(new GodotResourceLoader(), host.Dispatcher);
        audio = new AudioService(resources, new GodotAudioBackend(this), MaxCues);
        host.AddModule(new ResourceModule(resources));
        host.AddModule(new AudioModule(audio));
        host.AddModule(new TrunkDuelModule());
        host.AddModule(new ClientLifecycle(this));
        BuildInterface();
    }

    protected override async Task OnStartedAsync()
    {
        string[] args = OS.GetCmdlineUserArgs();
        bool smoke = args.Contains("--smoke");
        string captureDir = ReadArgument(args, "--capture-frames")
            ?? args.FirstOrDefault(v => v.StartsWith("--capture-frames=", StringComparison.Ordinal))?.Substring("--capture-frames=".Length);
        silentCapture = !string.IsNullOrWhiteSpace(captureDir);
        string overridePath = ReadArgument(args, "--save-directory");
        saveRoot = overridePath != null ? Path.GetFullPath(overridePath) :
            (smoke || silentCapture) ? Directory.CreateTempSubdirectory("TrunkDuel-smoke-").FullName : ProjectSettings.GlobalizePath("user://");
        serverPort = int.TryParse(ReadArgument(args, "--port"), out int port) ? port : DuelOnlineClient.DefaultPort;
        online = new DuelOnlineClient(serverPort);
        layout = await DuelCatalog.LoadAsync(Lifetime);
        campaign = await TrunkDuelCampaignSession.LoadOrCreateAsync(Path.Combine(saveRoot, "TrunkDuelCampaign"), cancellationToken: Lifetime);
        var catalog = await DuelTrialCatalog.LoadAsync(layout, Lifetime);
        trials = await DuelTrialSession.LoadAsync(catalog, Path.Combine(saveRoot, "M001Trials"), Lifetime);
        Practice();
        if (silentCapture)
        {
            await CaptureVisualFramesAsync(captureDir);
            return;
        }
        if (smoke) await SmokeAsync(args.Contains("--online-smoke"));
    }

    private void BuildInterface()
    {
        var background = new ColorRect { Color = TrunkDuelTheme.Obsidian, MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(background);
        background.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        var margins = new MarginContainer { Theme = TrunkDuelTheme.CreateTheme() };
        AddChild(margins);
        margins.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        foreach (string edge in new[] { "left", "top", "right", "bottom" }) margins.AddThemeConstantOverride("margin_" + edge, 12);

        var page = new VBoxContainer();
        page.AddThemeConstantOverride("separation", 8);
        margins.AddChild(page);

        // Flagship Obsidian & Gold Header Bar
        var headerPanel = new PanelContainer { CustomMinimumSize = new Vector2(0, 48) };
        headerPanel.AddThemeStyleboxOverride("panel", TrunkDuelTheme.MakeBox(new Color(0.07f, 0.09f, 0.14f, 0.96f), TrunkDuelTheme.Gold, 10, 2, 14, 6));
        page.AddChild(headerPanel);

        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", 12);
        headerPanel.AddChild(headerRow);

        heading = Text(headerRow, "TRUNKDUEL", 20);
        heading.AddThemeColorOverride("font_color", TrunkDuelTheme.GoldBright);
        heading.AutowrapMode = TextServer.AutowrapMode.Off;

        var tabs = new HBoxContainer();
        tabs.AddThemeConstantOverride("separation", 6);
        headerRow.AddChild(tabs);
        routeButtons.Add(ActionButton(tabs, "Practice", () => ChangeRoute(Practice)));
        routeButtons.Add(ActionButton(tabs, "Campaign", () => ChangeRoute(() => EnterMenu(Route.Campaign))));
        routeButtons.Add(ActionButton(tabs, "First Match", () => Run(token => LoadFirstMatchAsync(token))));
        routeButtons.Add(ActionButton(tabs, "Trials", () => ChangeRoute(() => EnterMenu(Route.Trial))));
        routeButtons.Add(ActionButton(tabs, "Multiplayer", () => ChangeRoute(() => EnterMenu(Route.Online))));

        status = Text(headerRow, "Loading rules …", 14);
        status.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        status.HorizontalAlignment = HorizontalAlignment.Right;
        status.VerticalAlignment = VerticalAlignment.Center;
        status.AutowrapMode = TextServer.AutowrapMode.Off;
        status.AddThemeColorOverride("font_color", TrunkDuelTheme.Ink);

        // Main tactical workspace: Arena/Campaign Vista + Obsidian Sidebar
        var body = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 10);
        page.AddChild(body);

        arena = new DuelArena
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(400, 320)
        };
        arena.Selected += Select;
        arena.Moved += Move;
        arena.Scouted += Scout;
        body.AddChild(arena);

        // Grand Campaign / Menu panoramic showcase when board is hidden
        overviewStage = new PanelContainer
        {
            Visible = false,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        overviewStage.AddThemeStyleboxOverride("panel", TrunkDuelTheme.MakeBox(new Color(0.07f, 0.09f, 0.13f, 0.96f), TrunkDuelTheme.Gold, 11, 2, 10, 10));
        body.AddChild(overviewStage);
        BuildCampaignOverviewStage();

        var sidePanel = new PanelContainer { CustomMinimumSize = new Vector2(316, 0) };
        sidePanel.AddThemeStyleboxOverride("panel", TrunkDuelTheme.MakeBox(TrunkDuelTheme.PanelBg, TrunkDuelTheme.Bronze, 10, 1, 10, 10));
        body.AddChild(sidePanel);

        var scroller = new ScrollContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        scroller.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        sidePanel.AddChild(scroller);
        sidebar = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        sidebar.AddThemeConstantOverride("separation", 7);
        scroller.AddChild(sidebar);

        // Bottom Command Dock
        var dockPanel = new PanelContainer { CustomMinimumSize = new Vector2(0, 58) };
        dockPanel.AddThemeStyleboxOverride("panel", TrunkDuelTheme.MakeBox(new Color(0.07f, 0.09f, 0.13f, 0.96f), TrunkDuelTheme.Bronze, 10, 2, 12, 8));
        page.AddChild(dockPanel);

        var dockRow = new HBoxContainer();
        dockRow.AddThemeConstantOverride("separation", 8);
        dockPanel.AddChild(dockRow);

        summon = ActionButton(dockRow, "✦ Summon", () => Command(DuelCommandKind.Summon));
        summon.CustomMinimumSize = new Vector2(128, 38);
        TrunkDuelTheme.StyleButton(summon, TrunkDuelTheme.Sapphire, TrunkDuelTheme.SapphireBright, Colors.White, 15);

        ready = ActionButton(dockRow, "⚔ Ready", () => Command(DuelCommandKind.Ready));
        ready.CustomMinimumSize = new Vector2(128, 38);
        TrunkDuelTheme.StyleButton(ready, TrunkDuelTheme.Emerald, TrunkDuelTheme.EmeraldBright, Colors.White, 15);

        sell = ActionButton(dockRow, "Sell", Sell);
        TrunkDuelTheme.StyleButton(sell, TrunkDuelTheme.Crimson, TrunkDuelTheme.CrimsonBright, Colors.White, 14);
        restart = ActionButton(dockRow, "Restart", Restart);
        speedButton = ActionButton(dockRow, "Speed ×1", CycleSpeed);

        blessings = new HBoxContainer();
        blessings.AddThemeConstantOverride("separation", 6);
        dockRow.AddChild(blessings);

        feedback = Text(dockRow, "", 13);
        feedback.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        feedback.HorizontalAlignment = HorizontalAlignment.Right;
        feedback.VerticalAlignment = VerticalAlignment.Center;
        feedback.AddThemeColorOverride("font_color", TrunkDuelTheme.GoldBright);

        UpdateCommands();
    }

    private void BuildCampaignOverviewStage()
    {
        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 10);
        overviewStage.AddChild(vbox);

        var banner = new TextureRect
        {
            Texture = TrunkDuelTheme.LoadTexture("res://Resources/Art/Generated/flagship_campaign_banner.png"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 340)
        };
        vbox.AddChild(banner);

        var realmBar = new HBoxContainer();
        realmBar.AddThemeConstantOverride("separation", 10);
        vbox.AddChild(realmBar);
        AddRealmCard(realmBar, "CH.1  DAWNWATCH", "Radiant Citadel · Vanguard & Marksmen", new Color("f2c45a"));
        AddRealmCard(realmBar, "CH.2  IRONROOT", "Emerald Sanctuary · Wardens & Druids", new Color("4fd18a"));
        AddRealmCard(realmBar, "CH.3  STORMSPIRE", "Tempest Bastion · Volt Mages & Snipers", new Color("56b0ff"));
        AddRealmCard(realmBar, "CH.4  VOIDLANTERN", "Shadow Shrine · Stalkers & Oracles", new Color("ba78ff"));
    }

    private static void AddRealmCard(Control parent, string title, string subtitle, Color accent)
    {
        var panel = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        panel.AddThemeStyleboxOverride("panel", TrunkDuelTheme.MakeBox(TrunkDuelTheme.CardBg, accent.Darkened(0.15f), 8, 2, 10, 8));
        parent.AddChild(panel);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 3);
        panel.AddChild(box);
        var t = new Label { Text = title };
        t.AddThemeFontSizeOverride("font_size", 13);
        t.AddThemeColorOverride("font_color", accent);
        box.AddChild(t);
        var s = new Label { Text = subtitle, AutowrapMode = TextServer.AutowrapMode.Word };
        s.AddThemeFontSizeOverride("font_size", 11);
        s.AddThemeColorOverride("font_color", TrunkDuelTheme.Muted);
        box.AddChild(s);
    }

    private void Practice()
    {
        route = Route.Practice;
        campaignBattle = null;
        match = profile == null ? new DuelSession(layout, seed++) : new DuelSession(layout, seed++, profile.CreateRoster(layout));
        match.Start();
        ResetSelection();
        ShowSidebar();
        Render("Summon a hero and drag matching pieces together to merge. Ready starts the round.");
    }

    private void EnterMenu(Route next)
    {
        route = next;
        campaignBattle = null;
        realmRun = null;
        match = null;
        ResetSelection();
        ShowSidebar();
        Render("");
    }

    private async Task LoadFirstMatchAsync(CancellationToken token)
    {
        if (onlineState != null || coopState != null || queueTicket != null) await LeaveRoomAsync(token);
        tutorial = await DuelTutorialSession.LoadAsync(layout, Path.Combine(saveRoot, "M098Tutorial"), token);
        route = Route.FirstMatch;
        match = tutorial.Match;
        ResetSelection();
        ShowSidebar();
        Render(TutorialHint());
    }

    private void StartTrial(int id)
    {
        if (!trials.TryStart(id, profile?.CreateRoster(layout))) return;
        route = Route.Trial;
        match = trials.Match;
        ResetSelection();
        ShowSidebar();
        Render("Win with fewer rounds for more stars.");
    }

    private void StartStage(int stage)
    {
        SetCampaignBattle(campaign.StartBattle(stage, layout));
    }

    private void SetCampaignBattle(TrunkDuelCampaignBattle battle)
    {
        route = Route.Campaign;
        campaignBattle = battle;
        match = battle.Match;
        ResetSelection();
        ShowSidebar();
        Render("Scout the rival formation, then summon, move or merge your heroes.");
    }

    private void Restart()
    {
        if (IsBusy || closing) return;
        switch (route)
        {
            case Route.Campaign when campaignBattle?.Result != null:
                SetCampaignBattle(campaignBattle.Retry());
                break;
            case Route.Campaign when campaignBattle != null:
                StartStage(campaignBattle.Stage.StageNumber);
                break;
            case Route.Trial when trials.ActiveTrial != null:
                StartTrial(trials.ActiveTrial.Id);
                break;
            case Route.FirstMatch:
                if (tutorial.Step == DuelTutorialStep.Completed) tutorial.Replay();
                else tutorial.RestartRound();
                match = tutorial.Match;
                ResetSelection();
                ShowSidebar();
                Render(TutorialHint());
                break;
            case Route.Practice:
                Practice();
                break;
        }
    }

    private void CycleSpeed()
    {
        speed = speed % 3 + 1;
        speedButton.Text = $"Speed ×{speed}";
    }

    private void ChangeRoute(Action show)
    {
        if (IsBusy || closing || layout == null) return;
        if (onlineState == null && coopState == null && queueTicket == null)
        {
            show();
            return;
        }
        Run(async token =>
        {
            await LeaveRoomAsync(token);
            show();
        });
    }

    private void Command(DuelCommandKind kind, int source = -1, int target = -1)
    {
        if (!CanCommand(kind)) return;
        if (route == Route.Online)
        {
            SendOnline(kind, source, target);
            return;
        }
        if (route == Route.Coop)
        {
            SendCoop(kind, source, target);
            return;
        }
        var action = new DuelCommand(kind, source, target);
        bool accepted = route == Route.FirstMatch ? tutorial.Apply(action) :
            route == Route.Realm ? realmRun.Apply(action) : match.Apply(0, action);
        if (accepted)
        {
            if (kind == DuelCommandKind.Merge) Play("synergy_unlock", -8);
            else Play("ui_confirm", -12);
            if (kind is DuelCommandKind.Sell or DuelCommandKind.Merge or DuelCommandKind.Ready) ResetSelection();
        }
        if (route == Route.FirstMatch) match = tutorial.Match;
        string message = route == Route.FirstMatch ? TutorialHint() : kind switch
        {
            DuelCommandKind.Merge => "Merged. Highlighted neighboring allies gained a level.",
            DuelCommandKind.Sell => "Hero sold. Food was returned.",
            DuelCommandKind.ChooseBlessing => "Blessing applied.",
            _ => ""
        };
        Render(accepted ? message : "This action is unavailable with the current board or food.");
    }

    private void Move(int source, int target)
    {
        if (IsBusy && route is Route.Online or Route.Coop)
        {
            queuedMove = (source, target);
            return;
        }
        if (campaignBattle != null && CanCommand(DuelCommandKind.Merge) &&
            !match.Player.CanMerge(source, target) && campaignBattle.TryReposition(source, target))
        {
            Select(target);
            Play("ui_confirm", -12);
            return;
        }
        Command(DuelCommandKind.Merge, source, target);
    }

    private void Select(int slot)
    {
        var board = PlayerBoard();
        selection = board?.Cells[slot] == null ? -1 : slot;
        confirmedSell = -1;
        var piece = selection >= 0 ? board.Cells[selection] : null;
        if (piece != null)
        {
            var hero = (match?.Rules ?? layout).HeroDefinitions.FirstOrDefault(item => item.Id == piece.HeroId);
            var stats = hero == null ? "" : $" · {hero.Health} HP · {hero.Damage} damage";
            Render($"{hero?.Name ?? $"Hero {piece.HeroId}"} · {piece.Stars}★ · Level {piece.Level}{stats}");
        }
        else Render();
    }

    private void Scout(int slot)
    {
        var hero = campaignBattle?.GetEnemyOpeningStats(slot);
        if (hero != null) Render($"Rival: {hero.Hero.Name} · {hero.Hero.Health} HP · {hero.Hero.Damage} damage · {hero.Armor} armor");
    }

    private void Sell()
    {
        if (!CanCommand(DuelCommandKind.Sell) || selection < 0) return;
        if (confirmedSell == selection) Command(DuelCommandKind.Sell, selection);
        else
        {
            confirmedSell = selection;
            Render($"Confirm to return {DuelBoard.SellFood(PlayerBoard().Cells[selection])} food.");
        }
    }

    private void Poll(double delta)
    {
        if (layout == null || closing || IsBusy) return;
        if (queuedMove is { } move)
        {
            queuedMove = null;
            Move(move.Source, move.Target);
            if (IsBusy) return;
        }
        if (route == Route.Online)
        {
            PollOnline(delta);
            return;
        }
        if (route == Route.Coop)
        {
            PollCoop(delta);
            return;
        }
        if (route == Route.Replay)
        {
            PollReplay(delta);
            return;
        }
        if (!BoardVisible || match == null || match.Phase == DuelPhase.Finished) return;
        if (campaignBattle != null && match.Phase == DuelPhase.Preparing) return;
        elapsed += Math.Min(0.25, delta) * (match.Phase == DuelPhase.Fighting ? speed : 1);
        if (elapsed < TickSeconds) return;
        DuelPhase previous = match.Phase;
        int round = match.Round;
        while (elapsed >= TickSeconds && match.Phase != DuelPhase.Finished)
        {
            elapsed -= TickSeconds;
            if (route == Route.FirstMatch)
            {
                tutorial.Tick();
                match = tutorial.Match;
            }
            else if (route == Route.Realm) realmRun.Step();
            else match.Step();
            var hits = match.Fight?.LastTickEvents;
            if (hits?.Count > 0) Play(hits.Any(hit => hit.IsSkill) ? "synergy_unlock" : "deflect_clang", -19);
            if (route == Route.FirstMatch && tutorial.CanSave)
            {
                Run(token => tutorial.SaveAsync(token));
                break;
            }
        }
        if (previous != match.Phase || round != match.Round) ResetSelection();
        if (match.Phase == DuelPhase.Finished && previous != DuelPhase.Finished)
        {
            Play(match.Winner == 0 ? "victory_fanfare" : "ui_cancel", -9);
            if (campaignBattle != null)
            {
                campaignBattle.Complete();
                ShowSidebar();
                Run(token => campaign.SaveAsync(token));
            }
            else if (route == Route.Trial && trials.Result == null)
                Run(async token =>
                {
                    var result = await trials.SettleAsync(token);
                    if (profile != null && result.BestStars > 0)
                        profile = await online.ReportCollectionTrialAsync(profile.Name, result.TrialId, result.BestStars, token);
                    ShowSidebar();
                    Render($"Trial finished. {result.Stars} stars, best {result.BestStars}.");
                });
            else if (route == Route.Realm) Run(SettleRealmAsync);
        }
        Render(route == Route.FirstMatch ? TutorialHint() : null);
    }

    private bool BoardVisible => route switch
    {
        Route.Campaign => campaignBattle != null,
        Route.Trial => trials?.Match != null && ReferenceEquals(match, trials.Match),
        Route.Online => onlineState?.Match != null,
        Route.Coop => coopState?.Match != null,
        Route.Realm => realmRun != null,
        Route.Replay => replay != null,
        _ => match != null
    };

    private int PlayerSeat => route switch
    {
        Route.Online => onlineState?.Seat ?? 0,
        Route.Coop => coopState?.Seat ?? 0,
        Route.Replay => replay?.Seat ?? 0,
        _ => 0
    };

    private DuelSeatSnapshot PlayerBoard() => route == Route.Coop ? coopState?.Match?.Seats[PlayerSeat] : Snapshot()?.Seats[PlayerSeat];

    private DuelSnapshot Snapshot() => route switch
    {
        Route.Online => onlineState?.Match,
        Route.Coop => null,
        Route.Replay => replay?.Frame.Match,
        _ => match?.Capture()
    };

    private bool CanCommand(DuelCommandKind kind)
    {
        if (closing || !BoardVisible || route == Route.Replay) return false;
        if (route == Route.Online)
            return !IsBusy && onlineState != null && !onlineState.Paused &&
                onlineState.Match.Phase == DuelPhase.Preparing && !onlineState.Match.Seats[PlayerSeat].Ready;
        if (route == Route.Coop)
            return !IsBusy && kind != DuelCommandKind.ChooseBlessing && !coopState.Paused &&
                coopState.Match.Phase == TrunkDuel.Application.Coop.CoopGuardPhase.Preparing && !coopState.Match.Seats[PlayerSeat].Ready;
        if (route == Route.FirstMatch) return tutorial.CanApply(kind);
        return !IsBusy && match.Phase == DuelPhase.Preparing;
    }

    private void Render(string message = null)
    {
        if (closing || !IsInsideTree()) return;
        if (message != null) feedback.Text = message;
        DuelSnapshot snapshot = Snapshot();
        arena.Visible = BoardVisible;
        if (overviewStage != null) overviewStage.Visible = !BoardVisible;
        arena.UseTheme(route == Route.Trial && arena.Visible ? trials.ActiveTrial.ThemeKey : route == Route.Realm ? realmTheme : null);
        if (route == Route.Coop && arena.Visible)
        {
            bool preparing = coopState.Match.Phase == TrunkDuel.Application.Coop.CoopGuardPhase.Preparing &&
                !coopState.Paused && !PlayerBoard().Ready;
            arena.ShowCoop(layout, coopState.Match, PlayerSeat, preparing, selection);
            heading.Text = "Co-op Guard";
            status.Text = $"Wave {coopState.Match.Wave}/2 · {coopState.Match.Phase} · Food {PlayerBoard().Food}";
        }
        else if (arena.Visible && snapshot != null)
        {
            arena.ShowMatch(route is Route.Online or Route.Replay ? layout : match.Rules,
                snapshot, PlayerSeat, snapshot.Phase == DuelPhase.Preparing && route != Route.Replay, selection);
            var player = snapshot.Seats[PlayerSeat];
            var rival = snapshot.Seats[1 - PlayerSeat];
            status.Text = $"Round {snapshot.Round}  ·  {PhaseCaption(snapshot)}  ·  Food {player.Food}  ·  Life {player.Life} / {rival.Life}";
            string boardTitle = route == Route.Campaign ? $"{campaignBattle.Stage.StageCode} · {campaignBattle.Stage.Name}" :
                route == Route.Trial ? trials.ActiveTrial.Name : route == Route.FirstMatch ? "M098 First Match" : "M001 TrunkDuel";
            heading.Text = boardTitle;
        }
        else
        {
            heading.Text = "M001 TrunkDuel";
            status.Text = layout == null ? "Loading the M001 rules …" :
                route == Route.Campaign ? $"Campaign · {campaign.Shards} shards · {campaign.Gold} gold" : route.ToString();
        }
        UpdateCommands(snapshot);
    }

    private string PhaseCaption(DuelSnapshot snapshot) => snapshot.Phase switch
    {
        DuelPhase.WaitingForOpponent => "Waiting for opponent",
        DuelPhase.Preparing => $"Prepare {Math.Ceiling(snapshot.RemainingTicks * TickSeconds):0}s",
        DuelPhase.Fighting => "Battle",
        DuelPhase.RoundResult => snapshot.RoundWinner < 0 ? "Round drawn" : snapshot.RoundWinner == PlayerSeat ? "Round won" : "Round lost",
        DuelPhase.Finished => snapshot.Winner < 0 ? "Draw" : snapshot.Winner == PlayerSeat ? "Victory" : "Defeat",
        _ => snapshot.Phase.ToString()
    };

    private void UpdateCommands(DuelSnapshot snapshot = null)
    {
        summon.Disabled = !CanCommand(DuelCommandKind.Summon);
        ready.Disabled = !CanCommand(DuelCommandKind.Ready);
        sell.Disabled = !CanCommand(DuelCommandKind.Sell) || selection < 0;
        sell.Text = confirmedSell < 0 ? "Sell" : "Confirm sell";
        restart.Disabled = !BoardVisible || IsBusy || route is Route.Online or Route.Replay or Route.Realm or Route.Coop;
        speedButton.Disabled = !BoardVisible || route is Route.Online or Route.Replay or Route.Realm or Route.Coop;
        foreach (var button in routeButtons) button.Disabled = layout == null || IsBusy;
        var offers = snapshot?.Seats[PlayerSeat].BlessingOffers;
        string newOptions = CanCommand(DuelCommandKind.ChooseBlessing) && offers != null
            ? string.Join(",", offers.Select(offer => offer.Id)) : "";
        if ((string)blessings.GetMeta("options", Variant.From(string.Empty)) == newOptions) return;
        blessings.SetMeta("options", newOptions);
        Clear(blessings);
        if (newOptions.Length == 0) return;
        foreach (var offer in offers)
            ActionButton(blessings, offer.Name, () => Command(DuelCommandKind.ChooseBlessing, offer.Id));
    }

    private void ResetSelection()
    {
        selection = confirmedSell = -1;
        queuedMove = null;
        elapsed = 0;
    }

    private string TutorialHint() => tutorial.Step switch
    {
        DuelTutorialStep.FirstSummon => $"Summon {tutorial.SummonsRemaining} more heroes.",
        DuelTutorialStep.FirstMerge => "Drag one matching hero onto another to merge.",
        DuelTutorialStep.FirstReady or DuelTutorialStep.SecondReady => "Ready starts the battle.",
        DuelTutorialStep.SecondSell => "Select a hero and confirm Sell.",
        DuelTutorialStep.SecondSummon => "Summon a replacement.",
        DuelTutorialStep.SecondBlessing => "Choose a blessing.",
        DuelTutorialStep.RetrySecond => "Restart the second round and try a different blessing.",
        DuelTutorialStep.Completed => "First Match completed.",
        _ => "Watch the heroes fight automatically."
    };

    private void Run(Func<CancellationToken, Task> action)
    {
        if (closing || IsBusy || layout == null) return;
        pending = ExecuteAsync(action);
        UpdateCommands(Snapshot());
    }

    private async Task ExecuteAsync(Func<CancellationToken, Task> action)
    {
        await Task.Yield();
        try
        {
            await action(Lifetime);
        }
        catch (OperationCanceledException) when (Lifetime.IsCancellationRequested) { }
        catch (Exception error) { if (!closing) Render(error.Message); }
        finally
        {
            pending = Task.CompletedTask;
            if (!closing) Render();
        }
    }

    private async void Play(string key, float volumeDb)
    {
        if (silentCapture || Lifetime.IsCancellationRequested || audio.ActiveCount >= MaxCues) return;
        try { await PlayCueAsync(key, volumeDb); }
        catch (OperationCanceledException) when (Lifetime.IsCancellationRequested) { }
        catch (Exception error) { GD.PushError(error.ToString()); }
    }

    private Task<AudioHandle> PlayCueAsync(string key, float volumeDb) => audio.PlayAsync(
        new AudioRequest($"res://Resources/Audio/Generated/{key}.wav", volume: Mathf.DbToLinear(volumeDb)), Lifetime);

    private static string ReadArgument(string[] args, string key)
    {
        int index = Array.IndexOf(args, key);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private static Label Text(Container parent, string value, int size)
    {
        var label = new Label { Text = value, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        label.AddThemeFontSizeOverride("font_size", size);
        parent.AddChild(label);
        return label;
    }

    private static Button ActionButton(Container parent, string caption, Action click)
    {
        var button = new Button { Text = caption, CustomMinimumSize = new Vector2(0, 30) };
        button.Pressed += click;
        parent.AddChild(button);
        return button;
    }

    private static void Clear(Container parent)
    {
        foreach (var child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }

    private sealed class ClientLifecycle : GameModule
    {
        private readonly DuelRoot root;

        internal ClientLifecycle(DuelRoot root) => this.root = root;

        public override string Id => "TrunkDuel.godot-client";

        public override void Tick(GameContext context, double deltaSeconds) => root.Poll(deltaSeconds);

        public override async Task StopAsync(GameContext context, CancellationToken token)
        {
            root.closing = true;
            try { await root.pending; }
            finally { root.online?.Dispose(); }
        }
    }
}
