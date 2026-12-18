using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.Presentation;
using NUnit.Framework;

namespace AwithGameFrame.Gameplay.Tests
{
    [TestFixture]
    public sealed class SceneTransitionAndThemeTests
    {
        private sealed class RecordingOverlay : ISceneTransitionOverlay
        {
            public readonly List<string> Events = new List<string>();
            public Func<CancellationToken, Task> OnFadeOut;
            public int FadeIns;
            public float LastProgress;
            public string LastLabel;

            public async Task FadeOutAsync(string label, float durationSeconds, CancellationToken cancellationToken)
            {
                Events.Add($"fade-out:{label}");
                LastLabel = label;
                if (OnFadeOut != null) await OnFadeOut(cancellationToken);
            }

            public void SetStatus(string label, float progress)
            {
                LastLabel = label;
                LastProgress = progress;
                Events.Add($"status:{label}:{progress:0.00}");
            }

            public Task FadeInAsync(float durationSeconds, CancellationToken cancellationToken)
            {
                FadeIns++;
                Events.Add("fade-in");
                return Task.CompletedTask;
            }
        }

        [Test]
        public async Task TransitionCoordinatorRunsFullLifecycleReportsClampedProgressAndRejectsReentry()
        {
            var overlay = new RecordingOverlay();
            var coordinator = new SceneTransitionCoordinator(overlay);
            var phases = new List<TransitionPhase>();
            coordinator.Changed += state => phases.Add(state.Phase);

            await coordinator.RunAsync("Entering Rain Pass", async (progress, token) =>
            {
                Assert.That(coordinator.IsTransitioning, Is.True);
                Assert.ThrowsAsync<InvalidOperationException>(() =>
                    coordinator.RunAsync("Concurrent", (_, _) => Task.CompletedTask));
                progress.Report(0.45f);
                progress.Report(1.5f);
                await Task.Yield();
            });

            Assert.That(coordinator.IsTransitioning, Is.False);
            Assert.That(coordinator.Current.Phase, Is.EqualTo(TransitionPhase.Idle));
            Assert.That(overlay.FadeIns, Is.EqualTo(1));
            Assert.That(overlay.LastProgress, Is.EqualTo(1f));
            Assert.That(phases, Does.Contain(TransitionPhase.FadingOut));
            Assert.That(phases, Does.Contain(TransitionPhase.Loading));
            Assert.That(phases, Does.Contain(TransitionPhase.FadingIn));
            Assert.That(phases[phases.Count - 1], Is.EqualTo(TransitionPhase.Idle));
        }

        [Test]
        public void TransitionCoordinatorAlwaysFadesBackInWhenWorkThrowsOrCancels()
        {
            var overlay = new RecordingOverlay();
            var coordinator = new SceneTransitionCoordinator(overlay);

            Assert.ThrowsAsync<InvalidOperationException>(() =>
                coordinator.RunAsync("Broken Load", (_, _) => Task.FromException(new InvalidOperationException("load failed"))));

            Assert.That(overlay.FadeIns, Is.EqualTo(1));
            Assert.That(coordinator.IsTransitioning, Is.False);
            Assert.That(coordinator.Current.Phase, Is.EqualTo(TransitionPhase.Idle));

            using var cts = new CancellationTokenSource();
            overlay.OnFadeOut = token =>
            {
                cts.Cancel();
                return Task.CompletedTask;
            };
            Assert.ThrowsAsync<OperationCanceledException>(() =>
                coordinator.RunAsync("Cancelled Load", (_, _) => Task.CompletedTask, cancellationToken: cts.Token));

            Assert.That(overlay.FadeIns, Is.EqualTo(2));
            Assert.That(coordinator.IsTransitioning, Is.False);
        }

        [Test]
        public void UiThemeTokensAndRgbaColorValidateAndFormatDeterministically()
        {
            var theme = UiThemeTokens.CreateDefault();
            Assert.That(theme.Name, Is.EqualTo("TwilightSlate"));
            Assert.That(theme.PanelPadding, Is.GreaterThan(0f));
            Assert.That(theme.TitleFontSize, Is.GreaterThan(theme.BodyFontSize));
            Assert.That(theme.BodyFontSize, Is.GreaterThan(theme.CaptionFontSize));

            var parsed = RgbaColor.FromHex("#8CE1BA");
            Assert.That(parsed, Is.EqualTo(theme.Accent));
            Assert.That(parsed.WithAlpha(128).ToString(), Is.EqualTo("#8CE1BA80"));
            Assert.That(RgbaColor.FromHex("0F1723E0"), Is.EqualTo(new RgbaColor(15, 23, 35, 224)));
            Assert.That(parsed == theme.Accent, Is.True);
            Assert.That(parsed != theme.Danger, Is.True);

            Assert.Throws<FormatException>(() => RgbaColor.FromHex("#1234"));
            Assert.Throws<ArgumentException>(() => RgbaColor.FromHex(""));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TransitionState(TransitionPhase.Loading, float.NaN, "bad"));
        }
    }
}
