using System;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using AwithGameFrame.Unity.Presentation;
using BBads.Combat;
using NUnit.Framework;
using Test.Application.Showcase;
using Test.Client.Showcase;
using Test.Client.TrunkDuel;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Test.Client.Tests
{
    public sealed class BoutiqueDemoSoakTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene");
        }

        [Test]
        public void PlaytestClockOmitsUnfocusedAndManuallyPausedTime()
        {
            var clock = new BoutiquePlaytestClock();
            Assert.That(clock.Observe(null, true, 8), Is.Null);
            Assert.That(clock.Observe(ShowcaseRoute.RainPassAdventure, true, 20), Is.Null);
            Assert.That(clock.Observe(ShowcaseRoute.RainPassAdventure, false, 35), Is.Null);
            Assert.That(clock.Observe(ShowcaseRoute.RainPassAdventure, true, 65), Is.Null);
            Assert.That(clock.Observe(ShowcaseRoute.RainPassAdventure, false, 70), Is.Null);

            var rain = clock.Observe(null, true, 80);
            Assert.That(rain.route, Is.EqualTo("RainPassAdventure"));
            Assert.That(rain.elapsedSeconds, Is.EqualTo(60));
            Assert.That(rain.foregroundSeconds, Is.EqualTo(20));

            Assert.That(clock.Observe(ShowcaseRoute.BBads, true, 110), Is.Null);
            var bbads = clock.Observe(null, false, 122);
            Assert.That(bbads.route, Is.EqualTo("BBads"));
            Assert.That(bbads.elapsedSeconds, Is.EqualTo(12));
            Assert.That(bbads.foregroundSeconds, Is.EqualTo(12));
            Assert.That(clock.Observe(null, false, 130), Is.Null);
        }

        [UnityTest]
        public IEnumerator FlagshipRoutesLoadAndReturnWithCleanSceneAndInputOwnership()
        {
            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            yield return Await(startup);
            var hub = startup.Result;

            // 1. Verify ShowcaseHub landing page polish: SafeArea + AI artwork thumbnails on flagship cards.
            Assert.That(hub.View.Canvas.GetComponentInChildren<UnitySafeAreaFitter>(true), Is.Not.Null);
            foreach (var route in new[] { ShowcaseRoute.RainPassAdventure, ShowcaseRoute.BBads, ShowcaseRoute.TrunkDuel })
            {
                var card = hub.View.Cards[(int)route];
                var artwork = card.transform.Find("Artwork")?.GetComponent<Image>();
                Assert.That(artwork, Is.Not.Null, $"Expected Artwork thumbnail on {route} card.");
                Assert.That(artwork.sprite, Is.Not.Null, $"Expected loaded AI sprite on {route} card.");
            }

            var adventureCard = hub.View.Cards[(int)ShowcaseRoute.RainPassAdventure];
            var bbadsCard = hub.View.Cards[(int)ShowcaseRoute.BBads];
            Assert.That(EventSystem.current.currentSelectedGameObject, Is.SameAs(adventureCard.gameObject));
            Assert.That(adventureCard.navigation.selectOnRight, Is.SameAs(bbadsCard));
            Assert.That(bbadsCard.navigation.selectOnRight, Is.SameAs(hub.View.Cards[(int)ShowcaseRoute.TrunkDuel]));

            ShowcasePlayerSmoke.Click(adventureCard);
            yield return Await(ShowcasePlayerSmoke.ReturnFromAdventure(hub));

            // 2. BBads live loop: enter BBads -> open campaign HUD -> buy item -> deploy into live backpack -> return cleanly.
            ShowcasePlayerSmoke.Click(bbadsCard);
            yield return Await(ShowcasePlayerSmoke.Playing(hub));
            var bbadsBootstrap = UnityEngine.Object.FindObjectOfType<BattleDemoBootstrap>();
            Assert.That(bbadsBootstrap, Is.Not.Null);
            Assert.That(bbadsBootstrap.CampaignHud, Is.Not.Null);
            Assert.That(bbadsBootstrap.CampaignHud.BoundPlayerBase, Is.Not.Null);
            Assert.That(bbadsBootstrap.CampaignHud.BoundBackpack, Is.Not.Null);
            Assert.That(bbadsBootstrap.CampaignHud.ChapterBannerImage?.sprite, Is.Not.Null);

            bbadsBootstrap.CampaignHud.SetOverlayOpen(true);
            yield return null;
            Assert.That(bbadsBootstrap.CampaignHud.Session.TryBuyOffer(0, false, out _, out _), Is.True);
            bbadsBootstrap.CampaignHud.SelectStage(1);
            Assert.That(bbadsBootstrap.CampaignHud.DeploySelectedStage(), Is.True);
            yield return null;
            Assert.That(bbadsBootstrap.CampaignHud.IsCampaignStageActive, Is.True);
            Assert.That(bbadsBootstrap.CampaignHud.LiveGrantedItemCount, Is.GreaterThanOrEqualTo(1));

            var bbadsExit = UnityEngine.Object.FindObjectsOfType<Button>().Single(b => b.name == "BBads Exit");
            ShowcasePlayerSmoke.Click(bbadsExit);
            yield return Await(ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.BBads));
            Assert.That(UnityEngine.Object.FindObjectsOfType<AudioSource>().Length, Is.Zero,
                "BBads return leaked AudioSource instances.");

            // 3. M001 TrunkDuel live loop: enter M001 -> verify live board cells render real AI portrait Sprites -> return cleanly.
            ShowcasePlayerSmoke.Click(hub.View.Cards[(int)ShowcaseRoute.TrunkDuel]);
            yield return Await(ShowcasePlayerSmoke.Playing(hub));
            yield return null;
            var duelView = UnityEngine.Object.FindObjectOfType<TrunkDuelView>();
            Assert.That(duelView, Is.Not.Null);
            var summonButton = UnityEngine.Object.FindObjectsOfType<Button>().FirstOrDefault(b => b.name == "Summon");
            if (summonButton != null && summonButton.interactable)
            {
                ShowcasePlayerSmoke.Click(summonButton);
                yield return null;
            }
            var portraitImages = duelView.GetComponentsInChildren<Image>(true)
                .Where(img => img.name == "Portrait" && img.enabled && img.sprite != null)
                .ToArray();
            Assert.That(portraitImages.Length, Is.GreaterThan(0),
                "Expected live TrunkDuel board to render AI hero portrait Sprites.");

            var duelBack = UnityEngine.Object.FindObjectsOfType<Button>()
                .FirstOrDefault(b => string.Equals(b.name, "Return to Showcase", StringComparison.OrdinalIgnoreCase));
            Assert.That(duelBack, Is.Not.Null);
            ShowcasePlayerSmoke.Click(duelBack);
            yield return Await(ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.TrunkDuel));
            Assert.That(UnityEngine.Object.FindObjectsOfType<AudioSource>().Length, Is.Zero,
                "TrunkDuel return leaked AudioSource instances.");

            // Revisit the demo and legacy routes to check native scene and input cleanup.
            ShowcasePlayerSmoke.Click(adventureCard);
            yield return Await(ShowcasePlayerSmoke.ReturnFromAdventure(hub));
            ShowcaseRoute[] soakRoutes = { ShowcaseRoute.Effects, ShowcaseRoute.RainPass };
            foreach (var route in soakRoutes)
            {
                ShowcasePlayerSmoke.Click(hub.View.Cards[(int)route]);
                yield return Await(ShowcasePlayerSmoke.Playing(hub));
                yield return null;
                ShowcasePlayerSmoke.Click(hub.View.Back);
                yield return Await(ShowcasePlayerSmoke.Returned(hub, route));
                Assert.That(hub.OwnedSceneCount, Is.Zero);
                Assert.That(UnityEngine.Object.FindObjectsOfType<AudioSource>().Length, Is.Zero,
                    $"Soak return from {route} leaked AudioSource.");
                Assert.That(UnityEngine.Object.FindObjectsOfType<EventSystem>().Count(es => es.isActiveAndEnabled), Is.EqualTo(1),
                    $"Soak return from {route} left unexpected active EventSystems.");
            }

            yield return Await(hub.ShutdownAsync());
        }

        private static IEnumerator Await(Task task)
        {
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
        }
    }
}
