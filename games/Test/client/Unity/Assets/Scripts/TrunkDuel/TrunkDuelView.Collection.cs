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
    public sealed partial class TrunkDuelView
    {
        private HeroCollectionCatalog heroCollectionCatalog;
        private string trialProfile;
        private string pendingTrialProfile;
        private DuelTrialResult pendingTrialResult;

        private void TryStartProfileTrial(int id)
        {
            if (!trialSession.Catalog.TryGet(id, out var trial) ||
                !TryLoadTrialTheme(trial.ThemeKey, out var colors)) return;
            if (!trialSession.TryStart(id, profile?.CreateFormationRoster(soloMatch.Rules))) return;
            if (!trialActive) soloMatch = Match;
            trialProfile = profile?.Name;
            trialActive = true;
            board.SetTheme(colors.Background, colors.Panel, colors.Accent);
            UseTrialMatch();
        }

        private async Task<bool> SyncTrialCollectionAsync(DuelTrialResult result)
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

        private async Task SyncPendingTrialAsync()
        {
            if (pendingTrialResult == null || pendingTrialProfile != profile?.Name) return;
            var updated = await OnlineClient.ReportCollectionTrialAsync(pendingTrialProfile, pendingTrialResult.TrialId,
                pendingTrialResult.Stars, OnlineLifetimeToken);
            if (!mounted) return;
            pendingTrialResult = null;
            pendingTrialProfile = null;
            SetDuelProfile(updated);
        }

        private void AddCollectionEntry(RectTransform actions)
        {
            if (profile?.Collection == null) return;
            AddButton(actions, "M001 Hero Collection", "Hero collection", () => _ = RunProgressionAsync(async () =>
            {
                await SyncPendingTrialAsync();
                if (mounted && ProgressionOpen) RenderCollection(profile.Collection.ActivePlanIndex);
            }));
        }

        private void RenderCollection(int plan)
        {
            var collection = profile.Collection;
            var rules = soloMatch.Rules;
            var formation = collection.Plans[plan].ToArray();
            OpenProgression($"Hero collection  |  {profile.Shards} shards");
            AddText(progressionRows, "M001 Owned Heroes",
                "Owned  |  " + string.Join("  /  ", collection.OwnedHeroIds.Select(HeroName)), 30);

            foreach (var hero in rules.HeroDefinitions)
            {
                if (collection.OwnedHeroIds.Contains(hero.Id) ||
                    !heroCollectionCatalog.TryGet(rules, hero.Id, out var unlock)) continue;
                string requirement = unlock.TrialId > 0 ? "Lantern Gate clear" :
                    unlock.CoopClear ? "co-op clear" : $"{unlock.ShardCost} shards";
                AddButton(progressionRows, $"M001 Unlock Hero {hero.Id}", $"Unlock {hero.Name}  |  {requirement}",
                    () => _ = ChangeCollectionAsync(plan, () => OnlineClient.UnlockHeroAsync(profile.Name, hero.Id, OnlineLifetimeToken)))
                    .interactable = (unlock.TrialId == 0 || collection.TrialCleared) && profile.Shards >= unlock.ShardCost;
            }

            var tabs = AddProfileButtonRow("M001 Formation Plans");
            for (int index = 0; index < collection.Plans.Count; index++)
            {
                int selectedPlan = index;
                string selected = index == collection.ActivePlanIndex ? "  |  Active" : "";
                AddButton(tabs, $"M001 Formation Plan {index + 1}", $"Plan {index + 1}{selected}",
                    () => RenderCollection(selectedPlan)).interactable = index != plan;
            }

            AddText(progressionRows, "M001 Formation Instructions", "Select a slot to cycle heroes. Paired slots swap.", 30);
            var slots = AddProfileButtonRow("M001 Formation Slots");
            var actions = AddProfileButtonRow("M001 Formation Actions");
            var save = AddButton(actions, "M001 Save Formation", $"Save plan {plan + 1}",
                () => _ = ChangeCollectionAsync(plan, () => OnlineClient.SaveFormationAsync(profile.Name, plan,
                    formation, OnlineLifetimeToken)));
            var activate = AddButton(actions, "M001 Activate Formation", $"Use plan {plan + 1} next match",
                () => _ = ChangeCollectionAsync(plan, () => OnlineClient.ActivateFormationAsync(profile.Name, plan,
                    OnlineLifetimeToken)));
            save.interactable = false;
            activate.interactable = plan != collection.ActivePlanIndex;
            var captions = new Text[formation.Length];
            var reserves = collection.OwnedHeroIds.Except(formation).ToArray();
            for (int index = 0; index < formation.Length; index++)
            {
                int slot = index;
                var options = new[] { formation[slot] }.Concat(reserves)
                    .Concat(formation.Where((_, otherSlot) => otherSlot != slot)).ToArray();
                var button = AddButton(slots, $"M001 Formation Slot {slot + 1}", HeroName(formation[slot]), () =>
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

            AddButton(progressionRows, "M001 Collection Profile", "Back to profile", RenderProfile);
            string HeroName(int id) => rules.HeroDefinitions.First(hero => hero.Id == id).Name;
        }

        private Task ChangeCollectionAsync(int plan, Func<Task<DuelProfile>> request) => RunProgressionAsync(async () =>
        {
            int page = progressionVersion;
            var updated = await request();
            if (!mounted || updated.Name != profile?.Name) return;
            SetDuelProfile(updated);
            if (ProgressionOpen && page == progressionVersion) RenderCollection(plan);
        });
    }
}
