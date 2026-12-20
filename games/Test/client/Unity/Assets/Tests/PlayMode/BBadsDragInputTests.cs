using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AwithGameFrame.Gameplay.Input;
using BBads.Audio;
using BBads.Backpack;
using BBads.Combat;
using BBads.Data;
using BBads.Timeline;
using BBads.UI;
using NUnit.Framework;
using Test.Application.BBads;
using Test.Application.BBads.Session;
using Test.Client.BBads;
using Test.Domain.BBads;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Test.Client.Tests
{
    public sealed class BBadsDragInputTests
    {
        static readonly Vector2Int FishAnchor = new Vector2Int(3, 2);
        static readonly Vector2Int CatAnchor = new Vector2Int(4, 1);

        readonly List<BackpackPlacementKind> placements = new List<BackpackPlacementKind>();
        readonly List<string> summons = new List<string>();

        BackpackController backpack;
        BackpackPresenter presenter;
        CardDragInfoView card;
        EventSystem eventSystem;
        StandaloneInputModule inputModule;
        MouseInput mouse;
        GraphicRaycaster raycaster;
        RectTransform grid;
        RectTransform tray;
        Scene overlappingBattle;

        [UnitySetUp]
        public IEnumerator OpenBattle()
        {
            placements.Clear();
            summons.Clear();
            yield return SceneManager.LoadSceneAsync("BBadsBattle");
            backpack = Object.FindFirstObjectByType<BackpackController>();
            presenter = Object.FindFirstObjectByType<BackpackPresenter>();
            card = Object.FindFirstObjectByType<CardDragInfoView>(FindObjectsInactive.Include);
            var runner = Object.FindFirstObjectByType<ScenarioRunner>();
            backpack.SetAutoPlaceItems(false);
            backpack.PlacementCompleted += result => placements.Add(result.Kind);
            backpack.SummonRequested += (id, _) => summons.Add(id);

            eventSystem = EventSystem.current;
            Assert.That(eventSystem.gameObject.scene.name, Is.EqualTo("BBadsBattle"));
            inputModule = eventSystem.GetComponent<StandaloneInputModule>();
            Assert.That(inputModule, Is.Not.Null);
            mouse = eventSystem.gameObject.AddComponent<MouseInput>();
            inputModule.inputOverride = mouse;
            SetFocus(true);

            var rects = presenter.GetComponentsInChildren<RectTransform>(true);
            grid = rects.Single(rect => rect.name == "GridCells");
            tray = rects.Single(rect => rect.name == "Tray");
            raycaster = grid.GetComponentInParent<GraphicRaycaster>();
            Assert.That(raycaster, Is.Not.Null);
            Assert.That(raycaster.eventCamera, Is.Not.Null);
            yield return null;
            runner.Tick(9f);
            runner.Pause();
            Assert.That(backpack.TrayItems.Select(item => item.Definition.id),
                Is.EqualTo(new[] { "Fish1", "CatRocket1" }));
            var fish = FindItem("Fish1", ItemViewOrigin.Tray);
            yield return Await(() => Mathf.Abs(fish.RectTransform.anchoredPosition.y) < 1f,
                "spawned items settle into the tray");
            Canvas.ForceUpdateCanvases();
        }

        [UnityTearDown]
        public IEnumerator ReleaseInput()
        {
            if (inputModule != null)
                inputModule.inputOverride = null;
            if (mouse != null)
                Object.Destroy(mouse);
            if (overlappingBattle.IsValid() && overlappingBattle.isLoaded)
                yield return SceneManager.UnloadSceneAsync(overlappingBattle);
            overlappingBattle = default;
            yield return null;
        }

        [UnityTest]
        public IEnumerator LegalDropAndOccupiedDropPreserveItemsAndCells()
        {
            var fishTarget = ItemCenter(FishAnchor);
            var fish = FindItem("Fish1", ItemViewOrigin.Tray);
            var cat = FindItem("CatRocket1", ItemViewOrigin.Tray);
            int catTrayId = cat.SourceId;

            Assert.That(Raycast(fishTarget).gameObject.name, Is.EqualTo("BG"),
                "empty grid resolves to the scene background graphic");
            BeginDrag(fish, fishTarget);
            Assert.That(card.DropHint, Is.EqualTo("Place here · no adjacent cats"));
            Assert.That(ActiveDropMarkers(), Is.EqualTo(2));
            Assert.That(backpack.Model.Items, Is.Empty, "preview leaves the bag untouched");
            SendMouse(fishTarget, up: true);
            AssertOccupancy("Fish1", FishAnchor);
            Assert.That(backpack.Model.Items.Count, Is.EqualTo(1));
            Assert.That(placements, Is.EqualTo(new[] { BackpackPlacementKind.Place }));
            Assert.That(ActiveDropMarkers(), Is.Zero);

            BeginDrag(cat, fishTarget);
            Assert.That(card.DropHint, Is.EqualTo("Item does not fit here"));
            Assert.That(ActiveDropMarkers(), Is.EqualTo(2));
            SendMouse(fishTarget, up: true);
            AssertOccupancy("Fish1", FishAnchor);
            Assert.That(backpack.Model.Items.Count, Is.EqualTo(1));
            Assert.That(backpack.TrayItems.Single().TrayId, Is.EqualTo(catTrayId));
            Assert.That(backpack.TrayItems.Single().Definition.id, Is.EqualTo("CatRocket1"));
            Assert.That(placements.Count, Is.EqualTo(1));
            Assert.That(summons, Is.Empty);

            yield return Await(() => Mathf.Abs(cat.RectTransform.anchoredPosition.y) < 1f,
                "rejected cat returns to its tray slot");
        }

        [UnityTest]
        public IEnumerator AdjacentDropsSummonOnceAndReturningFishClearsBothCells()
        {
            Drag(FindItem("Fish1", ItemViewOrigin.Tray), ItemCenter(FishAnchor));
            Vector2 catCenter = ItemCenter(CatAnchor);
            BeginDrag(FindItem("CatRocket1", ItemViewOrigin.Tray), catCenter);
            Assert.That(card.DropHint, Is.EqualTo("Place here · charged by 1 fish"));
            Assert.That(ActiveDropMarkers(), Is.EqualTo(4), "two target cells and two linked fish cells");
            Assert.That(summons, Is.Empty);
            SendMouse(catCenter, up: true);
            AssertOccupancy("Fish1", FishAnchor);
            AssertOccupancy("CatRocket1", CatAnchor);
            Assert.That(backpack.TrayItems, Is.Empty);

            yield return Await(() => summons.Count > 0, "adjacent fish charges the cat and summons", 8f);
            Assert.That(summons, Is.EqualTo(new[] { "CatRocket1" }));

            var fish = FindItem("Fish1", ItemViewOrigin.Grid);
            var original = backpack.Model.Items[fish.SourceId];
            Drag(fish, ScreenCenter(tray));
            var returned = backpack.TrayItems.Single();
            Assert.That(returned.Definition.id, Is.EqualTo("Fish1"));
            Assert.That(returned.HasRuntimeState, Is.True);
            Assert.That(returned.CooldownRemaining, Is.EqualTo(original.CooldownRemaining));
            Assert.That(backpack.Model.TryGetItemAt(FishAnchor, out _), Is.False);
            Assert.That(backpack.Model.TryGetItemAt(FishAnchor + Vector2Int.up, out _), Is.False);
            AssertOccupancy("CatRocket1", CatAnchor);
            Assert.That(backpack.Model.Items.Count, Is.EqualTo(1));
            Assert.That(placements, Is.EqualTo(new[]
            {
                BackpackPlacementKind.Place, BackpackPlacementKind.Place, BackpackPlacementKind.ReturnToTray
            }));
            yield return new WaitForSeconds(3f);
            Assert.That(summons, Is.EqualTo(new[] { "CatRocket1" }));
        }

        [UnityTest]
        public IEnumerator MergePreviewUsesTheUpgradeAndConsumesOneItemOnlyOnDrop()
        {
            Assert.That(backpack.TryPlaceNew("Fish1", FishAnchor, out var existing), Is.True);
            Vector2 target = ItemCenter(FishAnchor);
            BeginDrag(FindItem("Fish1", ItemViewOrigin.Tray), target);
            Assert.That(card.DropHint, Is.EqualTo("Merge into Fish Lv.2 · no adjacent cats"));
            Assert.That(ActiveDropMarkers(), Is.EqualTo(2));
            Assert.That(backpack.Model.Items[existing.InstanceId], Is.SameAs(existing));
            Assert.That(backpack.TrayItems.Count, Is.EqualTo(2));

            SendMouse(target, up: true);
            AssertOccupancy("Fish2", FishAnchor);
            Assert.That(placements, Is.EqualTo(new[] { BackpackPlacementKind.Merge }));
            Assert.That(backpack.TrayItems.Single().Definition.id, Is.EqualTo("CatRocket1"));
            Assert.That(ActiveDropMarkers(), Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator CampaignDeploysPurchasesAndRunsTheFirstTwoDistinctStages()
        {
            var hud = Object.FindFirstObjectByType<BBadsCampaignHud>();
            Assert.That(hud, Is.Not.Null);
            ScenarioRunner runner = hud.BoundScenarioRunner;
            ScenarioDefinition authored = runner.Scenario;
            int authoredSpawnCount = authored.EnemySpawns.Count;
            var spawns = new List<EnemySpawnEvent>();
            runner.EnemySpawnRequested += spawns.Add;
            backpack.SetAutoPlaceItems(true);
            hud.SetOverlayOpen(true);
            Button Button(string name) => hud.GetComponentsInChildren<Button>(true)
                .Single(button => button.name == name);

            Button("PlacementModeButton").onClick.Invoke();
            Assert.That(backpack.AutoPlaceItems, Is.True, "scheduled scenario placement has its own setting");
            Button("BuyBtn_0").onClick.Invoke();
            Assert.That(hud.Session.Inventory.Count, Is.EqualTo(1));
            Button("DeployStageBtn").onClick.Invoke();
            Assert.That(hud.IsOverlayOpen, Is.False);
            Assert.That(hud.LiveGrantedItemCount, Is.EqualTo(1));
            Assert.That(backpack.Model.Items, Is.Empty);
            Assert.That(backpack.TrayItems, Has.Count.EqualTo(1));
            Assert.That(runner.Scenario.ScenarioId, Is.EqualTo("campaign_1"));
            Assert.That(hud.BoundCombatWorld.Actors, Is.Empty, "practice actors return to the pool at deployment");
            Assert.That(hud.DeploySelectedStage(), Is.False, "repeat deploy cannot restart a live stage");

            runner.Tick(11.9f);
            Assert.That(spawns, Is.Empty, "starter fish and cat have time to arrive");
            runner.Tick(0.2f);
            yield return Await(() => hud.BoundCombatWorld.Actors.Any(actor => actor.Camp == UnitCamp.Enemy),
                "real spawner instantiated the first campaign enemy");
            CombatActor firstEnemy = hud.BoundCombatWorld.Actors.First(actor => actor.Camp == UnitCamp.Enemy);
            string firstEnemyId = firstEnemy.Definition.id;
            float firstEnemyHealth = firstEnemy.Definition.maxHealth;
            float firstEnemyAttack = firstEnemy.Definition.attack;

            float playback = backpack.Clock.PlaybackSpeed;
            backpack.Clock.SetPlaybackSpeed(4f);
            yield return Await(() => !hud.IsCampaignStageActive, "first stage reaches its survival result on the battle clock", 22f);
            backpack.Clock.SetPlaybackSpeed(playback);
            Assert.That(spawns, Has.Count.EqualTo(4));
            Assert.That(summons, Does.Contain("CatRocket1"), "starter fish powered a real summon");
            Assert.That(hud.Session.GetStageStars(1), Is.GreaterThan(0));
            Assert.That(hud.Session.CurrentStageNumber, Is.EqualTo(2));
            yield return null;
            Assert.That(hud.BoundCombatWorld.Actors, Is.Empty, "completed stage clears its actors before shopping");

            spawns.Clear();
            hud.SetOverlayOpen(true);
            Button("DeployStageBtn").onClick.Invoke();
            Assert.That(runner.Scenario.ScenarioId, Is.EqualTo("campaign_2"));
            runner.Tick(12.1f);
            yield return Await(() => hud.BoundCombatWorld.Actors.Any(actor => actor.Camp == UnitCamp.Enemy),
                "real spawner instantiated the second stage formation");
            CombatActor nextEnemy = hud.BoundCombatWorld.Actors.First(actor => actor.Camp == UnitCamp.Enemy);
            Assert.That(nextEnemy.Definition.id, Is.EqualTo(firstEnemyId));
            Assert.That(nextEnemy.Definition.maxHealth, Is.EqualTo(firstEnemyHealth * 1.08f).Within(0.01f));
            Assert.That(nextEnemy.Definition.attack, Is.EqualTo(firstEnemyAttack * 1.05f).Within(0.01f));

            runner.Tick(runner.Scenario.Duration);
            Assert.That(spawns, Has.Count.EqualTo(5));
            Assert.That(hud.Session.CurrentStageNumber, Is.EqualTo(3));
            Assert.That(authored.ScenarioId, Is.EqualTo("demo_001"));
            Assert.That(authored.EnemySpawns, Has.Count.EqualTo(authoredSpawnCount));
        }

        [UnityTest]
        public IEnumerator FrostMistSlowsLiveFishUntilBattleTimeExpires()
        {
            var hud = Object.FindFirstObjectByType<BBadsCampaignHud>();
            BBadsCampaignSession session = hud.Session;
            for (int stage = 1; stage < 6; stage++)
            {
                Assert.That(session.BeginStageCombat(), Is.True);
                session.CompleteStageVictory(1f);
            }
            hud.SelectStage(6);
            hud.SetOverlayOpen(true);
            Text forecast = hud.GetComponentsInChildren<Text>().Single(label => label.name == "StageInfoText");
            Assert.That(forecast.text, Does.Contain("Frost Mist"));
            Assert.That(forecast.text, Does.Contain("45s"));
            Assert.That(forecast.text, Does.Contain("Tide Charge"));

            Assert.That(hud.DeploySelectedStage(), Is.True);
            Assert.That(backpack.TryPlaceNew("Fish1", FishAnchor, out var fish), Is.True);
            Text hazard = hud.GetComponentsInChildren<Text>().Single(label => label.name == "ChargeHazardText");
            Assert.That(hazard.text, Does.Contain("Frost Mist"));
            Assert.That(backpack.ChargeRate, Is.EqualTo(0.9375f).Within(0.0001f));
            Assert.That(fish.CooldownRemaining, Is.EqualTo(2.6f).Within(0.0001f));

            float initialProgress = fish.CooldownRemaining;
            yield return Await(() => fish.CooldownRemaining < initialProgress, "fish accrues Frost Mist progress");
            Assert.That(initialProgress - fish.CooldownRemaining,
                Is.EqualTo(backpack.Clock.Delta * 0.9375f).Within(0.001f));

            backpack.Clock.SetPlaybackSpeed(0f);
            session.Tick(effectSeconds: 0.0, notificationSeconds: 90.0);
            float pausedProgress = fish.CooldownRemaining;
            yield return null;
            Assert.That(session.IsChargeHazardActive(BBadsHazardKind.FrostMist), Is.True);
            Assert.That(fish.CooldownRemaining, Is.EqualTo(pausedProgress));

            session.Tick(effectSeconds: BBadsCampaignSession.StageHazardDurationSeconds, notificationSeconds: 0.0);
            yield return Await(() => backpack.ChargeRate == 1f, "expired hazard updates the backpack");
            Assert.That(hazard.text, Does.Contain("Frost Mist cleared"));
            backpack.Clock.SetPlaybackSpeed(1f);
            yield return Await(() => fish.CooldownRemaining < pausedProgress, "fish accrues normal-speed progress");
            Assert.That(pausedProgress - fish.CooldownRemaining, Is.EqualTo(backpack.Clock.Delta).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator FocusLossCancelsThePendingDropAndAllowsAFreshDrag()
        {
            var fish = FindItem("Fish1", ItemViewOrigin.Tray);
            var start = ScreenCenter(fish.RectTransform);
            var target = ItemCenter(FishAnchor);
            BeginDrag(fish, target);
            Assert.That(card.gameObject.activeInHierarchy, Is.True);

            SetFocus(false);
            inputModule.UpdateModule();
            AssertUnplaced(fish, start, "focus loss");
            SetFocus(true);
            SendMouse(target, up: true);
            AssertUnplaced(fish, start, "release after regaining focus");

            Drag(fish, target);
            AssertOccupancy("Fish1", FishAnchor);
            Assert.That(placements.Count, Is.EqualTo(1));
            yield return null;
        }

        [UnityTest]
        public IEnumerator BattlePauseCancelsActiveDragAndBlocksNewPressesUntilResume()
        {
            var fish = FindItem("Fish1", ItemViewOrigin.Tray);
            var start = ScreenCenter(fish.RectTransform);
            var target = ItemCenter(FishAnchor);
            BeginDrag(fish, target);
            Assert.That(card.gameObject.activeInHierarchy, Is.True);

            var clock = backpack.Clock;
            float speed = clock.PlaybackSpeed;
            clock.SetPlaybackSpeed(0f);
            AssertUnplaced(fish, start, "battle paused during drag");
            SendMouse(target, up: true);
            SendMouse(start, down: true);
            SendMouse(target);
            AssertUnplaced(fish, start, "new drag while paused");
            clock.SetPlaybackSpeed(speed);
            SendMouse(target, up: true);
            AssertUnplaced(fish, start, "release after resume");

            Drag(fish, target);
            AssertOccupancy("Fish1", FishAnchor);
            Assert.That(placements.Count, Is.EqualTo(1));
            yield return null;
        }

        [UnityTest]
        public IEnumerator FrameworkModalReleasesTheDragAndRestoresOnlyAFreshPress()
        {
            var fish = FindItem("Fish1", ItemViewOrigin.Tray);
            var start = ScreenCenter(fish.RectTransform);
            var target = ItemCenter(FishAnchor);
            var input = presenter.DragInputService;
            var routing = new DragActionObserver();
            input.SetRouter(routing);
            using var modal = input.CreateContext("test.modal", priority: 20, modal: true);
            modal.SetEnabled(false);

            BeginDrag(fish, target);
            Assert.That(card.gameObject.activeInHierarchy, Is.True);
            modal.SetEnabled(true);
            yield return Await(() => !card.gameObject.activeInHierarchy, "modal releases the active drag");
            AssertUnplaced(fish, start, "modal cancels the pending drop");
            Assert.That(routing.Edges, Is.EqualTo(new[] { InputActionPhase.Pressed, InputActionPhase.Released }));

            SendMouse(target, up: true);
            SendMouse(start, down: true);
            SendMouse(target);
            AssertUnplaced(fish, start, "modal blocks a new drag");
            modal.SetEnabled(false);
            SendMouse(target + Vector2.right);
            SendMouse(target, up: true);
            AssertUnplaced(fish, start, "closing the modal does not replay the blocked press");
            Assert.That(routing.Edges.Count, Is.EqualTo(2));

            Drag(fish, target);
            AssertOccupancy("Fish1", FishAnchor);
            Assert.That(placements, Is.EqualTo(new[] { BackpackPlacementKind.Place }));
            Assert.That(summons, Is.Empty);
            Assert.That(routing.Edges, Is.EqualTo(new[]
            {
                InputActionPhase.Pressed, InputActionPhase.Released,
                InputActionPhase.Pressed, InputActionPhase.Released
            }));
        }

        [UnityTest]
        public IEnumerator AutoPlacementFlightResumesFromItsPausedPosition()
        {
            var fish = FindItem("Fish1", ItemViewOrigin.Tray);
            backpack.SetAutoPlaceItems(true);
            yield return Await(() => backpack.TrayItems[0].IsAutoPlacing,
                "scheduled fish begins its flight");

            var clock = backpack.Clock;
            float speed = clock.PlaybackSpeed;
            clock.SetPlaybackSpeed(0f);
            var position = fish.RectTransform.position;
            yield return new WaitForSeconds(0.55f);
            Assert.That(fish.RectTransform.position, Is.EqualTo(position));
            Assert.That(backpack.TrayItems[0].IsAutoPlacing, Is.True);
            Assert.That(placements, Is.Empty);
            clock.SetPlaybackSpeed(speed);
            yield return Await(() => placements.Count > 0, "fish completes its flight after resume");
            Assert.That(placements, Is.EqualTo(new[] { BackpackPlacementKind.Place }));
            AssertOccupancy("Fish1", FishAnchor);
        }

        [UnityTest]
        public IEnumerator DragCardStaysWithItsBattleWhileAnotherBattleIsLoaded()
        {
            Scene localBattle = presenter.gameObject.scene;
            yield return SceneManager.LoadSceneAsync(localBattle.path, LoadSceneMode.Additive);
            overlappingBattle = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
            Assert.That(overlappingBattle, Is.Not.EqualTo(localBattle));
            var overlapRoots = overlappingBattle.GetRootGameObjects();
            var foreignCard = overlapRoots.Select(root => root.GetComponentInChildren<CardDragInfoView>(true))
                .Single(candidate => candidate != null);
            foreach (var root in overlapRoots)
                foreach (var otherRaycaster in root.GetComponentsInChildren<GraphicRaycaster>())
                    otherRaycaster.enabled = false;

            // Simulate a card reference cached from the outgoing scene during a transition.
            typeof(BackpackPresenter).GetField("dragInfoView", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(presenter, foreignCard);
            var target = ItemCenter(FishAnchor);
            BeginDrag(FindItem("Fish1", ItemViewOrigin.Tray), target);
            Assert.That(card.gameObject.activeInHierarchy, Is.True, "the local battle shows its own drag card");
            Assert.That(foreignCard.gameObject.activeInHierarchy, Is.False);
            SendMouse(target, up: true);
            Assert.That(card.gameObject.activeInHierarchy, Is.False);
            AssertOccupancy("Fish1", FishAnchor);
        }

        [UnityTest]
        public IEnumerator FishChargedCatEmitsTransferEventsAndHoverInspectionShowsDpsAndChargeDetails()
        {
            var transfers = new List<(string FishId, string CatId, float Amount, bool Summoned)>();
            backpack.FishChargedCat += (fishInst, catInst, amount, summoned) =>
                transfers.Add((fishInst.Definition.id, catInst.Definition.id, amount, summoned));

            Drag(FindItem("Fish1", ItemViewOrigin.Tray), ItemCenter(FishAnchor));
            Drag(FindItem("CatRocket1", ItemViewOrigin.Tray), ItemCenter(CatAnchor));

            // Hover and click inspection without dragging.
            var placedCat = FindItem("CatRocket1", ItemViewOrigin.Grid);
            var pointerData = new PointerEventData(eventSystem) { position = ScreenCenter(placedCat.RectTransform) };
            placedCat.OnPointerEnter(pointerData);
            Assert.That(card.gameObject.activeInHierarchy, Is.True);
            Assert.That(card.DetailSummary, Does.Contain("DPS"));
            placedCat.OnPointerExit(pointerData);
            Assert.That(card.gameObject.activeInHierarchy, Is.False);

            var placedFish = FindItem("Fish1", ItemViewOrigin.Grid);
            var fishPointer = new PointerEventData(eventSystem) { position = ScreenCenter(placedFish.RectTransform) };
            placedFish.OnPointerClick(fishPointer);
            Assert.That(card.gameObject.activeInHierarchy, Is.True);
            Assert.That(card.DetailSummary, Does.Contain("+1 charge/cycle"));
            placedFish.OnPointerClick(fishPointer);
            Assert.That(card.gameObject.activeInHierarchy, Is.False);

            yield return Await(() => transfers.Any(t => t.Summoned),
                "adjacent fish emits FishChargedCat and triggers summon", 8f);
            Assert.That(transfers.First().FishId, Is.EqualTo("Fish1"));
            Assert.That(transfers.First().CatId, Is.EqualTo("CatRocket1"));
            Assert.That(transfers.First().Amount, Is.GreaterThan(0f));
            Assert.That(transfers.Any(t => t.Summoned), Is.True);
        }

        [UnityTest]
        public IEnumerator CampaignCombatStatsScaleLiveSummonedUnitsAndTeardownLeaksZeroAudioSources()
        {
            var hud = Object.FindFirstObjectByType<BBadsCampaignHud>();
            var csv = Object.FindFirstObjectByType<CsvRuntimeData>();
            Assert.That(hud, Is.Not.Null);
            Assert.That(csv, Is.Not.Null);
            Assert.That(csv.Units.TryGet("CatRocket1", out UnitDefinition baseCat), Is.True);

            Assert.That(hud.Session.TryGrantBonusItem("iron_crate", toReserve: false, out _, out _), Is.True);
            Assert.That(hud.Session.TryGrantBonusItem("aegis_bell", toReserve: false, out _, out _), Is.True);
            Assert.That(hud.Session.TryGrantBonusItem("cat_rocket", toReserve: false, out _, out _), Is.True);
            BBadsUnitCombatModifiers expectedMods = hud.Session.GetPlayerUnitCombatModifiers();
            Assert.That(expectedMods.AttackMultiplier, Is.GreaterThan(1.5f));
            Assert.That(expectedMods.HealthMultiplier, Is.GreaterThan(1.5f));
            Assert.That(expectedMods.Armor, Is.GreaterThan(10f));

            // Route granted campaign items to the tray so the test can place a fresh Fish1 + CatRocket1 pair cleanly.
            hud.GetComponentsInChildren<Button>(true)
                .Single(button => button.name == "PlacementModeButton")
                .onClick.Invoke();

            Assert.That(hud.DeploySelectedStage(), Is.True);
            Assert.That(backpack.TryPlaceNew("Fish1", FishAnchor, out _), Is.True);
            Assert.That(backpack.TryPlaceNew("CatRocket1", CatAnchor, out _), Is.True);

            var audio = BBadsBattleAudio.FindForScene(presenter.gameObject.scene);
            Assert.That(audio, Is.Not.Null);
            audio.PlayPickup();

            backpack.Clock.SetPlaybackSpeed(3f);
            yield return Await(() => hud.BoundCombatWorld.Actors.Any(a => a.Camp == UnitCamp.Player && a.Definition.id == "CatRocket1"),
                "campaign stage summons scaled player cat unit", 8f);
            CombatActor summonedCat = hud.BoundCombatWorld.Actors.First(a => a.Camp == UnitCamp.Player && a.Definition.id == "CatRocket1");
            Assert.That(summonedCat.Definition.attack,
                Is.EqualTo(baseCat.attack * expectedMods.AttackMultiplier).Within(0.05f));
            Assert.That(summonedCat.Definition.maxHealth,
                Is.EqualTo(baseCat.maxHealth * expectedMods.HealthMultiplier).Within(0.05f));
            Assert.That(summonedCat.Armor, Is.EqualTo(expectedMods.Armor).Within(0.01f));

            yield return SceneManager.LoadSceneAsync(BBadsSceneActions.ExitScene, LoadSceneMode.Single);
            yield return null;
            Assert.That(Object.FindObjectsOfType<AudioSource>().Length, Is.Zero,
                "BBads battle audio and HUD must not leak AudioSource instances on scene teardown.");
        }

        [UnityTest]
        public IEnumerator FirstCampaignBossFallsToDeployedCatsAndUnlocksTheNextStage()
        {
            var hud = Object.FindFirstObjectByType<BBadsCampaignHud>();
            BBadsCampaignSession session = PrepareCampaignShop(hud, 5);
            Assert.That(session.TryGrantBonusItem("fish_koi", false, out _, out _), Is.True);
            Assert.That(session.TryGrantBonusItem("cat_rocket", false, out _, out _), Is.True);
            Assert.That(session.TryGrantBonusItem("cat_grenade", false, out _, out _), Is.True);
            Assert.That(session.TryGrantBonusItem("iron_crate", false, out _, out _), Is.True);
            CampaignButton(hud, "ClaimWelcomeCrateBtn").onClick.Invoke();
            Assert.That(session.HasClaimedWelcomeCrate, Is.True);
            CampaignButton(hud, "PlacementModeButton").onClick.Invoke();
            CampaignButton(hud, "DeployStageBtn").onClick.Invoke();

            PlaceCampaignItem("Fish2", new Vector2Int(2, 1));
            PlaceCampaignItem("CatRocket1", new Vector2Int(3, 1));
            PlaceCampaignItem("Fish1", new Vector2Int(4, 1));
            PlaceCampaignItem("CatGrenade1", new Vector2Int(2, 3));
            PlaceCampaignItem("CatBaseball1", new Vector2Int(3, 3));
            var bossButton = CampaignButton(hud, "BossFocusBtn");
            Assert.That(bossButton.gameObject.activeInHierarchy, Is.False);

            float playback = backpack.Clock.PlaybackSpeed;
            backpack.Clock.SetPlaybackSpeed(4f);
            yield return Await(() => bossButton.gameObject.activeInHierarchy || !hud.IsCampaignStageActive,
                "first chapter reaches the actual boss battle", 27f);
            Assert.That(hud.IsCampaignStageActive, Is.True, "the base holds until the boss arrives");
            CombatActor boss = hud.BoundCombatWorld.Actors.Single(actor =>
                actor.Camp == UnitCamp.Enemy && actor.Definition.id == session.CurrentStage.BossUnitId);
            bossButton.onClick.Invoke();
            Assert.That(ReadButtonLabel(bossButton), Does.Contain("Boss Focus On"));
            float openingHealth = boss.CurrentHealth;
            yield return Await(() => !boss.IsAlive || boss.CurrentHealth < openingHealth,
                "real cats deal damage to the chapter boss", 6f);
            yield return Await(() => !hud.IsCampaignStageActive, "first boss stage settles", 16f);
            backpack.Clock.SetPlaybackSpeed(playback);

            Assert.That(session.GetStageStars(5), Is.Positive);
            Assert.That(session.CurrentStageNumber, Is.EqualTo(6));
            Assert.That(hud.BoundPlayerBase.IsAlive, Is.True);
            yield return ExitBattle();
        }

        [UnityTest]
        public IEnumerator FrostBearDeadlinePreventsAnUnearnedPromotion()
        {
            var hud = Object.FindFirstObjectByType<BBadsCampaignHud>();
            BBadsCampaignSession session = PrepareCampaignShop(hud, 10);
            CampaignButton(hud, "DeployStageBtn").onClick.Invoke();
            ScenarioRunner runner = hud.BoundScenarioRunner;
            ScenarioDefinition scenario = runner.Scenario;
            var bossButton = CampaignButton(hud, "BossFocusBtn");
            Assert.That(scenario.Duration - scenario.CampaignWaveDuration,
                Is.EqualTo(BBadsCampaignWaves.BossOvertimeSeconds));

            for (int wave = 0; wave < scenario.CampaignWaveCount; wave++)
            {
                runner.Tick(BBadsCampaignWaves.WaveSeconds);
                yield return null;
            }
            yield return Await(() => bossButton.gameObject.activeInHierarchy, "real Frost Bear spawns");

            Assert.That(hud.IsCampaignStageActive, Is.True, "a living boss extends the final wave");
            Assert.That(hud.BoundPlayerBase.IsAlive, Is.True);
            Assert.That(session.GetStageStars(10), Is.Zero);
            Assert.That(session.HighestUnlockedStage, Is.EqualTo(10));
            Assert.That(ReadButtonLabel(bossButton), Does.EndWith("s"));

            var world = hud.BoundCombatWorld;
            var boss = world.Actors.Single(actor => actor.Camp == UnitCamp.Enemy &&
                actor.Definition.id == session.CurrentStage.BossUnitId);
            var escort = world.Actors.First(actor => actor.Camp == UnitCamp.Enemy && actor != boss);
            CombatActor cat = Object.FindFirstObjectByType<CombatSpawner>().Spawn("CatRocket1", new Vector2(-2f, 0f));
            Assert.That(cat, Is.Not.Null);
            escort.transform.position = new Vector2(-1f, 0f);
            boss.transform.position = new Vector2(2.45f, 0f);
            bossButton.onClick.Invoke();
            yield return Await(() => ReferenceEquals(cat.CurrentTarget, escort),
                "focused cats still engage a nearby enemy while the boss is outside attack range");
            boss.transform.position = new Vector2(0.35f, 0f);
            yield return Await(() => ReferenceEquals(cat.CurrentTarget, boss),
                "the same cat switches when the focused boss comes into attack range");
            bossButton.onClick.Invoke();
            yield return Await(() => ReferenceEquals(cat.CurrentTarget, escort),
                "releasing focus returns to normal targeting");

            runner.Tick(BBadsCampaignWaves.BossOvertimeSeconds);

            Assert.That(hud.IsCampaignStageActive, Is.False);
            Assert.That(hud.BoundPlayerBase.IsAlive, Is.True);
            Assert.That(session.GetStageStars(10), Is.Zero);
            Assert.That(session.HighestUnlockedStage, Is.EqualTo(10));
            Text result = hud.GetComponentsInChildren<Text>(true).Single(label => label.name == "PostStageTitle");
            Assert.That(result.text, Is.EqualTo("Boss Escaped"));
            yield return ExitBattle();
        }

        static BBadsCampaignSession PrepareCampaignShop(BBadsCampaignHud hud, int targetStage)
        {
            var session = BBadsCampaignSession.CreateInMemory();
            session.StartRun();
            for (int stage = 1; stage < targetStage; stage++)
            {
                Assert.That(session.BeginStageCombat(), Is.True);
                session.CompleteStageVictory(1f);
            }
            hud.Configure(session, startOpen: true);
            hud.SelectStage(targetStage);
            return session;
        }

        void PlaceCampaignItem(string itemId, Vector2Int anchor)
        {
            BackpackTrayItem item = backpack.TrayItems.Single(entry => entry.Definition.id == itemId);
            Assert.That(backpack.TryPlaceFromTray(item.TrayId, anchor), Is.True, itemId);
        }

        [UnityTest]
        public IEnumerator VenomShopChoicesTradeRealCatDamageForSurvivability()
        {
            var combat = new (float Damage, float Health, float Taken)[2];
            for (int build = 0; build < combat.Length; build++)
            {
                if (build != 0)
                {
                    Assert.That(BBadsSceneActions.TryEnterBattle(), Is.True);
                    yield return Await(() => !BBadsSceneActions.IsTransitioning, "BBads reentry completes", 15f);
                }

                var hud = Object.FindFirstObjectByType<BBadsCampaignHud>();
                var csv = Object.FindFirstObjectByType<CsvRuntimeData>();
                var stageBackpack = hud.BoundBackpack;
                Assert.That(csv.Units.TryGet("CatRocket1", out UnitDefinition baseCat), Is.True);
                BBadsCampaignSession session = BBadsCampaignSession.CreateInMemory();
                session.StartRun(seed: 25u);
                for (int stage = 1; stage < 8; stage++)
                {
                    Assert.That(session.BeginStageCombat(), Is.True);
                    session.CompleteStageVictory(1f);
                }

                Assert.That(session.TryGrantBonusItem("iron_crate", false, out _, out _), Is.True);
                Assert.That(session.TryGrantBonusItem("venom_flask", false, out _, out _), Is.True);
                hud.Configure(session, startOpen: true);
                hud.SelectStage(8);
                CampaignButton(hud, "PlacementModeButton").onClick.Invoke();
                Text briefing = hud.GetComponentsInChildren<Text>().Single(label => label.name == "StageInfoText");
                Assert.That(briefing.text, Does.Contain("ATK -5.4%"));
                Assert.That(briefing.text, Does.Contain("HP -3.6%"));

                string itemId = build == 0 ? "iron_crate" : "venom_flask";
                int slot = session.Shop.Offers.Single(offer => offer.ItemId == itemId).SlotIndex;
                var offerCard = hud.GetComponentsInChildren<RectTransform>()
                    .Single(rect => rect.name == $"OfferCard_{slot}");
                var title = offerCard.GetComponentsInChildren<Text>().Single(label => label.name == "Title");
                Assert.That(title.text, Does.Contain("[VENOM]"));
                var preview = session.PreviewVenomSporePurchase(slot);
                Assert.That(preview.HasValue, Is.True);
                var stats = offerCard.GetComponentsInChildren<Text>().Single(label => label.name == "Stats");
                Assert.That(stats.text, Does.Contain(FormattableString.Invariant($"HP x{preview.Value.HealthMultiplier:0.00}")));

                Button buy = CampaignButton(hud, $"BuyBtn_{slot}");
                Assert.That(buy.interactable, Is.True);
                buy.onClick.Invoke();
                Assert.That(session.Shop.Offers[slot].IsPurchased, Is.True);
                Assert.That(session.PreviewVenomSporePurchase(slot), Is.Null);
                CampaignButton(hud, "DeployStageBtn").onClick.Invoke();
                Assert.That(hud.IsCampaignStageActive, Is.True);
                Assert.That(stageBackpack.Model.Items, Is.Empty);
                Assert.That(stageBackpack.TryPlaceNew("Fish1", FishAnchor, out _), Is.True);
                Assert.That(stageBackpack.TryPlaceNew("CatRocket1", CatAnchor, out _), Is.True);

                float playback = stageBackpack.Clock.PlaybackSpeed;
                stageBackpack.Clock.SetPlaybackSpeed(4f);
                yield return Await(() => hud.BoundCombatWorld.Actors.Any(actor =>
                    actor.Camp == UnitCamp.Player && actor.Definition.id == "CatRocket1"), "placed fish charges a real cat", 6f);
                stageBackpack.Clock.SetPlaybackSpeed(playback);
                CombatActor cat = hud.BoundCombatWorld.Actors.First(actor =>
                    actor.Camp == UnitCamp.Player && actor.Definition.id == "CatRocket1");
                Assert.That(cat.Definition.attack, Is.EqualTo(baseCat.attack * preview.Value.AttackMultiplier).Within(0.01f));
                Assert.That(cat.Definition.maxHealth, Is.EqualTo(baseCat.maxHealth * preview.Value.HealthMultiplier).Within(0.01f));
                Assert.That(cat.Armor, Is.EqualTo(preview.Value.Armor).Within(0.01f));
                float beforeHit = cat.CurrentHealth;
                cat.ReceiveDamage(20f);
                combat[build] = (cat.Definition.attack, cat.Definition.maxHealth, beforeHit - cat.CurrentHealth);

                yield return ExitBattle();
            }

            Assert.That(combat[0].Health, Is.GreaterThan(combat[1].Health), "Iron Bastion raises live max HP");
            Assert.That(combat[0].Taken, Is.LessThan(combat[1].Taken), "Iron Bastion reduces real hit damage");
            Assert.That(combat[1].Damage, Is.GreaterThan(combat[0].Damage), "Alchemist Venom boosts live attack");
        }

        [UnityTest]
        public IEnumerator BattleSpeedToggleAcceleratesClockRespectsPauseResetsOnRestartAndLeaksZeroAudioSources()
        {
            int previousRate = Time.captureFramerate;
            Time.captureFramerate = 60;
            try
            {
                BBadsBattleClock clock = backpack.Clock;
                Assert.That(clock, Is.Not.Null);
                Assert.That(clock.TimeScale, Is.EqualTo(1f).Within(0.001f));

                // Verify clamping to [1f, 2f].
                clock.SetTimeScale(5f);
                Assert.That(clock.TimeScale, Is.EqualTo(2f).Within(0.001f));
                clock.SetTimeScale(0.25f);
                Assert.That(clock.TimeScale, Is.EqualTo(1f).Within(0.001f));

                Button speedButton = Object.FindObjectsOfType<Button>(true)
                    .Single(button => button.name == BBadsSceneActions.SpeedButton);
                Assert.That(ReadButtonLabel(speedButton), Is.EqualTo("1x"));

                yield return null;
                float baseStep = (float)clock.Host.Clock.ScaledDeltaTime;
                Assert.That(baseStep, Is.GreaterThan(0f));
                Assert.That(clock.Delta, Is.EqualTo(baseStep).Within(0.0005f));

                // Toggle 1x -> 2x via scene button.
                speedButton.onClick.Invoke();
                Assert.That(clock.TimeScale, Is.EqualTo(2f).Within(0.001f));
                Assert.That(ReadButtonLabel(speedButton), Is.EqualTo("2x"));

                yield return null;
                float stepAt2x = (float)clock.Host.Clock.ScaledDeltaTime;
                Assert.That(stepAt2x, Is.GreaterThan(0f));
                Assert.That(clock.Delta, Is.EqualTo(stepAt2x * 2f).Within(0.0005f));

                // Pause while at 2x must still freeze Delta == 0f.
                clock.SetPlaybackSpeed(0f);
                yield return null;
                Assert.That(clock.IsPaused, Is.True);
                Assert.That(clock.TimeScale, Is.EqualTo(2f).Within(0.001f));
                Assert.That(clock.Delta, Is.EqualTo(0f));

                // Resume restores 2x delta without double-multiplying.
                clock.SetPlaybackSpeed(1f);
                yield return null;
                Assert.That(clock.IsPaused, Is.False);
                Assert.That(clock.Delta, Is.EqualTo((float)clock.Host.Clock.ScaledDeltaTime * 2f).Within(0.0005f));

                // Toggle 2x -> 1x via scene button.
                speedButton.onClick.Invoke();
                Assert.That(clock.TimeScale, Is.EqualTo(1f).Within(0.001f));
                Assert.That(ReadButtonLabel(speedButton), Is.EqualTo("1x"));

                yield return null;
                Assert.That(clock.Delta, Is.EqualTo((float)clock.Host.Clock.ScaledDeltaTime).Within(0.0005f));

                // Switch back to 2x and verify battle restart resets speed to 1x.
                speedButton.onClick.Invoke();
                Assert.That(clock.TimeScale, Is.EqualTo(2f).Within(0.001f));
                Assert.That(BBadsSceneActions.TryRestart(), Is.True);
                yield return Await(() => !BBadsSceneActions.IsTransitioning, "battle restart completes", 15f);

                BBadsBattleClock restartedClock = Object.FindFirstObjectByType<BBadsBattleClock>();
                Assert.That(restartedClock, Is.Not.Null);
                Assert.That(restartedClock.TimeScale, Is.EqualTo(1f).Within(0.001f));
                Button restartedSpeedButton = Object.FindObjectsOfType<Button>(true)
                    .Single(button => button.name == BBadsSceneActions.SpeedButton);
                Assert.That(ReadButtonLabel(restartedSpeedButton), Is.EqualTo("1x"));

                yield return SceneManager.LoadSceneAsync(BBadsSceneActions.ExitScene, LoadSceneMode.Single);
                yield return null;
                Assert.That(Object.FindObjectsOfType<AudioSource>().Length, Is.Zero,
                    "BBads speed toggle and battle teardown must leak zero AudioSource instances.");
            }
            finally
            {
                Time.captureFramerate = previousRate;
            }
        }

        [UnityTest]
        public IEnumerator StarterPairTeachesAdjacentPlacementBeforeAHonestFirstStageClear()
        {
            var hud = Object.FindFirstObjectByType<BBadsCampaignHud>();
            var runner = hud.BoundScenarioRunner;
            var spawns = new List<EnemySpawnEvent>();
            runner.EnemySpawnRequested += spawns.Add;
            backpack.SetAutoPlaceItems(true);

            CampaignButton(hud, BBadsCampaignHud.ToggleButtonName).onClick.Invoke();
            Button arrange = CampaignButton(hud, "ArrangeStarterPairBtn");
            Assert.That(arrange.gameObject.activeInHierarchy, Is.False);
            CampaignButton(hud, "ClaimWelcomeCrateBtn").onClick.Invoke();
            Assert.That(arrange.gameObject.activeInHierarchy && arrange.interactable, Is.True);
            arrange.onClick.Invoke();
            Button start = CampaignButton(hud, "StartStarterWavesBtn");
            Text guide = hud.GetComponentsInChildren<Text>(true).Single(label => label.name == "StarterGuideText");
            Assert.That(hud.IsOverlayOpen, Is.False);
            Assert.That(guide.text, Does.Contain("Place a fish beside a cat"));
            Assert.That(runner.IsPlaying, Is.False);
            Assert.That(runner.Elapsed, Is.Zero);
            Assert.That(backpack.Clock.IsPaused, Is.False, "only the wave schedule is paused while arranging");
            Assert.That(backpack.TrayItems.Count(item => item.Definition.id == "Fish1"), Is.EqualTo(2),
                "the purchased crate fish and authored opening fish are available immediately");
            int crateFishId = backpack.TrayItems[0].TrayId;
            ItemView crateFish = null;
            ItemView trayCat = null;
            yield return Await(() =>
            {
                var visibleTray = presenter.GetComponentsInChildren<ItemView>()
                    .Where(view => view.Origin == ItemViewOrigin.Tray);
                crateFish = visibleTray.SingleOrDefault(view => view.SourceId == crateFishId);
                trayCat = visibleTray.SingleOrDefault(view => view.Definition.id == "CatRocket1");
                return crateFish != null && trayCat != null &&
                    Mathf.Abs(crateFish.RectTransform.anchoredPosition.y) < 1f &&
                    Mathf.Abs(trayCat.RectTransform.anchoredPosition.y) < 1f;
            },
                "opening items settle before pointer input");

            var fishSlot = new Vector2Int(2, 2);
            Drag(crateFish, ItemCenter(fishSlot));
            Drag(trayCat, ItemCenter(CatAnchor));
            Assert.That(ReadButtonLabel(start), Is.EqualTo("Skip Layout"));
            Assert.That(backpack.HasConnectedCat(), Is.False);

            var cat = FindItem("CatRocket1", ItemViewOrigin.Grid);
            yield return Await(() => Vector2.Distance(ScreenCenter(cat.RectTransform), ItemCenter(CatAnchor)) < 1f,
                "the first attempt settles before moving the cat again");
            var connectedCatSlot = new Vector2Int(3, 1);
            Vector2 connectedTarget = ItemCenter(connectedCatSlot);
            BeginDrag(cat, connectedTarget);
            Assert.That(card.DropHint, Does.Contain("charged by 1 fish"));
            SendMouse(connectedTarget, up: true);
            Assert.That(backpack.HasConnectedCat(), Is.True);
            Assert.That(ReadButtonLabel(start), Is.EqualTo("Start Waves"));
            Assert.That(guide.text, Does.Contain("connected"));
            Assert.That(runner.Elapsed, Is.Zero);
            Assert.That(spawns, Is.Empty);
            Assert.That(summons, Is.Empty);

            start.onClick.Invoke();
            Assert.That(hud.IsCampaignStageActive, Is.True);
            Assert.That(start.gameObject.activeInHierarchy, Is.False);
            Assert.That(runner.IsPlaying, Is.True);
            float playback = backpack.Clock.PlaybackSpeed;
            backpack.Clock.SetPlaybackSpeed(4f);
            yield return Await(() => summons.Contains("CatRocket1"), "the manually connected cat summons", 6f);
            Assert.That(runner.Elapsed, Is.LessThan(runner.Scenario.EnemySpawns[0].time),
                "the player's pair must summon before any enemy arrives");
            yield return Await(() => !hud.IsCampaignStageActive, "the unchanged first stage reaches its result", 22f);
            backpack.Clock.SetPlaybackSpeed(playback);
            Assert.That(spawns, Has.Count.EqualTo(4), "the standard first stage runs all three waves");
            Assert.That(hud.BoundPlayerBase.IsAlive, Is.True);
            Assert.That(hud.Session.GetStageStars(1), Is.Positive);
        }

        [UnityTest]
        public IEnumerator SkippingStarterLayoutStartsTheOriginalFirstWaveClock()
        {
            var hud = Object.FindFirstObjectByType<BBadsCampaignHud>();
            ScenarioRunner runner = hud.BoundScenarioRunner;
            backpack.SetAutoPlaceItems(true);
            yield return Await(() => backpack.TrayItems[0].IsAutoPlacing, "practice fish begins its automatic flight");
            CampaignButton(hud, BBadsCampaignHud.ToggleButtonName).onClick.Invoke();
            CampaignButton(hud, "ClaimWelcomeCrateBtn").onClick.Invoke();
            CampaignButton(hud, "ArrangeStarterPairBtn").onClick.Invoke();
            Button start = CampaignButton(hud, "StartStarterWavesBtn");
            Assert.That(ReadButtonLabel(start), Is.EqualTo("Skip Layout"));
            runner.Tick(30f);
            Assert.That(runner.Elapsed, Is.Zero, "no waves or reissued starter items during layout");
            Assert.That(backpack.TrayItems, Has.Count.EqualTo(3));
            Assert.That(backpack.Model.Items, Is.Empty);
            yield return new WaitForSeconds(0.5f);
            Assert.That(backpack.TrayItems, Has.Count.EqualTo(3), "previous practice flight cannot consume new tray items");
            Assert.That(backpack.Model.Items, Is.Empty);

            Drag(FindItem("CatRocket1", ItemViewOrigin.Tray), ItemCenter(new Vector2Int(2, 2)));
            Assert.That(ReadButtonLabel(start), Is.EqualTo("Skip Layout"));
            start.onClick.Invoke();
            Assert.That(runner.IsPlaying, Is.True);
            Assert.That(runner.Elapsed, Is.Zero);
            Assert.That(hud.IsCampaignStageActive, Is.True);
            Assert.That(start.gameObject.activeInHierarchy, Is.False);
            Assert.That(runner.Scenario.EnemySpawns[0].time, Is.EqualTo(12f));
            Assert.That(backpack.TrayItems, Is.Empty, "skip uses deployment rather than carrying the practice tray");
            Assert.That(backpack.Model.Items.Values.Single().Definition.id, Is.EqualTo("Fish1"),
                "usual auto deployment places the claimed crate item");

            float playback = backpack.Clock.PlaybackSpeed;
            backpack.Clock.SetPlaybackSpeed(4f);
            yield return Await(() => backpack.HasConnectedCat(), "normal scheduled fish and cat land after skipping", 6f);
            backpack.Clock.SetPlaybackSpeed(playback);
            Assert.That(runner.Elapsed, Is.LessThan(runner.Scenario.EnemySpawns[0].time));
            AssertOccupancy("Fish1", FishAnchor);
            AssertOccupancy("CatRocket1", CatAnchor);
            yield return ExitBattle();
        }

        [UnityTest]
        public IEnumerator WelcomeCrateButtonClaimsStarterFishHidesItselfAndLeaksZeroAudioSources()
        {
            var hud = Object.FindFirstObjectByType<BBadsCampaignHud>();
            Assert.That(hud, Is.Not.Null);
            Assert.That(hud.Session.HasClaimedWelcomeCrate, Is.False);
            Assert.That(hud.Session.Inventory, Is.Empty);

            hud.SetOverlayOpen(true);
            yield return null;

            Button claimButton = hud.GetComponentsInChildren<Button>(true)
                .Single(button => button.name == "ClaimWelcomeCrateBtn");
            Assert.That(claimButton.gameObject.activeInHierarchy, Is.True,
                "ClaimWelcomeCrateBtn should be visible on a fresh run during intermission.");
            Assert.That(claimButton.interactable, Is.True);

            Text synergiesText = hud.GetComponentsInChildren<Text>(true)
                .Single(label => label.name == "SynergiesText");
            Assert.That(synergiesText.text, Does.Contain("2pc:"));

            Button postStageActionButton = hud.GetComponentsInChildren<Button>(true)
                .Single(button => button.name == "PostStageActionBtn");
            Assert.That(ReadButtonLabel(postStageActionButton), Is.EqualTo("Open Shop / Next"));

            claimButton.onClick.Invoke();
            yield return null;

            Assert.That(hud.Session.HasClaimedWelcomeCrate, Is.True);
            Assert.That(hud.Session.Inventory, Has.Count.EqualTo(1));
            Assert.That(hud.Session.Inventory[0].ItemId, Is.EqualTo("fish_tide"));
            Assert.That(hud.Session.Inventory[0].EvolutionTier, Is.EqualTo(1));
            Assert.That(hud.Session.ActiveSynergies.Single(s => s.Synergy == BBadsSynergyTag.TideCharge).ActiveCount,
                Is.EqualTo(1));
            Assert.That(claimButton.gameObject.activeSelf, Is.False,
                "ClaimWelcomeCrateBtn should hide itself immediately after claiming.");

            Assert.That(hud.DeploySelectedStage(), Is.True);
            Assert.That(hud.LiveGrantedItemCount, Is.EqualTo(1));
            bool fishGrantedLive = backpack.Model.Items.Values.Any(item => item.Definition.id == "Fish1")
                || backpack.TrayItems.Any(item => item.Definition.id == "Fish1");
            Assert.That(fishGrantedLive, Is.True, "Claimed starter fish should deploy into the live backpack.");

            yield return SceneManager.LoadSceneAsync(BBadsSceneActions.ExitScene, LoadSceneMode.Single);
            yield return null;
            Assert.That(Object.FindObjectsOfType<AudioSource>().Length, Is.Zero,
                "BBads welcome crate claim and teardown must leak zero AudioSource instances.");
        }

        [UnityTest]
        public IEnumerator LiveCampaignToggleBadgeAndAutoPlaceReserveButtonWorkWithoutLeakingAudioSources()
        {
            var hud = Object.FindFirstObjectByType<BBadsCampaignHud>();
            Assert.That(hud, Is.Not.Null);
            Assert.That(hud.IsOverlayOpen, Is.False);

            Button toggleButton = hud.GetComponentsInChildren<Button>(true)
                .Single(button => button.name == BBadsCampaignHud.ToggleButtonName);
            yield return null;

            // Fresh intermission run with unclaimed starter crate displays live gold + [FREE].
            Assert.That(ReadButtonLabel(toggleButton), Is.EqualTo("Shop · 12g · [FREE]"));

            // Opening overlay switches toggle button to Close Shop.
            toggleButton.onClick.Invoke();
            yield return null;
            Assert.That(hud.IsOverlayOpen, Is.True);
            Assert.That(ReadButtonLabel(toggleButton), Is.EqualTo("Close Shop"));

            // AutoPlaceReserveBtn starts disabled when reserve is empty.
            Button autoPlaceButton = hud.GetComponentsInChildren<Button>(true)
                .Single(button => button.name == "AutoPlaceReserveBtn");
            Assert.That(hud.Session.ReserveItems, Is.Empty);
            Assert.That(autoPlaceButton.interactable, Is.False);
            Assert.That(ReadButtonLabel(autoPlaceButton), Is.EqualTo("Auto Place"));

            // Claim starter crate (grants fish_tide) and close overlay -> badge switches [FREE] -> [REC].
            Button claimButton = hud.GetComponentsInChildren<Button>(true)
                .Single(button => button.name == "ClaimWelcomeCrateBtn");
            claimButton.onClick.Invoke();
            toggleButton.onClick.Invoke();
            yield return null;
            Assert.That(hud.IsOverlayOpen, Is.False);
            Assert.That(ReadButtonLabel(toggleButton), Is.EqualTo("Shop · 12g · [REC]"));

            // Buy offer 0 -> gold updates on the collapsed toggle badge.
            int goldBeforeBuy = hud.Session.Gold;
            toggleButton.onClick.Invoke();
            Button buyZero = hud.GetComponentsInChildren<Button>(true)
                .Single(button => button.name == "BuyBtn_0");
            buyZero.onClick.Invoke();
            Assert.That(hud.Session.Gold, Is.LessThan(goldBeforeBuy));
            toggleButton.onClick.Invoke();
            yield return null;
            Assert.That(ReadButtonLabel(toggleButton), Does.Contain(hud.Session.Gold + "g"));
            Assert.That(ReadButtonLabel(toggleButton), Does.Not.Contain("[FREE]"));

            // Grant a Tide item into reserve, reopen overlay, and verify AutoPlaceReserveBtn activates & places it.
            Assert.That(hud.Session.TryGrantBonusItem("fish_koi", toReserve: true, out _, out _), Is.True);
            toggleButton.onClick.Invoke();
            yield return null;
            Assert.That(hud.Session.ReserveItems, Has.Count.EqualTo(1));
            Assert.That(autoPlaceButton.interactable, Is.True);
            Assert.That(ReadButtonLabel(autoPlaceButton), Is.EqualTo("Auto Place (1)"));

            autoPlaceButton.onClick.Invoke();
            yield return null;
            Assert.That(hud.Session.ReserveItems, Is.Empty);
            Assert.That(autoPlaceButton.interactable, Is.False);
            Assert.That(ReadButtonLabel(autoPlaceButton), Is.EqualTo("Auto Place"));
            Assert.That(hud.Session.ActiveSynergies.Single(s => s.Synergy == BBadsSynergyTag.TideCharge).ActiveTier,
                Is.EqualTo(2), "Auto-placing fish_koi alongside claimed fish_tide activates 2pc Tide Charge.");
            Assert.That(backpack.Model.Items, Is.Not.Empty,
                "Auto-placing reserve items should populate open live backpack grid cells.");

            yield return SceneManager.LoadSceneAsync(BBadsSceneActions.ExitScene, LoadSceneMode.Single);
            yield return null;
            Assert.That(Object.FindObjectsOfType<AudioSource>().Length, Is.Zero,
                "BBads toggle badge and reserve auto-place must leak zero AudioSource instances on teardown.");
        }

        [UnityTest]
        public IEnumerator ShopHeaderHasNoTrailingPipeAndSellReserveLiquidatesWithoutLeakingAudioSources()
        {
            var hud = Object.FindFirstObjectByType<BBadsCampaignHud>();
            Assert.That(hud, Is.Not.Null);
            hud.SetOverlayOpen(true);
            yield return null;

            Text headerText = hud.GetComponentsInChildren<Text>(true)
                .Single(label => label.name == "HeaderSummary");
            Assert.That(headerText.text, Does.StartWith("BBADS CAMPAIGN | Gold:"));
            Assert.That(headerText.text.TrimEnd(), Does.Not.EndWith("|"),
                "Campaign shop header must never leave a dangling trailing pipe.");
            Assert.That(headerText.text, Does.Not.Contain("Endless"),
                "Endless segment should stay hidden until Endless mode is unlocked or active.");

            Button sellReserveBtn = hud.GetComponentsInChildren<Button>(true)
                .Single(button => button.name == "SellReserveBtn");
            Assert.That(hud.Session.ReserveItems, Is.Empty);
            Assert.That(sellReserveBtn.interactable, Is.False);
            Assert.That(ReadButtonLabel(sellReserveBtn), Is.EqualTo("Sell Reserve"));

            // Grant 1 active bag item (for Next Synergy goal) and 2 reserve items for liquidation.
            Assert.That(hud.Session.TryGrantBonusItem("fish_tide", toReserve: false, out _, out _), Is.True);
            Assert.That(hud.Session.TryGrantBonusItem("cat_stray", toReserve: true, out _, out _), Is.True);
            Assert.That(hud.Session.TryGrantBonusItem("fish_koi", toReserve: true, out _, out _), Is.True);
            hud.RefreshView();
            yield return null;

            Text advisorText = hud.GetComponentsInChildren<Text>(true)
                .Single(label => label.name == "ShopRecommendationText");
            Assert.That(advisorText.text, Does.Contain("Next Synergy: Tide Charge 1/2"),
                "Advisor line should surface the live next-synergy breakpoint goal.");

            int expectedRefund = hud.Session.ComputeReserveSellValue();
            Assert.That(expectedRefund, Is.GreaterThan(0));
            Assert.That(sellReserveBtn.interactable, Is.True);
            Assert.That(ReadButtonLabel(sellReserveBtn), Is.EqualTo($"Sell Res (+{expectedRefund}g)"));

            int goldBeforeSell = hud.Session.Gold;
            sellReserveBtn.onClick.Invoke();
            yield return null;

            Assert.That(hud.Session.Gold, Is.EqualTo(goldBeforeSell + expectedRefund));
            Assert.That(hud.Session.ReserveItems, Is.Empty);
            Assert.That(hud.Session.Inventory, Has.Count.EqualTo(1));
            Assert.That(hud.Session.Inventory[0].ItemId, Is.EqualTo("fish_tide"));
            Assert.That(sellReserveBtn.interactable, Is.False);
            Assert.That(ReadButtonLabel(sellReserveBtn), Is.EqualTo("Sell Reserve"));
            Assert.That(headerText.text, Does.Contain($"Gold: {hud.Session.Gold}g"));
            Assert.That(headerText.text.TrimEnd(), Does.Not.EndWith("|"));

            yield return SceneManager.LoadSceneAsync(BBadsSceneActions.ExitScene, LoadSceneMode.Single);
            yield return null;
            Assert.That(Object.FindObjectsOfType<AudioSource>().Length, Is.Zero,
                "BBads shop header polish and SellReserveBtn liquidation must leak zero AudioSource instances.");
        }

        void SetFocus(bool focused)
        {
            presenter.SendMessage("OnApplicationFocus", focused, SendMessageOptions.DontRequireReceiver);
            eventSystem.SendMessage("OnApplicationFocus", focused);
        }

        ItemView FindItem(string id, ItemViewOrigin origin) =>
            presenter.GetComponentsInChildren<ItemView>(true).Single(view =>
                view.gameObject.activeInHierarchy && view.Origin == origin && view.Definition.id == id);

        static Button CampaignButton(BBadsCampaignHud hud, string name) =>
            hud.GetComponentsInChildren<Button>(true).Single(button => button.name == name);

        static IEnumerator ExitBattle()
        {
            Assert.That(BBadsSceneActions.TryExit(), Is.True);
            yield return Await(() => !BBadsSceneActions.IsTransitioning, "BBads exit completes", 15f);
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(BBadsSceneActions.ExitScene));
        }

        RectTransform Cell(Vector2Int address) => (RectTransform)grid.Find($"Cell_{address.x}_{address.y}");

        Vector2 ScreenCenter(RectTransform rect) =>
            RectTransformUtility.WorldToScreenPoint(raycaster.eventCamera, rect.TransformPoint(rect.rect.center));

        Vector2 ItemCenter(Vector2Int anchor) =>
            (ScreenCenter(Cell(anchor)) + ScreenCenter(Cell(anchor + Vector2Int.up))) * 0.5f;

        void AssertOccupancy(string id, Vector2Int anchor)
        {
            Assert.That(backpack.Model.TryGetItemAt(anchor, out var item), Is.True, $"{id} at {anchor}");
            Assert.That(item.Anchor, Is.EqualTo(anchor));
            Assert.That(item.Definition.id, Is.EqualTo(id));
            Assert.That(backpack.Model.TryGetItemAt(anchor + Vector2Int.up, out var upper), Is.True);
            Assert.That(upper, Is.SameAs(item));
        }

        void AssertUnplaced(ItemView fish, Vector2 start, string stage)
        {
            Assert.That(backpack.Model.Items, Is.Empty, stage);
            Assert.That(backpack.TrayItems.Select(item => item.TrayId), Does.Contain(fish.SourceId), stage);
            Assert.That(summons, Is.Empty, stage);
            Assert.That(placements, Is.Empty, stage);
            Assert.That(card.gameObject.activeInHierarchy, Is.False, stage);
            Assert.That(ActiveDropMarkers(), Is.Zero, stage);
            Assert.That(Vector2.Distance(ScreenCenter(fish.RectTransform), start), Is.LessThan(1f), stage);
        }

        int ActiveDropMarkers() => presenter.GetComponentsInChildren<Image>().Count(image =>
            image.name.StartsWith("DropPreview_", StringComparison.Ordinal) && !image.raycastTarget);

        void Drag(ItemView item, Vector2 target)
        {
            BeginDrag(item, target);
            SendMouse(target, up: true);
            Canvas.ForceUpdateCanvases();
        }

        void BeginDrag(ItemView item, Vector2 target)
        {
            var source = ScreenCenter(item.RectTransform);
            var hit = Raycast(source);
            Assert.That(ExecuteEvents.GetEventHandler<IBeginDragHandler>(hit.gameObject),
                Is.EqualTo(item.gameObject), $"source for {item.Definition.id} at {source} hit {hit.gameObject}");
            SendMouse(source, down: true);
            SendMouse(target);
            Assert.That(Vector2.Distance(ScreenCenter(item.RectTransform), target), Is.LessThan(1f),
                "scene input module delivered drag movement");
        }

        RaycastResult Raycast(Vector2 point)
        {
            var hits = new List<RaycastResult>();
            eventSystem.RaycastAll(new PointerEventData(eventSystem) { position = point }, hits);
            Assert.That(hits, Is.Not.Empty, $"battle canvas at {point}, screen {Screen.width}x{Screen.height}");
            Assert.That(hits[0].module, Is.SameAs(raycaster));
            return hits[0];
        }

        void SendMouse(Vector2 position, bool down = false, bool up = false)
        {
            mouse.Position = position;
            mouse.Down = down;
            mouse.Up = up;
            inputModule.Process();
            mouse.Down = false;
            mouse.Up = false;
        }

        static string ReadButtonLabel(Button button)
        {
            Text uiText = button.GetComponentInChildren<Text>(true);
            if (uiText != null) return uiText.text;
            foreach (Component c in button.GetComponentsInChildren<Component>(true))
            {
                if (c == null) continue;
                PropertyInfo prop = c.GetType().GetProperty("text", BindingFlags.Instance | BindingFlags.Public);
                if (prop != null && prop.PropertyType == typeof(string))
                    return prop.GetValue(c) as string;
            }
            return null;
        }

        static IEnumerator Await(Func<bool> condition, string description, float timeout = 3f)
        {
            float deadline = Time.realtimeSinceStartup + timeout;
            while (!condition() && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(condition(), Is.True, description);
        }

        sealed class DragActionObserver : IInputRouter
        {
            public readonly List<InputActionPhase> Edges = new List<InputActionPhase>();

            public bool Route(InputActionEvent action)
            {
                if (action.ContextId == "bbads.backpack" && action.Action == "drag" &&
                    action.Phase != InputActionPhase.Held)
                    Edges.Add(action.Phase);
                return false;
            }
        }

        sealed class MouseInput : BaseInput
        {
            public Vector2 Position;
            public bool Down;
            public bool Up;

            public override bool mousePresent => true;
            public override Vector2 mousePosition => Position;
            public override Vector2 mouseScrollDelta => Vector2.zero;
            public override int touchCount => 0;
            public override bool GetMouseButtonDown(int button) => button == 0 && Down;
            public override bool GetMouseButtonUp(int button) => button == 0 && Up;
            public override bool GetButtonDown(string buttonName) => false;
            public override float GetAxisRaw(string axisName) => 0f;
        }
    }
}

