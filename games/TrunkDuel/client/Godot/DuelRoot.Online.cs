using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Gameplay.Diagnostics;
using Godot;
using TrunkDuel.Application.Activities;
using TrunkDuel.Application.Journey;
using TrunkDuel.Application.TrunkDuel;

public sealed partial class DuelRoot
{
    private DuelOnlineClient online;
    private DuelOnlineState onlineState;
    private DuelProfile profile;
    private string nickname = "";
    private string roomCode = "";
    private Guid? queueTicket;
    private double onlinePoll;
    private DuelReplayPage replay;
    private Guid replayMatch;
    private bool playReplay;
    private double replayTime;

    private void ShowOnline()
    {
        Text(sidebar, "Local Multiplayer", 22);
        if (onlineState != null)
        {
            Text(sidebar, $"Room {onlineState.RoomCode} · Seat {onlineState.Seat + 1}", 18);
            if (onlineState.Paused) Text(sidebar, "The server is waiting for a disconnected player.", 15);
            if (onlineState.Match.Phase == DuelPhase.WaitingForOpponent && onlineState.Seat == 0)
            {
                foreach (var difficulty in new[] { PvpBotDifficulty.Easy, PvpBotDifficulty.Normal, PvpBotDifficulty.Hard })
                    ActionButton(sidebar, $"Add {difficulty} bot", () => Run(async token =>
                    {
                        await AcceptRoomAsync(online.AddBotAsync(onlineState.RoomCode, onlineState.SeatToken, difficulty, token));
                    }));
            }
            if (onlineState.Match.Phase == DuelPhase.Finished && profile != null)
                ActionButton(sidebar, "Claim result", () => Run(async token =>
                {
                    var receipt = await online.SettleAsync(onlineState.RoomCode, onlineState.SeatToken, token);
                    profile = await online.ProfileAsync(profile.Name, token);
                    Render($"{receipt.Outcome} · {receipt.Gold} gold · {receipt.Shards} shards");
                }));
            ActionButton(sidebar, "Leave room", () => Run(async token =>
            {
                await LeaveRoomAsync(token);
                ShowSidebar();
                Render("Left the room.");
            }));
            return;
        }
        if (queueTicket != null)
        {
            Text(sidebar, "Waiting for another queued profile.", 15);
            ActionButton(sidebar, "Cancel matchmaking", () => Run(async token =>
            {
                await LeaveRoomAsync(token);
                ShowSidebar();
                Render("Matchmaking canceled.");
            }));
            return;
        }

        Entry("Local nickname", nickname, value => nickname = value);
        ActionButton(sidebar, "Load profile", () => Run(async token =>
        {
            profile = await online.ProfileAsync(RequireNickname(), token);
            nickname = profile.Name;
            ShowSidebar();
            Render($"Loaded {profile.Name}.");
        }));
        if (profile != null)
        {
            Text(sidebar, $"{profile.Name} · {profile.Gold} gold · {profile.Shards} shards", 16);
            ActionButton(sidebar, "Match history & replay", () => Run(ShowHistoryAsync));
            ActionButton(sidebar, "Leaderboard & season tasks", () => Run(ShowCompetitiveAsync));
            ActionButton(sidebar, "Activities", () => Run(async token =>
                ShowActivities(await online.ActivitiesAsync(profile.Name, token))));
            ActionButton(sidebar, "Main Journey & Inbox", () => Run(async token =>
                ShowJourney(await online.JourneyAsync(profile.Name, token))));
            ActionButton(sidebar, "Hero collection", ShowCollection);
            ActionButton(sidebar, "Co-op Guard", () => ChangeRoute(() => EnterMenu(Route.Coop)));
            ActionButton(sidebar, "Alien Realm", () => Run(OpenRealmAsync));
            ActionButton(sidebar, "Welcome mail", () => Run(async token =>
            {
                profile = await online.ClaimWelcomeMailAsync(profile.Name, token);
                ShowSidebar();
                Render($"Welcome reward · {profile.Gold} gold / {profile.Shards} shards in your profile.");
            }));
            ActionButton(sidebar, "Rotate roster", () => Run(async token =>
            {
                var candidates = profile.Candidates.Skip(1).Concat(profile.Candidates.Take(1)).ToArray();
                profile = await online.SaveCandidatesAsync(profile.Name, candidates, token);
                ShowSidebar();
                Render("Saved candidate order for the next match.");
            }));
            foreach (var hero in profile.Heroes)
                ActionButton(sidebar, $"Upgrade hero {hero.HeroId} · Lv{hero.Level}", () => Run(async token =>
                {
                    profile = await online.UpgradeAsync(profile.Name, hero.HeroId, token);
                    ShowSidebar();
                    Render("Upgrade applied to the next match.");
                }));
        }
        Entry("Room code", roomCode, value => roomCode = value);
        ActionButton(sidebar, "Create room", () => Run(token => AcceptRoomAsync(profile == null
            ? online.CreateAsync(token) : online.CreateAsync(profile.Name, token))));
        ActionButton(sidebar, "Join room", () => Run(token => AcceptRoomAsync(profile == null
            ? online.JoinAsync(roomCode.Trim(), token) : online.JoinAsync(roomCode.Trim(), profile.Name, token))));
        ActionButton(sidebar, "Find match", () => Run(async token =>
        {
            profile ??= await online.ProfileAsync(RequireNickname(), token);
            queueTicket = Guid.NewGuid();
            ShowSidebar();
            Render("Searching for a local opponent.");
        }));
    }

    private void Entry(string placeholder, string value, Action<string> edit)
    {
        var field = new LineEdit { PlaceholderText = placeholder, Text = value };
        field.TextChanged += value => edit(value);
        sidebar.AddChild(field);
    }

    private string RequireNickname() => string.IsNullOrWhiteSpace(nickname)
        ? throw new InvalidOperationException("Enter a local nickname first.") : nickname.Trim();

    private async Task AcceptRoomAsync(Task<DuelOnlineState> request)
    {
        onlineState = await request;
        queueTicket = null;
        ResetSelection();
        ShowSidebar();
        Render($"Room {onlineState.RoomCode}");
    }

    private void SendOnline(DuelCommandKind kind, int source, int target)
    {
        Run(async token =>
        {
            string command = kind switch
            {
                DuelCommandKind.ChooseBlessing => "blessing",
                _ => kind.ToString().ToLowerInvariant()
            };
            var room = onlineState;
            onlineState = await online.CommandAsync(room.RoomCode, room.SeatToken, room.Sequence + 1, command, source, target, token);
            if (onlineState.CommandAccepted && kind is DuelCommandKind.Sell or DuelCommandKind.Merge or DuelCommandKind.Ready)
                ResetSelection();
            Render(onlineState.CommandAccepted ? "" : "The server declined that action.");
        });
    }

    private void PollOnline(double delta)
    {
        onlinePoll += delta;
        if (onlinePoll < 0.3 || onlineState == null && queueTicket == null) return;
        onlinePoll = 0;
        Run(async token =>
        {
            if (queueTicket.HasValue)
            {
                var queued = await online.QueueMatchAsync(profile.Name, queueTicket.Value, token);
                if (queued.Match != null) await AcceptRoomAsync(Task.FromResult(queued.Match));
                return;
            }
            var previous = onlineState;
            onlineState = await online.StateAsync(previous.RoomCode, previous.SeatToken, token);
            if (onlineState.Match.Round != previous.Match.Round) ResetSelection();
            if (onlineState.Match.Phase != previous.Match.Phase || onlineState.Paused != previous.Paused) ShowSidebar();
            if (onlineState.Paused) Render("Waiting for the other player to reconnect.");
        });
    }

    private async Task LeaveRoomAsync(CancellationToken token)
    {
        if (queueTicket.HasValue)
        {
            await online.CancelMatchAsync(queueTicket.Value, token);
            queueTicket = null;
        }
        if (coopState != null)
        {
            await online.LeaveCoopAsync(coopState.RoomCode, coopState.SeatToken, token);
            coopState = null;
        }
        if (onlineState == null) return;
        await online.LeaveAsync(onlineState.RoomCode, onlineState.SeatToken, token);
        onlineState = null;
        ResetSelection();
    }

    private async Task ShowHistoryAsync(CancellationToken token)
    {
        DuelMatchHistory history = await online.HistoryAsync(profile.Name, token);
        Clear(sidebar);
        Text(sidebar, "Match history", 22);
        ActionButton(sidebar, "Back to profile", ShowSidebar);
        foreach (var entry in history.Matches)
        {
            Text(sidebar, $"{entry.Opponent} · {entry.Outcome} · {entry.Gold} gold / {entry.Shards} shards", 15);
            ActionButton(sidebar, "Replay", () => Run(async inner =>
            {
                replayMatch = entry.MatchId;
                replay = await online.ReplayAsync(profile.Name, replayMatch, 0, inner);
                route = Route.Replay;
                playReplay = false;
                replayTime = 0;
                ShowSidebar();
                Render("Recorded match replay.");
            }));
        }
    }

    private async Task ShowCompetitiveAsync(CancellationToken token)
    {
        profile = await online.ProfileAsync(profile.Name, token);
        DuelCompetitiveLeaderboard leaderboard = await online.LeaderboardAsync(profile.Name, token);
        Clear(sidebar);
        Text(sidebar, "Leaderboard & season tasks", 22);
        ActionButton(sidebar, "Back to profile", ShowSidebar);
        var season = profile.Competitive;
        Text(sidebar, $"Rating {season.Rating} · Rank {leaderboard.QueryRank?.ToString() ?? "—"}", 16);
        var matches = ActionButton(sidebar, $"Claim 3-match reward ({season.CompletedMatches}/3)", () => ClaimSeason(DuelCompetitiveTask.CompleteThreeMatches));
        matches.Disabled = season.CompletedMatches < 3 || season.MatchesTaskClaimed;
        var win = ActionButton(sidebar, $"Claim 1-win reward ({season.WinTaskProgress}/1)", () => ClaimSeason(DuelCompetitiveTask.WinOneMatch));
        win.Disabled = season.WinTaskProgress < 1 || season.WinTaskClaimed;
        foreach (var entry in leaderboard.Entries)
            Text(sidebar, $"{entry.Rank}. {entry.Name} · {entry.Rating}", 16);
    }

    private void ClaimSeason(DuelCompetitiveTask task) => Run(async token =>
    {
        profile = await online.ClaimSeasonTaskAsync(profile.Name, task, profile.Competitive.SeasonId, token);
        await ShowCompetitiveAsync(token);
        Render("Season reward claimed.");
    });

    private void ShowActivities(DuelActivityOverview overview)
    {
        Clear(sidebar);
        Text(sidebar, "Activities", 22);
        Text(sidebar, $"{overview.Gold} gold · {overview.Shards} shards", 15);
        ActionButton(sidebar, "Back to profile", ShowSidebar);
        foreach (var activity in overview.Activities)
        {
            Text(sidebar, $"{activity.Title} · {activity.Phase} · {activity.Progress}/{activity.Target}", 17);
            Text(sidebar, activity.Description, 15);
            var claim = ActionButton(sidebar, $"Claim {activity.RewardGold} gold / {activity.RewardShards} shards",
                () => Run(async token => ShowActivities(await online.ClaimActivityRewardAsync(profile.Name,
                    activity.Id, activity.PeriodKey, token))));
            claim.Disabled = !activity.CanClaim;
        }
    }

    private void ShowJourney(JourneyOverview overview)
    {
        Clear(sidebar);
        Text(sidebar, "Main Journey", 22);
        ActionButton(sidebar, "Back to profile", ShowSidebar);
        foreach (var chapter in overview.Chapters)
        {
            Text(sidebar, $"{chapter.Title} · {chapter.Progress}/{chapter.Target}", 17);
            Text(sidebar, chapter.Objective, 14);
            var send = ActionButton(sidebar, chapter.Delivered ? "Reward sent" : "Send reward", () => Run(async token =>
                ShowJourney(await online.CompleteJourneyChapterAsync(profile.Name, chapter.Id, token))));
            send.Disabled = chapter.Delivered || !chapter.Unlocked || chapter.Progress < chapter.Target;
        }
        Text(sidebar, $"Inbox · {overview.UnreadCount} unread", 19);
        foreach (var mail in overview.Mail)
        {
            var open = ActionButton(sidebar, mail.Read ? mail.Title : "Open " + mail.Title,
                () => Run(async token => ShowJourney(await online.ReadJourneyMailAsync(profile.Name, mail.ChapterId, token))));
            open.Disabled = mail.Read;
            var claim = ActionButton(sidebar, $"Claim {mail.Gold} gold / {mail.Shards} shards",
                () => Run(async token => ShowJourney(await online.ClaimJourneyMailAsync(profile.Name, mail.ChapterId, token))));
            claim.Disabled = !mail.Read || mail.Claimed;
        }
    }

    private void ShowCollection()
    {
        Clear(sidebar);
        Text(sidebar, "Hero collection", 22);
        ActionButton(sidebar, "Back to profile", ShowSidebar);
        foreach (var hero in layout.HeroDefinitions.Where(hero => !profile.Collection.OwnedHeroIds.Contains(hero.Id)))
            ActionButton(sidebar, $"Unlock {hero.Name}", () => Run(async token =>
            {
                profile = await online.UnlockHeroAsync(profile.Name, hero.Id, token);
                ShowCollection();
            }));
        for (int index = 0; index < profile.Collection.Plans.Count; index++)
        {
            int plan = index;
            var activate = ActionButton(sidebar, $"Activate plan {plan + 1}", () => Run(async token =>
            {
                profile = await online.ActivateFormationAsync(profile.Name, plan, token);
                ShowCollection();
            }));
            activate.Disabled = profile.Collection.ActivePlanIndex == plan;
            for (int position = 0; position < profile.Collection.Plans[plan].Count; position++)
            {
                int slot = position;
                var choices = new OptionButton();
                sidebar.AddChild(choices);
                var owned = profile.Collection.OwnedHeroIds;
                for (int option = 0; option < owned.Count; option++)
                {
                    int id = owned[option];
                    choices.AddItem($"Plan {plan + 1} · Slot {slot + 1} · {layout.HeroDefinitions.First(hero => hero.Id == id).Name}", id);
                    if (profile.Collection.Plans[plan][slot] == id) choices.Select(option);
                }
                choices.ItemSelected += selectionIndex => Run(async token =>
                {
                    int id = choices.GetItemId((int)selectionIndex);
                    var candidates = profile.Collection.Plans[plan].ToArray();
                    int existing = Array.IndexOf(candidates, id);
                    if (existing >= 0) candidates[existing] = candidates[slot];
                    candidates[slot] = id;
                    profile = await online.SaveFormationAsync(profile.Name, plan, candidates, token);
                    ShowCollection();
                });
            }
        }
    }

    private void ShowReplay()
    {
        Text(sidebar, "Match replay", 22);
        ActionButton(sidebar, "Back to multiplayer", () => EnterMenu(Route.Online));
        ActionButton(sidebar, "Previous frame", () => StepReplay(replay.Index - 1));
        ActionButton(sidebar, "Next frame", () => StepReplay(replay.Index + 1));
        ActionButton(sidebar, "Play / Pause", () => playReplay = !playReplay);
        for (int i = 0; i < replay.RoundStarts.Count; i++)
        {
            int frame = replay.RoundStarts[i];
            ActionButton(sidebar, $"Round {i + 1}", () => StepReplay(frame));
        }
    }

    private void PollReplay(double delta)
    {
        if (!playReplay || replay == null || replay.Index >= replay.Count - 1) return;
        replayTime += delta;
        if (replayTime >= 0.16)
        {
            replayTime = 0;
            StepReplay(replay.Index + 1);
        }
    }

    private void StepReplay(int index)
    {
        if (replay == null || index < 0 || index >= replay.Count) return;
        Run(async token =>
        {
            replay = await online.ReplayAsync(profile.Name, replayMatch, index, token);
            Render($"Replay frame {replay.Index + 1}/{replay.Count}");
        });
    }
}
