using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Test.Application.Coop;
using Test.Application.Showcase;
using Test.Application.TrunkDuel;
using Test.Client.Combat;
using Test.Client.Showcase;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Test.Client.TrunkDuel
{
    internal static class TrunkDuelPlayerSmoke
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Start()
        {
            string output = RainPassCamp.Argument("-trunk-duel-pvp-smoke");
            if (!UnityEngine.Application.isEditor && !string.IsNullOrEmpty(output)) _ = RunAsync(output);
        }

        private static async Task RunAsync(string output)
        {
            var report = new SmokeReport { version = UnityEngine.Application.unityVersion };
            try
            {
                UnityEngine.Application.runInBackground = true;
                report.role = RainPassCamp.Argument("-trunk-duel-pvp-role");
                string scenario = RainPassCamp.Argument("-trunk-duel-pvp-scenario");
                bool host = report.role == "host";
                var hub = await ShowcasePlayerSmoke.ReadyAsync();
                if (scenario is "competitive" or "competitive-reopen" or "journey" or "journey-reopen")
                {
                    await RunCompetitiveAsync(output, report, hub, host,
                        scenario is "competitive-reopen" or "journey-reopen", scenario is "journey" or "journey-reopen");
                    report.passed = true;
                    return;
                }
                Click(hub.View.Cards[(int)ShowcaseRoute.TrunkDuel]);
                await ShowcasePlayerSmoke.Playing(hub);
                var duel = ShowcaseHub.FindInScene<TrunkDuelView>(SceneManager.GetActiveScene());
                ShowcasePlayerSmoke.Need(duel != null && duel.Initialized, "M001 duel scene");
                if (scenario is "realm" or "realm-reopen")
                {
                    await VerifyRealmAsync(duel, output, report, scenario == "realm-reopen");
                    await Press(duel, "Return to Showcase");
                    await ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.TrunkDuel);
                    report.passed = true;
                    return;
                }
                if (scenario is "coop" or "activities")
                {
                    await VerifyCoopAsync(duel, output, report, host);
                    if (scenario == "activities") await VerifyActivitiesAsync(duel, output, report, host);
                    await Press(duel, "Return to Showcase");
                    await ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.TrunkDuel);
                    report.passed = true;
                    return;
                }
                if (host && scenario == "recovery") await LoadNewProfile(duel, report);
                Click(Find<Button>(duel, "Local Multiplayer"));
                report.room = await EnterRoom(duel, output, host, again: false);
                if (report.profile != null)
                    ShowcasePlayerSmoke.Need(duel.OnlineSeatedProfileName == report.profile, "Host entered using the loaded profile");
                await WaitState(duel, state => state.Match is { Phase: DuelPhase.Preparing, Round: 1 }, "Both seats joined");
                if (scenario == "strategy")
                {
                    await VerifyPreparationStrategyAsync(duel, output, report, host);
                    await Press(duel, "Return to Showcase");
                    await ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.TrunkDuel);
                    report.passed = true;
                    return;
                }
                if (scenario == "recovery")
                {
                    await BuildOpening(duel, host ? 6 : 5);
                    if (host) await MakeMerge(duel);
                }
                else await BuildOpening(duel, 2);

                Emit(output, "assembled", Snapshot(duel.OnlineState));
                await WaitFile(output, "ready");
                await Press(duel, "Ready");
                await WaitState(duel, state => state.Match.Phase == DuelPhase.Fighting, "First authoritative fight");
                Emit(output, "fighting", Snapshot(duel.OnlineState));

                if (scenario == "recovery")
                {
                    if (host)
                    {
                        await WaitState(duel, state => state.Paused, "Server pause after guest missed polling");
                        ShowcasePlayerSmoke.Need(Find<Text>(duel, "Action feedback").text.Contains("reconnect"),
                            "The host sees the paused room status");
                        Emit(output, "paused", Snapshot(duel.OnlineState));
                        await Task.Delay(500);
                        ShowcasePlayerSmoke.Need(duel.OnlineState.Paused, "Match stayed paused while the guest was away");
                        Emit(output, "frozen", Snapshot(duel.OnlineState));
                    }
                    else
                    {
                        await ShowcasePlayerSmoke.WaitAsync(() => duel.OnlineConnectionInterrupted, "Guest sees connection interruption");
                        ShowcasePlayerSmoke.Need(Find<Text>(duel, "Action feedback").text.Contains("Connection interrupted"),
                            "The guest sees the connection status");
                        await WaitState(duel, state => !state.Paused && !duel.OnlineConnectionInterrupted, "Guest reconnects to the same room");
                        Emit(output, "resumed", Snapshot(duel.OnlineState));
                    }

                    await FinishMatch(duel);
                    var result = Snapshot(duel.OnlineState);
                    report.winner = duel.OnlineState.Match.Winner;
                    report.result = result.snapshot;
                    string expectedText = report.winner < 0 ? "Draw" : report.winner == duel.OnlineState.Seat ? "Victory" : "Defeat";
                    ShowcasePlayerSmoke.Need(Find<Text>(duel, "Duel result").text == expectedText, "Authoritative result is visible");
                    Emit(output, "settled", result);
                    if (report.profile != null) await ClaimAndUpgrade(duel, report);
                    await WaitFile(output, "return");
                }
                else if (scenario == "restart")
                {
                    await ShowcasePlayerSmoke.WaitAsync(() => duel.OnlineState == null && duel.OnlineRoomEnded,
                        "The old room is visibly ended after server restart");
                    ShowcasePlayerSmoke.Need(Find<Text>(duel, "Action feedback").text.Contains("The room ended"),
                        "The expired room status is visible");
                    Emit(output, "ended", new RoomMarker { room = report.room });
                    await WaitFile(output, "new-room");
                    report.newRoom = await EnterRoom(duel, output, host, again: true);
                    ShowcasePlayerSmoke.Need(report.room != report.newRoom, "The new lobby regenerated the room");
                    await WaitState(duel, state => state.Match is { Phase: DuelPhase.Preparing, Round: 1 }, "Replacement room seats ready");
                    Emit(output, "recreated", Snapshot(duel.OnlineState));
                    await WaitFile(output, "return");
                }
                else throw new InvalidOperationException("Unknown M001 Player smoke scenario.");

                Click(Find<Button>(duel, "Return to Showcase"));
                await ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.TrunkDuel);
                report.passed = true;
            }
            catch (Exception error)
            {
                report.error = error.ToString();
                Debug.LogError(report.error);
            }
            finally
            {
                Emit(output, "result", report);
                UnityEngine.Application.Quit(report.passed ? 0 : 1);
            }
        }

        private static async Task VerifyRealmAsync(TrunkDuelView duel, string output, SmokeReport report, bool reopen)
        {
            report.profile = "realm-windows";
            var practice = duel.Match;
            await Press(duel, "Summon");
            var practicePiece = practice.Player.Cells.First(piece => piece != null);
            await Press(duel, "M001 Profile");
            SetProfileName(duel, report.profile);
            await Press(duel, "M001 Load Profile");
            await WaitForProfileStatus(duel, $"{report.profile}  |  {(reopen ? "4 gold  |  2 shards" : "0 gold  |  0 shards")}");
            var originalRoster = Find<Text>(duel, "Candidate order").text;
            await Press(duel, "M001 Alien Realm");
            await WaitForTextAsync(duel, "M001 Realm Stars", text => text.EndsWith(reopen ? "6 / 6" : "0 / 6"));
            if (reopen)
            {
                await WaitForRealmClaimAsync(duel, 2);
                await WaitForRealmClaimAsync(duel, 5);
                await Press(duel, "M001 Realm Formation");
                await WaitForTextAsync(duel, "M001 Realm Slot 1 Caption", text => text == "Ranger");
                await WaitForTextAsync(duel, "M001 Realm Slot 2 Caption", text => text == "Spark");
                await WaitForTextAsync(duel, "M001 Realm Slot 3 Caption", text => text == "Guard");
                await Press(duel, "M001 Realm Chapters");
            }
            else
            {
                ShowcasePlayerSmoke.Need(!Find<Button>(duel, "M001 Realm Stage 2").IsInteractable(), "Chapter 2 starts locked");
                await Press(duel, "M001 Realm Formation");
                await Press(duel, "M001 Realm Slot 1");
                await Press(duel, "M001 Realm Slot 3");
                await WaitForTextAsync(duel, "M001 Realm Slot 2 Caption", text => text == "Spark");
                await Press(duel, "M001 Realm Save Formation");
                await Press(duel, "M001 Realm Stage 1");
                await WaitForTextAsync(duel, "M001 Realm Stage Formation", text => text.EndsWith("Ranger  /  Spark  /  Guard"));
                await Press(duel, "M001 Realm Start");
                await FinishRealmBattleAsync(duel, summon: false);
                report.realmDefeat = await WaitForTextAsync(duel, "M001 Realm Result", text => text.EndsWith("0 / 3 stars"));

                await Press(duel, "M001 Realm Retry");
                Emit(output, "realm-ready", report);
                await WaitFile(output, "interrupt-realm");
                await FinishRealmBattleAsync(duel, summon: true);
                report.realmFailure = await WaitForProfileStatus(duel, "Chapter result unavailable");
                Emit(output, "realm-retry", report);
                await WaitFile(output, "resume-realm");
                await Press(duel, "M001 Realm Retry Settlement");
                report.realmFirstClear = await WaitForTextAsync(duel, "M001 Realm Result", text => text == "Round 1  |  3 / 3 stars");
                await Press(duel, "M001 Realm Chapters");
                await Press(duel, "M001 Realm Claim 2");
                await WaitForRealmClaimAsync(duel, 2);
                await Press(duel, "M001 Realm Stage 2");
                await Press(duel, "M001 Realm Start");
                await FinishRealmBattleAsync(duel, summon: true);
                report.realmSecondClear = await WaitForTextAsync(duel, "M001 Realm Result", text => text == "Round 1  |  3 / 3 stars");
                await Press(duel, "M001 Realm Chapters");
                await Press(duel, "M001 Realm Claim 5");
                await WaitForRealmClaimAsync(duel, 5);
            }

            report.realmStars = await WaitForTextAsync(duel, "M001 Realm Stars", text => text.EndsWith("6 / 6"));
            await Press(duel, "M001 Realm Profile");
            report.realmBalance = await WaitForProfileStatus(duel, $"{report.profile}  |  4 gold  |  2 shards");
            ShowcasePlayerSmoke.Need(Find<Text>(duel, "Candidate order").text == originalRoster,
                "Realm formation leaves the normal profile roster intact");
            await Press(duel, "Close progression");
            ShowcasePlayerSmoke.Need(duel.Match == practice && practice.Player.Cells.Contains(practicePiece),
                "The original practice board resumes");
        }

        private static Task<string> WaitForRealmClaimAsync(TrunkDuelView duel, int stars) =>
            WaitForTextAsync(duel, $"M001 Realm Claim {stars} Caption", text => text.StartsWith("Claimed", StringComparison.Ordinal));

        private static async Task FinishRealmBattleAsync(TrunkDuelView duel, bool summon)
        {
            await ShowcasePlayerSmoke.WaitAsync(() => duel.Match.Phase == DuelPhase.Preparing &&
                Active<Button>(duel, "M001 Profile") == null, "Realm battle begins");
            while (duel.Match.Phase != DuelPhase.Finished)
            {
                int round = duel.Match.Round;
                while (summon && duel.Match.Player.Food >= duel.Match.Rules.SummonCost && duel.Match.Player.Cells.Contains(null))
                    await Press(duel, "Summon");
                await Press(duel, "Ready");
                await ShowcasePlayerSmoke.WaitAsync(() => duel.Match.Phase == DuelPhase.Finished || duel.Match.Round > round,
                    $"Realm round {round} resolves");
            }
        }

        private static async Task VerifyCoopAsync(TrunkDuelView duel, string output, SmokeReport report, bool host)
        {
            await Press(duel, "M001 Profile");
            await Press(duel, "M001 Co-op Guard");
            Find<InputField>(duel, "Co-op Profile").text = host ? "coop-player-host" : "coop-player-guest";
            if (!host) Find<InputField>(duel, "Co-op Room Code").text = await WaitFile(output, "join");
            await Press(duel, host ? "Co-op Create Room" : "Co-op Join Room");
            await ShowcasePlayerSmoke.WaitAsync(() => duel.CoopState != null, "Co-op room assigned");
            report.room = duel.CoopState.RoomCode;
            if (host) Emit(output, "created", new RoomMarker { room = report.room });
            int seat = host ? 0 : 1;
            ShowcasePlayerSmoke.Need(duel.CoopState.Seat == seat, "Correct co-op seat");

            for (int wave = 1; wave <= 2; wave++)
            {
                int expectedWave = wave;
                await ShowcasePlayerSmoke.WaitAsync(() => duel.CoopState.Match.Wave == expectedWave &&
                    duel.CoopState.Match.Phase == CoopGuardPhase.Preparing, $"Co-op preparation {wave}");
                for (int unit = 0; unit < 4; unit++)
                {
                    int before = duel.CoopState.Match.Seats[seat].Food;
                    await Press(duel, "Co-op Summon");
                    await ShowcasePlayerSmoke.WaitAsync(() => duel.CoopState.Match.Seats[seat].Food == before - 3,
                        "A co-op summon consumes food");
                }
                if (wave == 1)
                {
                    if (host)
                    {
                        int before = duel.CoopState.Match.Seats[0].Food;
                        await Press(duel, "Co-op Board 0 Cell 0");
                        await Press(duel, "Co-op Sell");
                        await ShowcasePlayerSmoke.WaitAsync(() => duel.CoopState.Match.Seats[0].Cells[0] == null &&
                            duel.CoopState.Match.Seats[0].Food == before + 1, "Co-op sale refunds food");
                        await Press(duel, "Co-op Summon");
                        await ShowcasePlayerSmoke.WaitAsync(() => duel.CoopState.Match.Seats[0].Cells[0] != null,
                            "Co-op summon refills the sold slot");
                    }
                    Emit(output, "assembled", new MatchMarker { room = report.room, seat = seat, round = wave });
                    if (host)
                    {
                        await ShowcasePlayerSmoke.WaitAsync(() => duel.CoopState.Paused, "Co-op room paused");
                        Emit(output, "paused", CoopMarker(duel.CoopState));
                    }
                    await WaitFile(output, "ready");
                }
                await Press(duel, "Co-op Ready");
            }
            await ShowcasePlayerSmoke.WaitAsync(() => duel.CoopState.ClearSaved &&
                duel.CoopState.Match.Outcome == CoopGuardOutcome.Victory, "Saved co-op victory");
            await WaitForProfileStatus(duel, "Victory  |  First clear saved");
            report.result = CoopMarker(duel.CoopState).snapshot;
            Emit(output, "settled", CoopMarker(duel.CoopState));
            await Press(duel, "Close progression");
        }

        private static async Task VerifyActivitiesAsync(TrunkDuelView duel, string output, SmokeReport report, bool host)
        {
            const string coopId = "coop-first-clear";
            const string competitiveId = "competitive-week";
            string name = host ? "coop-player-host" : "coop-player-guest";
            int port = int.Parse(RainPassCamp.Argument("-trunk-duel-port"));
            using var client = new DuelOnlineClient(port);
            var before = await client.ActivitiesAsync(name);
            var expected = before.Activities.Single(activity => activity.Id == coopId);
            await Press(duel, "M001 Profile");
            SetProfileName(duel, name);
            await Press(duel, "M001 Load Profile");
            await WaitForProfileStatus(duel, $"{name}  |  {before.Gold} gold  |  {before.Shards} shards");
            await Press(duel, "M001 Activities");
            await WaitForTextAsync(duel, "M001 Activity Server Time", text => text.EndsWith("UTC", StringComparison.Ordinal));
            await WaitForTextAsync(duel, $"M001 Activity Details {competitiveId}", text => text.EndsWith("0 / 2", StringComparison.Ordinal));
            report.activity = await WaitForTextAsync(duel, $"M001 Activity Details {coopId}",
                text => text.EndsWith($"{expected.Progress} / {expected.Target}", StringComparison.Ordinal));
            var claim = Find<Button>(duel, $"M001 Activity Claim {coopId}");
            ShowcasePlayerSmoke.Need(claim.IsInteractable() == expected.CanClaim, "Co-op activity eligibility matches the server");
            var opened = await client.ActivitiesAsync(name);
            ShowcasePlayerSmoke.Need(opened.Gold == before.Gold && opened.Shards == before.Shards &&
                !opened.Activities.Single(activity => activity.Id == coopId).Claimed, "Opening activities only reads the reward state");

            if (!host)
            {
                Emit(output, "activities-open", report);
                await WaitFile(output, "interrupt-activities");
                await Press(duel, "M001 Activity Refresh");
                await WaitForProfileStatus(duel, "Activities unavailable");
                report.activityFailure = await WaitForTextAsync(duel, "M001 Activity Notice",
                    text => text == "Could not load activities from the local server.");
                Emit(output, "activities-unavailable", report);
                await WaitFile(output, "restore-activities");
                await Press(duel, "M001 Activity Refresh");
                await WaitForProfileStatus(duel, $"Activities  |  {before.Gold} gold  |  {before.Shards} shards");
                report.activityRecovered = true;
            }

            int shards = before.Shards;
            if (expected.CanClaim)
            {
                await Press(duel, $"M001 Activity Claim {coopId}");
                await WaitForTextAsync(duel, $"M001 Activity Claim {coopId} Caption", text => text.StartsWith("Claimed", StringComparison.Ordinal));
                shards += expected.RewardShards;
                var saved = await client.ActivitiesAsync(name);
                ShowcasePlayerSmoke.Need(saved.Shards == shards, "Co-op activity adds the configured shards once");
                report.activityClaimed = true;
            }

            await Press(duel, "M001 Activity Refresh");
            await WaitForProfileStatus(duel, $"Activities  |  {before.Gold} gold  |  {shards} shards");
            await Press(duel, "M001 Activity Back");
            report.activityBalance = await WaitForProfileStatus(duel, $"{name}  |  {before.Gold} gold  |  {shards} shards");
            await Press(duel, "Close progression");
        }

        private static MatchMarker CoopMarker(CoopGuardOnlineState state)
        {
            var match = state.Match;
            string board = string.Join("|", match.Seats.Select(seat => $"{seat.Food}:" +
                string.Join(",", seat.Cells.Select(piece => piece == null ? "_" : $"{piece.HeroId}/{piece.Stars}/{piece.Level}"))));
            string units = string.Join(",", match.Fighters.Select(unit => $"{unit.Id}/{unit.Health}/{unit.X}/{unit.Y}"));
            return new MatchMarker { room = state.RoomCode, seat = state.Seat, round = match.Wave, board = board,
                snapshot = $"{match.Outcome}:{match.FightTick}:{board}:{units}" };
        }

        private static async Task VerifyPreparationStrategyAsync(TrunkDuelView duel, string output, SmokeReport report, bool host)
        {
            if (host)
            {
                await BuildOpening(duel, 1);
                var state = duel.OnlineState;
                var board = state.Match.Seats[state.Seat];
                var selection = Find<RectTransform>(duel, "Your cell 0");
                var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
                ExecuteEvents.Execute(selection.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                await WaitForTextAsync(duel, "Sell Hero Caption", text => text.Contains($"+{board.Cells[0].Stars} food"));
                await Press(duel, "Sell Hero");
                await WaitState(duel, next => next.Sequence > state.Sequence && next.Match.Seats[state.Seat].Cells[0] == null &&
                    next.Match.Seats[state.Seat].Food == board.Food + board.Cells[0].Stars, "Sale frees the slot and refunds food");
                var sale = duel.OnlineState.Match.Seats[state.Seat];
                await BuildOpening(duel, 1);
                var returned = duel.OnlineState.Match.Seats[state.Seat];
                ShowcasePlayerSmoke.Need(returned.Cells[0] != null && returned.Food == sale.Food - duel.Match.Rules.SummonCost,
                    "Summoning fills the freed slot at the expected price");
                Emit(output, "sold", new SaleMarker { before = board.Food, after = sale.Food, resummoned = returned.Food });
                await BuildOpening(duel, 4);
            }
            else await BuildOpening(duel, 2);

            Emit(output, "assembled", Snapshot(duel.OnlineState));
            await WaitFile(output, "ready");
            await Press(duel, "Ready");
            await WaitState(duel, state => state.Match is { Phase: DuelPhase.Preparing, Round: 2 } &&
                state.Match.Seats[state.Seat].BlessingOffers.Count == 2, "Round two blessing offer");
            var offers = duel.OnlineState.Match.Seats[duel.OnlineState.Seat].BlessingOffers;
            ShowcasePlayerSmoke.Need(offers[0].Id != offers[1].Id, "The round offers two distinct blessings");
            for (int index = 0; index < offers.Count; index++)
            {
                string name = offers[index].Name;
                await WaitForTextAsync(duel, $"Blessing Option {index + 1} Caption", text => text.Contains(name));
            }
            int choice = host ? 0 : 1;
            await Press(duel, $"Blessing Option {choice + 1}");
            await WaitState(duel, state => state.Match.Seats[state.Seat].Blessing?.Id == offers[choice].Id &&
                state.Match.Seats[state.Seat].BlessingOffers.Count == 0, "Selected blessing replaces the offer");
            await WaitForTextAsync(duel, "Active Blessing", text => text.Contains(offers[choice].Name));
            await WaitState(duel, state => state.Match.Seats.All(seat => seat.Blessing != null), "Both choices visible in authoritative state");
            Emit(output, "chosen", Snapshot(duel.OnlineState));
            if (host)
            {
                await WaitState(duel, state => state.Paused, "Guest disconnected after making its choice");
                Emit(output, "paused", Snapshot(duel.OnlineState));
            }
            else
            {
                await ShowcasePlayerSmoke.WaitAsync(() => duel.OnlineConnectionInterrupted, "Strategy connection interruption");
                await WaitState(duel, state => !state.Paused && !duel.OnlineConnectionInterrupted, "Same strategy room resumed");
                await WaitForTextAsync(duel, "Active Blessing", text => text.Contains(offers[choice].Name));
                Emit(output, "resumed", Snapshot(duel.OnlineState));
            }

            await WaitFile(output, "finish");
            await FinishMatch(duel);
            Emit(output, "settled", Snapshot(duel.OnlineState));
            await WaitFile(output, "new-room");
            await Press(duel, "Local Multiplayer");
            await ShowcasePlayerSmoke.WaitAsync(() => !duel.OnlineActive, "Left finished strategy room");
            await Press(duel, "Local Multiplayer");
            report.newRoom = await EnterRoom(duel, output, host, again: true);
            await WaitState(duel, state => state.Match is { Phase: DuelPhase.Preparing, Round: 1 }, "Fresh strategy room");
            ShowcasePlayerSmoke.Need(duel.OnlineState.Match.Seats.All(seat => seat.Blessing == null && seat.BlessingOffers.Count == 0 &&
                seat.Cells.All(piece => piece == null)), "Fresh match resets the strategy state");
            Emit(output, "recreated", Snapshot(duel.OnlineState));
            await WaitFile(output, "return");
        }

        private static async Task RunCompetitiveAsync(string output, SmokeReport report, ShowcaseHub hub, bool host,
            bool reopen, bool journey)
        {
            report.profile = RainPassCamp.Argument("-trunk-duel-pvp-profile");
            string matchNumber = RainPassCamp.Argument("-trunk-duel-pvp-match-number");
            if (reopen)
                Click(hub.View.Cards[(int)ShowcaseRoute.TrunkDuel]);
            else
                Click(hub.GetComponentsInChildren<Button>().Single(button => button.name == "M001 Quick Match"));
            await ShowcasePlayerSmoke.Playing(hub);
            var duel = ShowcaseHub.FindInScene<TrunkDuelView>(SceneManager.GetActiveScene());
            if (reopen)
            {
                await Press(duel, "M001 Profile");
                SetProfileName(duel, report.profile);
                await Press(duel, "M001 Load Profile");
                if (journey)
                {
                    await VerifyJourneyAsync(duel, output, report, reopen: true);
                    await Press(duel, "Return to Showcase");
                    await ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.TrunkDuel);
                    return;
                }
                await VerifyCompetitivePanelsAsync(duel, report, alreadyClaimed: true);
                await VerifyHeroCollectionAsync(duel, report);
                return;
            }

            SetProfileName(duel, report.profile);
            if (!host) await WaitFile(output, "queue");
            await Press(duel, "M001 Start Matchmaking");
            if (host)
            {
                await WaitForProfileStatus(duel, $"Waiting for another local player  |  {report.profile}");
                Emit(output, "queued", report);
            }
            await WaitState(duel, state => state.Match is { Phase: DuelPhase.Preparing, Round: 1 }, "Competitive pair");
            await BuildOpening(duel, host ? 6 : 3);
            if (host) await MakeMerge(duel);
            await FinishMatch(duel, chooseBlessing: true);
            await WaitState(duel, state => state.Competitive != null && state.AutoSettlement == DuelAutoSettlement.Saved,
                "Saved competitive result");
            var state = duel.OnlineState;
            report.winner = state.Match.Winner;
            report.room = state.RoomCode;
            report.result = Snapshot(state).snapshot;
            report.competitive = new CompetitiveEvidence
            {
                season = state.Competitive.SeasonId,
                before = state.Competitive.RatingBefore,
                after = state.Competitive.RatingAfter,
                matches = state.Competitive.CompletedMatches,
                wins = state.Competitive.Wins,
                seat = state.Seat
            };
            string delta = (report.competitive.after - report.competitive.before).ToString("+0;-0;0");
            string resultLabel = $"{report.competitive.before} to {report.competitive.after} ({delta})";
            report.competitive.ratingLabel = await WaitForTextAsync(duel, "M001 Competitive Result", text => text.Contains(resultLabel));
            string progress = $"Season {report.competitive.season}  |  Matches {report.competitive.matches} / 3  |  Wins {Math.Min(report.competitive.wins, 1)} / 1";
            report.competitive.progressLabel = await WaitForTextAsync(duel, "M001 Competitive Result Progress", text => text == progress);
            int port = int.Parse(RainPassCamp.Argument("-trunk-duel-port"));
            using var server = new DuelOnlineClient(port);
            var first = await server.SettleAsync(state.RoomCode, state.SeatToken);
            var repeated = await server.SettleAsync(state.RoomCode, state.SeatToken);
            ShowcasePlayerSmoke.Need(first.MatchId == repeated.MatchId && first.Gold == repeated.Gold && first.Shards == repeated.Shards,
                "Competitive settlement retry preserves the receipt");
            report.competitive.matchId = first.MatchId.ToString();
            var afterRetry = await server.ProfileAsync(report.profile);
            ShowcasePlayerSmoke.Need(afterRetry.Competitive.Rating == report.competitive.after &&
                afterRetry.Competitive.CompletedMatches == report.competitive.matches, "Competitive settlement retry preserves rating and matches");
            if (host && journey)
            {
                await Press(duel, "M001 Profile");
                await VerifyJourneyAsync(duel, output, report, reopen: false);
            }
            else if (host && matchNumber == "3")
            {
                await Press(duel, "M001 Profile");
                await VerifyCompetitivePanelsAsync(duel, report, alreadyClaimed: false);
            }
            await Press(duel, "Return to Showcase");
            await ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.TrunkDuel);
        }

        private static async Task VerifyJourneyAsync(TrunkDuelView duel, string output, SmokeReport report, bool reopen)
        {
            int port = int.Parse(RainPassCamp.Argument("-trunk-duel-port"));
            using var server = new DuelOnlineClient(port);
            var initial = await server.JourneyAsync(report.profile);
            await Press(duel, "M001 Journey");
            await WaitForTextAsync(duel, "M001 Journey Chapter 1", text => text.Contains("1 / 1"));
            if (!reopen)
            {
                ShowcasePlayerSmoke.Need(!Find<Button>(duel, "M001 Journey Deliver 2").IsInteractable(), "The second chapter starts locked");
                await Press(duel, "M001 Journey Deliver 1");
                report.journeySent = await WaitForTextAsync(duel, "M001 Journey Inbox Caption", text => text.Contains("1 unread"));
                string balanceBeforeClaim = $"{initial.Gold} gold  |  {initial.Shards} shards";
                await WaitForProfileStatus(duel, "Main Journey  |  " + balanceBeforeClaim);
                await Press(duel, "M001 Journey Inbox");
                await WaitForTextAsync(duel, "M001 Journey Mail 1 Caption", text => text.EndsWith("Unread"));
                await Press(duel, "M001 Journey Mail 1");
                await WaitForTextAsync(duel, "M001 Journey Message State", text => text == "Reward ready");
                await Press(duel, "M001 Journey Back Inbox");
                await WaitForTextAsync(duel, "M001 Journey Unread", text => text == "0 unread");
                report.journeyRead = await WaitForTextAsync(duel, "M001 Journey Mail 1 Caption", text => text.EndsWith("Read"));
                await Press(duel, "M001 Journey Mail 1");
                await WaitForProfileStatus(duel, "First Steps  |  " + balanceBeforeClaim);

                Emit(output, "journey-before-claim", report);
                await WaitFile(output, "interrupt-journey");
                await Press(duel, "M001 Journey Claim 1");
                report.journeyFailure = await WaitForProfileStatus(duel, "Journey unavailable. Try again or refresh.");
                Emit(output, "journey-claim-failed", report);
                await WaitFile(output, "resume-journey");
                await Press(duel, "M001 Journey Claim 1");
                report.journeyClaim = await WaitForTextAsync(duel, "M001 Journey Message State", text => text == "Reward claimed");
                await WaitForProfileStatus(duel, $"First Steps  |  {initial.Gold + 4} gold  |  {initial.Shards} shards");
                await Press(duel, "M001 Journey Back Inbox");
            }
            else await Press(duel, "M001 Journey Inbox");

            report.journeyReadback = await WaitForTextAsync(duel, "M001 Journey Mail 1 Caption", text => text.EndsWith("Claimed"));
            await WaitForTextAsync(duel, "M001 Journey Unread", text => text == "0 unread");
            await Press(duel, "M001 Journey Mail 1");
            await WaitForTextAsync(duel, "M001 Journey Message State", text => text == "Reward claimed");
            ShowcasePlayerSmoke.Need(!Find<Button>(duel, "M001 Journey Claim 1").IsInteractable(), "The claimed mail cannot be claimed again");

            await Press(duel, "M001 Journey Profile");
            int expectedGold = initial.Gold + (reopen ? 0 : 4);
            report.journeyBalance = await WaitForProfileStatus(duel, $"{report.profile}  |  {expectedGold} gold  |  {initial.Shards} shards");
            await Press(duel, "Close progression");
        }

        private static void SetProfileName(TrunkDuelView duel, string name) => Find<InputField>(duel, "M001 Profile Name").text = name;

        private static async Task VerifyCompetitivePanelsAsync(TrunkDuelView duel, SmokeReport report, bool alreadyClaimed)
        {
            report.competitive ??= new CompetitiveEvidence();
            var evidence = report.competitive;
            evidence.profile = await WaitForTextAsync(duel, "M001 Competitive Stats", text => text.Contains("Rating 1075") && text.Contains("3 W / 0 L / 0 D"));
            await Press(duel, "M001 Leaderboard");
            evidence.rank = await WaitForTextAsync(duel, "M001 Leaderboard Own Rank", text => text.Contains("#1"));
            evidence.leaders = await Task.WhenAll(new[]
            {
                WaitForTextAsync(duel, "M001 Leaderboard Row 1", text => text.Contains("windows-alpha") && text.Contains("1075")),
                WaitForTextAsync(duel, "M001 Leaderboard Row 2", text => text.Contains("windows-gamma") && text.Contains("985")),
                WaitForTextAsync(duel, "M001 Leaderboard Row 3", text => text.Contains("windows-beta") && text.Contains("970"))
            });
            await Press(duel, "M001 Competitive Back");
            await Press(duel, "M001 Season Tasks");
            if (!alreadyClaimed)
            {
                await WaitForTextAsync(duel, "M001 Season Match Task Caption", text => text.Contains("3 / 3"));
                await Press(duel, "M001 Season Match Task");
                await WaitForTextAsync(duel, "M001 Season Match Task Caption", text => text.Contains("Claimed"));
                await WaitForTextAsync(duel, "M001 Season Win Task Caption", text => text.Contains("1 / 1"));
                await Press(duel, "M001 Season Win Task");
            }
            evidence.matchTask = await WaitForTextAsync(duel, "M001 Season Match Task Caption", text => text.Contains("Claimed"));
            evidence.winTask = await WaitForTextAsync(duel, "M001 Season Win Task Caption", text => text.Contains("Claimed"));
            ShowcasePlayerSmoke.Need(!Find<Button>(duel, "M001 Season Match Task").IsInteractable() &&
                !Find<Button>(duel, "M001 Season Win Task").IsInteractable(), "Claimed task buttons prevent duplicate UI clicks");
            await Press(duel, "M001 Competitive Back");
            evidence.balance = await WaitForProfileStatus(duel, $"{report.profile}  |  14 gold  |  5 shards");
            await Press(duel, "M001 Match History");
            await WaitForTextAsync(duel, "M001 Match History Entry 2", text => text.Contains("Victory"));
            evidence.historyCount = duel.gameObject.scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Text>())
                .Count(item => item.name.StartsWith("M001 Match History Entry ", StringComparison.Ordinal));
            ShowcasePlayerSmoke.Need(evidence.historyCount == 3, "Exactly three competitive matches appear in profile history");
            await Press(duel, "M001 Watch Replay 0");
            await WaitForTextAsync(duel, "Progression status", text => text.Contains("Round 1") && text.Contains("Step 1/"));
            await Press(duel, "M001 Replay Next");
            await WaitForTextAsync(duel, "M001 Replay Action", text => text.Contains("Summon"));
            await Press(duel, "M001 Replay Round 2");
            string roundStart = await WaitForTextAsync(duel, "Progression status", text => text.Contains("Round 2"));
            await Press(duel, "M001 Replay Toggle");
            await WaitForTextAsync(duel, "Progression status", text => text != roundStart && text.Contains("Round 2"));
            await Press(duel, "M001 Replay Toggle");
            int steps = 0;
            while (Active<Button>(duel, "M001 Replay Next") is { interactable: true })
            {
                ShowcasePlayerSmoke.Need(++steps <= 64, "Competitive replay reaches the final step");
                string previous = Active<Text>(duel, "Progression status").text;
                await Press(duel, "M001 Replay Next");
                await WaitForTextAsync(duel, "Progression status", text => text != previous);
            }
            evidence.replayResult = await WaitForTextAsync(duel, "M001 Replay Result", text => text == "Win  |  Rating 1050 to 1075");
            evidence.replayBlessing = await WaitForTextAsync(duel, "M001 Replay Seat 0", text =>
                duel.Match.Rules.Blessings.Any(blessing => text.EndsWith($"  |  {blessing.Name}", StringComparison.Ordinal)));
            await Press(duel, "M001 Replay Back");
            await WaitForTextAsync(duel, "Progression status", text => text.Contains("Match history"));
            await Press(duel, "Close progression");
        }

        private static async Task<string> WaitForTextAsync(TrunkDuelView duel, string name, Func<string, bool> predicate)
        {
            string visible = null;
            await ShowcasePlayerSmoke.WaitAsync(() =>
            {
                visible = Active<Text>(duel, name)?.text;
                return visible != null && predicate(visible);
            }, name);
            return visible;
        }

        private static async Task VerifyHeroCollectionAsync(TrunkDuelView duel, SmokeReport report)
        {
            await Press(duel, "M001 Profile");
            await Press(duel, "M001 Hero Collection");
            await Press(duel, "M001 Formation Slot 1");
            await WaitForTextAsync(duel, "M001 Formation Slot 1 Caption", text => text == "Ranger");
            await WaitForTextAsync(duel, "M001 Formation Slot 2 Caption", text => text == "Guard");
            await Press(duel, "M001 Save Formation");
            await ShowcasePlayerSmoke.WaitAsync(() => Active<Button>(duel, "M001 Save Formation") is { interactable: false },
                "Saved starter formation order");
            await Press(duel, "M001 Unlock Hero 6");
            await WaitForTextAsync(duel, "M001 Owned Heroes", text => text.Contains("Bolt"));
            await WaitForTextAsync(duel, "Progression status", text => text.EndsWith("3 shards", StringComparison.Ordinal));
            await Press(duel, "M001 Formation Plan 2");
            await Press(duel, "M001 Formation Slot 1");
            await WaitForTextAsync(duel, "M001 Formation Slot 1 Caption", text => text == "Bolt");
            await Press(duel, "M001 Save Formation");
            await Press(duel, "M001 Activate Formation");
            report.formation = await WaitForTextAsync(duel, "M001 Formation Plan 2 Caption", text => text.Contains("Active"));
            await Press(duel, "Close progression");
            await Press(duel, "Restart");
            await Press(duel, "Summon");
            report.collectionSummon = duel.Match.Player.Cells[0]?.HeroId ?? 0;
            ShowcasePlayerSmoke.Need(report.collectionSummon == 6, "Current plan summons Bolt in the next practice match");

            await Press(duel, "M001 Trials");
            await Press(duel, "M001 Trial 1");
            ShowcasePlayerSmoke.Need(duel.Match.Player.Roster[0].Id == 6 && duel.Match.OpponentLife == 2,
                "Lantern Gate uses the active hero formation");
            while (duel.Match.Phase != DuelPhase.Finished)
            {
                int round = duel.Match.Round;
                if (duel.Match.Phase == DuelPhase.Preparing)
                {
                    while (duel.Match.Player.Food >= duel.Match.Rules.SummonCost && duel.Match.Player.Cells.Contains(null))
                        await Press(duel, "Summon");
                    await Press(duel, "Ready");
                }
                await ShowcasePlayerSmoke.WaitAsync(() => duel.Match.Round > round || duel.Match.Phase == DuelPhase.Finished,
                    "Lantern Gate round result");
            }
            ShowcasePlayerSmoke.Need(duel.Match.Winner == 0, "Lantern Gate clear");
            await WaitForTextAsync(duel, "Action feedback", text => text.Contains("Trial complete"));
            await Press(duel, "M001 Profile");
            await Press(duel, "M001 Hero Collection");
            await Press(duel, "M001 Unlock Hero 4");
            await WaitForTextAsync(duel, "M001 Owned Heroes", text => text.Contains("Bastion"));
        }

        private static async Task LoadNewProfile(TrunkDuelView duel, SmokeReport report)
        {
            report.profile = "smoke-" + Guid.NewGuid().ToString("N").Substring(0, 12);
            await Press(duel, "M001 Profile");
            Find<InputField>(duel, "M001 Profile Name").text = report.profile;
            await Press(duel, "M001 Load Profile");
            await WaitForProfileStatus(duel, $"{report.profile}  |  0 gold  |  0 shards");
            ShowcasePlayerSmoke.Need(Active<Button>(duel, "M001 Welcome Mail") is { interactable: false },
                "First match mail starts locked");
            await Press(duel, "Close progression");
        }

        private static async Task ClaimAndUpgrade(TrunkDuelView duel, SmokeReport report)
        {
            ShowcasePlayerSmoke.Need(report.winner == 0, "The fixture earns a winning profile reward");
            await Press(duel, "M001 Claim Match");
            report.reward = await WaitForProfileStatus(duel, "Match reward: 3 gold and 1 shards");
            await Press(duel, "Close progression");
            await Press(duel, "M001 Profile");
            report.earnedBalance = await WaitForProfileStatus(duel, $"{report.profile}  |  3 gold  |  1 shards");

            await Press(duel, "M001 Upgrade Hero");
            await WaitForProfileStatus(duel, $"{report.profile}  |  0 gold  |  0 shards");
            report.upgradedRoster = Find<Text>(duel, "Candidate order").text;
            ShowcasePlayerSmoke.Need(report.upgradedRoster.StartsWith("Guard Lv 2", StringComparison.Ordinal),
                "The profile shows the upgraded hero");
            ShowcasePlayerSmoke.Need(Active<Button>(duel, "M001 Upgrade Hero") is { interactable: false },
                "An additional upgrade is unavailable after spending the reward");

            await Press(duel, "M001 Welcome Mail");
            report.mailBalance = await WaitForProfileStatus(duel, $"{report.profile}  |  2 gold  |  0 shards");
            var mail = Active<Button>(duel, "M001 Welcome Mail");
            report.mailStatus = mail.GetComponentInChildren<Text>().text;
            ShowcasePlayerSmoke.Need(!mail.IsInteractable() && report.mailStatus == "First match mail claimed",
                "The UI shows the claimed mail");
            await Press(duel, "Close progression");
        }

        private static async Task<string> WaitForProfileStatus(TrunkDuelView duel, string expected)
        {
            string current = null;
            await ShowcasePlayerSmoke.WaitAsync(() =>
            {
                current = Active<Text>(duel, "Progression status")?.text;
                return current == expected;
            }, expected);
            return current;
        }

        private static async Task<string> EnterRoom(TrunkDuelView duel, string output, bool host, bool again)
        {
            if (!host)
            {
                string code = await WaitFile(output, again ? "rejoin" : "join");
                Find<InputField>(duel, "Room code").text = code;
            }
            await Press(duel, host ? "Create Room" : "Join Room");
            await WaitState(duel, state => state.Seat == (host ? 0 : 1), "Player joined expected seat");
            string room = duel.OnlineState.RoomCode;
            if (host) Emit(output, again ? "recreated-host" : "created", new RoomMarker { room = room });
            return room;
        }

        private static async Task BuildOpening(TrunkDuelView duel, int count)
        {
            for (int attempt = 0; attempt < count; ++attempt)
            {
                var state = duel.OnlineState;
                int before = state.Match.Seats[state.Seat].Cells.Count(piece => piece != null);
                await Press(duel, "Summon");
                await WaitState(duel, next => next.Sequence > state.Sequence &&
                    next.Match.Seats[next.Seat].Cells.Count(piece => piece != null) == before + 1, "Authoritative summon");
            }
        }

        private static async Task MakeMerge(TrunkDuelView duel)
        {
            await WaitButton(Find<Button>(duel, "Summon"));
            var state = duel.OnlineState;
            var cells = state.Match.Seats[state.Seat].Cells;
            int source = 0;
            int target = Enumerable.Range(1, cells.Count - 1).First(index => cells[index]?.HeroId == cells[source].HeroId);
            Canvas.ForceUpdateCanvases();
            var from = Find<RectTransform>(duel, $"Your cell {source}");
            var to = Find<RectTransform>(duel, $"Your cell {target}");
            var pointer = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(null, from.TransformPoint(from.rect.center))
            };
            ExecuteEvents.Execute(from.gameObject, pointer, ExecuteEvents.beginDragHandler);
            pointer.position = RectTransformUtility.WorldToScreenPoint(null, to.TransformPoint(to.rect.center));
            ExecuteEvents.Execute(from.gameObject, pointer, ExecuteEvents.dragHandler);
            ExecuteEvents.Execute(from.gameObject, pointer, ExecuteEvents.endDragHandler);
            await WaitState(duel, next => next.Sequence > state.Sequence && next.Match.Seats[next.Seat].Cells[target]?.Stars == 2,
                "Authoritative merge from the board drag");
        }

        private static async Task FinishMatch(TrunkDuelView duel, bool chooseBlessing = false)
        {
            while (duel.OnlineState.Match.Phase != DuelPhase.Finished)
            {
                await WaitState(duel, state => state.Match.Phase is DuelPhase.Preparing or DuelPhase.Finished && !state.Paused,
                    "Next preparation or final result");
                if (duel.OnlineState.Match.Phase == DuelPhase.Finished) return;
                int round = duel.OnlineState.Match.Round;
                var seat = duel.OnlineState.Match.Seats[duel.OnlineState.Seat];
                if (chooseBlessing && seat.BlessingOffers.Count > 0)
                {
                    int blessing = seat.BlessingOffers[0].Id;
                    await Press(duel, "Blessing Option 1");
                    await WaitState(duel, state => state.Match.Seats[state.Seat].Blessing?.Id == blessing, "Competitive blessing");
                }
                if (!duel.OnlineState.Match.Seats[duel.OnlineState.Seat].Ready) await Press(duel, "Ready");
                await WaitState(duel, state => state.Match.Round > round || state.Match.Phase == DuelPhase.Finished, "Round result");
            }
        }

        private static MatchMarker Snapshot(DuelOnlineState state)
        {
            var match = state.Match;
            string board = string.Join("|", match.Seats.Select(seat =>
                $"{seat.Food}:{seat.Life}:" + string.Join(",", seat.Cells.Select(piece =>
                    piece == null ? "_" : $"{piece.HeroId}/{piece.Stars}/{piece.Level}"))));
            string fighters = string.Join(",", match.Fighters.Select(unit => $"{unit.Id}/{unit.Health}/{unit.X}/{unit.Y}"));
            return new MatchMarker
            {
                room = state.RoomCode, seat = state.Seat, round = match.Round, board = board,
                blessings = match.Seats.Select(seat => seat.Blessing?.Id ?? 0).ToArray(),
                offers = match.Seats.Select(seat => seat.BlessingOffers.Count).ToArray(),
                snapshot = $"{match.Round}:{match.Phase}:{match.RemainingTicks}:{match.Winner}:{match.FightTick}:{board}:{fighters}"
            };
        }

        private static Task WaitState(TrunkDuelView duel, Func<DuelOnlineState, bool> predicate, string label) =>
            ShowcasePlayerSmoke.WaitAsync(() => duel.OnlineState != null && predicate(duel.OnlineState), label);

        private static async Task<string> WaitFile(string directory, string name)
        {
            string file = Path.Combine(directory, name + ".txt");
            await ShowcasePlayerSmoke.WaitAsync(() => File.Exists(file) && new FileInfo(file).Length > 0, name + " signal");
            return File.ReadAllText(file).Trim();
        }

        private static void Emit(string directory, string name, object value)
        {
            string path = Path.Combine(directory, name + ".json");
            string staging = path + ".tmp";
            File.WriteAllText(staging, JsonUtility.ToJson(value, true));
            File.Move(staging, path);
        }

        private static void Click(Button button)
        {
            ShowcasePlayerSmoke.Need(button != null && button.isActiveAndEnabled && button.IsInteractable(), "Expected active M001 button");
            var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        }

        private static async Task Press(TrunkDuelView duel, string name)
        {
            Button button = null;
            await ShowcasePlayerSmoke.WaitAsync(() =>
            {
                button = Active<Button>(duel, name);
                return button != null && button.IsInteractable();
            }, name);
            Click(button);
        }

        private static Task WaitButton(Button button) => ShowcasePlayerSmoke.WaitAsync(
            () => button != null && button.isActiveAndEnabled && button.IsInteractable(), button.name);

        private static T Find<T>(TrunkDuelView duel, string name) where T : Component => duel.gameObject.scene
            .GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>()).Single(item => item.name == name);

        private static T Active<T>(TrunkDuelView duel, string name) where T : Behaviour => duel.gameObject.scene
            .GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>())
            .SingleOrDefault(item => item.name == name && item.isActiveAndEnabled);

        [Serializable]
        private sealed class RoomMarker { public string room; }

        [Serializable]
        private sealed class SaleMarker { public int before, after, resummoned; }

        [Serializable]
        private sealed class MatchMarker
        {
            public string room, board, snapshot;
            public int seat, round;
            public int[] blessings, offers;
        }

        [Serializable]
        private sealed class SmokeReport
        {
            public string version, role, room, newRoom, result, error;
            public string profile, reward, earnedBalance, upgradedRoster, mailBalance, mailStatus, formation, activity, activityBalance,
                activityFailure;
            public string realmDefeat, realmFailure, realmFirstClear, realmSecondClear, realmStars, realmBalance;
            public string journeySent, journeyRead, journeyFailure, journeyClaim, journeyReadback, journeyBalance;
            public CompetitiveEvidence competitive;
            public int winner, collectionSummon;
            public bool passed, activityClaimed, activityRecovered;
        }

        [Serializable]
        private sealed class CompetitiveEvidence
        {
            public int season, before, after, matches, wins, seat, historyCount;
            public string ratingLabel, progressLabel, matchId, profile, rank, balance, matchTask, winTask, replayResult, replayBlessing;
            public string[] leaders;
        }
    }
}
