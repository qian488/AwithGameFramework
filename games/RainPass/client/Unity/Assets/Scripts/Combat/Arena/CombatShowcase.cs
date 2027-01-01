using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Gameplay.Input;
using AwithGameFrame.Unity.Hosting;
using AwithGameFrame.Unity.Input;
using AwithGameFrame.Unity.Presentation;
using Test.Application.Combat;
using Test.Domain.Combat;
using UnityEngine;
using Numerics = System.Numerics;

namespace Test.Client.Combat
{
    [DisallowMultipleComponent]
    public sealed partial class CombatShowcase : GameHostBehaviour
    {
        public const string ScenePath = "Assets/Scenes/CombatShowcase.unity";
        private const double StepSeconds = 1.0 / CombatRun.StepsPerSecond;
        [SerializeField] private Shader surfaceShader;
        [SerializeField] private Shader effectsShader;
        [SerializeField] private RainPassEnvironmentProfile environmentProfile;
        [SerializeField] private RainPassEnvironmentMode environmentMode = RainPassEnvironmentMode.RuntimeGenerated;
        [SerializeField] private int seed = 27041;
        [SerializeField, Range(0, 120)] private int detailDensity = 65;
        [SerializeField, Range(0, 1200)] private int rainDensity = 485;
        [SerializeField, Range(0, 1)] private float soundVolume = .62f;
        [SerializeField, Range(0, 1)] private float musicVolume = .65f;
        [SerializeField] private Color moonlight = new Color(.66f, .79f, .94f);
        [SerializeField] private Color fogColor = new Color(.115f, .15f, .187f);
        [SerializeField, Range(.7f, 1.3f)] private float characterScale = 1;
        private PassWorld world;
        private PassSpace space;
        private CombatRun run;
        private PassEffects effects;
        private PassAudio audio;
        private (PassWorld World, PassSpace Space, CombatRun Run, PassEffects Effects, PassAudio Audio) original;
        private PassHud hud;
        private RainPassAdventureSession adventure;
        private RainPassCombatUguiHud uguiHud;
        private bool adventureActive;
        private AdventureClearSummary adventureClear;
        private bool encounterPlayerPostureBroke;
        private bool marshalFollowUpHit;
        private Task adventureSave = Task.CompletedTask;
        private bool adventureSaveFailed;
        private Action returnToHub;
        private bool drawerWasOpen;
        private IReadOnlyList<TrialOpponent> opponents;
        private IReadOnlyList<MapBossOption> mapBossOptions;
        private MapBossCatalogResult mapBossCatalog;
        private string mapBossError;
        private TrialSession trials;
        private string trialCatalogError;
        private bool expedition;
        private bool commission;
        private Vector2 opponentScroll;
        private Camera lens;
        private InputService input;
        private UnityInputBackend backend;
        private SettingsEvidenceInput evidenceInput;
        private IDisposable inputEvents;
        private float forwardHeld, backHeld, leftHeld, rightHeld;
        private bool guard, paused, debug, fixedCamera, previousFocus;
        private RainPassGamepad gamepad;
        private float yaw, pitch = 17, noticeUntil;
        private Vector3 cameraBasePos;
        private float cameraClearance = 5f;
        private bool hasCameraBase, stickCycleLatched;
        private float userMusicGain = 1f, userEffectsGain = 1f;
        private BossPhase lastAnnouncedBossPhase = BossPhase.Phase1Opening;
        private Encounter lastPresentedEncounter = Encounter.Practice;
        private readonly UnityFeedbackRig feedback = new UnityFeedbackRig();
        private string notice = "";
        private Color noticeColor;
        private double accumulator;
        private RenderState previousRender;

        internal bool AdventureReady => IsReady && uguiHud != null;
        internal bool AdventureLoadFailed { get; private set; }
        internal AdventureRegionId? ActiveAdventureRegion => adventureActive ? adventure.CurrentRegion : (AdventureRegionId?)null;
        internal RainPassAdventureSession AdventureSession => adventure;
        internal bool CanLeaveAdventure => adventureActive && !Playing && adventureSave.IsCompleted;

        internal bool StartAdventure()
        {
            if (!AdventureReady || !IsTrialSelection) return false;
            adventureActive = true;
            uguiHud.SetVisible(true);
            OpenAdventureRegion(adventure.CurrentRegion);
            return true;
        }

        internal void AttachAdventureToHub(Action callback) => returnToHub = callback;

        private void ResetAdventureEncounter()
        {
            adventure.ResetEncounterRuntime();
            adventureClear = null;
            lastAnnouncedBossPhase = BossPhase.Phase1Opening;
        }

        private async Task LoadAdventureAsync()
        {
            string adventureDirectory = TestVerificationHooks.AdventureSaveDirectory ?? RainPassCamp.Argument("-adventure-data") ??
                Path.Combine(UnityEngine.Application.persistentDataPath, "RainPassAdventure");
            adventure = new RainPassAdventureSession(adventureDirectory);
            try { await adventure.OpenAsync(); }
            catch (Exception error)
            {
                AdventureLoadFailed = true;
                Debug.LogWarning($"Rain Pass could not read adventure save from '{adventureDirectory}'. {error}", this);
                return;
            }
            if (this == null) return;

            uguiHud = new RainPassCombatUguiHud(transform, adventure, SelectAdventureRegion, OnAdventureLoadoutChanged,
                HandleAdventurePrimaryAction, LeaveAdventure, EndDefensePractice, CanUseAdventureShortcut,
                EnterAdventureShortcutToBoss);
        }

        private void UpdateAdventure(float delta)
        {
            if (run.PracticeStage == AdventurePracticeStage.Complete) RecordDefensePractice();
            if (Playing && run.PracticeStage == AdventurePracticeStage.None)
            {
                adventure.Tick(delta);
                if (run.Encounter == Encounter.Gate && run.Count > 1)
                {
                    FighterView boss = run.View(1);
                    if (boss.Vitality.Alive)
                    {
                        BossPhase phase = adventure.UpdateBossHealth(boss.Vitality.Health, boss.HealthLimit);
                        if (phase > lastAnnouncedBossPhase)
                        {
                            lastAnnouncedBossPhase = phase;
                            OnBossPhaseTransition(phase);
                        }
                    }
                }
            }
            if (run.Status == RunStatus.Victory && adventureClear == null)
            {
                adventureClear = adventure.RecordRegionVictory(adventure.CurrentRegion, run.Tick);
                world?.SetShortcutUnlockedVisual(adventure.HasShortcut(adventure.CurrentRegion));
                uguiHud.PlaySound(RainPassCombatUguiHud.SoundVictoryFanfare, 0.80f);
                SaveAdventureProgress();
            }
        }

        private void OnBossPhaseTransition(BossPhase phase)
        {
            AdventureRegionSpec region = RainPassAdventureRules.GetRegion(adventure.CurrentRegion);
            bool phase3 = phase == BossPhase.Phase3Desperation;
            Color accent = phase3 ? new Color(0.95f, 0.28f, 0.24f, 1f) : new Color(0.96f, 0.70f, 0.28f, 1f);
            string heading = phase3 ? "PHASE III  ·  DESPERATION" : "PHASE II  ·  ENRAGE";
            uguiHud?.ShowTitleBanner(heading, region.BossName.ToUpperInvariant(), accent, 2.4f);

            Vector3? bossFocus = run.Count > 1 ? space.Fighter(1).Focus : (Vector3?)null;
            audio?.PlayPhaseShift(bossFocus);
            if (bossFocus.HasValue)
            {
                effects?.TriggerShockwave(bossFocus.Value, accent, 0.45f, phase3 ? 5.2f : 4.1f, 0.46f);
                space.Fighter(1).TriggerHitFlash(phase3 ? new Color(3.4f, 0.45f, 0.16f) : new Color(2.6f, 1.3f, 0.25f), 0.32f, 0.4f);
            }
            bool interactive = !TestVerificationHooks.PassEvidenceRequested && evidenceInput == null && playingReplay == null;
            if (interactive)
                feedback.TriggerImpact(shake: phase3 ? 0.70f : 0.56f, hitStopSeconds: phase3 ? 0.072f : 0.056f, fovPunchDegrees: phase3 ? 5.2f : 4.0f);
        }

        private void RefreshAdventureHud(float delta)
        {
            uguiHud.Refresh(run, space, lens, Time.unscaledTime < noticeUntil ? notice : "", noticeColor, delta);
            uguiHud.RefreshEncounterMenu(run, adventureClear, !adventureSave.IsCompleted,
                adventureSaveFailed, returnToHub != null, AdventureRetryTip());
        }

        private bool IsFirstAdventureCourtyard => adventureActive && run.Encounter == Encounter.Courtyard &&
            adventure.CurrentRegion == AdventureRegionId.CedarOutskirts &&
            !adventure.IsRegionUnlocked(AdventureRegionId.MistwoodBridge);

        private bool IsFirstSaltCauseway => adventureActive &&
            adventure.IsFirstClearPending(AdventureRegionId.SaltCauseway);

        private string AdventureRetryTip()
        {
            if (run.Status != RunStatus.Defeated || !(IsFirstAdventureCourtyard || IsFirstSaltCauseway)) return null;
            if (marshalFollowUpHit)
                return "The Marshal's follow-up caught you. Sidestep the thrust, then wait out the full combo before striking.";
            if (encounterPlayerPostureBroke)
                return "Your posture broke. As it fills, dodge a strike with Space / X to make room.";
            if (adventure.HealingCharges == adventure.MaxHealingCharges)
                return "You still had all your tonics. Step back and heal with Q / D-pad Up before your vitality runs out.";
            if (IsFirstSaltCauseway)
                return run.Encounter == Encounter.Courtyard
                    ? "The lancers reach far ahead. Move across the spear line when a lancer winds up."
                    : "Step across the Marshal's thrust. Stop and read the next windup before countering.";
            return "Click the mouse wheel / right stick to lock one scout. Keep that scout in front of you and watch the windup.";
        }

        private void OpenAdventureRegion(AdventureRegionId regionId)
        {
            CombatMap map = CombatMap.ForAdventureRegion(regionId);
            commission = false;
            uguiHud.SetDrawerOpen(false);
            StartRoute(map, adventure.ShouldPracticeDefense);
            world?.SetShortcutUnlockedVisual(adventure.HasShortcut(regionId));
            ResetAdventureEncounter();
            adventure.ApplyToCombatRun(run);
            if (!adventure.ShouldPracticeDefense)
            {
                AdventureRegionSpec region = RainPassAdventureRules.GetRegion(regionId);
                string heading = adventure.NgPlusTier > 0
                    ? $"NG+{adventure.NgPlusTier}  ·  CHAPTER {region.ChapterNumber}  ·  {region.Name.ToUpperInvariant()}"
                    : $"CHAPTER {region.ChapterNumber}  ·  {region.Name.ToUpperInvariant()}";
                uguiHud?.ShowTitleBanner(
                    heading,
                    region.Subtitle,
                    new Color(0.95f, 0.72f, 0.34f, 1f),
                    2.8f);
            }
        }

        private void SelectAdventureRegion(AdventureRegionId regionId)
        {
            if (!adventureActive || !adventure.TrySelectRegion(regionId)) return;
            OpenAdventureRegion(regionId);
            SaveAdventureProgress();
        }

        private bool CanUseAdventureShortcut()
        {
            return adventureActive && adventure != null && run != null &&
                adventure.HasShortcut(adventure.CurrentRegion) &&
                run.Encounter != Encounter.Gate &&
                run.Encounter != Encounter.Cleared &&
                run.PracticeStage == AdventurePracticeStage.None &&
                run.TrialOpponent == null &&
                (run.Status == RunStatus.Fighting || run.Status == RunStatus.Proceed);
        }

        private void EnterAdventureShortcutToBoss()
        {
            if (!CanUseAdventureShortcut()) return;
            uguiHud?.SetDrawerOpen(false);
            ResetAdventureEncounter();
            adventure.ApplyToCombatRun(run);
            if (!run.EnterGateViaShortcut()) return;
            AdventureRegionSpec region = RainPassAdventureRules.GetRegion(adventure.CurrentRegion);
            uguiHud?.ShowTitleBanner(
                $"{region.ShortcutName.ToUpperInvariant()} · SHORTCUT TO BOSS",
                $"{region.BossName.ToUpperInvariant()}  ·  CHAPTER {region.ChapterNumber} BOSS",
                new Color(0.95f, 0.72f, 0.34f, 1f),
                2.8f);
            uguiHud?.PlaySound(RainPassCombatUguiHud.SoundConfirm, 0.76f);
        }

        private void OnAdventureLoadoutChanged()
        {
            if (!adventureActive) return;
            adventure.ApplyToCombatRun(run);
            SaveAdventureProgress();
        }

        private void HandleAdventurePrimaryAction()
        {
            if (!adventureActive) return;
            switch (run.Status)
            {
                case RunStatus.Paused:
                    run.TogglePause();
                    break;
                case RunStatus.Defeated:
                    RetryEncounter();
                    break;
                case RunStatus.Fighting when run.PracticeStage == AdventurePracticeStage.Complete:
                    if (adventureSaveFailed) SaveAdventureProgress();
                    else EndDefensePractice();
                    break;
                case RunStatus.Victory:
                    if (!adventureSave.IsCompleted || adventureClear == null) break;
                    if (adventureSaveFailed) SaveAdventureProgress();
                    else if (RainPassAdventureRules.TryGetNextRegion(adventureClear.RegionId, out AdventureRegionId next))
                        SelectAdventureRegion(next);
                    else if (adventure.TryAscendNgPlus())
                        SelectAdventureRegion(adventure.CurrentRegion);
                    break;
            }
        }

        private void LeaveAdventure()
        {
            if (!CanLeaveAdventure) return;
            if (returnToHub != null) returnToHub();
            else ShowTrialSelection();
        }

        private void EndDefensePractice()
        {
            if (!adventureActive || !run.EnterCourtyardAfterPractice()) return;
            RecordDefensePractice();
        }

        private void RecordDefensePractice()
        {
            if (adventure.DefensePracticeComplete) return;
            adventure.CompleteDefensePractice();
            SaveAdventureProgress();
        }

        private void SaveAdventureProgress() => adventureSave = SaveAdventureAsync(adventureSave);

        private async Task SaveAdventureAsync(Task pending)
        {
            await pending;
            try
            {
                await adventure.SaveAsync();
                adventureSaveFailed = false;
            }
            catch (Exception error)
            {
                adventureSaveFailed = true;
                Debug.LogWarning($"Rain Pass could not save adventure progress. {error}", this);
            }
        }

        public RainPassEnvironmentProfile EnvironmentProfile => environmentProfile;
        public RainPassEnvironmentMode EnvironmentMode => environmentMode;
        public RainPassEnvironmentParameters GetEnvironmentParameters()
        {
            return environmentProfile != null ? environmentProfile.Parameters.Clone() : new RainPassEnvironmentParameters
            {
                seed = seed,
                detailDensity = detailDensity,
                moonlight = moonlight,
                fogColor = fogColor
            };
        }

        public PassWorld GenerateEnvironmentForBake()
        {
            return BuildWorld(false, true);
        }

        public PassWorld GeneratePreview()
        {
            var preview = BuildWorld(true, false);
            try
            {
                var previewSpace = new PassSpace(preview, characterScale);
                var previewRun = new CombatRun(previewSpace);
                for (int actor = 0; actor < previewRun.Count; actor++) previewSpace.Fighter(actor).Pose(previewRun.View(actor), 0, 1);
                return preview;
            }
            catch { preview.Dispose(); throw; }
        }

        public string LayoutDigest => world?.LayoutDigest;
        public int ArchitectureCount => world?.ArchitectureCount ?? 0;
        public string CurrentArea => run?.Encounter.ToString();
        public int SimulationTick => run?.Tick ?? 0;
        public bool IsTrialSelection => run != null && !expedition && run.TrialOpponent == null && ActivePvp == null;
        public bool TrialsReady => opponents != null;
        internal bool CommissionReady => mapBossOptions != null;
        internal bool CommissionUnavailable => mapBossError != null || Failure != null;
        public int? ActiveTrialId => run?.TrialOpponent?.Id;
        public CombatMapId? ActiveMapId => run?.Map?.Id;
        public string BossConfigurationHash => mapBossCatalog?.ConfigurationHash;

        public void RestartRun()
        {
            if (run == null || ActivePvp != null || trials?.IsSaving == true) return;
            expedition = true;
            if (adventureActive) ResetAdventureEncounter();
            run.Restart();
            if (adventureActive) adventure.ApplyToCombatRun(run);
        }

        public void RetryEncounter()
        {
            if (ActivePvp != null || trials?.IsSaving == true) return;
            if (adventureActive)
            {
                ResetAdventureEncounter();
                adventure.ApplyToCombatRun(run);
            }
            if (run?.TrialOpponent != null) trials.Start(run.TrialOpponent);
            else run?.Retry();
        }

        public void ShowTrialSelection()
        {
            if (ActivePvp != null)
            {
                ClosePvp();
                return;
            }
            if (run == null || trials?.IsSaving == true) return;
            Debug.Log($"Rain Pass stage=return-selection map={run.Map?.Name ?? "Original"} objects={GetComponentsInChildren<Transform>(true).Length}.", this);
            uguiHud?.SetVisible(false);
            uguiHud?.ReleaseAudio();
            adventureActive = false;
            expedition = false;
            lastPresentedEncounter = Encounter.Practice;
            lastAnnouncedBossPhase = BossPhase.Phase1Opening;
            if (original.World != null)
            {
                run.Cue -= ReceiveCue;
                run.Rebuilt -= ResetPresentation;
                audio.Sleep();
                world.Root.SetActive(false);
                world.Dispose();
                (world, space, run, effects, audio) = original;
                original = default;
                world.Root.SetActive(true);
                audio.SetMix(userMusicGain, userEffectsGain);
                ApplyEnvironment(null);
            }
            run.Restart();
        }

        public bool StartMap(CombatMapId id)
        {
            if (!IsTrialSelection || trials?.IsSaving == true) return false;
            foreach (var map in CombatMap.Routes)
            {
                if (map.Id == id) return StartRoute(map);
            }
            Debug.LogWarning($"Rain Pass could not open route '{id}'.", this);
            return false;
        }

        public bool StartMapBoss(int id)
        {
            if (!IsTrialSelection || trials?.IsSaving == true || mapBossOptions == null) return false;
            foreach (var option in mapBossOptions)
                if (option.Id == id) return StartRoute(option.Route);
            Debug.LogWarning($"Rain Pass could not open BossChallenge ID {id}.", this);
            return false;
        }

        internal bool StartCommission()
        {
            if (!StartMapBoss(ContractSession.BossId)) return false;
            commission = true;
            return true;
        }

        internal int CommissionTicks { get; private set; }
        internal string CommissionConfigHash { get; private set; }
        internal Material CommissionMaterial { get; private set; }

        internal bool StartCommission(InstalledContract contract, Material material)
        {
            if (!IsTrialSelection || trials?.IsSaving == true) return false;
            if (!StartRoute(contract.Boss.Route)) return false;
            commission = true;
            CommissionConfigHash = contract.ConfigurationHash;
            CommissionMaterial = material;
            var marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            marker.name = "Contract route banner";
            marker.transform.SetParent(world.Root.transform, false);
            marker.transform.localPosition = new Vector3(2.8f, 2.1f, 3.2f);
            marker.transform.localScale = new Vector3(1.35f, 2.1f, .12f);
            Destroy(marker.GetComponent<Collider>());
            marker.GetComponent<Renderer>().sharedMaterial = material;
            return true;
        }

        internal void StepCommissionTimer() { if (commission) CommissionTicks++; }

        private bool StartRoute(CombatMap map, bool teachDefense = false)
        {
            Debug.Log($"Rain Pass stage=route-building map={map.Name} boss={map.Boss.Name} config={BossConfigurationHash}.", this);
            PassWorld previousWorld = null;
            var nextWorld = BuildWorld(false, false, map);
            try
            {
                var nextSpace = new PassSpace(nextWorld, characterScale);
                var nextRun = new CombatRun(nextSpace, map, teachDefense);
                if (teachDefense) nextRun.Queue(CombatButtons.Lock);
                var nextEffects = new PassEffects(nextWorld, effectsShader, map.Id == CombatMapId.CedarGrove ? rainDensity / 3 : 0);
                var nextAudio = new PassAudio(nextWorld, soundVolume, musicVolume);
                nextAudio.SetMix(userMusicGain, userEffectsGain);
                if (original.World == null)
                {
                    original = (world, space, run, effects, audio);
                }
                else
                {
                    run.Cue -= ReceiveCue;
                    run.Rebuilt -= ResetPresentation;
                    previousWorld = world;
                }
                audio.Sleep();
                world.Root.SetActive(false);
                (world, space, run, effects, audio) = (nextWorld, nextSpace, nextRun, nextEffects, nextAudio);
            }
            catch
            {
                nextWorld.Dispose();
                throw;
            }
            previousWorld?.Dispose();
            Physics.SyncTransforms();
            run.Cue += ReceiveCue;
            run.Rebuilt += ResetPresentation;
            expedition = true;
            ApplyEnvironment(map);
            ResetPresentation();
            Debug.Log($"Rain Pass stage=route-ready map={map.Name} boss={map.Boss.Name} objects={GetComponentsInChildren<Transform>(true).Length}.", this);
            return true;
        }

        public bool StartTrial(int opponentId)
        {
            if (opponents == null || !IsTrialSelection) return false;
            foreach (var opponent in opponents)
            {
                if (opponent.Id != opponentId) continue;
                trials.Start(opponent);
                return true;
            }
            Debug.LogWarning($"Rain Pass could not start trial for unknown opponent ID {opponentId}.", this);
            return false;
        }
        internal CombatRun Run => run;
        internal PassSpace Space => space;
        internal void SetEvidenceCamera(bool enabled) => fixedCamera = enabled;
        internal void RetryTrialSave() => _ = ObserveTrialSave(trials.SaveRecordAsync());

        protected override void ConfigureHost(GameHost host)
        {
            input = new InputService(host.Events, new BattleInputRouter(this, null));
            backend = new UnityInputBackend();
            backend.MapMouse("mouse/middle", 2);
            backend.MapKey("keyboard/r", KeyCode.R);
            backend.MapKey("keyboard/1", KeyCode.Alpha1);
            backend.MapKey("keyboard/2", KeyCode.Alpha2);
            backend.MapKey("keyboard/f2", KeyCode.F2);
            backend.MapKey("keyboard/f3", KeyCode.F3);
            for (KeyCode key = KeyCode.A; key <= KeyCode.Z; key++)
                backend.MapKey("keyboard/" + key.ToString().ToLowerInvariant(), key);
            RainPassPreferences.BindBattle(input);
            inputEvents = host.Events.Subscribe<InputActionEvent>(Receive);
            if (RainPassCamp.Argument("-settings-evidence") != null) evidenceInput = new SettingsEvidenceInput();
            gamepad = new RainPassGamepad(backend);
            host.AddModule(new InputModule(input, evidenceInput ?? (IInputBackend)gamepad));
        }

        internal InputService BattleInput => input;
        internal bool ForwardHeld => forwardHeld != 0;
        internal float CameraYaw => yaw;
        internal void SetViewInput(IInputRouter views) => input.SetRouter(new BattleInputRouter(this, views));
        internal (float Music, float Effects) Mix => audio.Mix;
        internal void FeedEvidenceInput(string control, string secondControl = null)
        {
            evidenceInput.Control = control;
            evidenceInput.SecondControl = secondControl;
            input.Poll(evidenceInput).ThrowIfFailed();
        }

        internal void ApplyPlayerSettings(AwithGameFrame.Gameplay.Settings.UserSettingsData settings)
        {
            var current = input.CaptureBindings();
            var next = AwithGameFrame.Gameplay.Settings.UserSettingsRules.BuildInputBindings(settings, current);
            foreach (var binding in next)
                if (binding.Action == "pause") gamepad.PauseControl = binding.Control;
            for (int index = 0; index < current.Count; index++)
            {
                if (current[index].Control == next[index].Control) continue;
                input.ApplyBindings(next);
                break;
            }
            float master = settings.MasterMuted ? 0 : settings.MasterVolume;
            userMusicGain = master * (settings.BusMuted["music"] ? 0 : settings.BusVolumes["music"]);
            userEffectsGain = master * (settings.BusMuted["sfx"] ? 0 : settings.BusVolumes["sfx"]);
            audio?.SetMix(userMusicGain, userEffectsGain);
            original.Audio?.SetMix(userMusicGain, userEffectsGain);
            uguiHud?.SetAudioMix(userEffectsGain, userMusicGain, settings.MasterMuted);
        }

        private sealed class SettingsEvidenceInput : IInputBackend
        {
            public bool IsFocused => true;
            internal string Control, SecondControl;
            public float ReadControl(string control) => control == Control || control == SecondControl ? 1 : 0;
        }

        private sealed class BattleInputRouter : IInputRouter
        {
            private readonly CombatShowcase battle;
            private readonly IInputRouter views;

            internal BattleInputRouter(CombatShowcase battle, IInputRouter views)
            {
                this.battle = battle;
                this.views = views;
            }

            public bool Route(InputActionEvent action)
            {
                if (views?.Route(action) == true) return true;
                if (battle.run?.Status != RunStatus.Paused) return false;
                return action.Action != "pause" && action.Action != "retry" && action.Action != "restart";
            }
        }

        protected override async Task OnStartedAsync()
        {
            previousRender = new RenderState();
            previousRender.Capture();
            QualitySettings.pixelLightCount = Mathf.Max(QualitySettings.pixelLightCount, 8);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = .018f;
            RenderSettings.fogColor = EffectiveEnvironmentParameters.fogColor;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.55f, .65f, .77f);
            RenderSettings.ambientEquatorColor = new Color(.31f, .36f, .42f);
            RenderSettings.ambientGroundColor = new Color(.18f, .20f, .23f);
            world = BuildWorld(false, false);
            Debug.Log("Rain Pass stage=environment-built.", this);
            space = new PassSpace(world, characterScale);
            run = new CombatRun(space);
            var cameraNode = PassWorld.Group("Shoulder camera", transform);
            lens = cameraNode.gameObject.AddComponent<Camera>();
            lens.clearFlags = CameraClearFlags.SolidColor;
            ApplyEnvironment(null);
            lens.fieldOfView = 58;
            lens.nearClipPlane = .075f;
            lens.farClipPlane = 155;
            cameraNode.gameObject.AddComponent<AudioListener>();
            effects = new PassEffects(world, effectsShader, rainDensity);
            audio = new PassAudio(world, soundVolume, musicVolume);
            hud = new PassHud();
            run.Cue += ReceiveCue;
            run.Rebuilt += ResetPresentation;
            expedition = TestVerificationHooks.PassEvidenceRequested;
            ResetPresentation();
            try
            {
                mapBossCatalog = await MapBossCatalog.LoadAsync(ReadConfiguration("BossStrike"), ReadConfiguration("BossChallenge"));
                mapBossOptions = mapBossCatalog;
                Debug.Log($"Rain Pass stage=configuration-loaded hash={mapBossCatalog.ConfigurationHash} options={mapBossCatalog.Count}.", this);
            }
            catch (Exception error)
            {
                mapBossError = "Boss challenges could not be loaded. See the log.";
                Debug.LogError($"Rain Pass BossChallenge or BossStrike configuration failed. {error}", this);
            }
            if (this == null) return;
            if (expedition)
            {
                TestVerificationHooks.OnCombatShowcaseStarted?.Invoke(this);
                return;
            }

            if (!TestVerificationHooks.PassEvidenceRequested) await LoadAdventureAsync();
            if (this == null) return;
            IReadOnlyList<TrialOpponent> catalog;
            try { catalog = await TrialCatalog.LoadAsync(ReadConfiguration("Opponents")); }
            catch (Exception error)
            {
                trialCatalogError = "Opponent configuration could not be loaded. See the log for details.";
                Debug.LogError($"Rain Pass configuration (rain-pass-opponents.json) failed. {error}", this);
                return;
            }
            var saveDirectory = RainPassCamp.Argument("-trial-data") ??
                Path.Combine(UnityEngine.Application.persistentDataPath, "RainPassTrials");
            trials = new TrialSession(run, saveDirectory);
            try { await trials.OpenAsync(); }
            catch (Exception error) { Debug.LogError($"Rain Pass could not read records from '{saveDirectory}'. {error}", this); }
            if (this != null)
            {
                opponents = catalog;
                Debug.Log($"Rain Pass stage=selection-ready opponents={catalog.Count}.", this);
            }
        }

        private static byte[] ReadConfiguration(string id)
        {
            var asset = Resources.Load<TextAsset>("AwithConfiguration/RainPass/" + id);
            if (asset == null) throw new FileNotFoundException($"Missing Rain Pass configuration '{id}'. Sync the game workspace.");
            try { return asset.bytes; }
            finally { Resources.UnloadAsset(asset); }
        }

        private RainPassEnvironmentParameters EffectiveEnvironmentParameters
        {
            get
            {
                return environmentProfile != null ? environmentProfile.Parameters : new RainPassEnvironmentParameters
                {
                    seed = seed,
                    detailDensity = detailDensity,
                    moonlight = moonlight,
                    fogColor = fogColor
                };
            }
        }

        private void ApplyEnvironment(CombatMap map)
        {
            if (map != null)
            {
                var palette = PassWorld.RoutePalette.For(map.Id, map.RegionId);
                RenderSettings.fogDensity = palette.FogDensity * 0.72f;
                RenderSettings.fogColor = palette.Sky;
            }
            else
            {
                RenderSettings.fogDensity = .013f;
                RenderSettings.fogColor = EffectiveEnvironmentParameters.fogColor;
            }
            lens.backgroundColor = RenderSettings.fogColor;
        }

        private PassWorld BuildWorld(bool preview, bool forceRuntime, CombatMap map = null)
        {
            var parameters = EffectiveEnvironmentParameters;
            if (map == null && !preview && !forceRuntime && environmentMode == RainPassEnvironmentMode.BakedAsset)
            {
                if (environmentProfile == null || !environmentProfile.HasCurrentBakedAsset)
                    throw new InvalidOperationException("Rain Pass BakedAsset mode requires a current baked environment profile.");
                return PassWorld.FromBakedPrefab(environmentProfile.BakedPrefab, transform, surfaceShader, parameters.seed);
            }

            var built = new PassWorld(transform, surfaceShader, parameters.seed, parameters.detailDensity, preview, map,
                keepTextureData: forceRuntime);
            var moon = PassWorld.Group("Moon key", built.Root.transform);
            moon.localRotation = Quaternion.Euler(38, -132, 0);
            var key = moon.gameObject.AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 1.38f;
            key.color = map != null ? PassWorld.RoutePalette.For(map.Id, map.RegionId).Key : new Color(.68f, .83f, .98f);
            key.shadows = LightShadows.Soft;
            var bounce = PassWorld.Group("Sky rim", built.Root.transform);
            bounce.localRotation = Quaternion.Euler(22, 86, 0);
            var fill = bounce.gameObject.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.intensity = .46f;
            fill.color = new Color(.44f, .76f, 1f);
            return built;
        }

        protected override void Update()
        {
            base.Update();
            if (run == null || Failure != null || !IsReady) return;
            if (playingReplay != null || ActivePvp != null)
            {
                uguiHud?.SetVisible(false);
                uguiHud?.ReleaseAudio();
                return;
            }
            bool automation = TestVerificationHooks.PassEvidenceRequested || evidenceInput != null;
            bool focused = RainPassGamepad.HasFocus;
            if (!automation && focused && adventureActive && run.PracticeStage == AdventurePracticeStage.None &&
                (Playing || uguiHud.IsDrawerOpen))
            {
                if (Input.GetKeyDown(KeyCode.Tab) || RainPassGamepad.AdventureDrawerPressed)
                {
                    uguiHud.SetVisible(true);
                    uguiHud.ToggleDrawer();
                }
                else if (!uguiHud.IsDrawerOpen && Playing)
                {
                    if (Input.GetKeyDown(KeyCode.E) || RainPassGamepad.AdventureTechniquePressed) TryActivateTechnique();
                    else if (Input.GetKeyDown(KeyCode.Q) || RainPassGamepad.AdventureTonicPressed) TryActivateCampfireTonic();
                }
            }
            bool drawerBlocking = uguiHud != null && uguiHud.IsDrawerOpen;
            if (drawerWasOpen != drawerBlocking)
            {
                drawerWasOpen = drawerBlocking;
                if (!automation) LockCursor(!drawerBlocking && !paused && Playing);
                accumulator = 0;
            }
            if (!automation && !UnityEngine.Application.isBatchMode && !focused && previousFocus && Playing && !drawerBlocking) run.TogglePause();
            previousFocus = focused;
            if (paused != (run.Status == RunStatus.Paused))
            {
                paused = run.Status == RunStatus.Paused;
                effects.Pause(paused);
                LockCursor(!paused && !automation && !drawerBlocking);
                accumulator = 0;
            }
            if ((!Playing || drawerBlocking) && !automation) LockCursor(false);
            float delta = Mathf.Min(Time.unscaledDeltaTime, .1f);
            bool steppedFeedback = false;
            if (!automation && Playing && focused && !drawerBlocking)
            {
                if (Cursor.lockState == CursorLockMode.Locked && run.Locked == 0)
                {
                    yaw += Input.GetAxisRaw("Mouse X") * 2.1f;
                    pitch = Mathf.Clamp(pitch - Input.GetAxisRaw("Mouse Y") * 1.55f, 6, 43);
                }
                var look = RainPassGamepad.Look;
                if (run.Locked == 0)
                {
                    yaw += look.x * 155 * delta;
                    pitch = Mathf.Clamp(pitch - look.y * 95 * delta, 6, 43);
                    stickCycleLatched = false;
                }
                else
                {
                    if (!stickCycleLatched && Mathf.Abs(look.x) >= 0.65f)
                    {
                        stickCycleLatched = true;
                        run.CycleLockedTarget(look.x > 0f ? 1 : -1);
                    }
                    else if (stickCycleLatched && Mathf.Abs(look.x) <= 0.25f)
                    {
                        stickCycleLatched = false;
                    }
                }
                if (Input.GetKeyDown(KeyCode.T)) run.CycleLockedTarget(1);
                else if (run.Locked > 0 && Mathf.Abs(Input.mouseScrollDelta.y) > 0.05f)
                    run.CycleLockedTarget(Input.mouseScrollDelta.y > 0f ? 1 : -1);

                steppedFeedback = true;
                if (!feedback.Step(delta, shakeDecay: 1.9f, fovDecay: 18f))
                {
                    accumulator += delta;
                }
                var forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                var right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
                var desired = Vector2.ClampMagnitude(new Vector2(rightHeld - leftHeld, forwardHeld - backHeld), 1);
                var direction = forward * desired.y + right * desired.x;
                Numerics.Vector3? arrowAim = run.Weapon == PlayerWeapon.Bow && run.Locked == 0
                    ? space.AimPoint(lens.ViewportPointToRay(new Vector3(.5f, .5f))) : (Numerics.Vector3?)null;
                for (int steps = 0; accumulator >= StepSeconds && steps < 6; steps++)
                {
                    accumulator -= StepSeconds;
                    var movement = new Numerics.Vector3(direction.x, 0, direction.z);
                    var facing = new Numerics.Vector3(forward.x, 0, forward.z);
                    if (run.TrialOpponent == null)
                    {
                        StepCommissionTimer();
                        run.Step(movement, facing, guard, arrowAim);
                    }
                    else
                    {
                        Task save = trials.Step(movement, facing, guard, arrowAim);
                        if (save != null) _ = ObserveTrialSave(save);
                    }
                    audio.Step(run, space);
                    if (!Playing || feedback.IsHitStopped)
                    {
                        if (feedback.IsHitStopped) accumulator = 0;
                        break;
                    }
                }
            }
            audio.Advance(run, IsTrialSelection, delta);
            if (!paused)
            {
                if (adventureActive && !drawerBlocking && !automation) UpdateAdventure(delta);
                if (!steppedFeedback) feedback.Step(delta, shakeDecay: 1.9f, fovDecay: 18f);
                bool hitStopped = feedback.IsHitStopped;
                BossPhase? bossPhase = run.ActiveBossPhase;
                float bossAura = bossPhase == BossPhase.Phase3Desperation
                    ? .82f + .18f * Mathf.Sin(Time.unscaledTime * 8f)
                    : bossPhase == BossPhase.Phase2Enrage ? .52f : 0f;
                Color bossAuraColor = bossPhase == BossPhase.Phase3Desperation
                    ? new Color(2.35f, .34f, .12f)
                    : new Color(1.55f, .62f, .16f);

                for (int actor = 0; actor < run.Count; actor++)
                {
                    var view = run.View(actor);
                    var fighter = space.Fighter(actor);
                    fighter.Controller.enabled = view.Vitality.Alive;
                    fighter.AdvanceVisuals(delta, actor == 1 && view.IsBoss && view.Vitality.Alive ? bossAura : 0f, bossAuraColor);
                    if (!hitStopped)
                    {
                        fighter.Pose(view, (float)run.Tick / CombatRun.StepsPerSecond, 1 - Mathf.Exp(-22 * delta),
                            actor == 0 && run.Weapon == PlayerWeapon.Bow, actor == 0 && run.DeflectRemaining > 0);
                    }
                }
                space.DrawArrows(run.AirborneArrows);
                space.Gates(run.Status == RunStatus.Proceed, 1 - Mathf.Exp(-7 * delta));
                world?.AdvanceLandmarks(Time.unscaledTime);
                if (!hitStopped) effects.Advance(run, space, delta);
                CameraPosition(delta);
            }
            if (uguiHud != null)
            {
                uguiHud.SetVisible(adventureActive);
                if (adventureActive) RefreshAdventureHud(delta);
            }
        }

        private bool Playing => ActivePvp == null && !IsTrialSelection && run.PracticeStage != AdventurePracticeStage.Complete &&
            (run.Status == RunStatus.Fighting || run.Status == RunStatus.Proceed);

        private async Task ObserveTrialSave(Task save)
        {
            try { await save; }
            catch (Exception error) { Debug.LogError($"Rain Pass could not save the trial record. {error}", this); }
        }

        private void TryActivateTechnique()
        {
            if (adventure == null || run == null || run.Status != RunStatus.Fighting) return;
            WeaponTechniqueSpec tech = adventure.GetEquippedTechnique(run.Weapon);
            if (!adventure.TryTriggerTechnique(run.Weapon))
            {
                uguiHud?.PlaySound(RainPassCombatUguiHud.SoundCancel, 0.58f);
                return;
            }

            bool isBow = run.Weapon == PlayerWeapon.Bow;
            AdventureCombatBalance balance = adventure.ComputeCombatBalance();
            int baseDamage = isBow ? balance.PlayerBowDamage : balance.PlayerSwordDamage;
            int burstDamage = Math.Max(1, (int)Math.Round(baseDamage * (tech != null ? tech.DamageMultiplier : 1.25f)));
            int burstPosture = Math.Max(1, (int)Math.Round(balance.PlayerPosturePressure * (tech != null ? tech.PostureMultiplier : 1.3f)));
            float reach = isBow ? 14f : 3.8f;

            PassFighter playerFighter = space.Fighter(0);
            playerFighter.TriggerTechniqueAnim(isBow, 0.30f);
            effects?.TriggerTechniqueVfx(playerFighter.Root.position, playerFighter.Root.forward, isBow);
            audio?.PlayTechnique(isBow, playerFighter.Focus);

            run.ApplyPlayerTechniqueBurst(burstDamage, burstPosture, reach);
            feedback.TriggerImpact(0.45f, 0.045f, 3.5f);
            uguiHud?.PlaySound(RainPassCombatUguiHud.SoundDeflectClang, 0.78f);
        }

        private void TryActivateCampfireTonic()
        {
            if (adventure == null || run == null || run.Status != RunStatus.Fighting) return;
            if (!adventure.TryUseCampfireTonic())
            {
                uguiHud?.PlaySound(RainPassCombatUguiHud.SoundCancel, 0.58f);
                return;
            }

            AdventureCombatBalance balance = adventure.ComputeCombatBalance();
            int healthRestore = Math.Max(25, (int)Math.Round(balance.PlayerMaxHealth * 0.35f));
            int postureRelief = Math.Max(30, (int)Math.Round(balance.PlayerMaxPosture * 0.45f));
            run.ApplyPlayerTonic(healthRestore, postureRelief);
            uguiHud?.PlaySound(RainPassCombatUguiHud.SoundSynergyUnlock, 0.76f);
        }

        private void CameraPosition(float delta)
        {
            var origin = space.Fighter(0).Root.position;
            var anchor = origin + Vector3.up * 1.58f;
            var focus = anchor + Quaternion.Euler(0, yaw, 0) * new Vector3(.79f, -.18f, 2f);
            if (run.Locked > 0 && run.Locked < run.Count && run.View(run.Locked).Vitality.Alive)
            {
                var targetFighter = space.Fighter(run.Locked);
                var target = targetFighter.Root.position;
                var toward = target - origin;
                float smoothYaw = delta <= 0 ? 1f : 1f - Mathf.Exp(-9f * delta);
                yaw = Mathf.LerpAngle(yaw, Mathf.Atan2(toward.x, toward.z) * Mathf.Rad2Deg, smoothYaw);
                float dist = toward.magnitude;
                float heightDelta = anchor.y - targetFighter.Focus.y;
                float targetPitch = Mathf.Clamp(20f - Mathf.Clamp(dist - 3.0f, 0f, 9f) * 0.8f + heightDelta * 3.2f, 10f, 27f);
                pitch = delta <= 0 ? targetPitch : Mathf.Lerp(pitch, targetPitch, 1f - Mathf.Exp(-6f * delta));
                focus = Vector3.Lerp(anchor, target + Vector3.up * 1.24f, .56f) + Quaternion.Euler(0, yaw, 0) * Vector3.right * .37f;
            }
            var offset = Quaternion.Euler(pitch, yaw, 0) * new Vector3(1.69f, .69f, -4.65f);
            if (fixedCamera)
            {
                offset = new Vector3(-4.5f, 3.6f, -7.0f);
                focus = origin + new Vector3(0, 1.35f, 4.5f);
            }
            float desiredDist = offset.magnitude;
            float targetDist = desiredDist;
            if (!fixedCamera && Physics.SphereCast(anchor, .22f, offset.normalized, out var hit, desiredDist,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                targetDist = hit.distance > .22f ? hit.distance - .18f : hit.distance * .5f;
            }
            if (delta <= 0 || fixedCamera || !hasCameraBase || targetDist < cameraClearance)
            {
                cameraClearance = targetDist;
            }
            else
            {
                cameraClearance = Mathf.Lerp(cameraClearance, targetDist, 1f - Mathf.Exp(-7.5f * delta));
            }
            if (!fixedCamera) offset = offset.normalized * Mathf.Max(.12f, cameraClearance);

            var desired = anchor + offset;
            if (delta <= 0 || fixedCamera || !hasCameraBase)
            {
                cameraBasePos = desired;
                hasCameraBase = true;
            }
            else
            {
                cameraBasePos = Vector3.Lerp(cameraBasePos, desired, 1f - Mathf.Exp(-18f * delta));
            }

            Vector3 postLerpShake = fixedCamera
                ? Vector3.zero
                : feedback.EvaluateCameraOffset(Quaternion.Euler(0, yaw, 0), amplitude: .16f);

            Vector3 finalPos = cameraBasePos + postLerpShake;
            if (!fixedCamera)
            {
                Vector3 toCamera = finalPos - anchor;
                if (toCamera.sqrMagnitude > .0025f && Physics.Linecast(anchor, finalPos, out var lineHit,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    float safeDist = lineHit.distance > .22f ? lineHit.distance - .16f : lineHit.distance * .5f;
                    finalPos = anchor + toCamera.normalized * safeDist;
                    cameraBasePos = finalPos;
                    cameraClearance = Mathf.Min(cameraClearance, safeDist);
                }
            }

            lens.transform.position = finalPos;
            Vector3 lookDir = focus - finalPos;
            if (lookDir.sqrMagnitude > .0001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(lookDir);
                Quaternion smoothedRot = delta <= 0 || fixedCamera
                    ? targetRot
                    : Quaternion.Slerp(lens.transform.rotation, targetRot, 1f - Mathf.Exp(-16f * delta));
                lens.transform.rotation = fixedCamera
                    ? smoothedRot
                    : smoothedRot * Quaternion.Euler(0f, 0f, feedback.RollKick);
            }
            lens.fieldOfView = fixedCamera ? 58f : feedback.EvaluateFov(58f);
        }

        private void ResetPresentation()
        {
            yaw = 0;
            pitch = 17;
            guard = false;
            forwardHeld = backHeld = leftHeld = rightHeld = 0;
            accumulator = 0;
            hasCameraBase = false;
            cameraClearance = 5f;
            stickCycleLatched = false;
            feedback.Reset();
            noticeUntil = 0;
            encounterPlayerPostureBroke = false;
            marshalFollowUpHit = false;
            effects.Reset();
            audio.Reset(run);
            for (int actor = 0; actor < run.Count; actor++)
            {
                var view = run.View(actor);
                var fighter = space.Fighter(actor);
                fighter.Controller.enabled = view.Vitality.Alive;
                fighter.Pose(view, 0, 1, actor == 0 && run.Weapon == PlayerWeapon.Bow);
            }
            if (adventureActive && run.Encounter == Encounter.Gate && lastPresentedEncounter != Encounter.Gate)
            {
                lastAnnouncedBossPhase = BossPhase.Phase1Opening;
                AdventureRegionSpec region = RainPassAdventureRules.GetRegion(adventure.CurrentRegion);
                uguiHud?.ShowTitleBanner(
                    region.BossName.ToUpperInvariant(),
                    $"CHAPTER {region.ChapterNumber} BOSS  ·  {region.Name.ToUpperInvariant()}",
                    new Color(0.95f, 0.34f, 0.26f, 1f),
                    2.8f);
            }
            lastPresentedEncounter = run.Encounter;
            CameraPosition(0);
            LockCursor(Playing && !TestVerificationHooks.PassEvidenceRequested);
        }

        private void ReceiveCue(CombatCue cue)
        {
            if (adventureActive && run.PracticeStage == AdventurePracticeStage.None) adventure.NotifyCombatCue(cue);
            if (cue.Target == 0)
            {
                if (cue.Result == ContactResult.Break && (IsFirstAdventureCourtyard || IsFirstSaltCauseway))
                    encounterPlayerPostureBroke = true;
                if ((cue.Result is ContactResult.Hit or ContactResult.Break or ContactResult.Fall) &&
                    run.Encounter == Encounter.Gate && IsFirstSaltCauseway && run.View(cue.Attacker).ComboStep > 1)
                    marshalFollowUpHit = true;
            }
            if (cue.Result == ContactResult.Fall || cue.Result == ContactResult.Finish)
                space.Fighter(cue.Target).Controller.enabled = false;
            space.TriggerHitFlash(cue);
            effects.Cue(cue, space);
            audio.Cue(cue, run, space);

            bool deflect = cue.Result == ContactResult.Deflect;
            bool bowInterrupt = cue.IsArrow && cue.Attacker == 0 && run.LastContactWasBowInterrupt;
            bool cinderWindupHit = bowInterrupt && adventureActive && run.Encounter == Encounter.Gate &&
                adventure.IsFirstClearPending(AdventureRegionId.EmberFoundry) && cue.Target == 1;
            bool playerTarget = cue.Target == 0;
            bool perfectDodge = cue.Result == ContactResult.Dodge && playerTarget && run.PracticeStage == AdventurePracticeStage.None;
            bool shadowStepCounter = cue.Attacker == 0 && !cue.IsArrow && run.LastContactWasPerfectDodgeCounter;
            if (playerTarget && (cue.Result == ContactResult.Hit || cue.Result == ContactResult.Break || cue.Result == ContactResult.Fall))
                uguiHud?.TriggerDamageVignette(cue.Result == ContactResult.Hit ? 0.68f : 0.90f);
            if ((cue.Attacker == 0 && (cue.Result == ContactResult.Hit || cue.Result == ContactResult.Break || cue.Result == ContactResult.Finish || cue.Result == ContactResult.Fall)) ||
                (deflect && playerTarget) || perfectDodge)
            {
                Color hitColor = deflect || bowInterrupt || perfectDodge || shadowStepCounter || cue.Result == ContactResult.Break || cue.Result == ContactResult.Finish
                    ? new Color(1f, 0.84f, 0.38f, 1f)
                    : Color.white;
                uguiHud?.TriggerHitConfirm(hitColor, deflect || bowInterrupt || perfectDodge || shadowStepCounter ? 0.24f : 0.16f);
            }
            if (bowInterrupt && cue.Target > 0 && cue.Target < run.Count)
                effects?.TriggerShockwave(space.Fighter(cue.Target).Focus, new Color(1f, 0.82f, 0.34f, 1f), 0.30f, 2.8f, 0.34f);
            if (perfectDodge)
            {
                PassFighter playerFighter = space.Fighter(0);
                effects?.TriggerShockwave(playerFighter.Focus, new Color(1f, 0.86f, 0.36f, 0.92f), 0.24f, 2.5f, 0.28f);
                playerFighter.TriggerHitFlash(new Color(2.4f, 1.9f, 0.65f), 0.24f);
                audio?.PlayPerfectDodge(playerFighter.Focus, cashedIn: false);
            }
            else if (shadowStepCounter && cue.Target > 0 && cue.Target < run.Count)
            {
                Vector3 targetFocus = space.Fighter(cue.Target).Focus;
                effects?.TriggerShockwave(targetFocus, new Color(1f, 0.84f, 0.34f, 0.95f), 0.32f, 3.0f, 0.34f);
                audio?.PlayPerfectDodge(targetFocus, cashedIn: true);
            }

            bool streakDeflect = deflect && playerTarget && run.RunDeflectStreak >= 2;
            notice = cinderWindupHit ? cue.Result switch
                {
                    ContactResult.Break => "POSTURE BROKEN · HAMMER STOPPED",
                    ContactResult.Fall => "CINDER SMITH DEFEATED",
                    _ => "POSTURE BONUS · HAMMER STILL COMING"
                }
                : bowInterrupt ? "BOW INTERRUPT!"
                : shadowStepCounter ? (cue.Result == ContactResult.Break ? "SHADOW STEP · POSTURE BROKEN!" : "SHADOW STEP!")
                : perfectDodge ? "PERFECT DODGE! · SHADOW STEP"
                : streakDeflect
                    ? (run.HasDeflectMomentum
                        ? $"DEFLECT x{run.RunDeflectStreak} · MOMENTUM!"
                        : $"DEFLECT x{run.RunDeflectStreak}!")
                : deflect ? (run.View(cue.Attacker).Broken ? "POSTURE BROKEN" : "DEFLECT")
                : cue.Result == ContactResult.Finish ? "FINISH"
                : cue.Result == ContactResult.Break ? (playerTarget ? "GUARD BROKEN" : "POSTURE BROKEN")
                : cue.Result == ContactResult.Guard && playerTarget ? "BLOCK"
                : cue.Result == ContactResult.Dodge && playerTarget ? "DODGED"
                : cue.Result == ContactResult.Hit && playerTarget && run.PracticeStage != AdventurePracticeStage.None ? "TRY AGAIN" : "";
            if (notice.Length > 0)
            {
                noticeColor = deflect || bowInterrupt || perfectDodge || shadowStepCounter || cue.Result == ContactResult.Finish
                    ? new Color(1f, .77f, .39f)
                    : new Color(.95f, .56f, .43f);
                noticeUntil = Time.unscaledTime + (bowInterrupt || streakDeflect || perfectDodge || shadowStepCounter ? .90f : .64f);
            }
            else noticeUntil = 0;

            bool interactive = !TestVerificationHooks.PassEvidenceRequested && evidenceInput == null && playingReplay == null;
            if (interactive)
            {
                Vector3 impactDir = space.Fighter(cue.Target).Root.position - space.Fighter(cue.Attacker).Root.position;
                impactDir.y = 0f;
                if (impactDir.sqrMagnitude > .001f) impactDir.Normalize();
                else impactDir = Quaternion.Euler(0, yaw, 0) * Vector3.forward;

                if (cue.Result == ContactResult.Break)
                {
                    feedback.TriggerImpact(shake: .72f, hitStopSeconds: 0.076f, fovPunchDegrees: 5.4f);
                    feedback.TriggerDirectionalPunch(impactDir * .19f, rollDegrees: playerTarget ? -1.8f : 1.4f);
                }
                else if (bowInterrupt)
                {
                    feedback.TriggerImpact(shake: .52f, hitStopSeconds: 0.048f, fovPunchDegrees: 3.6f);
                    feedback.TriggerDirectionalPunch(impactDir * .15f, rollDegrees: 0.8f);
                }
                else if (shadowStepCounter)
                {
                    feedback.TriggerImpact(shake: .50f, hitStopSeconds: 0.046f, fovPunchDegrees: 3.5f);
                    feedback.TriggerDirectionalPunch(impactDir * .15f, rollDegrees: 0.85f);
                }
                else if (perfectDodge)
                {
                    feedback.TriggerImpact(shake: .34f, hitStopSeconds: 0.036f, fovPunchDegrees: 2.8f);
                }
                else if (cue.Result == ContactResult.Finish)
                {
                    feedback.TriggerImpact(shake: .66f, hitStopSeconds: 0.070f, fovPunchDegrees: 4.8f);
                    feedback.TriggerDirectionalPunch(impactDir * .17f, rollDegrees: 1.2f);
                }
                else if (deflect)
                {
                    feedback.TriggerImpact(shake: .54f, hitStopSeconds: 0.044f, fovPunchDegrees: 3.4f);
                    feedback.TriggerDirectionalPunch(impactDir * .14f, rollDegrees: 0.9f);
                }
                else if (cue.Result == ContactResult.Fall)
                {
                    feedback.TriggerImpact(shake: .44f, hitStopSeconds: 0.036f, fovPunchDegrees: 2.4f);
                    feedback.TriggerDirectionalPunch(impactDir * .12f, rollDegrees: playerTarget ? -1.2f : 0.8f);
                }
                else if (cue.Result == ContactResult.Guard)
                {
                    feedback.TriggerImpact(shake: .22f, hitStopSeconds: 0.018f, fovPunchDegrees: 1.0f);
                    feedback.TriggerDirectionalPunch(impactDir * .08f);
                }
                else if (cue.Result == ContactResult.Hit)
                {
                    feedback.TriggerImpact(shake: playerTarget ? .36f : .28f, hitStopSeconds: 0.026f, fovPunchDegrees: 1.9f);
                    feedback.TriggerDirectionalPunch(impactDir * .11f, rollDegrees: playerTarget ? -0.9f : 0.4f);
                }
            }
            else if (deflect || bowInterrupt || perfectDodge || shadowStepCounter || playerTarget)
            {
                feedback.TriggerShake(deflect || bowInterrupt || perfectDodge || shadowStepCounter ? .54f : .32f);
            }
        }

        private void Receive(InputActionEvent message)
        {
            if (ActivePvp != null)
            {
                ActivePvp.ReceiveInput(message);
                return;
            }
            if (run == null || IsTrialSelection || TestVerificationHooks.PassEvidenceRequested || playingReplay != null || uguiHud?.IsDrawerOpen == true) return;
            bool pressed = message.Phase == InputActionPhase.Pressed;
            bool held = message.Phase != InputActionPhase.Released;
            switch (message.Action)
            {
                case "forward": forwardHeld = message.Value; break;
                case "back": backHeld = message.Value; break;
                case "right": rightHeld = message.Value; break;
                case "left": leftHeld = message.Value; break;
                case "guard": guard = held; if (pressed) run.Queue(CombatButtons.Guard); break;
                case "attack":
                    if (pressed) run.Queue(CombatButtons.AttackPressed);
                    else if (!held) run.Queue(CombatButtons.AttackReleased);
                    break;
                case "sword": if (pressed) run.Queue(CombatButtons.EquipSword); break;
                case "bow": if (pressed) run.Queue(CombatButtons.EquipBow); break;
                case "lock": if (pressed) run.Queue(CombatButtons.Lock); break;
                case "dodge": if (pressed) run.Queue(CombatButtons.Dodge); break;
                case "pause":
                    if (pressed && run.PracticeStage != AdventurePracticeStage.Complete) run.TogglePause();
                    break;
                case "retry": if (pressed && !Playing && (run.TrialOpponent != null || run.Status != RunStatus.Victory)) RetryEncounter(); break;
                case "restart":
                    if (pressed && !Playing && !commission && !adventureActive)
                    {
                        if (run.TrialOpponent != null) ShowTrialSelection();
                        else RestartRun();
                    }
                    break;
                case "debug": if (pressed) debug = !debug; break;
                case "fixed": if (pressed) fixedCamera = !fixedCamera; break;
            }
        }

        private void OnGUI()
        {
            if (hud == null || run == null || playingReplay != null || ActivePvp != null) return;
            if (IsTrialSelection)
            {
                hud.DrawTrialSelection(this, opponents, trials, mapBossOptions, trialCatalogError, mapBossError, ref opponentScroll);
                if (IsTrialSelection && !commission && !TestVerificationHooks.PassEvidenceRequested) DrawPvpEntry();
                return;
            }
            if (adventureActive) return;
            if (uguiHud == null || !uguiHud.IsVisible)
            {
                hud.Draw(run, space, lens, debug, EffectiveEnvironmentParameters.seed, world.LayoutDigest,
                    Time.unscaledTime < noticeUntil ? notice : "", noticeColor, drawStatusOverlay: !commission);
            }
            if (run.TrialOpponent != null && !Playing) hud.DrawTrialResult(this, trials);
            else if (!commission && !TestVerificationHooks.PassEvidenceRequested && !Playing && GUI.Button(new Rect(Screen.width / 2f - 90f, Screen.height * .67f, 180f, 30f), "Route and trial selection"))
                ShowTrialSelection();
        }

        private static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        protected override void OnClosing()
        {
            CleanupRuntimeResources();
            base.OnClosing();
        }

        protected override void OnDestroy()
        {
            CleanupRuntimeResources();
            recording?.Dispose();
            inputEvents?.Dispose();
            world?.Dispose();
            original.World?.Dispose();
            if (previousRender != null && gameObject.scene == UnityEngine.SceneManagement.SceneManager.GetActiveScene())
                previousRender.Restore();
            if (run != null) LockCursor(false);
            base.OnDestroy();
        }

        private void CleanupRuntimeResources()
        {
            if (run != null)
            {
                run.Cue -= ReceiveCue;
                run.Rebuilt -= ResetPresentation;
            }
            if (original.Run != null && original.Run != run)
            {
                original.Run.Cue -= ReceiveCue;
                original.Run.Rebuilt -= ResetPresentation;
            }
            audio?.Sleep();
            original.Audio?.Sleep();
            uguiHud?.ReleaseAudio();
            uguiHud?.Dispose();
            uguiHud = null;
        }

        private sealed class RenderState
        {
            private bool fog;
            private FogMode mode;
            private float density;
            private Color color, sky, equator, ground;
            private UnityEngine.Rendering.AmbientMode ambientMode;

            public void Capture()
            {
                fog = RenderSettings.fog;
                mode = RenderSettings.fogMode;
                density = RenderSettings.fogDensity;
                color = RenderSettings.fogColor;
                sky = RenderSettings.ambientSkyColor;
                equator = RenderSettings.ambientEquatorColor;
                ground = RenderSettings.ambientGroundColor;
                ambientMode = RenderSettings.ambientMode;
            }

            public void Restore()
            {
                RenderSettings.fog = fog;
                RenderSettings.fogMode = mode;
                RenderSettings.fogDensity = density;
                RenderSettings.fogColor = color;
                RenderSettings.ambientMode = ambientMode;
                RenderSettings.ambientSkyColor = sky;
                RenderSettings.ambientEquatorColor = equator;
                RenderSettings.ambientGroundColor = ground;
            }
        }
    }
}
