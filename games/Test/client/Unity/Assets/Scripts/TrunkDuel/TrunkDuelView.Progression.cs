using System;
using System.IO;
using System.Linq;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Collections.Generic;
using System.Runtime.InteropServices;
using AwithGameFrame.Foundation.DataPersistence;
#endif
using System.Threading;
using System.Threading.Tasks;
using Test.Application.TrunkDuel;
using Test.Client.Combat;
using UnityEngine;
using UnityEngine.UI;

namespace Test.Client.TrunkDuel
{
    public sealed partial class TrunkDuelView
    {
        private DuelTrialSession trialSession;
        private byte[] trialConfigurationBytes;
        private DuelSession soloMatch;
        private bool trialActive;
        private bool progressionBusy;
        private DuelProfile profile;
        private GameObject progressionPanel;
        private RectTransform progressionRows;
        private Text progressionStatus;
        private InputField profileName;
        private Button trialsButton;
        private Button claimMatchButton;
        private Button closeProgressionButton;
        private bool showingProfile;
        private int progressionVersion;
        internal string TrialDataDirectory { get; set; }
        private bool ProgressionOpen => progressionPanel != null && progressionPanel.activeSelf;
        private bool CanClaimMatch => !isQueuedRoom && OnlineState?.Match.Phase == DuelPhase.Finished &&
            profile != null && string.Equals(profile.Name, OnlineSeatedProfileName, StringComparison.OrdinalIgnoreCase);

        partial void InstallSupplementalControls()
        {
            soloMatch = Match;
            trialsButton = board.AddSupplementalButton("M001 Trials", "Trials", () => _ = OpenTrialsAsync());
            board.AddSupplementalButton("M001 Profile", "Profile", OpenProfile);
            claimMatchButton = board.AddSupplementalButton("M001 Claim Match", "Claim result", () => _ = ClaimMatchAsync());
            claimMatchButton.gameObject.SetActive(false);
            matchmakingButton = board.AddSupplementalButton("M001 Matchmaking", "Find Match", () => OpenMatchmaking(), shareLastSlot: true);
            var overlay = AddRect(board.SupplementalRoot, "M001 Progression Overlay");
            overlay.anchorMin = Vector2.zero;
            overlay.anchorMax = Vector2.one;
            overlay.offsetMin = overlay.offsetMax = Vector2.zero;
            overlay.gameObject.AddComponent<Image>().color = new Color32(12, 24, 20, 170);
            progressionPanel = overlay.gameObject;
            var panel = AddRect(overlay, "M001 Progression");
            panel.anchorMin = panel.anchorMax = new Vector2(.5f, .5f);
            panel.sizeDelta = new Vector2(620, 526);
            panel.gameObject.AddComponent<Image>().color = new Color32(24, 46, 38, 255);
            var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(24, 24, 18, 18);
            layout.spacing = 7;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            progressionStatus = AddText(panel, "Progression status", "", 45);
            progressionRows = AddRect(panel, "Progression actions");
            var rows = progressionRows.gameObject.AddComponent<VerticalLayoutGroup>();
            rows.spacing = 5;
            rows.childControlHeight = true;
            rows.childForceExpandHeight = false;
            progressionRows.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1;
            closeProgressionButton = AddButton(panel, "Close progression", "Close", CloseProgression);
            progressionPanel.SetActive(false);
        }

        partial void StopSupplementalControls()
        {
            if (progressionPanel != null) progressionPanel.SetActive(false);
        }

        partial void GetOnlineProfile(ref string name) => name = profile?.Name;

        partial void OnlineChanged()
        {
            if (claimMatchButton == null) return;
            claimMatchButton.gameObject.SetActive(CanClaimMatch);
            RefreshAutomaticallySettledProfile();
            trialsButton.interactable = !OnlineActive;
            if (OnlineActive && trialActive)
            {
                RestorePractice();
                progressionPanel.SetActive(false);
            }
        }

        partial void OnOfflineMatchChanged()
        {
            if (!trialActive) return;
            if (Match.Phase == DuelPhase.Finished && trialSession.Result == null && !progressionBusy)
                _ = SettleTrialAsync();
        }

        partial void TryRestartSupplemental(ref bool handled)
        {
            if (!trialActive) return;
            handled = true;
            if (!progressionBusy && Match.Phase == DuelPhase.Finished && trialSession.Result == null)
                _ = SettleTrialAsync();
            else if (!progressionBusy)
                TryStartProfileTrial(trialSession.ActiveTrial.Id);
        }

        private async Task OpenTrialsAsync()
        {
            if (!mounted || OnlineActive || progressionBusy) return;
            await RunProgressionAsync(async () =>
            {
                if (trialSession == null)
                {
                    var catalog = await DuelTrialCatalog.LoadAsync(soloMatch.Rules, trialConfigurationBytes, OnlineLifetimeToken);
#if UNITY_WEBGL && !UNITY_EDITOR
                    trialSession = await DuelTrialSession.LoadAsync(catalog, new BrowserTrialProgressStore(), OnlineLifetimeToken);
#else
                    string custom = TrialDataDirectory ?? RainPassCamp.Argument("-trunk-duel-trial-data");
                    string directory = string.IsNullOrEmpty(custom) ?
                        Path.Combine(UnityEngine.Application.persistentDataPath, "M001Trials") : custom;
                    trialSession = await DuelTrialSession.LoadAsync(catalog, directory, OnlineLifetimeToken);
#endif
                }
                if (mounted && !OnlineActive) RenderTrials();
            });
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private sealed class BrowserTrialProgressStore : IDuelTrialProgressStore
        {
            private static readonly JsonSerializer Serializer = new JsonSerializer();

            [DllImport("__Internal")]
            private static extern string M001TrialProgress(int trialId, int stars);

            public Task<Dictionary<int, int>> ReadAsync(CancellationToken token) => GetProgress(0, 0, token);

            public Task<Dictionary<int, int>> RecordAsync(int trialId, int stars, CancellationToken token) =>
                GetProgress(trialId, stars, token);

            private static Task<Dictionary<int, int>> GetProgress(int trialId, int stars, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                string json = M001TrialProgress(trialId, stars);
                if (json == null) throw new IOException("Could not read or save browser trial progress.");
                return Serializer.DeserializeFromStringAsync<Dictionary<int, int>>(json);
            }
        }
#endif

        private void RenderTrials()
        {
            OpenProgression("Trials");
            foreach (var trial in trialSession.Catalog.Trials)
            {
                bool unlocked = trialSession.IsUnlocked(trial.Id);
                string caption = unlocked ? $"{trial.Name}  |  {trialSession.BestStars(trial.Id)} / 3 stars" : $"{trial.Name}  |  Locked";
                AddButton(progressionRows, "M001 Trial " + trial.Id, caption, () =>
                {
                    if (progressionBusy || OnlineActive) return;
                    TryStartProfileTrial(trial.Id);
                }).interactable = unlocked;
            }
            AddButton(progressionRows, "M001 Solo", "Back to practice", () =>
            {
                if (trialActive) RestorePractice();
                CloseProgression();
            });
        }

        private void RestorePractice()
        {
            trialActive = false;
            Match = soloMatch;
            board.SetTitle("M001 Duel");
            board.ResetTheme();
            feedback = "";
            elapsed = 0;
            ResetDrag();
            selectedCell = -1;
        }

        private void UseTrialMatch()
        {
            Match = trialSession.Match;
            board.SetTitle(trialSession.ActiveTrial.Name);
            elapsed = 0;
            feedback = "";
            ResetDrag();
            selectedCell = -1;
            CloseProgression();
        }

        internal bool TryLoadTrialTheme(string key, out (Color Background, Color Panel, Color Accent) colors) =>
            TryLoadTheme(key, "trial", out colors);

        private bool TryLoadTheme(string key, string mode, out (Color Background, Color Panel, Color Accent) colors)
        {
            colors = default;
            var asset = Resources.Load<TextAsset>(key);
            if (asset == null)
            {
                progressionStatus.text = $"Missing {mode} theme '{key}'.";
                return false;
            }

            TrialTheme theme;
            try { theme = JsonUtility.FromJson<TrialTheme>(asset.text); }
            catch (ArgumentException) { theme = null; }
            if (theme != null && ColorUtility.TryParseHtmlString(theme.Background, out colors.Background) &&
                ColorUtility.TryParseHtmlString(theme.Panel, out colors.Panel) &&
                ColorUtility.TryParseHtmlString(theme.Accent, out colors.Accent)) return true;

            progressionStatus.text = $"Invalid {mode} theme '{key}'. Expected Background, Panel and Accent colors.";
            return false;
        }

        [Serializable]
        private sealed class TrialTheme
        {
            public string Background = "";
            public string Panel = "";
            public string Accent = "";
        }

        private Task SettleTrialAsync() => RunProgressionAsync(async () =>
        {
            var result = await trialSession.SettleAsync(OnlineLifetimeToken);
            if (!mounted || !trialActive) return;
            bool synced = await SyncTrialCollectionAsync(result);
            if (!mounted || !trialActive) return;
            feedback = $"Trial complete: {result.Stars} / 3 stars. Best: {result.BestStars} / 3.";
            if (!synced) feedback += " Open Hero collection to retry profile sync.";
            Render();
        });

        private void OpenProfile()
        {
            if (progressionBusy) return;
            RenderProfile();
        }

        private void RenderProfile()
        {
            OpenProgression(profile == null ? "Local player profile" : $"{profile.Name}  |  {profile.Gold} gold  |  {profile.Shards} shards");
            showingProfile = true;
            var profileForm = AddProfileButtonRow("M001 Profile Form");
            profileName = AddInput(profileForm, profile?.Name ?? "");
            profileName.GetComponent<LayoutElement>().flexibleWidth = 2;
            AddButton(profileForm, "M001 Load Profile", "Load profile", () =>
            {
                string name = profileName.text.Trim();
                _ = ChangeProfileAsync(() => OnlineClient.ProfileAsync(name, OnlineLifetimeToken));
            });
            AddCoopEntry(profileForm);
            if (profile == null) return;

            AddCompetitiveProfileSummary(profile);

            var goals = profile.Goals;
            var heroes = profile.Candidates.Select(id => soloMatch.Rules.Heroes.First(hero => hero.Id == id)).ToArray();
            AddText(progressionRows, "Candidate order", string.Join("  /  ", heroes.Select(hero =>
                $"{hero.Name} Lv {profile.Heroes.First(item => item.HeroId == hero.Id).Level}")), 30);
            var rosterActions = AddProfileButtonRow("M001 Roster and Activities");
            AddButton(rosterActions, "M001 Rotate Roster", "Move first candidate to last", () =>
                _ = ChangeProfileAsync(() => OnlineClient.SaveCandidatesAsync(profile.Name,
                    profile.Candidates.Skip(1).Concat(profile.Candidates.Take(1)).ToArray(), OnlineLifetimeToken)));
            string activityProfile = profile.Name;
            AddButton(rosterActions, "M001 Activities", "Activities", () => _ = OpenActivitiesAsync(activityProfile));
            AddButton(rosterActions, "M001 Alien Realm", "Alien Realm", () => _ = OpenRealmAsync(activityProfile))
                .interactable = CanEnterRealm;
            AddButton(rosterActions, "M001 Journey", "Main Journey", () => _ = LoadJourneyAsync(activityProfile));
            var profileActions = AddProfileButtonRow("M001 Profile Actions");
            AddButton(profileActions, "M001 Match History", "Match history", () => _ = OpenMatchHistoryAsync());
            AddCollectionEntry(profileActions);
            if (profile.Competitive != null)
            {
                AddButton(profileActions, "M001 Season Tasks", "Season tasks", RenderCompetitiveTasks);
                AddButton(profileActions, "M001 Leaderboard", "Leaderboard", () => _ = OpenCompetitiveLeaderboardAsync());
            }
            int upgrade = profile.Candidates.FirstOrDefault(id => profile.Heroes.Any(hero => hero.HeroId == id && hero.Level < DuelProfile.MaxHeroLevel));
            if (upgrade != 0)
            {
                string heroName = heroes.First(hero => hero.Id == upgrade).Name;
                AddButton(progressionRows, "M001 Upgrade Hero", $"Upgrade {heroName}  |  3 gold + 1 shard", () =>
                    _ = ChangeProfileAsync(() => OnlineClient.UpgradeAsync(profile.Name, upgrade, OnlineLifetimeToken)))
                    .interactable = profile.Gold >= DuelProfile.UpgradeGoldCost && profile.Shards >= DuelProfile.UpgradeShardCost;
            }
            if (goals == null) return;
            AddButton(progressionRows, "M001 Welcome Mail", goals.WelcomeMailClaimed ? "First match mail claimed" :
                $"First match mail  |  {Math.Min(1, goals.CompletedMatches)} / 1  |  2 gold", () =>
                _ = ChangeProfileAsync(() => OnlineClient.ClaimWelcomeMailAsync(profile.Name, OnlineLifetimeToken)))
                .interactable = goals.CompletedMatches > 0 && !goals.WelcomeMailClaimed;
            string activity = !goals.ActivityOpen ? "Weekly duel event closed" : goals.ActivityClaimed ? "Weekly duel reward claimed" :
                $"Weekly duels  |  {Math.Min(2, goals.ActivityMatches)} / 2  |  3 gold";
            if (goals.LatestClaimedWeek is DateTimeOffset lastWeek)
                activity += $"  |  Last reward: {lastWeek:yyyy-MM-dd} UTC";
            AddButton(progressionRows, "M001 Weekly Event", activity, () =>
                _ = ChangeProfileAsync(() => OnlineClient.ClaimActivityAsync(profile.Name, OnlineLifetimeToken)))
                .interactable = goals.ActivityOpen && goals.ActivityMatches >= 2 && !goals.ActivityClaimed;
        }

        private Task ChangeProfileAsync(Func<Task<DuelProfile>> request) => RunProgressionAsync(async () =>
        {
            var loaded = await request();
            if (!mounted) return;
            SetDuelProfile(loaded);
            RenderProfile();
            OnlineChanged();
        });

        private Task ClaimMatchAsync() => RunProgressionAsync(async () =>
        {
            var state = OnlineState;
            if (!CanClaimMatch) return;
            string name = profile.Name;
            CancellationToken token = OnlineLifetimeToken;
            var award = await OnlineClient.SettleAsync(state.RoomCode, state.SeatToken, token);
            if (!mounted) return;
            var updated = await OnlineClient.ProfileAsync(name, token);
            if (!mounted) return;
            SetDuelProfile(updated);
            RenderProfile();
            progressionStatus.text = $"Match reward: {award.Gold} gold and {award.Shards} shards";
        });

        private async Task RunProgressionAsync(Func<Task> action)
        {
            if (progressionBusy) return;
            progressionBusy = true;
            CancellationToken token = OnlineLifetimeToken;
            try { await action(); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (!mounted) return;
                progressionStatus.text = error.Message;
                feedback = error.Message;
                if (!ProgressionOpen) Render();
            }
            finally { progressionBusy = false; }
        }

        private void OpenProgression(string title)
        {
            ++progressionVersion;
            showingProfile = false;
            foreach (Transform child in progressionRows)
            {
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
            progressionStatus.text = title;
            ResetDrag();
            selectedCell = -1;
            progressionPanel.SetActive(true);
            progressionPanel.transform.SetAsLastSibling();
            closeProgressionButton.gameObject.SetActive(true);
            input.SetSelectedGameObject(null);
        }

        private void CloseProgression()
        {
            CloseCoopPanel();
            ++progressionVersion;
            showingProfile = false;
            progressionPanel.SetActive(false);
            if (!OnlineActive) input.SetSelectedGameObject(board.SummonButton.gameObject);
            Render();
        }

        private static RectTransform AddRect(Transform parent, string name)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static Text AddText(Transform parent, string name, string caption, float height)
        {
            var rect = AddRect(parent, name);
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            var text = rect.gameObject.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 19;
            text.color = new Color32(231, 244, 226, 255);
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            text.text = caption;
            return text;
        }

        private static Button AddButton(Transform parent, string name, string caption, Action action)
        {
            var rect = AddRect(parent, name);
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = 40;
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color32(73, 113, 91, 255);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => action());
            var label = AddText(rect, name + " Caption", caption, 40).rectTransform;
            label.anchorMin = Vector2.zero;
            label.anchorMax = Vector2.one;
            label.offsetMin = label.offsetMax = Vector2.zero;
            return button;
        }

        private static InputField AddInput(Transform parent, string name)
        {
            var rect = AddRect(parent, "M001 Profile Name");
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = 40;
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color32(47, 79, 63, 255);
            var field = rect.gameObject.AddComponent<InputField>();
            var value = AddText(rect, "Name", "", 40);
            var placeholder = AddText(rect, "Placeholder", "Local profile name", 40);
            foreach (var element in new[] { value.rectTransform, placeholder.rectTransform })
            {
                element.anchorMin = Vector2.zero;
                element.anchorMax = Vector2.one;
                element.offsetMin = element.offsetMax = Vector2.zero;
            }
            placeholder.color = new Color32(166, 189, 174, 255);
            field.targetGraphic = image;
            field.textComponent = value;
            field.placeholder = placeholder;
            field.characterLimit = 24;
            field.text = name;
            return field;
        }
    }
}
