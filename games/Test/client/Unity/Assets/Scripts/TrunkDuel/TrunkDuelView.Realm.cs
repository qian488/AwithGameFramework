using System;
using System.Linq;
using System.Threading.Tasks;
using Test.Application.Realm;
using Test.Application.TrunkDuel;
using UnityEngine;
using UnityEngine.UI;

namespace Test.Client.TrunkDuel
{
    public sealed partial class TrunkDuelView
    {
        private const string RealmConfigurationKey = "AwithConfiguration/Test/TrunkDuelRealm";
        private RealmCatalog realmCatalog;
        private RealmOverview realmOverview;
        private RealmRun realmRun;
        private RealmAttempt realmAttempt;
        private DuelSession realmReturnMatch;
        private bool realmResultShown;

        private bool CanEnterRealm => !OnlineActive && !onlineBusy && !MatchmakingActive && matchmakingCleanup.IsCompleted &&
            !trialActive && tutorial == null && realmRun == null;

        private Task OpenRealmAsync(string name) => RunProgressionAsync(async () =>
        {
            if (!CanEnterRealm || name != profile?.Name) return;
            OpenProgression("Loading Alien Realm…");
            int page = progressionVersion;
            var overview = await OnlineClient.RealmAsync(name, OnlineLifetimeToken);
            if (IsRealmPage(name, page)) RenderRealmChapters(overview);
        });

        private bool IsRealmPage(string name, int page) =>
            mounted && profile?.Name == name && ProgressionOpen && page == progressionVersion;

        private void RenderRealmChapters(RealmOverview overview)
        {
            realmOverview = overview;
            OpenProgression("Alien Realm");
            AddText(progressionRows, "M001 Realm Stars", $"Total stars  |  {overview.TotalStars} / {overview.Stages.Length * 3}", 30);
            foreach (var stage in overview.Stages)
            {
                string state = stage.Unlocked ? $"{stage.BestStars} / 3 stars" : "Locked";
                AddButton(progressionRows, $"M001 Realm Stage {stage.Id}", $"{stage.Name}  |  {state}",
                    () => RenderRealmPreparation(stage.Id)).interactable = stage.Unlocked;
            }

            string name = profile.Name;
            AddButton(progressionRows, "M001 Realm Formation", "Realm formation", RenderRealmFormation);
            var rewards = AddProfileButtonRow("M001 Realm Rewards");
            foreach (var reward in overview.Rewards)
            {
                string prize = reward.Gold > 0 ? $"{reward.Gold} gold" : $"{reward.Shards} shards";
                if (reward.Gold > 0 && reward.Shards > 0) prize += $" + {reward.Shards} shards";
                string state = reward.Claimed ? "Claimed" : overview.TotalStars >= reward.Stars ? "Claim" : "Locked";
                AddButton(rewards, $"M001 Realm Claim {reward.Stars}", $"{state}  |  {reward.Stars} stars\n{prize}",
                    () => _ = ClaimRealmRewardAsync(name, reward.Stars))
                    .interactable = !reward.Claimed && overview.TotalStars >= reward.Stars;
            }
            AddText(progressionRows, "M001 Realm Balance", $"{overview.Gold} gold  |  {overview.Shards} shards", 30);
            AddButton(progressionRows, "M001 Realm Profile", "Back to profile", () => _ = ReturnFromRealmAsync(name));
        }

        private void RenderRealmPreparation(int stageId)
        {
            var stage = realmOverview.Stages.FirstOrDefault(candidate => candidate.Id == stageId && candidate.Unlocked);
            if (stage == null || progressionBusy) return;

            OpenProgression(stage.Name);
            AddText(progressionRows, "M001 Realm Stage Best", $"Best  |  {stage.BestStars} / 3 stars", 34);
            AddText(progressionRows, "M001 Realm Stage Goals", "Win in round 1 for 3 stars, round 2 for 2, or round 3 for 1.", 52);
            AddText(progressionRows, "M001 Realm Stage Formation", "Formation  |  " +
                string.Join("  /  ", realmOverview.Formation.Select(RealmHeroName)), 36);
            string name = profile.Name;
            AddButton(progressionRows, "M001 Realm Start", "Start battle", () => _ = StartRealmBattleAsync(name, stageId));
            AddButton(progressionRows, "M001 Realm Chapters", "Back to chapters", ShowRealmChapters);
        }

        private void RenderRealmFormation()
        {
            if (progressionBusy) return;
            OpenProgression("Realm formation");
            AddText(progressionRows, "M001 Realm Formation Help", "Select a slot to cycle owned heroes. Paired slots swap.", 48);
            int[] formation = (int[])realmOverview.Formation.Clone();
            var owned = profile.Collection.OwnedHeroIds;
            var slots = AddProfileButtonRow("M001 Realm Slots");
            string name = profile.Name;
            var save = AddButton(progressionRows, "M001 Realm Save Formation", "Save realm formation",
                () => _ = SaveRealmFormationAsync(name, formation));
            save.interactable = false;
            var captions = new Text[formation.Length];
            for (int index = 0; index < formation.Length; index++)
            {
                int slot = index;
                var button = AddButton(slots, $"M001 Realm Slot {slot + 1}", RealmHeroName(formation[slot]), () =>
                {
                    if (progressionBusy) return;
                    int previous = formation[slot];
                    int next = owned.SkipWhile(hero => hero != previous).Skip(1).DefaultIfEmpty(owned[0]).First();
                    int other = Array.IndexOf(formation, next);
                    if (other >= 0)
                    {
                        formation[other] = previous;
                        captions[other].text = RealmHeroName(previous);
                    }
                    formation[slot] = next;
                    captions[slot].text = RealmHeroName(next);
                    save.interactable = !formation.SequenceEqual(realmOverview.Formation);
                });
                captions[slot] = button.GetComponentInChildren<Text>();
            }
            AddButton(progressionRows, "M001 Realm Chapters", "Back to chapters", ShowRealmChapters);
        }

        private string RealmHeroName(int id) => Match.Rules.HeroDefinitions.First(hero => hero.Id == id).Name;

        private Task SaveRealmFormationAsync(string name, int[] formation) => RunProgressionAsync(async () =>
        {
            int page = progressionVersion;
            var overview = await OnlineClient.SaveRealmFormationAsync(name, formation, OnlineLifetimeToken);
            if (IsRealmPage(name, page)) RenderRealmChapters(overview);
        });

        private Task ClaimRealmRewardAsync(string name, int stars) => RunProgressionAsync(async () =>
        {
            int page = progressionVersion;
            var overview = await OnlineClient.ClaimRealmRewardAsync(name, stars, OnlineLifetimeToken);
            if (IsRealmPage(name, page)) RenderRealmChapters(overview);
        });

        private Task ReturnFromRealmAsync(string name) => RunProgressionAsync(async () =>
        {
            int page = progressionVersion;
            var updated = await OnlineClient.ProfileAsync(name, OnlineLifetimeToken);
            if (!IsRealmPage(name, page)) return;
            SetDuelProfile(updated);
            RenderProfile();
        });

        private Task StartRealmBattleAsync(string name, int stageId) => RunProgressionAsync(async () =>
        {
            int page = progressionVersion;
            if (realmCatalog == null)
            {
                var asset = Resources.Load<TextAsset>(RealmConfigurationKey);
                if (asset == null) throw new InvalidOperationException("Missing Alien Realm configuration.");
                realmCatalog = await RealmCatalog.LoadAsync(soloMatch.Rules, asset.bytes, OnlineLifetimeToken);
            }
            if (!IsRealmPage(name, page)) return;
            if (!realmCatalog.TryGet(stageId, out var chapter)) throw new InvalidOperationException("Unknown Alien Realm chapter.");
            if (!TryLoadTheme(chapter.ThemeKey, "Alien Realm", out var colors)) return;

            var attempt = await OnlineClient.StartRealmAsync(name, stageId, realmCatalog.Fingerprint, OnlineLifetimeToken);
            if (!IsRealmPage(name, page)) return;
            if (attempt.Id == Guid.Empty || attempt.StageId != stageId || attempt.Fingerprint != realmCatalog.Fingerprint)
                throw new InvalidOperationException("The local server returned a different Alien Realm chapter or configuration.");
            var run = new RealmRun(realmCatalog, stageId, attempt.Formation);
            realmReturnMatch ??= Match;
            realmAttempt = attempt;
            board.SetTitle(chapter.Name);
            board.SetTheme(colors.Background, colors.Panel, colors.Accent);
            StartLocalRealmRun(run);
            CloseProgression();
        });

        private void StartLocalRealmRun(RealmRun run)
        {
            realmRun = run;
            realmResultShown = false;
            Match = realmRun.Match;
            feedback = "";
            elapsed = 0;
            ResetDrag();
            selectedCell = -1;
        }

        private bool RestartRealm()
        {
            if (realmRun == null) return false;
            if (!progressionBusy && !ProgressionOpen)
            {
                StartLocalRealmRun(new RealmRun(realmCatalog, realmAttempt.StageId, realmAttempt.Formation));
                input.SetSelectedGameObject(board.SummonButton.gameObject);
                Render();
            }
            return true;
        }

        private void UpdateRealmResult()
        {
            if (realmResultShown || Match.Phase != DuelPhase.Finished) return;
            realmResultShown = true;
            OpenProgression("Verifying chapter result…");
            closeProgressionButton.gameObject.SetActive(false);
            _ = SettleRealmBattleAsync();
        }

        private Task SettleRealmBattleAsync() => RunProgressionAsync(async () =>
        {
            int page = progressionVersion;
            string name = profile.Name;
            var attempt = realmAttempt;
            try
            {
                var result = await OnlineClient.SettleRealmAsync(name, attempt.Id, realmRun.Commands, OnlineLifetimeToken);
                if (!IsRealmPage(name, page)) return;
                realmOverview = result.Overview;
                var stage = realmOverview.Stages.First(item => item.Id == attempt.StageId);
                OpenProgression(stage.Name);
                closeProgressionButton.gameObject.SetActive(false);
                AddText(progressionRows, "M001 Realm Result", $"Round {result.Round}  |  {result.Stars} / 3 stars", 48);
                AddText(progressionRows, "M001 Realm Best", $"Best  |  {stage.BestStars} / 3 stars", 40);
                AddButton(progressionRows, "M001 Realm Retry", "Retry chapter",
                    () => _ = StartRealmBattleAsync(name, stage.Id));
            }
            catch (DuelOnlineException error)
            {
                if (!IsRealmPage(name, page)) return;
                OpenProgression("Chapter result unavailable");
                closeProgressionButton.gameObject.SetActive(false);
                AddText(progressionRows, "M001 Realm Settlement Error", error.Message, 52);
                AddButton(progressionRows, "M001 Realm Retry Settlement", "Retry settlement", () => _ = SettleRealmBattleAsync());
            }
            AddButton(progressionRows, "M001 Realm Chapters", "Back to chapters", ShowRealmChapters);
        });

        private void ShowRealmChapters()
        {
            if (progressionBusy) return;
            if (realmRun != null)
            {
                realmRun = null;
                realmAttempt = null;
                Match = realmReturnMatch;
                realmReturnMatch = null;
                board.SetTitle("M001 Duel");
                board.ResetTheme();
                elapsed = 0;
                feedback = "";
                Render();
            }
            RenderRealmChapters(realmOverview);
        }
    }
}
