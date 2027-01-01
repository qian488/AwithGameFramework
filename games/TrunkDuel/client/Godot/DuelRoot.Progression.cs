using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using TrunkDuel.Application.TrunkDuel;
using TrunkDuel.Domain.TrunkDuel;

public sealed partial class DuelRoot
{
    private void ShowSidebar()
    {
        Clear(sidebar);
        switch (route)
        {
            case Route.Campaign: ShowCampaign(); break;
            case Route.Trial: ShowTrials(); break;
            case Route.FirstMatch:
                Text(sidebar, "First Match · M098", 21);
                Text(sidebar, "Learn to summon, merge, sell and choose blessings over two rounds. Round 2 progress is saved.", 16);
                ActionButton(sidebar, "First Match from the beginning", () =>
                {
                    tutorial.Replay();
                    match = tutorial.Match;
                    ResetSelection();
                    Render(TutorialHint());
                });
                break;
            case Route.Online: ShowOnline(); break;
            case Route.Coop: ShowCoop(); break;
            case Route.Realm: ShowRealm(); break;
            case Route.Replay: ShowReplay(); break;
            default:
                Text(sidebar, "Practice · M001", 22);
                Text(sidebar,
                    "Summon with food. Drag matching heroes to merge and light up nearby allies. " +
                    "Select a hero to inspect or sell it. Each round won takes one life from the rival.", 16);
                Text(sidebar, "Start with First Match for a guided board, or open Campaign & Roster for the 16-stage run.", 16);
                break;
        }
    }

    private void ShowTrials()
    {
        Text(sidebar, "Trials", 22);
        if (trials.Result is { } result)
            Text(sidebar, $"Last result · {result.Stars}★ / Best {result.BestStars}★", 16);
        foreach (var trial in trials.Catalog.Trials)
        {
            var choice = ActionButton(sidebar, $"{trial.Name} · {trials.BestStars(trial.Id)}★", () =>
            {
                if (!IsBusy) StartTrial(trial.Id);
            });
            choice.Disabled = !trials.IsUnlocked(trial.Id);
        }
        Text(sidebar, "Complete Lantern Gate with at least one star to open Ember Rampart.", 16);
    }

    private void ShowCampaign()
    {
        Text(sidebar, "Campaign & Roster", 22);
        Text(sidebar, $"Cleared {campaign.HighestClearedStage}/16 · {campaign.Shards} shards · Deck {campaign.ActiveDeckHeroIds.Count}/6", 15);
        if (campaignBattle != null)
        {
            Text(sidebar, campaignBattle.FormatStarChecklist(), 15);
            if (campaignBattle.IsBossBattle)
                Text(sidebar, TrunkDuelCampaignBattle.DescribeBossMechanic(campaignBattle.Stage), 15);
            if (campaignBattle.Result != null) ShowFinishedStage();
            else
            {
                ActionButton(sidebar, "Auto-arrange formation", () =>
                {
                    int moved = campaignBattle.AutoArrangeFormation();
                    Render($"Moved {moved} units.");
                });
                ActionButton(sidebar, "Suggest a move", SuggestMove);
            }
            ActionButton(sidebar, "Chapter & roster selection", () =>
            {
                EnterMenu(Route.Campaign);
            });
            return;
        }

        if (campaign.HasPendingRelicDraft) ShowRelicDraft();
        foreach (var stage in TrunkDuelExtendedCatalog.CampaignStages)
        {
            var option = ActionButton(sidebar, $"{stage.StageCode} · {stage.Name} · {campaign.GetBestStars(stage.StageNumber)}★",
                () => { if (!IsBusy) StartStage(stage.StageNumber); });
            option.Disabled = !campaign.IsStageUnlocked(stage.StageNumber);
        }
        if (campaign.IsEndlessUnlocked)
        {
            int floor = Math.Max(TrunkDuelExtendedCatalog.EndlessStartFloor, campaign.HighestEndlessFloor + 1);
            ActionButton(sidebar, $"Endless · Floor {floor}", () => { if (!IsBusy) StartStage(floor); });
        }

        Text(sidebar, "Heroes", 20);
        ActionButton(sidebar, "Build best synergy deck", () => CampaignChange(() =>
        {
            campaign.TryApplyBestSynergyDeck(null, out string message);
            return message;
        }));
        foreach (var hero in TrunkDuelExtendedCatalog.Heroes)
        {
            bool unlocked = campaign.IsHeroUnlocked(hero.Id);
            bool active = campaign.ActiveDeckHeroIds.Contains(hero.Id);
            var row = new HBoxContainer();
            sidebar.AddChild(row);
            var portrait = arena.Portrait(hero.Id);
            if (portrait != null)
                row.AddChild(new TextureRect
                {
                    Texture = portrait, CustomMinimumSize = new Vector2(36, 36),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
                });
            var add = ActionButton(row, $"{(active ? "✓ " : "")}{hero.Name} {(unlocked ? $"{campaign.GetHeroStarLevel(hero.Id)}★" : "· Unlock")}",
                () => CampaignChange(() =>
                {
                        if (!unlocked) return campaign.TryUnlockHero(hero.Id, out string reason) ? $"Unlocked {hero.Name}." : reason;
                        if (!campaign.TryToggleHeroInDeck(hero.Id, out string message)) return message;
                        return campaign.ActiveDeckHeroIds.Contains(hero.Id) ? $"{hero.Name} is in the active deck." : $"{hero.Name} is in reserve.";
                }));
            add.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            if (unlocked)
                ActionButton(row, "↑", () => CampaignChange(() => campaign.TryPromoteHeroStar(hero.Id)
                    ? $"Promoted {hero.Name}." : "Promotion is unavailable or requires more shards."));
        }
    }

    private void ShowFinishedStage()
    {
        var result = campaignBattle.Result;
        Text(sidebar, result.Victory ? $"Victory · {result.StarsEarned}★" : "Defeat · revise your formation", 19);
        var report = campaignBattle.Report;
        if (report != null)
        {
            Text(sidebar, report.Diagnosis, 15);
            if (report.Mvp != null) Text(sidebar, $"MVP {report.Mvp.Name} · {report.Mvp.DamageDealt} damage · {report.Mvp.Kills} KO", 15);
            foreach (var ally in report.AllyReports)
                Text(sidebar, $"{ally.Name} · {ally.DamageDealt} dealt / {ally.DamageTaken} taken", 14);
        }
        if (campaignBattle.TryGetNextStage(out var next))
            ActionButton(sidebar, "Next stage", () => { if (!IsBusy) StartStage(next.StageNumber); });
        if (campaign.HasPendingRelicDraft) ShowRelicDraft();
        if (campaignBattle.CanCompareRoster)
            ActionButton(sidebar, "Compare squad", () =>
            {
                if (IsBusy) return;
                var swap = Best(campaignBattle.EvaluateRosterSwaps(), (item, best) => item.IsBetterThan(best));
                if (swap == null)
                {
                    Render("No better unlocked swap found.");
                    return;
                }
                var outgoing = TrunkDuelExtendedCatalog.GetHero(swap.OutgoingHeroId);
                var incoming = TrunkDuelExtendedCatalog.GetHero(swap.IncomingHeroId);
                Text(sidebar, $"{outgoing.Name} → {incoming.Name} · Predicted {(swap.After.Victory ? "victory" : "defeat")} · {swap.After.AllyHealthPercent}% team HP", 15);
                ActionButton(sidebar, "Swap and retry", () =>
                {
                    if (IsBusy || !campaignBattle.TrySwapRosterAndRetry(swap, out var retry)) return;
                    SetCampaignBattle(retry);
                    Run(token => campaign.SaveAsync(token));
                });
            });
    }

    private void ShowRelicDraft()
    {
        Text(sidebar, "Relic draft", 20);
        foreach (var relic in campaign.CurrentDraftChoices)
        {
            string caption = relic.Name;
            if (campaignBattle != null && campaignBattle.TryPreviewDraftRelic(relic.Id, out var projection))
                caption += $" · {(projection.Victory ? "win" : "loss")} at {projection.AllyHealthPercent}%";
            ActionButton(sidebar, caption, () => CampaignChange(() =>
            {
                if (campaignBattle?.Result?.Victory == false && campaignBattle.TryDraftRelicAndRetry(relic.Id, out var retry))
                {
                    SetCampaignBattle(retry);
                    return $"Equipped {relic.Name}. Retry ready.";
                }
                return campaign.TryPickDraftRelic(relic.Id, out _) ? $"Equipped {relic.Name}." : "That relic is unavailable.";
            }));
        }
    }

    private void SuggestMove()
    {
        if (IsBusy || campaignBattle?.Match.Phase != DuelPhase.Preparing) return;
        var move = Best(campaignBattle.EvaluateFormationMoves(), (item, best) => item.IsBetterThan(best));
        if (move == null)
        {
            Render("No better single move found.");
            return;
        }
        ActionButton(sidebar, $"Apply move {move.Source + 1} → {move.Target + 1}", () =>
        {
            if (campaignBattle?.TryReposition(move.Source, move.Target) == true) Render("Suggested move applied.");
            ShowSidebar();
        });
    }

    private static T Best<T>(System.Collections.Generic.IEnumerable<T> options, Func<T, T, bool> improves) where T : class
    {
        T best = null;
        foreach (var option in options)
            if (improves(option, best)) best = option;
        return best;
    }

    private void CampaignChange(Func<string> change) =>
        Run(async token =>
        {
            string message = change();
            await campaign.SaveAsync(token);
            ShowSidebar();
            Render(message);
        });

    private async Task SmokeAsync(bool includeOnline)
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Must(arena.IsVisibleInTree() && !summon.Disabled, "Practice board is not ready.");
        for (int i = 0; i < 4; i++) summon.EmitSignal(BaseButton.SignalName.Pressed);
        int pair = Enumerable.Range(0, match.Player.Cells.Count).FirstOrDefault(index => match.Player.FindMergeTargets(index).Count > 0, -1);
        Must(pair >= 0, "No matching pieces to merge.");
        int target = match.Player.FindMergeTargets(pair)[0];
        Vector2 from = arena.CenterOf(pair);
        Vector2 to = arena.CenterOf(target);
        using (var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = from })
            arena._GuiInput(press);
        using (var drag = new InputEventMouseMotion { Position = to })
            arena._GuiInput(drag);
        using (var release = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = to })
            arena._GuiInput(release);
        Must(match.Player.Cells[pair] == null && match.Player.Cells[target].Stars == 2, "Drag did not merge the selected heroes.");
        ready.EmitSignal(BaseButton.SignalName.Pressed);
        Must(match.Fight?.Fighters.Count > 0, "Ready did not start combat.");
        for (int i = 0; i < 5000 && match.Phase != DuelPhase.Finished; i++)
        {
            if (match.Phase == DuelPhase.Preparing) match.Ready();
            Poll(0.1);
        }
        Must(match.Phase == DuelPhase.Finished, "Practice did not complete.");

        StartStage(1);
        Must(campaignBattle.Match == match && match.Player.Cells.Any(piece => piece != null), "Campaign squad was not loaded.");
        summon.EmitSignal(BaseButton.SignalName.Pressed);
        summon.EmitSignal(BaseButton.SignalName.Pressed);
        ready.EmitSignal(BaseButton.SignalName.Pressed);
        for (int i = 0; i < 5000 && match.Phase != DuelPhase.Finished; i++) Poll(0.1);
        await pending;
        Must(campaignBattle.Result != null, "Campaign did not settle.");
        int shards = campaign.Shards;
        var loaded = await TrunkDuelCampaignSession.LoadOrCreateAsync(Path.Combine(saveRoot, "TrunkDuelCampaign"), cancellationToken: Lifetime);
        Must(loaded.Shards == shards && loaded.GetBestStars(1) == campaign.GetBestStars(1), "Campaign results did not reopen.");
        Restart();
        Must(match.Phase == DuelPhase.Preparing, "Retry did not restore preparation.");
        if (includeOnline) await SmokeOnlineAsync();
        var tree = GetTree();

        ulong deadline = Godot.Time.GetTicksMsec() + 5000;
        while (audio.ActiveCount != 0 && Godot.Time.GetTicksMsec() < deadline)
            await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        Must(audio.ActiveCount == 0, "The previous sound effects did not finish.");
        await PlayCueAsync("victory_fanfare", -9);
        var player = GetChildren().OfType<AudioStreamPlayer>().Single();
        var stream = player.Stream;
        deadline = Godot.Time.GetTicksMsec() + 1500;
        while (player.GetPlaybackPosition() <= 0 && Godot.Time.GetTicksMsec() < deadline)
            await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        Must(player.Playing && player.GetPlaybackPosition() > 0, "Godot did not start the victory cue.");

        await ShutdownAsync();
        Must(audio.ActiveCount == 0 && !GodotObject.IsInstanceValid(player) && !GodotObject.IsInstanceValid(stream), "Audio resources survived host shutdown.");
        GD.Print("TRUNKDUEL_GODOT_PASSED player-summon drag-merge fight-completion campaign-save retry audio=played-and-drained" + (includeOnline ? " online-bot co-op" : ""));
        tree.Quit();
    }

    private async Task WaitFramesAsync(int count)
    {
        for (int i = 0; i < count; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task CaptureVisualFramesAsync(string directory)
    {
        Directory.CreateDirectory(directory);
        await WaitFramesAsync(4);

        // 1. Preparation phase: populate board & merge a 2★ hero so leveled constellation badges shine
        for (int i = 0; i < 6; i++) summon.EmitSignal(BaseButton.SignalName.Pressed);
        int pair = Enumerable.Range(0, match.Player.Cells.Count).FirstOrDefault(index => match.Player.FindMergeTargets(index).Count > 0, -1);
        if (pair >= 0)
        {
            int target = match.Player.FindMergeTargets(pair)[0];
            Command(DuelCommandKind.Merge, pair, target);
        }
        Render("2★ Hero forged! Neighboring allies leveled up via Merge Constellation.");
        await WaitFramesAsync(5);
        string prepPng = Path.Combine(directory, "trunkduel-prep-1280x720.png");
        GetViewport().GetTexture().GetImage().SavePng(prepPng);

        // 2. Active Combat phase: trigger Ready and advance until combat beams & damage numbers appear
        ready.EmitSignal(BaseButton.SignalName.Pressed);
        for (int i = 0; i < 80 && match.Phase == DuelPhase.Fighting; i++)
        {
            match.Step();
            Render("Clash in progress!");
            if (match.Fight?.LastTickEvents.Count > 0 && i >= 6)
                break;
        }
        await WaitFramesAsync(3);
        string combatPng = Path.Combine(directory, "trunkduel-combat-1280x720.png");
        GetViewport().GetTexture().GetImage().SavePng(combatPng);

        // 3. Campaign & Roster panoramic hub
        EnterMenu(Route.Campaign);
        Render("Select a realm chapter or promote your active 6-hero warband.");
        await WaitFramesAsync(5);
        string campaignPng = Path.Combine(directory, "trunkduel-campaign-1280x720.png");
        GetViewport().GetTexture().GetImage().SavePng(campaignPng);

        var tree = GetTree();
        await ShutdownAsync();
        GD.Print($"TRUNKDUEL_VISUAL_CAPTURE_PASSED prep={prepPng} combat={combatPng} campaign={campaignPng}");
        tree.Quit();
    }

    private static void Must(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
