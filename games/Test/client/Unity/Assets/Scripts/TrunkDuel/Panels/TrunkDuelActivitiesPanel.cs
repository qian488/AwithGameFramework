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
    internal sealed class TrunkDuelActivitiesPanel
    {
        private readonly TrunkDuelView host;

        internal TrunkDuelActivitiesPanel(TrunkDuelView host) => this.host = host;

        internal Task OpenAsync(string name) => host.RunProgressionOperationAsync(async () =>
        {
            host.OpenProgressionPage("Loading activities…");
            int view = host.ProgressionVersion;
            await ReadAsync(name, view);
        });

        private async Task ReadAsync(string name, int view, string notice = null)
        {
            try
            {
                var overview = await host.OnlineClient.ActivitiesAsync(name, host.OnlineLifetimeToken);
                Render(name, view, overview, notice);
            }
            catch (DuelOnlineException)
            {
                if (!host.IsProfileProgressionPage(name, view)) return;
                host.OpenProgressionPage("Activities unavailable");
                TrunkDuelUiWidgets.AddText(host.ProgressionRows, "M001 Activity Notice",
                    "Could not load activities from the local server.", 34);
                AddNavigation(name);
            }
        }

        private Task ClaimAsync(string name, string activityId, string periodKey) => host.RunProgressionOperationAsync(async () =>
        {
            int view = host.ProgressionVersion;
            try
            {
                var overview = await host.OnlineClient.ClaimActivityRewardAsync(name, activityId, periodKey, host.OnlineLifetimeToken);
                Render(name, view, overview, "Activity reward claimed.");
                if (host.IsMounted && host.CurrentProfile?.Name == name)
                {
                    var updated = await host.OnlineClient.ProfileAsync(name, host.OnlineLifetimeToken);
                    if (host.IsMounted && host.CurrentProfile?.Name == name) host.SetProfileSnapshot(updated);
                }
            }
            catch (DuelOnlineException error) when (error.StatusCode == HttpStatusCode.Conflict)
            {
                await ReadAsync(name, view, "The activity changed. Check the current progress.");
            }
            catch (DuelOnlineException)
            {
                if (host.IsProfileProgressionPage(name, view))
                    host.SetProgressionStatus("Could not confirm the claim. Refresh to check its status.");
            }
        });

        private void Render(string name, int view, DuelActivityOverview overview, string notice)
        {
            if (!host.IsProfileProgressionPage(name, view)) return;

            host.OpenProgressionPage($"Activities  |  {overview.Gold} gold  |  {overview.Shards} shards");
            var time = TrunkDuelUiWidgets.AddText(host.ProgressionRows, "M001 Activity Server Time",
                $"Server time {FormatUtc(overview.ServerTime)} UTC", 22);
            time.fontSize = 15;
            if (overview.Activities.Count == 0)
                TrunkDuelUiWidgets.AddText(host.ProgressionRows, "M001 Activity Empty", "No activities are configured.", 34);

            foreach (var activity in overview.Activities)
            {
                var card = TrunkDuelUiWidgets.AddRect(host.ProgressionRows, $"M001 Activity {activity.Id}");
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
                TrunkDuelUiWidgets.AddText(card, $"M001 Activity Heading {activity.Id}", $"{activity.Title}  |  {phase}", 25);
                var details = TrunkDuelUiWidgets.AddText(card, $"M001 Activity Details {activity.Id}",
                    $"{activity.Description}  |  {activity.Progress} / {activity.Target}", 25);
                details.fontSize = 16;
                var schedule = TrunkDuelUiWidgets.AddText(card, $"M001 Activity Schedule {activity.Id}",
                    $"Progress {FormatUtc(activity.StartsAt)} – {FormatUtc(activity.EndsAt)}  |  Claim by {FormatUtc(activity.ClaimUntil)} UTC", 23);
                schedule.fontSize = 13;

                string claimStatus = activity.Claimed ? "Claimed" : activity.CanClaim ? "Claim reward" : "Reward locked";
                string reward = TrunkDuelUiWidgets.FormatReward(activity.RewardGold, activity.RewardShards);
                var claim = TrunkDuelUiWidgets.AddButton(card, $"M001 Activity Claim {activity.Id}", $"{claimStatus}  |  {reward}",
                    () => _ = ClaimAsync(name, activity.Id, activity.PeriodKey));
                claim.GetComponent<LayoutElement>().preferredHeight = 34;
                claim.interactable = activity.CanClaim;
            }

            if (!string.IsNullOrEmpty(notice))
                TrunkDuelUiWidgets.AddText(host.ProgressionRows, "M001 Activity Notice", notice, 27);
            AddNavigation(name);
        }

        private void AddNavigation(string name)
        {
            var actions = host.CreateProfileButtonRow("M001 Activity Actions");
            var back = TrunkDuelUiWidgets.AddButton(actions, "M001 Activity Back", "Back to profile", () => _ = ReturnToProfileAsync(name));
            TrunkDuelUiWidgets.AddButton(actions, "M001 Activity Refresh", "Refresh", () => _ = OpenAsync(name));
            host.FocusControl(back.gameObject);
        }

        private Task ReturnToProfileAsync(string name) => host.RunProgressionOperationAsync(async () =>
        {
            int view = host.ProgressionVersion;
            var updated = await host.OnlineClient.ProfileAsync(name, host.OnlineLifetimeToken);
            if (!host.IsProfileProgressionPage(name, view)) return;
            host.SetProfileSnapshot(updated);
            host.ShowProfilePage();
        });

        private static string FormatUtc(DateTimeOffset time) => time.ToUniversalTime()
            .ToString("MMM d HH:mm", CultureInfo.InvariantCulture);
    }
}
