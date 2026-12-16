using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Test.Application.TrunkDuel;
using UnityEngine;
using UnityEngine.UI;

namespace Test.Client.TrunkDuel
{
    public sealed partial class TrunkDuelView
    {
        private const float MatchmakingPollInterval = .4f;
        private const int MatchHistoryPageSize = 4;
        private Button matchmakingButton;
        private Guid matchmakingTicket;
        private float nextMatchmakingPoll;
        private Task matchmakingPoll = Task.CompletedTask;
        private Task matchmakingCleanup = Task.CompletedTask;
        private Task automaticProfileRefresh = Task.CompletedTask;
        private string queueProfileName;
        private string refreshedRoom;
        private bool isQueuedRoom;

        private bool MatchmakingActive => matchmakingTicket != Guid.Empty;

        internal void OpenMatchmaking(string rememberedProfile = null)
        {
            if (!mounted || progressionBusy || OnlineState != null || onlineBusy || MatchmakingActive || !matchmakingCleanup.IsCompleted)
                return;

            if (profile != null)
            {
                BeginMatchmaking(profile.Name);
                return;
            }

            RenderMatchmakingEntry(rememberedProfile);
            if (DuelProfileStore.IsValidName(rememberedProfile)) _ = LoadMatchmakingProfileAsync(rememberedProfile);
        }

        private void RenderMatchmakingEntry(string name, string status = "Choose a local profile to find a match")
        {
            OpenProgression(status);
            var nameField = AddInput(progressionRows, name ?? "");
            AddButton(progressionRows, "M001 Start Matchmaking", "Find Match", () =>
                _ = LoadMatchmakingProfileAsync(nameField.text.Trim()));
            input.SetSelectedGameObject(nameField.gameObject);
        }

        private Task LoadMatchmakingProfileAsync(string name) => RunProgressionAsync(async () =>
        {
            if (!DuelProfileStore.IsValidName(name))
            {
                progressionStatus.text = "Use 1–24 letters, numbers, underscores or hyphens. Start with a letter or number.";
                return;
            }

            int view = progressionVersion;
            progressionStatus.text = "Loading local profile…";
            var loaded = await OnlineClient.ProfileAsync(name, OnlineLifetimeToken);
            if (!mounted || !ProgressionOpen || progressionVersion != view) return;
            SetDuelProfile(loaded);
            BeginMatchmaking(loaded.Name);
        });

        private void BeginMatchmaking(string name)
        {
            matchmakingTicket = Guid.NewGuid();
            queueProfileName = name;
            nextMatchmakingPoll = 0;
            OpenProgression($"Finding a match  |  {name}");
            closeProgressionButton.gameObject.SetActive(false);
            var cancel = AddButton(progressionRows, "M001 Cancel Matchmaking", "Cancel matchmaking", RequestCancelMatchmaking);
            input.SetSelectedGameObject(cancel.gameObject);
            PollMatchmaking();
        }

        private void RenderMatchmakingControls()
        {
            if (matchmakingButton == null) return;
            matchmakingButton.gameObject.SetActive(OnlineState == null && !MatchmakingActive);
            matchmakingButton.interactable = !onlineBusy && matchmakingCleanup.IsCompleted;
        }

        private void PollMatchmaking()
        {
            if (!mounted || !MatchmakingActive || !matchmakingPoll.IsCompleted || Time.realtimeSinceStartup < nextMatchmakingPoll) return;
            matchmakingPoll = ReadMatchmakingAsync(matchmakingTicket, queueProfileName, OnlineLifetimeToken);
        }

        private async Task ReadMatchmakingAsync(Guid ticket, string name, CancellationToken token)
        {
            try
            {
                var queued = await OnlineClient.QueueMatchAsync(name, ticket, token);
                if (!mounted || ticket != matchmakingTicket || token.IsCancellationRequested) return;
                if (queued.Match == null)
                {
                    progressionStatus.text = $"Waiting for another local player  |  {name}";
                    return;
                }

                matchmakingTicket = Guid.Empty;
                EnterOnlineMode(true);
                isQueuedRoom = true;
                OnlineSeatedProfileName = name;
                ApplyOnlineState(queued.Match);
                CloseProgression();
                input.SetSelectedGameObject(board.SummonButton.gameObject);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (DuelOnlineException error)
            {
                if (!mounted || ticket != matchmakingTicket) return;
                if (error.StatusCode == 0 || error.StatusCode == HttpStatusCode.ServiceUnavailable)
                {
                    progressionStatus.text = "Waiting for the local M001 server…";
                    return;
                }

                matchmakingTicket = Guid.Empty;
                string status = error.StatusCode == HttpStatusCode.Conflict
                    ? "This profile is already using local matchmaking."
                    : error.Message;
                RenderMatchmakingEntry(name, status);
            }
            finally
            {
                nextMatchmakingPoll = Time.realtimeSinceStartup + MatchmakingPollInterval;
            }
        }

        private void RequestCancelMatchmaking()
        {
            if (!MatchmakingActive) return;
            Guid ticket = matchmakingTicket;
            matchmakingTicket = Guid.Empty;
            OpenProgression("Cancelling matchmaking…");
            closeProgressionButton.gameObject.SetActive(false);
            matchmakingCleanup = CancelMatchmakingAsync(ticket, matchmakingPoll, showResult: true);
        }

        private async Task CancelMatchmakingAsync(Guid ticket, Task pendingPoll, bool showResult)
        {
            await pendingPoll;
            try
            {
                await OnlineClient.CancelMatchAsync(ticket);
            }
            catch (DuelOnlineException error)
            {
                if (showResult && mounted && error.StatusCode != HttpStatusCode.NotFound)
                {
                    RenderMatchmakingEntry(queueProfileName, "The local server did not confirm cancellation.");
                    return;
                }
            }

            if (showResult && mounted) CloseProgression();
        }

        private async Task StopMatchmakingAsync()
        {
            Guid ticket = matchmakingTicket;
            matchmakingTicket = Guid.Empty;
            if (ticket != Guid.Empty) await CancelMatchmakingAsync(ticket, matchmakingPoll, showResult: false);
            await matchmakingCleanup;
        }

        private void SetDuelProfile(DuelProfile loaded)
        {
            profile = loaded;
            rememberDuelProfile?.Invoke(loaded.Name);
        }

        private void RefreshAutomaticallySettledProfile()
        {
            var state = OnlineState;
            if (state?.AutoSettlement != DuelAutoSettlement.Saved || state.RoomCode == refreshedRoom || profile == null ||
                !string.Equals(profile.Name, OnlineSeatedProfileName, StringComparison.OrdinalIgnoreCase) ||
                progressionBusy || !automaticProfileRefresh.IsCompleted) return;

            automaticProfileRefresh = ReloadAfterSettlementAsync(state.RoomCode, profile.Name, OnlineLifetimeToken);
        }

        private async Task ReloadAfterSettlementAsync(string room, string name, CancellationToken token)
        {
            try
            {
                var updated = await OnlineClient.ProfileAsync(name, token);
                if (!mounted || progressionBusy || OnlineState?.RoomCode != room || profile?.Name != name) return;
                refreshedRoom = room;
                SetDuelProfile(updated);
                if (showingProfile) RenderProfile();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (DuelOnlineException) { }
        }

        private Task OpenMatchHistoryAsync() => RunProgressionAsync(async () =>
        {
            string name = profile.Name;
            OpenProgression("Loading match history…");
            int view = progressionVersion;
            var history = await OnlineClient.HistoryAsync(name, OnlineLifetimeToken);
            if (mounted && ProgressionOpen && progressionVersion == view) RenderMatchHistory(name, history.Matches, 0);
        });

        private void RenderMatchHistory(string name, IReadOnlyList<DuelMatchHistoryEntry> matches, int offset)
        {
            OpenProgression($"Match history  |  {name}");
            if (matches.Count == 0) AddText(progressionRows, "M001 Empty Match History", "No completed matches yet.", 40);
            int end = Math.Min(offset + MatchHistoryPageSize, matches.Count);
            for (int index = offset; index < end; ++index)
            {
                var entry = matches[index];
                string result = entry.Outcome switch
                {
                    DuelProfileOutcome.Win => "Victory",
                    DuelProfileOutcome.Loss => "Defeat",
                    _ => "Draw"
                };
                string opponent = string.IsNullOrEmpty(entry.Opponent) ? "" : $"  |  vs {entry.Opponent}";
                string date = entry.CompletedAt?.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);
                string caption = $"{result}{opponent}  |  +{entry.Gold} gold  +{entry.Shards} shards";
                if (date != null) caption += "\n" + date;
                var row = AddProfileButtonRow("M001 History Row " + index);
                row.GetComponent<LayoutElement>().preferredHeight = 44;
                AddText(row, "M001 Match History Entry " + index, caption, 44).GetComponent<LayoutElement>().flexibleWidth = 4;
                AddButton(row, "M001 Watch Replay " + index, "Replay",
                    () => replayPanel.Begin(name, entry, () => RenderMatchHistory(name, matches, offset)))
                    .GetComponent<LayoutElement>().flexibleWidth = 1;
            }

            if (offset > 0) AddButton(progressionRows, "M001 Newer Matches", "Newer matches",
                () => RenderMatchHistory(name, matches, offset - MatchHistoryPageSize));
            if (end < matches.Count) AddButton(progressionRows, "M001 Older Matches", "Older matches",
                () => RenderMatchHistory(name, matches, end));
            var back = AddButton(progressionRows, "M001 Match History Back", "Back to profile", RenderProfile);
            input.SetSelectedGameObject(back.gameObject);
        }
    }
}
