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
        private bool adventureVictoryRecorded;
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
        private readonly UnityFeedbackRig feedback = new UnityFeedbackRig();
        private string notice = "";
        private Color noticeColor;
        private double accumulator;
        private RenderState previousRender;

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
            adventureVictoryRecorded = false;
            adventure?.ResetEncounterRuntime();
            run.Restart();
        }

        public void RetryEncounter()
        {
            if (ActivePvp != null || trials?.IsSaving == true) return;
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
            expedition = false;
            if (original.World != null)
            {
                audio.Sleep();
                world.Root.SetActive(false);
                world.Dispose();
                (world, space, run, effects, audio) = original;
                original = default;
                world.Root.SetActive(true);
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

        private bool StartRoute(CombatMap map)
        {
            Debug.Log($"Rain Pass stage=route-building map={map.Name} boss={map.Boss.Name} config={BossConfigurationHash}.", this);
            PassWorld previousWorld = null;
            var nextWorld = BuildWorld(false, false, map);
            try
            {
                var nextSpace = new PassSpace(nextWorld, characterScale);
                var nextRun = new CombatRun(nextSpace, map);
                var nextEffects = new PassEffects(nextWorld, effectsShader, map.Id == CombatMapId.CedarGrove ? rainDensity / 3 : 0);
                var nextAudio = new PassAudio(nextWorld, soundVolume, musicVolume);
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
            adventureVictoryRecorded = false;
            adventure?.ResetEncounterRuntime();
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
            audio.SetMix(master * (settings.BusMuted["music"] ? 0 : settings.BusVolumes["music"]),
                master * (settings.BusMuted["sfx"] ? 0 : settings.BusVolumes["sfx"]));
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

            IReadOnlyList<TrialOpponent> catalog;
            try { catalog = await TrialCatalog.LoadAsync(ReadConfiguration("Opponents")); }
            catch (Exception error)
            {
                trialCatalogError = "Opponent configuration could not be loaded. See the log for details.";
                Debug.LogError($"Rain Pass configuration (rain-pass-opponents.json) failed. {error}", this);
                return;
            }
            var saveDirectory = Path.Combine(UnityEngine.Application.persistentDataPath, "RainPassTrials");
            trials = new TrialSession(run, saveDirectory);
            try { await trials.OpenAsync(); }
            catch (Exception error) { Debug.LogError($"Rain Pass could not read records from '{saveDirectory}'. {error}", this); }
            if (this != null)
            {
                opponents = catalog;
                Debug.Log($"Rain Pass stage=selection-ready opponents={catalog.Count}.", this);
            }
            if (this != null && !TestVerificationHooks.PassEvidenceRequested)
            {
                string adventureDirectory = Path.Combine(UnityEngine.Application.persistentDataPath, "RainPassAdventure");
                adventure = new RainPassAdventureSession(adventureDirectory);
                try { await adventure.OpenAsync(); }
                catch (Exception error) { Debug.LogError($"Rain Pass could not read adventure save from '{adventureDirectory}'. {error}", this); }
                if (this != null && ActivePvp == null)
                {
                    uguiHud = new RainPassCombatUguiHud(transform, adventure, OnAdventureRegionSelected, OnAdventureLoadoutChanged);
                    uguiHud.SetVisible(false);
                }
            }
        }

        private static byte[] ReadConfiguration(string id)
        {
            var asset = Resources.Load<TextAsset>("AwithConfiguration/Test/" + id);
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
            RenderSettings.fogDensity = map?.Id == CombatMapId.CedarGrove ? .031f : .018f;
            RenderSettings.fogColor = map != null ? PassWorld.RoutePalette.For(map.Id).Sky : EffectiveEnvironmentParameters.fogColor;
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
            moon.localRotation = Quaternion.Euler(43, -126, 0);
            var key = moon.gameObject.AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 1.15f;
            key.color = map != null ? PassWorld.RoutePalette.For(map.Id).Key : parameters.moonlight;
            key.shadows = LightShadows.Soft;
            var bounce = PassWorld.Group("Sky rim", built.Root.transform);
            bounce.localRotation = Quaternion.Euler(25, 92, 0);
            var fill = bounce.gameObject.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.intensity = .32f;
            fill.color = new Color(.47f, .78f, 1);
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
            if (!automation && focused && uguiHud != null && !IsTrialSelection && (Playing || uguiHud.IsDrawerOpen))
            {
                if (Input.GetKeyDown(KeyCode.Tab))
                {
                    uguiHud.SetVisible(true);
                    uguiHud.ToggleDrawer();
                }
                else if (adventure != null && !uguiHud.IsDrawerOpen && Playing)
                {
                    if (Input.GetKeyDown(KeyCode.E)) TryActivateTechnique();
                    else if (Input.GetKeyDown(KeyCode.Q)) TryActivateCampfireTonic();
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
            if (!automation && Playing && focused && !drawerBlocking)
            {
                if (Cursor.lockState == CursorLockMode.Locked && run.Locked == 0)
                {
                    yaw += Input.GetAxisRaw("Mouse X") * 2.1f;
                    pitch = Mathf.Clamp(pitch - Input.GetAxisRaw("Mouse Y") * 1.55f, 6, 43);
                }
                if (run.Locked == 0)
                {
                    var look = RainPassGamepad.Look;
                    yaw += look.x * 155 * delta;
                    pitch = Mathf.Clamp(pitch - look.y * 95 * delta, 6, 43);
                }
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
                    if (!Playing) break;
                }
            }
            audio.Advance(run, IsTrialSelection, delta);
            if (!paused)
            {
                if (!automation && !drawerBlocking && adventure != null && !IsTrialSelection)
                {
                    adventure.Tick(delta);
                    if (run.Status == RunStatus.Victory && !adventureVictoryRecorded && !commission && run.TrialOpponent == null)
                    {
                        adventureVictoryRecorded = true;
                        adventure.RecordRegionVictory(adventure.CurrentRegion, run.Tick);
                        uguiHud?.PlaySound(RainPassCombatUguiHud.SoundVictoryFanfare, 0.80f);
                        _ = ObserveAdventureSave(adventure.SaveAsync());
                    }
                }
                for (int actor = 0; actor < run.Count; actor++)
                {
                    var view = run.View(actor);
                    var fighter = space.Fighter(actor);
                    fighter.Controller.enabled = view.Vitality.Alive;
                    fighter.Pose(view, (float)run.Tick / CombatRun.StepsPerSecond, 1 - Mathf.Exp(-22 * delta), actor == 0 && run.Weapon == PlayerWeapon.Bow);
                }
                space.DrawArrows(run.AirborneArrows);
                space.Gates(run.Status == RunStatus.Proceed, 1 - Mathf.Exp(-7 * delta));
                effects.Advance(run, space, delta);
                if (automation || !Playing || !focused || drawerBlocking) feedback.Step(delta, shakeDecay: 1.9f, fovDecay: 18f);
                CameraPosition(delta);
            }
            if (uguiHud != null)
            {
                bool showUgui = !TestVerificationHooks.PassEvidenceRequested && ActivePvp == null && playingReplay == null &&
                    !IsTrialSelection && (Playing || uguiHud.IsDrawerOpen);
                uguiHud.SetVisible(showUgui);
                if (showUgui)
                    uguiHud.Refresh(run, space, lens, Time.unscaledTime < noticeUntil ? notice : "", noticeColor);
            }
        }

        private bool Playing => ActivePvp == null && !IsTrialSelection &&
            (run.Status == RunStatus.Fighting || run.Status == RunStatus.Proceed);

        private async Task ObserveTrialSave(Task save)
        {
            try { await save; }
            catch (Exception error) { Debug.LogError($"Rain Pass could not save the trial record. {error}", this); }
        }

        private async Task ObserveAdventureSave(Task save)
        {
            try { await save; }
            catch (Exception error) { Debug.LogError($"Rain Pass could not save adventure progress. {error}", this); }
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

            AdventureCombatBalance balance = adventure.ComputeCombatBalance();
            int baseDamage = run.Weapon == PlayerWeapon.Bow ? balance.PlayerBowDamage : balance.PlayerSwordDamage;
            int burstDamage = Math.Max(1, (int)Math.Round(baseDamage * (tech != null ? tech.DamageMultiplier : 1.25f)));
            int burstPosture = Math.Max(1, (int)Math.Round(balance.PlayerPosturePressure * (tech != null ? tech.PostureMultiplier : 1.3f)));
            float reach = run.Weapon == PlayerWeapon.Bow ? 14f : 3.8f;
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

        private static CombatMap FindRouteMap(CombatMapId id)
        {
            for (int i = 0; i < CombatMap.Routes.Count; i++)
            {
                if (CombatMap.Routes[i].Id == id) return CombatMap.Routes[i];
            }
            return null;
        }

        private void OnAdventureRegionSelected(AdventureRegionId regionId)
        {
            if (adventure == null) return;
            if (!commission && run?.TrialOpponent == null && !TestVerificationHooks.PassEvidenceRequested && ActivePvp == null)
            {
                AdventureRegionSpec region = RainPassAdventureRules.GetRegion(regionId);
                CombatMapId targetMapId = RainPassAdventureSession.MapBiomeToCombatMapId(region.Biome);
                CombatMap targetMap = FindRouteMap(targetMapId);
                if (targetMap != null)
                {
                    uguiHud?.SetDrawerOpen(false);
                    StartRoute(targetMap);
                    adventure.ApplyToCombatRun(run);
                }
            }
            _ = ObserveAdventureSave(adventure.SaveAsync());
        }

        private void OnAdventureLoadoutChanged()
        {
            if (adventure == null) return;
            if (run != null && !commission && run.TrialOpponent == null && !TestVerificationHooks.PassEvidenceRequested && ActivePvp == null)
                adventure.ApplyToCombatRun(run);
            _ = ObserveAdventureSave(adventure.SaveAsync());
        }

        private void CameraPosition(float delta)
        {
            var origin = space.Fighter(0).Root.position;
            var anchor = origin + Vector3.up * 1.58f;
            var focus = anchor + Quaternion.Euler(0, yaw, 0) * new Vector3(.79f, -.18f, 2f);
            if (run.Locked > 0)
            {
                var target = space.Fighter(run.Locked).Root.position;
                var toward = target - origin;
                yaw = Mathf.LerpAngle(yaw, Mathf.Atan2(toward.x, toward.z) * Mathf.Rad2Deg, 1 - Mathf.Exp(-9 * delta));
                focus = Vector3.Lerp(anchor, target + Vector3.up * 1.24f, .56f) + Quaternion.Euler(0, yaw, 0) * Vector3.right * .37f;
            }
            var offset = Quaternion.Euler(pitch, yaw, 0) * new Vector3(1.69f, .69f, -4.65f);
            if (fixedCamera)
            {
                offset = new Vector3(-4.5f, 3.6f, -7.0f);
                focus = origin + new Vector3(0, 1.35f, 4.5f);
            }
            if (Physics.SphereCast(anchor, .19f, offset.normalized, out var hit, offset.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) offset = offset.normalized * Mathf.Max(.28f, hit.distance - .16f);
            var desired = anchor + offset;
            desired += feedback.EvaluateCameraOffset(Quaternion.Euler(0, yaw, 0), amplitude: .14f);
            lens.transform.position = delta <= 0 || fixedCamera ? desired : Vector3.Lerp(lens.transform.position, desired, 1 - Mathf.Exp(-18 * delta));
            lens.transform.rotation = Quaternion.LookRotation(focus - lens.transform.position);
            lens.fieldOfView = fixedCamera ? 58f : feedback.EvaluateFov(58f);
        }

        private void ResetPresentation()
        {
            yaw = 0;
            pitch = 17;
            guard = false;
            forwardHeld = backHeld = leftHeld = rightHeld = 0;
            accumulator = 0;
            feedback.Reset();
            noticeUntil = 0;
            effects.Reset();
            audio.Reset(run);
            CameraPosition(0);
            LockCursor(Playing && !TestVerificationHooks.PassEvidenceRequested);
        }

        private void ReceiveCue(CombatCue cue)
        {
            adventure?.NotifyCombatCue(cue);
            if (cue.Result == ContactResult.Fall || cue.Result == ContactResult.Finish)
                space.Fighter(cue.Target).Controller.enabled = false;
            effects.Cue(cue, space);
            audio.Cue(cue, run, space);
            bool deflect = cue.Result == ContactResult.Deflect;
            bool playerTarget = cue.Target == 0;
            notice = deflect ? (run.View(cue.Attacker).Broken ? "POSTURE BROKEN" : "DEFLECT")
                : cue.Result == ContactResult.Finish ? "FINISH"
                : cue.Result == ContactResult.Break ? (playerTarget ? "GUARD BROKEN" : "POSTURE BROKEN")
                : cue.Result == ContactResult.Guard && playerTarget ? "BLOCK" : "";
            if (notice.Length > 0)
            {
                noticeColor = deflect || cue.Result == ContactResult.Finish ? new Color(1f, .77f, .39f) : new Color(.95f, .56f, .43f);
                noticeUntil = Time.unscaledTime + .64f;
            }
            else noticeUntil = 0;
            if (deflect || playerTarget) feedback.TriggerShake(deflect ? .54f : .32f);
            bool interactive = !TestVerificationHooks.PassEvidenceRequested && evidenceInput == null && playingReplay == null;
            if (interactive)
            {
                if (cue.Result == ContactResult.Finish || cue.Result == ContactResult.Break)
                    feedback.TriggerImpact(shake: .62f, hitStopSeconds: 0.068f, fovPunchDegrees: 4.6f);
                else if (deflect)
                    feedback.TriggerImpact(shake: .54f, hitStopSeconds: 0.042f, fovPunchDegrees: 3.2f);
                else if (cue.Result == ContactResult.Hit)
                    feedback.TriggerImpact(shake: .28f, hitStopSeconds: 0.024f, fovPunchDegrees: 1.8f);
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
                case "pause": if (pressed) run.TogglePause(); break;
                case "retry": if (pressed && !Playing && (run.TrialOpponent != null || run.Status != RunStatus.Victory)) RetryEncounter(); break;
                case "restart":
                    if (pressed && !Playing && !commission)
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
            uguiHud?.Dispose();
            uguiHud = null;
            base.OnClosing();
        }

        protected override void OnDestroy()
        {
            uguiHud?.Dispose();
            uguiHud = null;
            recording?.Dispose();
            inputEvents?.Dispose();
            world?.Dispose();
            original.World?.Dispose();
            if (previousRender != null && gameObject.scene == UnityEngine.SceneManagement.SceneManager.GetActiveScene())
                previousRender.Restore();
            if (run != null) LockCursor(false);
            base.OnDestroy();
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
