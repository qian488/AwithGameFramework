using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using NUnit.Framework;
using Test.Application.Showcase;

namespace Test.Application.Tests
{
    public sealed class ShowcaseNavigationTests
    {
        [Test]
        public async Task ReplacedLoadClosesBeforeTheNextRouteOpens()
        {
            var host = new GameHost();
            var opened = new List<ShowcaseRoute>();
            var allowLateLoad = new TaskCompletionSource<bool>();
            var closing = new TaskCompletionSource<bool>();
            var navigation = new ShowcaseNavigation(host.Context, async (route, token) =>
            {
                opened.Add(route);
                if (route != ShowcaseRoute.Effects) return;
                await allowLateLoad.Task;
                token.ThrowIfCancellationRequested();
            }, () => closing.Task);
            await navigation.StartAsync();

            Task first = navigation.EnterAsync(ShowcaseRoute.Effects);
            await navigation.EnterAsync(ShowcaseRoute.Effects);
            navigation.Cancel();
            Task next = navigation.EnterAsync(ShowcaseRoute.RainPass);
            allowLateLoad.SetResult(true);
            Assert.That(opened, Is.EqualTo(new[] { ShowcaseRoute.Effects }));
            closing.SetResult(true);
            await Task.WhenAll(first, next);

            Assert.That(opened, Is.EqualTo(new[] { ShowcaseRoute.Effects, ShowcaseRoute.RainPass }));
            Assert.That(navigation.Phase, Is.EqualTo(ShowcasePhase.Playing));
            await navigation.ReturnAsync();
            Assert.That(navigation.Phase, Is.EqualTo(ShowcasePhase.Lobby));
            Assert.That(navigation.Selected, Is.EqualTo(ShowcaseRoute.RainPass));
            await navigation.StopAsync();
        }

        [Test]
        public async Task FailedExitRetriesTheSameSessionWithoutReopeningIt()
        {
            var host = new GameHost();
            int opens = 0, closes = 0;
            var navigation = new ShowcaseNavigation(host.Context, (_, _) =>
            {
                opens++;
                return Task.CompletedTask;
            }, () => ++closes == 1 ? Task.FromException(new InvalidOperationException("unload failed")) : Task.CompletedTask);
            await navigation.StartAsync();
            await navigation.EnterAsync(ShowcaseRoute.BBads);

            await navigation.ReturnAsync();
            Assert.That(navigation.Phase, Is.EqualTo(ShowcasePhase.ReturnFailed));
            Assert.That(navigation.Failure, Is.Not.Null);
            await navigation.ReturnAsync();
            Assert.That(navigation.Phase, Is.EqualTo(ShowcasePhase.Lobby));
            Assert.That(opens, Is.EqualTo(1));
            Assert.That(closes, Is.EqualTo(2));
            await navigation.StopAsync();
        }
    }
}
