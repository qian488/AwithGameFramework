using System;
using System.Globalization;
using System.Net;
using System.Threading.Tasks;
using Test.Application.Activities;
using Test.Application.TrunkDuel;
using UnityEngine;
using UnityEngine.UI;

namespace Test.Client.TrunkDuel
{
    public sealed partial class TrunkDuelView
    {
        private Task OpenActivitiesAsync(string name) => RunProgressionAsync(async () =>
        {
            OpenProgression("Loading activities…");
            int view = progressionVersion;
            await ReadActivitiesAsync(name, view);
        });

        private async Task ReadActivitiesAsync(string name, int view, string notice = null)
        {
            try
            {
                var overview = await OnlineClient.ActivitiesAsync(name, OnlineLifetimeToken);
                ShowActivities(name, view, overview, notice);
            }
            catch (DuelOnlineException)
            {
                if (!IsActivityPage(name, view)) return;
                OpenProgression("Activities unavailable");
                AddText(progressionRows, "M001 Activity Notice", "Could not load activities from the local server.", 34);
                AddActivityNavigation(name);
            }
        }

        private Task ClaimActivityRewardAsync(string name, string activityId, string periodKey) => RunProgressionAsync(async () =>
        {
            int view = progressionVersion;
            try
            {
                var overview = await OnlineClient.ClaimActivityRewardAsync(name, activityId, periodKey, OnlineLifetimeToken);
                ShowActivities(name, view, overview, "Activity reward claimed.");
                if (mounted && profile?.Name == name)
                {
                    var updated = await OnlineClient.ProfileAsync(name, OnlineLifetimeToken);
                    if (mounted && profile?.Name == name) SetDuelProfile(updated);
                }
            }
            catch (DuelOnlineException error) when (error.StatusCode == HttpStatusCode.Conflict)
            {
                await ReadActivitiesAsync(name, view, "The activity changed. Check the current progress.");
            }
            catch (DuelOnlineException)
            {
                if (IsActivityPage(name, view))
                    progressionStatus.text = "Could not confirm the claim. Refresh to check its status.";
            }
        });

        private bool IsActivityPage(string name, int view) =>
            mounted && profile?.Name == name && ProgressionOpen && progressionVersion == view;

        private void ShowActivities(string name, int view, DuelActivityOverview overview, string notice)
        {
            if (!IsActivityPage(name, view)) return;

            OpenProgression($"Activities  |  {overview.Gold} gold  |  {overview.Shards} shards");
            var time = AddText(progressionRows, "M001 Activity Server Time", $"Server time {ActivityTime(overview.ServerTime)} UTC", 22);
            time.fontSize = 15;
            if (overview.Activities.Count == 0)
                AddText(progressionRows, "M001 Activity Empty", "No activities are configured.", 34);

            foreach (var activity in overview.Activities)
            {
                var card = AddRect(progressionRows, $"M001 Activity {activity.Id}");
                card.gameObject.AddComponent<LayoutElement>().preferredHeight = 130;
                card.gameObject.AddComponent<Image>().color = new Color32(36, 68, 52, 255);
                var layout = card.gameObject.AddComponent<VerticalLayoutGroup>();
                layout.padding = new RectOffset(12, 12, 7, 7);
                layout.spacing = 2;
                layout.childControlHeight = true;
                layout.childForceExpandHeight = false;

                string phase = activity.Phase switch
                {
                    DuelActivityPhase.Upcoming => "Upcoming",
                    DuelActivityPhase.Open => "Open",
                    DuelActivityPhase.ClaimOnly => "Claims only",
                    _ => "Closed"
                };
                AddText(card, $"M001 Activity Heading {activity.Id}", $"{activity.Title}  |  {phase}", 25);
                var details = AddText(card, $"M001 Activity Details {activity.Id}",
                    $"{activity.Description}  |  {activity.Progress} / {activity.Target}", 25);
                details.fontSize = 16;
                var schedule = AddText(card, $"M001 Activity Schedule {activity.Id}",
                    $"Progress {ActivityTime(activity.StartsAt)} – {ActivityTime(activity.EndsAt)}  |  Claim by {ActivityTime(activity.ClaimUntil)} UTC", 23);
                schedule.fontSize = 13;

                string claimStatus = activity.Claimed ? "Claimed" : activity.CanClaim ? "Claim reward" : "Reward locked";
                string reward = ActivityRewardText(activity.RewardGold, activity.RewardShards);
                var claim = AddButton(card, $"M001 Activity Claim {activity.Id}", $"{claimStatus}  |  {reward}",
                    () => _ = ClaimActivityRewardAsync(name, activity.Id, activity.PeriodKey));
                claim.GetComponent<LayoutElement>().preferredHeight = 34;
                claim.interactable = activity.CanClaim;
            }

            if (!string.IsNullOrEmpty(notice)) AddText(progressionRows, "M001 Activity Notice", notice, 27);
            AddActivityNavigation(name);
        }

        private void AddActivityNavigation(string name)
        {
            var actions = AddProfileButtonRow("M001 Activity Actions");
            var back = AddButton(actions, "M001 Activity Back", "Back to profile", () => _ = ReturnFromActivitiesAsync(name));
            AddButton(actions, "M001 Activity Refresh", "Refresh", () => _ = OpenActivitiesAsync(name));
            input.SetSelectedGameObject(back.gameObject);
        }

        private Task ReturnFromActivitiesAsync(string name) => RunProgressionAsync(async () =>
        {
            int view = progressionVersion;
            var updated = await OnlineClient.ProfileAsync(name, OnlineLifetimeToken);
            if (!IsActivityPage(name, view)) return;
            SetDuelProfile(updated);
            RenderProfile();
        });

        private static string ActivityTime(DateTimeOffset time) => time.ToUniversalTime()
            .ToString("MMM d HH:mm", CultureInfo.InvariantCulture);

        private static string ActivityRewardText(int gold, int shards)
        {
            if (gold == 0) return $"{shards} shards";
            if (shards == 0) return $"{gold} gold";
            return $"{gold} gold + {shards} shards";
        }
    }
}
