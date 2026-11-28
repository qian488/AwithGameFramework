using System.Collections;
using System.Threading.Tasks;
using NUnit.Framework;
using Test.Application.Showcase;
using Test.Client.Showcase;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Test.Client.Tests
{
    public sealed class ShowcaseHubTests
    {
        [UnityTest]
        public IEnumerator CancellingAStartedNativeLoadMakesRoomForTheNextRoute()
        {
            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            yield return Await(startup);
            var hub = startup.Result;
            int initialized = 0;
            hub.BeforeInitialize = (route, _) =>
            {
                Assert.That(route, Is.EqualTo(ShowcaseRoute.BBads));
                initialized++;
                return Task.CompletedTask;
            };

            ShowcasePlayerSmoke.Click(hub.View.Cards[(int)ShowcaseRoute.Effects]);
            ShowcasePlayerSmoke.Click(hub.View.Cancel);
            ShowcasePlayerSmoke.Click(hub.View.Cards[(int)ShowcaseRoute.BBads]);
            yield return Await(ShowcasePlayerSmoke.Playing(hub));
            Assert.That(hub.OwnedSceneCount, Is.EqualTo(1));
            Assert.That(initialized, Is.EqualTo(1));
            Assert.That(SceneManager.GetSceneByName("EffectShowcase").isLoaded, Is.False);
            Assert.That(Test.Client.BBads.BBadsSceneActions.TryExit(), Is.True);
            yield return Await(ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.BBads));
            yield return Await(hub.ShutdownAsync());
            yield return SceneManager.LoadSceneAsync("SampleScene");
        }

        private static IEnumerator Await(Task task)
        {
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
        }
    }
}
