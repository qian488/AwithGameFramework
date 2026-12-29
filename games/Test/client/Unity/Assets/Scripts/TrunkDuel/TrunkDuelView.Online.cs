using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Gameplay.Diagnostics;
using Test.Application.TrunkDuel;
using Test.Client.Combat;
using Test.Domain.TrunkDuel;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Test.Client.TrunkDuel
{
    public sealed partial class TrunkDuelView
    {
        private const float PollInterval = .2f;
        private const float ReconnectInterval = .4f;
        private CancellationTokenSource onlineLifetime;
        private DuelOnlineClient onlineClient;
        private Task onlineOperation = Task.CompletedTask;
        private bool onlineBusy;
        private bool polling;
        private float nextPoll;
        private InputField roomCode;
        private Button onlineToggle, createRoom, joinRoom;
        private Button addEasyBot, addNormalBot, addHardBot;
        private string onlineMessage;
        private PendingCommand pending;

        internal bool OnlineActive { get; private set; }
        internal bool OnlineConnectionInterrupted { get; private set; }
        internal bool OnlineRoomEnded { get; private set; }
        internal DuelOnlineState OnlineState { get; private set; }
        internal string OnlineSeatedProfileName { get; private set; }
        internal DuelOnlineClient OnlineClient => onlineClient ??= CreateDuelOnlineClient();
        internal CancellationToken OnlineLifetimeToken => onlineLifetime.Token;

        private string OnlineProfileName
        {
            get
            {
                string name = null;
                GetOnlineProfile(ref name);
                return name;
            }
        }

        private bool CanPrepare => mounted && campaignOverlay?.IsOpen != true && (OnlineActive ?
            pending == null && (!onlineBusy || polling) && !OnlineConnectionInterrupted &&
            OnlineState is { Paused: false, Match: { Phase: DuelPhase.Preparing } } state &&
            !state.Match.Seats[state.Seat].Ready : Match.Phase == DuelPhase.Preparing);

        private IReadOnlyList<DuelPiece> PlayerCells => OnlineState is { } state ? state.Match.Seats[state.Seat].Cells : Match.Player.Cells;

        private void CreateOnlineControls(CancellationToken hostToken)
        {
            onlineLifetime = CancellationTokenSource.CreateLinkedTokenSource(hostToken);
            onlineToggle = board.AddSupplementalButton("Local Multiplayer", "Local Multiplayer", ToggleOnline);
            roomCode = board.AddRoomCode();
            createRoom = board.AddRoomButton("Create Room", 0, () => OpenRoom(join: false));
            joinRoom = board.AddRoomButton("Join Room", 1, () => OpenRoom(join: true));
            addEasyBot = board.AddRoomButton("Bot: Easy", 0, () => AddOnlineBot(PvpBotDifficulty.Easy));
            addNormalBot = board.AddRoomButton("Bot: Normal", 1, () => AddOnlineBot(PvpBotDifficulty.Normal));
            addHardBot = board.AddRoomButton("Bot: Hard", 2, () => AddOnlineBot(PvpBotDifficulty.Hard));
            RenderOnlineControls();
        }

        private void ToggleOnline()
        {
            if (!mounted || onlineBusy || MatchmakingActive || !matchmakingCleanup.IsCompleted) return;
            ResetDrag();
            feedback = "";
            if (OnlineActive && OnlineState != null)
            {
                RunOnline(async token =>
                {
                    var state = OnlineState;
                    await OnlineClient.LeaveAsync(state.RoomCode, state.SeatToken, token);
                    EnterOnlineMode(false);
                });
                return;
            }
            EnterOnlineMode(!OnlineActive);
            if (OnlineActive) input.SetSelectedGameObject(createRoom.gameObject);
        }

        private void EnterOnlineMode(bool active)
        {
            OnlineActive = active;
            OnlineState = null;
            selectedCell = -1;
            isQueuedRoom = false;
            OnlineSeatedProfileName = null;
            OnlineConnectionInterrupted = false;
            OnlineRoomEnded = false;
            pending = null;
            onlineMessage = null;
            OnlineChanged();
            Render();
        }

        private void OpenRoom(bool join)
        {
            if (!OnlineActive || onlineBusy || OnlineState != null || MatchmakingActive || !matchmakingCleanup.IsCompleted) return;
            string code = roomCode.text.Trim().ToUpperInvariant();
            if (join && code.Length == 0)
            {
                onlineMessage = "Enter the room code from the other client.";
                Render();
                return;
            }
            string profile = OnlineProfileName;
            RunOnline(async token =>
            {
                DuelOnlineState state;
                if (join)
                    state = profile == null ? await OnlineClient.JoinAsync(code, token) : await OnlineClient.JoinAsync(code, profile, token);
                else
                    state = profile == null ? await OnlineClient.CreateAsync(token) : await OnlineClient.CreateAsync(profile, token);
                roomCode.text = state.RoomCode;
                OnlineRoomEnded = false;
                OnlineSeatedProfileName = profile;
                ApplyOnlineState(state);
            });
        }

        internal void AddOnlineBot(PvpBotDifficulty difficulty)
        {
            if (!OnlineActive || onlineBusy || OnlineState == null ||
                OnlineState.Match.Phase != DuelPhase.WaitingForOpponent || isQueuedRoom)
                return;

            RunOnline(async token =>
            {
                var state = OnlineState;
                ApplyOnlineState(await OnlineClient.AddBotAsync(state.RoomCode, state.SeatToken, difficulty, token));
            });
        }

        private void SubmitOnline(string kind, int source = -1, int target = -1)
        {
            if (!CanPrepare) return;
            int? sellFocusVersion = kind == "sell" && input.currentSelectedGameObject == board.SellButton.gameObject
                ? progressionVersion : (int?)null;
            pending = new PendingCommand(OnlineState.Sequence + 1, kind, source, target, sellFocusVersion);
            if (polling) Render();
            else RunOnline(SendPendingAsync);
        }

        private async Task SendPendingAsync(CancellationToken token)
        {
            var state = OnlineState;
            var command = pending;
            var result = await OnlineClient.CommandAsync(state.RoomCode, state.SeatToken, command.Sequence, command.Kind,
                command.Source, command.Target, token);
            pending = null;
            ApplyOnlineState(result);
            if (!result.CommandAccepted) onlineMessage = "That action is unavailable in the current round.";
            else if (command.SellFocusVersion == progressionVersion && mounted && !ProgressionOpen && EventSystem.current == input &&
                result.Match.Phase == DuelPhase.Preparing && !result.Paused && !result.Match.Seats[result.Seat].Ready &&
                (input.currentSelectedGameObject == null || input.currentSelectedGameObject == board.SellButton.gameObject))
                input.SetSelectedGameObject(board.SummonButton.gameObject);
            else if (command.Kind == "blessing" && result.Match.Phase == DuelPhase.Preparing && mounted && !ProgressionOpen)
                input.SetSelectedGameObject(board.SummonButton.gameObject);
        }

        private void PollOnline()
        {
            if (!mounted || OnlineState == null || onlineBusy) return;
            if (Time.realtimeSinceStartup < nextPoll && (pending == null || OnlineConnectionInterrupted)) return;
            if (pending != null)
            {
                RunOnline(SendPendingAsync);
                return;
            }
            RunOnline(async token =>
            {
                var state = OnlineState;
                ApplyOnlineState(await OnlineClient.StateAsync(state.RoomCode, state.SeatToken, token));
            }, isPoll: true);
        }

        private void ApplyOnlineState(DuelOnlineState state)
        {
            bool clearedDrag = OnlineState == null || state.Match.Phase != OnlineState.Match.Phase || state.Paused;
            if (OnlineState == null || state.Match.Round != OnlineState.Match.Round) selectedCell = -1;
            OnlineState = state;
            OnlineConnectionInterrupted = false;
            onlineMessage = null;
            if (clearedDrag) ResetDrag();
            OnlineChanged();
        }

        private void RunOnline(Func<CancellationToken, Task> operation, bool isPoll = false)
        {
            onlineBusy = true;
            polling = isPoll;
            if (!isPoll) Render();
            onlineOperation = RunOnlineAsync(operation);
        }

        private async Task RunOnlineAsync(Func<CancellationToken, Task> operation)
        {
            var token = OnlineLifetimeToken;
            try
            {
                await operation(token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (DuelOnlineException error)
            {
                if (OnlineState != null && error.StatusCode == HttpStatusCode.NotFound)
                {
                    OnlineState = null;
                    OnlineSeatedProfileName = null;
                    OnlineConnectionInterrupted = false;
                    OnlineRoomEnded = true;
                    pending = null;
                    onlineMessage = isQueuedRoom ? "The room ended. Find another match." : "The room ended. Create or join a new room.";
                    isQueuedRoom = false;
                    selectedCell = -1;
                    ResetDrag();
                    OnlineChanged();
                }
                else if (OnlineState != null && error.StatusCode == HttpStatusCode.Conflict)
                {
                    pending = null;
                    OnlineConnectionInterrupted = true;
                    onlineMessage = "Refreshing the current room state.";
                }
                else if (OnlineState != null)
                {
                    if (!OnlineConnectionInterrupted) ResetDrag();
                    OnlineConnectionInterrupted = true;
                    onlineMessage = "Connection interrupted. Reconnecting to this room…";
                }
                else onlineMessage = error.StatusCode == HttpStatusCode.NotFound ? "Room code was not found." : error.Message;
            }
            catch (ArgumentOutOfRangeException)
            {
                onlineMessage = "The M001 server port must be between 1 and 65535.";
            }
            finally
            {
                onlineBusy = false;
                polling = false;
                nextPoll = Time.realtimeSinceStartup + (OnlineConnectionInterrupted ? ReconnectInterval : PollInterval);
                if (mounted) Render();
            }
        }

        private string FeedbackText()
        {
            if (!OnlineActive) return feedback;
            if (onlineMessage != null) return onlineMessage;
            var state = OnlineState;
            if (state == null) return "Start Test.Server, then create or join a local room.";
            if (state.Paused) return $"Room {state.RoomCode}  /  Waiting for the other client to reconnect.";
            if (state.Match.Phase == DuelPhase.WaitingForOpponent)
                return isQueuedRoom ? "Waiting for the matched player to connect…" : $"Room {state.RoomCode}  /  Share this code with the other client.";
            if (state.Match.Phase == DuelPhase.Preparing && state.Match.Seats[state.Seat].Ready) return "Ready. Waiting for the other player.";
            if (state.CompetitiveSaveRetrying && state.AutoSettlement != DuelAutoSettlement.Saved)
                return "The local server is retrying the result save.";
            if (state.AutoSettlement == DuelAutoSettlement.Pending) return "Saving the match result…";
            if (state.AutoSettlement == DuelAutoSettlement.Saved) return "Match result saved. View it in Profile.";
            if (isQueuedRoom && state.Match.Phase == DuelPhase.Finished && state.Match.ForfeitedSeat >= 0)
                return "Match ended by forfeit. Rewards require a completed match.";
            return feedback;
        }

        private void RenderOnlineControls()
        {
            if (onlineToggle == null) return;
            onlineToggle.interactable = !onlineBusy;
            onlineToggle.GetComponentInChildren<Text>().text = OnlineActive ? "Leave Multiplayer" : "Local Multiplayer";
            bool chooser = OnlineActive && OnlineState == null;
            bool waitingForBot = OnlineActive && OnlineState != null &&
                OnlineState.Match.Phase == DuelPhase.WaitingForOpponent && !isQueuedRoom;
            roomCode.gameObject.SetActive(chooser);
            roomCode.interactable = !onlineBusy;
            createRoom.gameObject.SetActive(chooser);
            createRoom.interactable = !onlineBusy;
            joinRoom.gameObject.SetActive(chooser);
            joinRoom.interactable = !onlineBusy;
            addEasyBot.gameObject.SetActive(waitingForBot);
            addEasyBot.interactable = !onlineBusy;
            addNormalBot.gameObject.SetActive(waitingForBot);
            addNormalBot.interactable = !onlineBusy;
            addHardBot.gameObject.SetActive(waitingForBot);
            addHardBot.interactable = !onlineBusy;
            RenderMatchmakingControls();
        }

        private async Task StopOnlineAsync()
        {
            if (onlineLifetime == null) return;
            onlineLifetime.Cancel();
            try
            {
                await StopMatchmakingAsync();
                await onlineOperation;
                var state = OnlineState;
                if (state != null && onlineClient != null)
                {
                    try { await onlineClient.LeaveAsync(state.RoomCode, state.SeatToken); }
                    catch (DuelOnlineException) { }
                }
            }
            finally
            {
                onlineLifetime.Dispose();
                onlineClient?.Dispose();
                onlineLifetime = null;
                onlineClient = null;
                OnlineState = null;
                OnlineSeatedProfileName = null;
            }
        }

        private static int ReadOnlinePort()
        {
            string value = RainPassCamp.Argument("-trunk-duel-port");
            if (value == null) return DuelOnlineClient.DefaultPort;
            return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int port) ? port : 0;
        }

        partial void OnlineChanged();
        partial void GetOnlineProfile(ref string name);

        private sealed class PendingCommand
        {
            internal PendingCommand(long sequence, string kind, int source, int target, int? sellFocusVersion)
            { Sequence = sequence; Kind = kind; Source = source; Target = target; SellFocusVersion = sellFocusVersion; }

            internal long Sequence { get; }
            internal string Kind { get; }
            internal int Source { get; }
            internal int Target { get; }
            internal int? SellFocusVersion { get; }
        }
    }
}
