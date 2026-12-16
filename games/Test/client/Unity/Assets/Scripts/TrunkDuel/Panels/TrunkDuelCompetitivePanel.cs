using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Test.Application.TrunkDuel;
using UnityEngine;
using UnityEngine.UI;

namespace Test.Client.TrunkDuel
{
    internal sealed class TrunkDuelCompetitivePanel
    {
        private readonly TrunkDuelView host;

        internal TrunkDuelCompetitivePanel(TrunkDuelView host) => this.host = host;

        internal void AddProfileSummary(DuelProfile current)
        {
            var state = current.Competitive;
            if (state == null) return;

            var section = TrunkDuelUiWidgets.AddRect(host.ProgressionRows, "M001 Competitive Summary");
            section.gameObject.AddComponent<LayoutElement>().preferredHeight = 68;
            var layout = section.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            TrunkDuelUiWidgets.AddText(section, "M001 Competitive Stats", FormatStats(state), 24);
            var rank = TrunkDuelUiWidgets.AddText(section, "M001 Competitive Rank", "Loading rank…", 22);
            TrunkDuelUiWidgets.AddText(section, "M001 Competitive Task Summary",
                $"Season tasks  |  Matches {FormatTaskProgress(state.CompletedMatches, DuelCompetitiveRules.MatchTaskTarget, state.MatchesTaskClaimed)}" +
                $"  |  Wins {FormatTaskProgress(state.WinTaskProgress, DuelCompetitiveRules.WinTaskTarget, state.WinTaskClaimed)}", 22);
            _ = ReadProfileRankAsync(current, rank, host.ProgressionVersion, host.OnlineLifetimeToken);
        }

        internal void ShowTasks(string notice = null)
        {
            var profile = host.CurrentProfile;
            var state = profile.Competitive;
            host.OpenProgressionPage($"Season {state.SeasonId} tasks  |  {profile.Gold} gold  |  {profile.Shards} shards");
            TrunkDuelUiWidgets.AddText(host.ProgressionRows, "M001 Season Task Stats", FormatStats(state), 32);
            if (state.PreviousSeason is { } previous)
                TrunkDuelUiWidgets.AddText(host.ProgressionRows, "M001 Previous Season",
                    $"Previous season {previous.SeasonId}  |  Rating {previous.Rating}  |  {FormatRecord(previous.Wins, previous.Losses, previous.Draws)}", 36);
            AddSeasonTask("M001 Season Match Task", "Complete matches", DuelCompetitiveTask.CompleteThreeMatches,
                state.CompletedMatches, DuelCompetitiveRules.MatchTaskTarget, $"{DuelCompetitiveRules.MatchTaskGold} gold", state.MatchesTaskClaimed);
            AddSeasonTask("M001 Season Win Task", "Win a match", DuelCompetitiveTask.WinOneMatch,
                state.WinTaskProgress, DuelCompetitiveRules.WinTaskTarget, $"{DuelCompetitiveRules.WinTaskShards} shards", state.WinTaskClaimed);
            if (!string.IsNullOrEmpty(notice))
                TrunkDuelUiWidgets.AddText(host.ProgressionRows, "M001 Season Task Notice", notice, 42);
            var back = TrunkDuelUiWidgets.AddButton(host.ProgressionRows, "M001 Competitive Back", "Back to profile", host.ShowProfilePage);
            host.FocusControl(back.gameObject);
        }

        internal Task OpenLeaderboardAsync() => host.RunProgressionOperationAsync(async () =>
        {
            string name = host.CurrentProfile.Name;
            host.OpenProgressionPage("Loading leaderboard…");
            int view = host.ProgressionVersion;
            try
            {
                var leaderboard = await host.OnlineClient.LeaderboardAsync(name, host.OnlineLifetimeToken);
                if (host.IsProgressionPage(view)) ShowLeaderboard(name, leaderboard);
            }
            catch (DuelOnlineException)
            {
                if (!host.IsProgressionPage(view)) return;
                host.OpenProgressionPage("Leaderboard unavailable");
                TrunkDuelUiWidgets.AddText(host.ProgressionRows, "M001 Leaderboard Error", "Could not load rankings from the local server.", 42);
                TrunkDuelUiWidgets.AddButton(host.ProgressionRows, "M001 Leaderboard Retry", "Retry", () => _ = OpenLeaderboardAsync());
                TrunkDuelUiWidgets.AddButton(host.ProgressionRows, "M001 Competitive Back", "Back to profile", host.ShowProfilePage);
            }
        });

        internal static string FormatMatchResult(DuelOnlineState state, bool isQueuedRoom, bool connectionInterrupted)
        {
            if (!isQueuedRoom || state?.Match.Phase != DuelPhase.Finished) return "";
            if (state.Match.ForfeitedSeat >= 0) return "Rating unchanged";
            if (state.AutoSettlement == DuelAutoSettlement.Saved && state.Competitive is { } result)
            {
                int difference = result.RatingAfter - result.RatingBefore;
                return $"Rating {result.RatingBefore} to {result.RatingAfter} ({difference:+0;-0;0})";
            }

            if (connectionInterrupted) return "Rating confirmation unavailable. Reconnecting…";
            if (state.CompetitiveSaveRetrying) return "Could not save the competitive result. Retrying…";
            return "Saving competitive result…";
        }

        internal static string FormatMatchProgress(DuelOnlineState state, bool isQueuedRoom)
        {
            if (!isQueuedRoom || state?.AutoSettlement != DuelAutoSettlement.Saved || state.Competitive == null) return "";

            var result = state.Competitive;
            return $"Season {result.SeasonId}  |  Matches {Math.Min(result.CompletedMatches, DuelCompetitiveRules.MatchTaskTarget)} / {DuelCompetitiveRules.MatchTaskTarget}" +
                $"  |  Wins {Math.Min(result.Wins, DuelCompetitiveRules.WinTaskTarget)} / {DuelCompetitiveRules.WinTaskTarget}";
        }

        private async Task ReadProfileRankAsync(DuelProfile current, Text label, int view, CancellationToken token)
        {
            try
            {
                var standings = await host.OnlineClient.LeaderboardAsync(current.Name, token);
                if (host.IsProgressionPage(view))
                    label.text = standings.Season.Id != current.Competitive.SeasonId ? "New season available. Reload profile." :
                        standings.QueryRank is int rank ? $"Rank #{rank}" : "Unranked";
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (DuelOnlineException)
            {
                if (host.IsProgressionPage(view)) label.text = "Rank unavailable. Open Leaderboard to retry.";
            }
        }

        private void AddSeasonTask(string name, string objective, DuelCompetitiveTask task, int progress, int target,
            string reward, bool claimed)
        {
            string status = claimed ? "Claimed" : progress >= target ? "Claim" : "In progress";
            TrunkDuelUiWidgets.AddButton(host.ProgressionRows, name, $"{objective}  |  {Math.Min(progress, target)} / {target}  |  {reward}  |  {status}",
                () => _ = ClaimSeasonTaskAsync(task)).interactable = !claimed && progress >= target;
        }

        private Task ClaimSeasonTaskAsync(DuelCompetitiveTask task) => host.RunProgressionOperationAsync(async () =>
        {
            string name = host.CurrentProfile.Name;
            int seasonId = host.CurrentProfile.Competitive.SeasonId;
            int view = host.ProgressionVersion;
            CancellationToken token = host.OnlineLifetimeToken;
            DuelProfile updated;
            string notice;
            try
            {
                updated = await host.OnlineClient.ClaimSeasonTaskAsync(name, task, seasonId, token);
                notice = "Season reward claimed.";
            }
            catch (DuelOnlineException error) when (error.StatusCode == HttpStatusCode.Conflict)
            {
                updated = await host.OnlineClient.ProfileAsync(name, token);
                notice = updated.Competitive.SeasonId != seasonId ? "The season ended. Showing the new season's tasks." :
                    "The task state changed. Check your current progress.";
            }

            if (!host.IsMounted || host.CurrentProfile.Name != name) return;
            host.SetProfileSnapshot(updated);
            if (host.IsProgressionPage(view)) ShowTasks(notice);
        });

        private void ShowLeaderboard(string name, DuelCompetitiveLeaderboard leaderboard)
        {
            host.OpenProgressionPage($"Season {leaderboard.Season.Id} leaderboard");
            TrunkDuelUiWidgets.AddText(host.ProgressionRows, "M001 Leaderboard Season",
                $"{leaderboard.Season.Start.UtcDateTime:yyyy-MM-dd} to {leaderboard.Season.End.UtcDateTime:yyyy-MM-dd} UTC", 24);
            TrunkDuelUiWidgets.AddText(host.ProgressionRows, "M001 Leaderboard Own Rank", leaderboard.QueryRank is int rank
                ? $"Your rank: #{rank}" : "Unranked this season", 30);
            if (leaderboard.Entries.Count == 0)
            {
                TrunkDuelUiWidgets.AddText(host.ProgressionRows, "M001 Leaderboard Empty", "No ranked players this season.", 42);
            }
            else
            {
                var rows = AddLeaderboardScroll(leaderboard.Entries.Count);
                foreach (var entry in leaderboard.Entries)
                {
                    var row = TrunkDuelUiWidgets.AddText(rows, $"M001 Leaderboard Row {entry.Rank}",
                        $"#{entry.Rank}  {entry.Name}  |  {entry.Rating} rating  |  {FormatRecord(entry.Wins, entry.Losses, entry.Draws)}", 29);
                    row.fontSize = 17;
                    if (string.Equals(name, entry.Name, StringComparison.OrdinalIgnoreCase))
                        row.color = new Color32(167, 226, 155, 255);
                }
            }

            var back = TrunkDuelUiWidgets.AddButton(host.ProgressionRows, "M001 Competitive Back", "Back to profile", host.ShowProfilePage);
            host.FocusControl(back.gameObject);
        }

        private RectTransform AddLeaderboardScroll(int rowCount)
        {
            var frame = TrunkDuelUiWidgets.AddRect(host.ProgressionRows, "M001 Leaderboard Scroll");
            frame.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1;
            frame.gameObject.AddComponent<Image>().color = new Color32(37, 68, 54, 255);
            var scroll = frame.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 27;

            var viewport = TrunkDuelUiWidgets.AddRect(frame, "Viewport");
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(4, 4);
            viewport.offsetMax = new Vector2(-22, -4);
            viewport.gameObject.AddComponent<RectMask2D>();
            scroll.viewport = viewport;

            var content = TrunkDuelUiWidgets.AddRect(viewport, "Ranked players");
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(.5f, 1);
            content.sizeDelta = new Vector2(0, rowCount * 29);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            scroll.content = content;

            var track = TrunkDuelUiWidgets.AddRect(frame, "M001 Leaderboard Scrollbar");
            track.anchorMin = new Vector2(1, 0);
            track.anchorMax = Vector2.one;
            track.offsetMin = new Vector2(-18, 4);
            track.offsetMax = new Vector2(-4, -4);
            track.gameObject.AddComponent<Image>().color = new Color32(24, 46, 38, 255);
            var slidingArea = TrunkDuelUiWidgets.AddRect(track, "Sliding Area");
            slidingArea.anchorMin = Vector2.zero;
            slidingArea.anchorMax = Vector2.one;
            slidingArea.offsetMin = Vector2.zero;
            slidingArea.offsetMax = Vector2.zero;
            var handle = TrunkDuelUiWidgets.AddRect(slidingArea, "Handle");
            handle.offsetMin = Vector2.zero;
            handle.offsetMax = Vector2.zero;
            var handleImage = handle.gameObject.AddComponent<Image>();
            handleImage.color = new Color32(118, 168, 136, 255);
            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.targetGraphic = handleImage;
            scrollbar.handleRect = handle;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.value = 1;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            return content;
        }

        private static string FormatStats(DuelCompetitiveState state) =>
            $"Season {state.SeasonId}  |  Rating {state.Rating}  |  {FormatRecord(state.Wins, state.Losses, state.Draws)}";

        private static string FormatTaskProgress(int value, int target, bool claimed) =>
            claimed ? "claimed" : $"{Math.Min(value, target)} / {target}";

        private static string FormatRecord(int wins, int losses, int draws) =>
            $"{wins} W / {losses} L / {draws} D";
    }
}
