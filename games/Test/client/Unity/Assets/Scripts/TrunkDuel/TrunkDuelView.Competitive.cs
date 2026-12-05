using System;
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
        private RectTransform AddProfileButtonRow(string name)
        {
            var row = AddRect(progressionRows, name);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 40;
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 7;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            return row;
        }

        private void AddCompetitiveProfileSummary(DuelProfile current)
        {
            var state = current.Competitive;
            if (state == null) return;

            var section = AddRect(progressionRows, "M001 Competitive Summary");
            section.gameObject.AddComponent<LayoutElement>().preferredHeight = 68;
            var layout = section.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            AddText(section, "M001 Competitive Stats", CompetitiveStats(state), 24);
            var rank = AddText(section, "M001 Competitive Rank", "Loading rank…", 22);
            AddText(section, "M001 Competitive Task Summary",
                $"Season tasks  |  Matches {TaskProgress(state.CompletedMatches, DuelCompetitiveRules.MatchTaskTarget, state.MatchesTaskClaimed)}" +
                $"  |  Wins {TaskProgress(state.WinTaskProgress, DuelCompetitiveRules.WinTaskTarget, state.WinTaskClaimed)}", 22);
            _ = ReadProfileRankAsync(current, rank, progressionVersion, OnlineLifetimeToken);
        }

        private async Task ReadProfileRankAsync(DuelProfile current, Text label, int view, CancellationToken token)
        {
            try
            {
                var standings = await OnlineClient.LeaderboardAsync(current.Name, token);
                if (mounted && ProgressionOpen && progressionVersion == view)
                    label.text = standings.Season.Id != current.Competitive.SeasonId ? "New season available. Reload profile." :
                        standings.QueryRank is int rank ? $"Rank #{rank}" : "Unranked";
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (DuelOnlineException)
            {
                if (mounted && ProgressionOpen && progressionVersion == view) label.text = "Rank unavailable. Open Leaderboard to retry.";
            }
        }

        private void RenderCompetitiveTasks() => RenderCompetitiveTasks(null);

        private void RenderCompetitiveTasks(string notice)
        {
            var state = profile.Competitive;
            OpenProgression($"Season {state.SeasonId} tasks  |  {profile.Gold} gold  |  {profile.Shards} shards");
            AddText(progressionRows, "M001 Season Task Stats", CompetitiveStats(state), 32);
            if (state.PreviousSeason is { } previous)
                AddText(progressionRows, "M001 Previous Season",
                    $"Previous season {previous.SeasonId}  |  Rating {previous.Rating}  |  {Record(previous.Wins, previous.Losses, previous.Draws)}", 36);
            AddSeasonTask("M001 Season Match Task", "Complete matches", DuelCompetitiveTask.CompleteThreeMatches,
                state.CompletedMatches, DuelCompetitiveRules.MatchTaskTarget, $"{DuelCompetitiveRules.MatchTaskGold} gold", state.MatchesTaskClaimed);
            AddSeasonTask("M001 Season Win Task", "Win a match", DuelCompetitiveTask.WinOneMatch,
                state.WinTaskProgress, DuelCompetitiveRules.WinTaskTarget, $"{DuelCompetitiveRules.WinTaskShards} shards", state.WinTaskClaimed);
            if (!string.IsNullOrEmpty(notice)) AddText(progressionRows, "M001 Season Task Notice", notice, 42);
            var back = AddButton(progressionRows, "M001 Competitive Back", "Back to profile", RenderProfile);
            input.SetSelectedGameObject(back.gameObject);
        }

        private void AddSeasonTask(string name, string objective, DuelCompetitiveTask task, int progress, int target,
            string reward, bool claimed)
        {
            string status = claimed ? "Claimed" : progress >= target ? "Claim" : "In progress";
            AddButton(progressionRows, name, $"{objective}  |  {Math.Min(progress, target)} / {target}  |  {reward}  |  {status}",
                () => _ = ClaimSeasonTaskAsync(task)).interactable = !claimed && progress >= target;
        }

        private Task ClaimSeasonTaskAsync(DuelCompetitiveTask task) => RunProgressionAsync(async () =>
        {
            string name = profile.Name;
            int seasonId = profile.Competitive.SeasonId;
            int view = progressionVersion;
            CancellationToken token = OnlineLifetimeToken;
            DuelProfile updated;
            string notice;
            try
            {
                updated = await OnlineClient.ClaimSeasonTaskAsync(name, task, seasonId, token);
                notice = "Season reward claimed.";
            }
            catch (DuelOnlineException error) when (error.StatusCode == HttpStatusCode.Conflict)
            {
                updated = await OnlineClient.ProfileAsync(name, token);
                notice = updated.Competitive.SeasonId != seasonId ? "The season ended. Showing the new season's tasks." :
                    "The task state changed. Check your current progress.";
            }

            if (!mounted || profile.Name != name) return;
            SetDuelProfile(updated);
            if (ProgressionOpen && progressionVersion == view) RenderCompetitiveTasks(notice);
        });

        private Task OpenCompetitiveLeaderboardAsync() => RunProgressionAsync(async () =>
        {
            string name = profile.Name;
            OpenProgression("Loading leaderboard…");
            int view = progressionVersion;
            try
            {
                var leaderboard = await OnlineClient.LeaderboardAsync(name, OnlineLifetimeToken);
                if (mounted && ProgressionOpen && progressionVersion == view) RenderCompetitiveLeaderboard(name, leaderboard);
            }
            catch (DuelOnlineException)
            {
                if (!mounted || !ProgressionOpen || progressionVersion != view) return;
                OpenProgression("Leaderboard unavailable");
                AddText(progressionRows, "M001 Leaderboard Error", "Could not load rankings from the local server.", 42);
                AddButton(progressionRows, "M001 Leaderboard Retry", "Retry", () => _ = OpenCompetitiveLeaderboardAsync());
                AddButton(progressionRows, "M001 Competitive Back", "Back to profile", RenderProfile);
            }
        });

        private void RenderCompetitiveLeaderboard(string name, DuelCompetitiveLeaderboard leaderboard)
        {
            OpenProgression($"Season {leaderboard.Season.Id} leaderboard");
            AddText(progressionRows, "M001 Leaderboard Season",
                $"{leaderboard.Season.Start.UtcDateTime:yyyy-MM-dd} to {leaderboard.Season.End.UtcDateTime:yyyy-MM-dd} UTC", 24);
            AddText(progressionRows, "M001 Leaderboard Own Rank", leaderboard.QueryRank is int rank
                ? $"Your rank: #{rank}" : "Unranked this season", 30);
            if (leaderboard.Entries.Count == 0)
            {
                AddText(progressionRows, "M001 Leaderboard Empty", "No ranked players this season.", 42);
            }
            else
            {
                var rows = AddLeaderboardScroll(leaderboard.Entries.Count);
                foreach (var entry in leaderboard.Entries)
                {
                    var row = AddText(rows, $"M001 Leaderboard Row {entry.Rank}",
                        $"#{entry.Rank}  {entry.Name}  |  {entry.Rating} rating  |  {Record(entry.Wins, entry.Losses, entry.Draws)}", 29);
                    row.fontSize = 17;
                    if (string.Equals(name, entry.Name, StringComparison.OrdinalIgnoreCase))
                        row.color = new Color32(167, 226, 155, 255);
                }
            }

            var back = AddButton(progressionRows, "M001 Competitive Back", "Back to profile", RenderProfile);
            input.SetSelectedGameObject(back.gameObject);
        }

        private RectTransform AddLeaderboardScroll(int rowCount)
        {
            var frame = AddRect(progressionRows, "M001 Leaderboard Scroll");
            frame.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1;
            frame.gameObject.AddComponent<Image>().color = new Color32(37, 68, 54, 255);
            var scroll = frame.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 27;

            var viewport = AddRect(frame, "Viewport");
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(4, 4);
            viewport.offsetMax = new Vector2(-22, -4);
            viewport.gameObject.AddComponent<RectMask2D>();
            scroll.viewport = viewport;

            var content = AddRect(viewport, "Ranked players");
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(.5f, 1);
            content.sizeDelta = new Vector2(0, rowCount * 29);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            scroll.content = content;

            var track = AddRect(frame, "M001 Leaderboard Scrollbar");
            track.anchorMin = new Vector2(1, 0);
            track.anchorMax = Vector2.one;
            track.offsetMin = new Vector2(-18, 4);
            track.offsetMax = new Vector2(-4, -4);
            track.gameObject.AddComponent<Image>().color = new Color32(24, 46, 38, 255);
            var slidingArea = AddRect(track, "Sliding Area");
            slidingArea.anchorMin = Vector2.zero;
            slidingArea.anchorMax = Vector2.one;
            slidingArea.offsetMin = Vector2.zero;
            slidingArea.offsetMax = Vector2.zero;
            var handle = AddRect(slidingArea, "Handle");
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

        private string CompetitiveResultText(DuelOnlineState state)
        {
            if (!isQueuedRoom || state?.Match.Phase != DuelPhase.Finished) return "";
            if (state.Match.ForfeitedSeat >= 0) return "Rating unchanged";
            if (state.AutoSettlement == DuelAutoSettlement.Saved && state.Competitive is { } result)
            {
                int difference = result.RatingAfter - result.RatingBefore;
                return $"Rating {result.RatingBefore} to {result.RatingAfter} ({difference:+0;-0;0})";
            }

            if (OnlineConnectionInterrupted) return "Rating confirmation unavailable. Reconnecting…";
            if (state.CompetitiveSaveRetrying) return "Could not save the competitive result. Retrying…";
            return "Saving competitive result…";
        }

        private string CompetitiveResultProgress(DuelOnlineState state)
        {
            if (!isQueuedRoom || state?.AutoSettlement != DuelAutoSettlement.Saved || state.Competitive == null) return "";

            var result = state.Competitive;
            return $"Season {result.SeasonId}  |  Matches {Math.Min(result.CompletedMatches, DuelCompetitiveRules.MatchTaskTarget)} / {DuelCompetitiveRules.MatchTaskTarget}" +
                $"  |  Wins {Math.Min(result.Wins, DuelCompetitiveRules.WinTaskTarget)} / {DuelCompetitiveRules.WinTaskTarget}";
        }

        private static string CompetitiveStats(DuelCompetitiveState state) =>
            $"Season {state.SeasonId}  |  Rating {state.Rating}  |  {Record(state.Wins, state.Losses, state.Draws)}";

        private static string TaskProgress(int value, int target, bool claimed) => claimed ? "claimed" : $"{Math.Min(value, target)} / {target}";

        private static string Record(int wins, int losses, int draws) => $"{wins} W / {losses} L / {draws} D";
    }
}
