using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Test.Application.HeroCollection;
using Test.Application.TrunkDuel;
using UnityEngine;
using UnityEngine.UI;

namespace Test.Client.TrunkDuel
{
    internal sealed class TrunkDuelCollectionPanel
    {
        private readonly TrunkDuelView host;
        private HeroCollectionCatalog catalog;
        private string trialProfile;
        private string pendingTrialProfile;
        private DuelTrialResult pendingTrialResult;

        internal TrunkDuelCollectionPanel(TrunkDuelView host) => this.host = host;

        internal void SetCatalog(HeroCollectionCatalog value) => catalog = value;

        internal void RecordTrialProfile(string profileName) => trialProfile = profileName;

        internal async Task<bool> SyncTrialResultAsync(DuelTrialResult result)
        {
            string name = trialProfile;
            if (name == null || result.Stars == 0) return true;
            pendingTrialProfile = name;
            pendingTrialResult = result;
            try
            {
                await SyncPendingTrialAsync();
                return true;
            }
            catch (IOException)
            {
                return false;
            }
        }

        internal async Task SyncPendingTrialAsync()
        {
            if (pendingTrialResult == null || pendingTrialProfile != host.CurrentProfile?.Name) return;
            var updated = await host.OnlineClient.ReportCollectionTrialAsync(pendingTrialProfile, pendingTrialResult.TrialId,
                pendingTrialResult.Stars, host.OnlineLifetimeToken);
            if (!host.IsMounted) return;
            pendingTrialResult = null;
            pendingTrialProfile = null;
            host.SetProfileSnapshot(updated);
        }

        internal void AddProfileEntry(RectTransform actions)
        {
            if (host.CurrentProfile?.Collection == null) return;
            TrunkDuelUiWidgets.AddButton(actions, "M001 Hero Collection", "Hero collection", () => _ = host.RunProgressionOperationAsync(async () =>
            {
                await SyncPendingTrialAsync();
                if (host.IsMounted && host.IsProgressionOpen) Render(host.CurrentProfile.Collection.ActivePlanIndex);
            }));
        }

        private void Render(int plan)
        {
            var profile = host.CurrentProfile;
            var collection = profile.Collection;
            var rules = host.SoloRules;
            var formation = collection.Plans[plan].ToArray();
            host.OpenProgressionPage($"Hero collection  |  {profile.Shards} shards");
            TrunkDuelUiWidgets.AddText(host.ProgressionRows, "M001 Owned Heroes",
                "Owned  |  " + string.Join("  /  ", collection.OwnedHeroIds.Select(HeroName)), 30);

            foreach (var hero in rules.HeroDefinitions)
            {
                if (collection.OwnedHeroIds.Contains(hero.Id) ||
                    !catalog.TryGet(rules, hero.Id, out var unlock)) continue;
                string requirement = unlock.TrialId > 0 ? "Lantern Gate clear" :
                    unlock.CoopClear ? "co-op clear" : $"{unlock.ShardCost} shards";
                TrunkDuelUiWidgets.AddButton(host.ProgressionRows, $"M001 Unlock Hero {hero.Id}", $"Unlock {hero.Name}  |  {requirement}",
                    () => _ = ChangeAsync(plan, () => host.OnlineClient.UnlockHeroAsync(profile.Name, hero.Id, host.OnlineLifetimeToken)))
                    .interactable = (unlock.TrialId == 0 || collection.TrialCleared) && profile.Shards >= unlock.ShardCost;
            }

            var tabs = host.CreateProfileButtonRow("M001 Formation Plans");
            for (int index = 0; index < collection.Plans.Count; index++)
            {
                int selectedPlan = index;
                string selected = index == collection.ActivePlanIndex ? "  |  Active" : "";
                TrunkDuelUiWidgets.AddButton(tabs, $"M001 Formation Plan {index + 1}", $"Plan {index + 1}{selected}",
                    () => Render(selectedPlan)).interactable = index != plan;
            }

            TrunkDuelUiWidgets.AddText(host.ProgressionRows, "M001 Formation Instructions",
                "Select a slot to cycle heroes. Paired slots swap.", 30);
            var slots = host.CreateProfileButtonRow("M001 Formation Slots");
            var actions = host.CreateProfileButtonRow("M001 Formation Actions");
            var save = TrunkDuelUiWidgets.AddButton(actions, "M001 Save Formation", $"Save plan {plan + 1}",
                () => _ = ChangeAsync(plan, () => host.OnlineClient.SaveFormationAsync(profile.Name, plan,
                    formation, host.OnlineLifetimeToken)));
            var activate = TrunkDuelUiWidgets.AddButton(actions, "M001 Activate Formation", $"Use plan {plan + 1} next match",
                () => _ = ChangeAsync(plan, () => host.OnlineClient.ActivateFormationAsync(profile.Name, plan,
                    host.OnlineLifetimeToken)));
            save.interactable = false;
            activate.interactable = plan != collection.ActivePlanIndex;
            var captions = new Text[formation.Length];
            var reserves = collection.OwnedHeroIds.Except(formation).ToArray();
            for (int index = 0; index < formation.Length; index++)
            {
                int slot = index;
                var options = new[] { formation[slot] }.Concat(reserves)
                    .Concat(formation.Where((_, otherSlot) => otherSlot != slot)).ToArray();
                var button = TrunkDuelUiWidgets.AddButton(slots, $"M001 Formation Slot {slot + 1}", HeroName(formation[slot]), () =>
                {
                    int previous = formation[slot];
                    int candidate = options[(Array.IndexOf(options, previous) + 1) % options.Length];
                    int otherSlot = Array.IndexOf(formation, candidate);
                    if (otherSlot >= 0)
                    {
                        formation[otherSlot] = previous;
                        captions[otherSlot].text = HeroName(previous);
                    }
                    formation[slot] = candidate;
                    captions[slot].text = HeroName(candidate);
                    save.interactable = !formation.SequenceEqual(collection.Plans[plan]);
                    activate.interactable = !save.interactable && plan != collection.ActivePlanIndex;
                });
                captions[slot] = button.GetComponentInChildren<Text>();
                button.interactable = options.Length > 1;
            }

            TrunkDuelUiWidgets.AddButton(host.ProgressionRows, "M001 Collection Profile", "Back to profile", host.ShowProfilePage);
            string HeroName(int id) => rules.HeroDefinitions.First(hero => hero.Id == id).Name;
        }

        private Task ChangeAsync(int plan, Func<Task<DuelProfile>> request) => host.RunProgressionOperationAsync(async () =>
        {
            int page = host.ProgressionVersion;
            var updated = await request();
            if (!host.IsMounted || updated.Name != host.CurrentProfile?.Name) return;
            host.SetProfileSnapshot(updated);
            if (host.IsProgressionPage(page)) Render(plan);
        });
    }
}
