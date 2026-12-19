using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Test.Application.Combat.Pvp;
using Test.Application.Protocol;
using Test.Application.Showcase;
using Test.Client.Showcase;
using Test.Domain.Combat.Pvp;
using UnityEngine;
using UnityEngine.SceneManagement;
using InputFrame = Test.Application.Protocol.PvpInputFrame;
using PlayerSnapshot = Test.Application.Protocol.PvpPlayerSnapshot;

namespace Test.Client.Combat
{
    internal sealed class PvpPlayerSmoke : MonoBehaviour, IPvpSmokeDriver
    {
        private const string Finished = "Finished";
        private readonly Report report = new Report();
        private string output;
        private PvpClientShowcase client;
        private string endReason;
        private string sessionFailure;
        private string laneCapture;
        private bool splitSeries;
        private bool repeatLane;
        private int lastReadyRound;
        private string lastActiveRound;
        private PvpTournamentState awaitingReady;
        private PvpTournamentState finishedTournament;
        private ShowcaseHub showcaseHub;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartFromCommandLine()
        {
            if (UnityEngine.Application.isEditor ||
                Array.IndexOf(Environment.GetCommandLineArgs(), "-pvp-smoke") < 0) return;
            var runner = new GameObject("PvP Player smoke").AddComponent<PvpPlayerSmoke>();
            DontDestroyOnLoad(runner.gameObject);
            _ = runner.RunAsync();
        }

        private async Task RunAsync()
        {
            try
            {
                output = RequiredArgument("-pvp-report");
                report.mode = RequiredArgument("-pvp-smoke");
                report.server = RequiredArgument("-pvp-server");
                report.roomId = RequiredArgument("-pvp-room");
                report.playerId = RequiredArgument("-pvp-player");
                report.unityVersion = UnityEngine.Application.unityVersion;
                report.batchMode = UnityEngine.Application.isBatchMode;
                splitSeries = Array.IndexOf(Environment.GetCommandLineArgs(), "-pvp-split") >= 0;
                repeatLane = Array.IndexOf(Environment.GetCommandLineArgs(), "-pvp-repeat-lane") >= 0;
                bool expectDisconnect = Array.IndexOf(Environment.GetCommandLineArgs(), "-pvp-expect-disconnect") >= 0;
                laneCapture = RainPassCamp.Argument("-pvp-lane-capture");
                if (report.mode != PvpClientShowcase.RainPassMode && report.mode != PvpClientShowcase.BBadsMode &&
                    report.mode != PvpTournamentRules.Tournament)
                    throw new ArgumentException("-pvp-smoke expects rain-pass, bbads or tournament.");

                UnityEngine.Application.runInBackground = true;
                QualitySettings.vSyncCount = 0;
                UnityEngine.Application.targetFrameRate = 60;
                if (RainPassCamp.Argument("-pvp-from-showcase") == "yes")
                {
                    showcaseHub = await ShowcasePlayerSmoke.ReadyAsync();
                    ShowcasePlayerSmoke.Click(showcaseHub.View.Cards[(int)ShowcaseRoute.Tournament]);
                    await ShowcasePlayerSmoke.Playing(showcaseHub);
                }
                else
                {
                    if (SceneManager.GetActiveScene().path != CombatShowcase.ScenePath)
                        SceneManager.LoadScene(CombatShowcase.ScenePath, LoadSceneMode.Single);

                    CombatShowcase showcase = null;
                    await WaitForAsync(() =>
                    {
                        if (showcase == null) showcase = FindObjectOfType<CombatShowcase>();
                        if (showcase != null && showcase.Failure != null)
                            throw new InvalidOperationException("CombatShowcase failed to start.", showcase.Failure);
                        return showcase != null && showcase.IsReady;
                    }, 30, "CombatShowcase did not become ready.");
                    if (!showcase.OpenPvp()) throw new InvalidOperationException("Could not open Online PvP from CombatShowcase.");
                    client = showcase.ActivePvp;
                }
                if (showcaseHub != null) client = showcaseHub.Tournament;
                await client.StartSmokeAsync(this, report.server, report.roomId, report.playerId, report.mode);
                if (report.mode == PvpTournamentRules.Tournament)
                    report.nativeJoin = client.TournamentLobby != null && client.TournamentLobby.Joining.IsCompletedSuccessfully;
                if (report.slot < 0) throw new InvalidOperationException(client.ConnectionError ?? "PvP join failed.");

                if (showcaseHub != null && RainPassCamp.Argument("-pvp-forfeit") == "yes")
                {
                    await VerifyForfeitAsync();
                    report.passed = true;
                    return;
                }
                bool tournament = report.mode == PvpTournamentRules.Tournament;
                await WaitForAsync(() => (expectDisconnect ? finishedTournament != null :
                    tournament ? TournamentReportReady() : report.finalSnapshot != null) || sessionFailure != null,
                    tournament ? 110 : 65,
                    "Timed out waiting for the final PvP snapshot.");
                if (sessionFailure != null) throw new InvalidOperationException(sessionFailure);
                if (expectDisconnect)
                {
                    ValidateExpectedDisconnect();
                    report.passed = true;
                    return;
                }
                if (tournament) ValidateTournament();
                else ValidateResult();
                if (repeatLane) await PlayLaneAgainAsync();
                if (showcaseHub != null)
                {
                    await ReturnToShowcaseAsync();
                    ShowcasePlayerSmoke.Click(showcaseHub.View.Cards[(int)ShowcaseRoute.Tournament]);
                    await ShowcasePlayerSmoke.Playing(showcaseHub);
                    ShowcasePlayerSmoke.Need(showcaseHub.Tournament.TournamentLobby.Page == "join", "A fresh tournament can be opened");
                    await ReturnToShowcaseAsync();
                }
                report.passed = true;
            }
            catch (Exception exception)
            {
                report.error = exception.ToString();
            }
            finally
            {
                if (client != null)
                {
                    var closing = client.LeaveAsync();
                    await Task.WhenAny(closing, Task.Delay(TimeSpan.FromSeconds(3)));
                }
                Finish();
            }
        }

        private async Task VerifyForfeitAsync()
        {
            if (report.playerId == "alpha")
            {
                await WaitForAsync(() => lastActiveRound != null && showcaseHub.View.Back.isActiveAndEnabled, 45,
                    "Did not enter an active tournament round.");
                ShowcasePlayerSmoke.Click(showcaseHub.View.Back);
                ShowcasePlayerSmoke.Need(showcaseHub.View.Forfeit.isActiveAndEnabled, "Forfeit confirmation was not displayed");
                ShowcasePlayerSmoke.Click(showcaseHub.View.Stay);
                ShowcasePlayerSmoke.Need(client.IsConnected && showcaseHub.Phase == ShowcasePhase.Playing, "Cancelling forfeit closed the game");
                ShowcasePlayerSmoke.Click(showcaseHub.View.Back);
                ShowcasePlayerSmoke.Click(showcaseHub.View.Forfeit);
                showcaseHub.View.Forfeit.onClick.Invoke();
                await ShowcasePlayerSmoke.Returned(showcaseHub, ShowcaseRoute.Tournament);
                report.hubReturned = true;
            }
            else
            {
                await WaitForAsync(() => finishedTournament != null || sessionFailure != null, 60, "Missing opponent forfeit result.");
                if (finishedTournament?.EndReason != "PlayerLeft" || finishedTournament.Winner != report.slot)
                    throw new InvalidOperationException("The server did not record the remaining player as the winner.");
                report.winner = finishedTournament.Winner;
                report.tournamentId = finishedTournament.TournamentId;
                report.forfeitReason = finishedTournament.EndReason;
                await ReturnToShowcaseAsync();
            }
        }

        private async Task ReturnToShowcaseAsync()
        {
            ShowcasePlayerSmoke.Click(showcaseHub.Tournament.TournamentLobby.Back);
            await ShowcasePlayerSmoke.Returned(showcaseHub, ShowcaseRoute.Tournament);
            report.hubReturned = true;
        }

        private async Task PlayLaneAgainAsync()
        {
            var first = report.finalSnapshot;
            var lane = client.BBadsLane;
            int before = lane.ReusedCount;
            report.roundFinals.Add(first);
            report.finalSnapshot = null;
            await client.PlayAgainAsync();
            await WaitForAsync(() => report.finalSnapshot != null || sessionFailure != null, 65,
                "Timed out waiting for the BBads rematch.");
            if (sessionFailure != null) throw new InvalidOperationException(sessionFailure);
            ValidateResult();
            if (report.finalSnapshot.matchId == first.matchId || report.laneResets == 0 ||
                report.activeAfterReset != 0 || lane.ReusedCount <= before)
                throw new InvalidOperationException("BBads borrowed or retained presentation objects incorrectly across rounds.");
            report.laneReuseAfterRematch = true;
            report.roundFinals.Add(report.finalSnapshot);
        }

        private static async Task WaitForAsync(Func<bool> completed, float seconds, string timeout)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!completed())
            {
                if (Time.realtimeSinceStartup >= deadline) throw new TimeoutException(timeout);
                await Task.Yield();
            }
        }

        private static string RequiredArgument(string name)
        {
            string value = RainPassCamp.Argument(name);
            if (string.IsNullOrWhiteSpace(value) || value[0] == '-')
                throw new ArgumentException("Missing value for " + name);
            return value;
        }

        private void Update()
        {
            if (awaitingReady == null || awaitingReady.RoundNumber == lastReadyRound) return;
            var ready = client.TournamentLobby?.Ready;
            if (ready == null || !ready.isActiveAndEnabled || !ready.IsInteractable()) return;

            lastReadyRound = awaitingReady.RoundNumber;
            ready.onClick.Invoke();
            report.nativeReady++;
        }

        public void RecordJoin(PvpJoinResponse join)
        {
            report.matchId = join.MatchId;
            report.slot = join.PlayerSlot;
            report.joinEpoch = join.SessionEpoch;
            Debug.Log($"PVP_SMOKE_JOINED mode={report.mode} matchId={report.matchId} slot={report.slot}");
        }

        public void RecordRoom(PvpRoomMessage room)
        {
            if (room.RoomState == Finished) endReason = room.Reason;
        }

        public void RecordSentInput() => report.inputsSent++;
        public void RecordFailure(string message) => sessionFailure = message;

        public void RecordLaneReset(BBadsPvpLaneView lane)
        {
            report.laneResets++;
            report.activeAfterReset = lane.ActiveCount;
        }

        public void RecordTournament(PvpTournamentState state)
        {
            bool finished = state.Phase == PvpTournament.Finished;
            string observed = $"{state.Phase}:{state.RoundNumber}:{state.MatchId}:{state.FirstScore}:{state.SecondScore}";
            if (!report.tournamentStages.Contains(observed)) report.tournamentStages.Add(observed);
            if (finished) finishedTournament = state;
            if (state.Phase == PvpTournament.StorageError) RecordFailure("Tournament storage failed.");
            // The first room event can arrive before the native lobby finishes changing pages.
            awaitingReady = state.Phase == PvpTournament.AwaitingReady && state.ConnectedMask == 3 ? state : null;
        }

        public void RecordSnapshot(PvpSnapshotMessage snapshot, PlayerSnapshot[] players, int localSimulationTick)
        {
            bool tournament = report.mode == PvpTournamentRules.Tournament;
            if (tournament && snapshot.ServerTick >= 12 && snapshot.MatchId != lastActiveRound)
            {
                lastActiveRound = snapshot.MatchId;
                Debug.Log($"PVP_SMOKE_ROUND_ACTIVE mode={snapshot.Mode} matchId={lastActiveRound}");
            }
            var evidence = new Snapshot
            {
                sequence = snapshot.SnapshotSequence,
                serverTick = snapshot.ServerTick,
                localSimulationTick = localSimulationTick,
                stateHash = snapshot.StateHash,
                matchId = snapshot.MatchId,
                sessionEpoch = snapshot.SessionEpoch,
                confirmedInputSequence = snapshot.ConfirmedInputSequence,
                roomState = snapshot.RoomState,
                phase = snapshot.Phase,
                peerConnected = snapshot.PeerConnected,
                remainingTicks = snapshot.RemainingTicks,
                cueCount = snapshot.CueCount,
                players = new[] { RecordPlayer(players[0]), RecordPlayer(players[1]) }
            };
            if (snapshot.Mode == PvpTournamentRules.BBads && client.BBadsLane?.State is BBadsLaneState lane)
            {
                evidence.spawned = lane.Spawned;
                evidence.removed = lane.Removed;
                evidence.projectiles = lane.Launched;
                evidence.baseHits = lane.BaseHits;
                evidence.living = lane.Units.Length;
                evidence.firstUnits = lane.Units.Count(unit => unit.Side == 0);
                evidence.secondUnits = lane.Units.Count(unit => unit.Side == 1);
                evidence.presentationObjects = client.BBadsLane.ActiveCount;
                if (repeatLane)
                    evidence.laneSignature = string.Join(",", lane.Units.Select(unit => FormattableString.Invariant(
                        $"{unit.Id}/{unit.Side}/{unit.Position:R}/{unit.Health:R}"))) + "|" +
                        string.Join(",", lane.Projectiles.Select(shot => FormattableString.Invariant($"{shot.Id}/{shot.Position:R}")));
                if (snapshot.PeerConnected && evidence.firstUnits > 0 && evidence.secondUnits > 0 &&
                    evidence.projectiles > 0 && snapshot.MatchId != lastLaneSkirmish)
                {
                    lastLaneSkirmish = snapshot.MatchId;
                    Debug.Log($"PVP_SMOKE_BBADS_SKIRMISH matchId={snapshot.MatchId} tick={snapshot.ServerTick}");
                    if (!string.IsNullOrEmpty(laneCapture))
                    {
                        try { client.BBadsLane.Capture(laneCapture); }
                        catch (Exception exception) { RecordFailure(exception.ToString()); }
                        laneCapture = null;
                    }
                }
            }
            report.snapshots.Add(evidence);
            if (!string.IsNullOrEmpty(evidence.phase) && !report.phases.Contains(evidence.phase))
                report.phases.Add(evidence.phase);
            if (snapshot.RoomState != Finished && snapshot.Phase != Finished) return;
            if (tournament)
            {
                if (!report.roundFinals.Any(round => round.matchId == evidence.matchId))
                    report.roundFinals.Add(evidence);
                return;
            }
            if (report.finalSnapshot != null) return;

            report.finalSnapshot = evidence;
            report.winner = snapshot.Winner;
            report.endReason = endReason;
        }

        private static Player RecordPlayer(PlayerSnapshot player) => new Player
        {
            playerId = player.PlayerId,
            slot = player.PlayerSlot,
            health = player.Health,
                arrows = player.Arrows,
            posture = player.Posture,
            positionX = player.PositionX,
            positionY = player.PositionY,
            alive = player.Alive,
            ready = player.Ready,
            backpack = player.Backpack ?? Array.Empty<string>()
        };

        public InputFrame BuildInput(PvpSnapshotMessage snapshot, PlayerSnapshot[] players, int slot, long tick)
        {
            if (snapshot.Mode == PvpClientShowcase.BBadsMode)
                return BuildBackpackInput(snapshot, players[slot], tick, slot == (splitSeries ? 1 : 0));

            var local = players[slot];
            var peer = players[1 - slot];
            var direction = new Vector2((float)(peer.PositionX - local.PositionX), (float)(peer.PositionY - local.PositionY));
            var aim = direction.normalized;
            var buttons = PvpButtons.None;
            var movement = Vector2.zero;
            if (slot == 0)
            {
                if (tick < 24)
                    movement = new Vector2(.5f, .5f);
                else if (local.Arrows == Test.Domain.Combat.BowRules.QuiverCapacity)
                    buttons = local.Weapon == (int)PvpWeapon.Bow ? PvpButtons.Attack : PvpButtons.EquipBow;
                else if (local.Weapon == (int)PvpWeapon.Bow)
                    buttons = PvpButtons.EquipSword;
                else if (direction.sqrMagnitude > 2.2f * 2.2f) movement = aim;
                else buttons = peer.Broken ? PvpButtons.Finish : PvpButtons.Attack;
            }
            return new InputFrame
            {
                SimulationTick = tick,
                Buttons = (int)buttons,
                MoveX = Mathf.RoundToInt(movement.x * 1000),
                MoveY = Mathf.RoundToInt(movement.y * 1000),
                AimX = Mathf.RoundToInt(aim.x * 1000),
                AimY = Mathf.RoundToInt(aim.y * 1000)
            };
        }

        private static InputFrame BuildBackpackInput(PvpSnapshotMessage snapshot, PlayerSnapshot local, long tick, bool stronger)
        {
            if (snapshot.Phase != "Preparing" || local.Ready) return null;
            var placements = local.Backpack ?? Array.Empty<string>();
            if (Array.IndexOf(placements, "Cat:1:0") < 0)
                return new InputFrame { SimulationTick = tick, MoveX = 1000, Buttons = (int)(PvpButtons.EquipSword | PvpButtons.AttackPressed) };
            if (Array.IndexOf(placements, "Fish:0:0") < 0)
                return new InputFrame
                {
                    SimulationTick = tick,
                    Buttons = (int)(PvpButtons.EquipBow | PvpButtons.AttackPressed)
                };
            if (stronger && Array.IndexOf(placements, "ReserveFish:3:0") < 0)
                return new InputFrame { SimulationTick = tick, MoveX = 3000, Buttons = (int)(PvpButtons.EquipReserveFish | PvpButtons.AttackPressed) };
            return new InputFrame { SimulationTick = tick, Buttons = (int)PvpButtons.Finish };
        }

        private void ValidateTournament()
        {
            var state = finishedTournament;
            var lobby = client.TournamentLobby;
            if (!report.nativeJoin || report.nativeReady < state.Rounds.Length || lobby.Page != "results" ||
                !lobby.Details.isActiveAndEnabled)
                throw new InvalidOperationException("The native lobby did not present the completed tournament.");
            lobby.Details.onClick.Invoke();
            if (!lobby.ReportText.Contains("Fish 2")) throw new InvalidOperationException("The tournament report did not show the fourth backpack column.");
            int expectedSecond = splitSeries ? 1 : 0;
            if (state.EndReason != "Completed" || state.Winner != 0 || state.FirstScore != 2 ||
                state.SecondScore != expectedSecond || state.Rounds.Length != 2 + expectedSecond)
                throw new InvalidOperationException($"Unexpected tournament result {state.FirstScore}:{state.SecondScore} ({state.EndReason}).");
            foreach (var round in state.Rounds)
            {
                var final = report.roundFinals.SingleOrDefault(snapshot => snapshot.matchId == round.MatchId);
                bool rainPass = round.Mode == PvpTournamentRules.RainPass;
                if (final == null || final.stateHash != round.StateHash || final.serverTick != round.FinalTick ||
                    final.localSimulationTick != (rainPass ? round.FinalTick : 0) ||
                    final.players[report.slot].playerId != report.playerId ||
                    !rainPass && (!round.FirstBackpack.SequenceEqual(final.players[0].backpack) ||
                        !round.SecondBackpack.SequenceEqual(final.players[1].backpack)))
                    throw new InvalidOperationException("Tournament report did not match the final gameplay state for " + round.MatchId);
            }
            report.winner = state.Winner;
            report.firstScore = state.FirstScore;
            report.secondScore = state.SecondScore;
            report.tournamentId = state.TournamentId;
        }

        private bool TournamentReportReady() => finishedTournament != null &&
            report.roundFinals.Count >= (finishedTournament.Rounds?.Length ?? int.MaxValue);

        private void ValidateExpectedDisconnect()
        {
            if (finishedTournament == null || finishedTournament.EndReason != "PlayerDisconnected" ||
                finishedTournament.Winner != report.slot || finishedTournament.Rounds.Length != 0)
                throw new InvalidOperationException("The surviving player did not receive the authoritative disconnect result.");
            report.winner = finishedTournament.Winner;
            report.tournamentId = finishedTournament.TournamentId;
            report.forfeitReason = finishedTournament.EndReason;
        }

        private void ValidateResult()
        {
            var final = report.finalSnapshot;
            if (report.winner != 0 || string.IsNullOrEmpty(final.stateHash) || final.confirmedInputSequence == 0 ||
                report.inputsSent == 0 || report.endReason != "Combat" ||
                final.players[report.slot].playerId != report.playerId ||
                string.IsNullOrEmpty(final.players[1 - report.slot].playerId) ||
                final.players[0].health <= 0 || final.players[1].alive)
                throw new InvalidOperationException("Final PvP snapshot did not confirm the scripted two-player win.");

            if (report.mode == PvpClientShowcase.BBadsMode &&
                (!report.phases.Contains("Preparing") || !report.phases.Contains("Countdown") ||
                 !report.phases.Contains("Fighting") || !report.phases.Contains(Finished) ||
                 final.localSimulationTick != 0 ||
                 !HasPreparedBackpack(final.players[0], stronger: true) || !HasPreparedBackpack(final.players[1], stronger: false) ||
                 final.spawned < 2 || final.projectiles < 2 || final.removed == 0 || final.baseHits == 0 ||
                 !report.snapshots.Any(snapshot => snapshot.matchId == final.matchId && snapshot.firstUnits > 0 && snapshot.secondUnits > 0) ||
                 final.presentationObjects != final.living))
                throw new InvalidOperationException("BBads snapshot did not confirm both backpacks and all battle phases.");
            if (report.mode == PvpClientShowcase.RainPassMode &&
                (final.localSimulationTick != final.serverTick ||
                 final.players[0].arrows >= Test.Domain.Combat.BowRules.QuiverCapacity ||
                 !report.snapshots.Any(snapshot => Math.Abs(snapshot.players[0].positionY) >= .01)))
                throw new InvalidOperationException("Rain Pass did not confirm movement, bow use and a locally simulated final frame.");
        }

        private string lastLaneSkirmish;

        private static bool HasPreparedBackpack(Player player, bool stronger) =>
            player.ready && Array.IndexOf(player.backpack, "Cat:1:0") >= 0 && Array.IndexOf(player.backpack, "Fish:0:0") >= 0 &&
            (Array.IndexOf(player.backpack, "ReserveFish:3:0") >= 0) == stronger;

        private void Finish()
        {
            try
            {
                if (!string.IsNullOrEmpty(output))
                {
                    string path = Path.GetFullPath(output);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllText(path, JsonUtility.ToJson(report, true));
                }
            }
            catch (Exception exception)
            {
                report.passed = false;
                report.error = exception.ToString();
            }

            if (report.passed) Debug.Log($"PVP_SMOKE_PASSED mode={report.mode} matchId={report.matchId} slot={report.slot}");
            else Debug.LogError("PVP_SMOKE_FAILED " + report.error);
            UnityEngine.Application.Quit(report.passed ? 0 : 1);
        }

        [Serializable]
        private sealed class Report
        {
            public bool passed;
            public string error, mode, server, roomId, playerId, matchId, unityVersion, endReason;
            public bool batchMode;
            public bool nativeJoin;
            public bool hubReturned;
            public string forfeitReason;
            public bool laneReuseAfterRematch;
            public int nativeReady;
            public int slot = -1, winner = -1, inputsSent;
            public int laneResets, activeAfterReset;
            public string tournamentId;
            public int firstScore, secondScore;
            public long joinEpoch;
            public Snapshot finalSnapshot;
            public List<string> phases = new List<string>();
            public List<Snapshot> snapshots = new List<Snapshot>();
            public List<Snapshot> roundFinals = new List<Snapshot>();
            public List<string> tournamentStages = new List<string>();
        }

        [Serializable]
        private sealed class Snapshot
        {
            public long sequence, serverTick, sessionEpoch, confirmedInputSequence;
            public int localSimulationTick;
            public int spawned, removed, projectiles, baseHits, living, firstUnits, secondUnits, presentationObjects;
            public string laneSignature;
            public string stateHash, roomState, phase, matchId;
            public bool peerConnected;
            public int remainingTicks, cueCount;
            public Player[] players;
        }

        [Serializable]
        private sealed class Player
        {
            public string playerId;
            public int slot, health, posture, arrows;
            public double positionX, positionY;
            public bool alive, ready;
            public string[] backpack;
        }
    }
}
