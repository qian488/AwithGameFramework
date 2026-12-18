using System.Collections.Generic;
using AwithGameFrame.Extensions.Presentation;
using AwithGameFrame.Gameplay.Diagnostics;
using AwithGameFrame.Gameplay.Effects;
using AwithGameFrame.Gameplay.Stats;
using NUnit.Framework;

namespace AwithGameFrame.Gameplay.Tests
{
    [TestFixture]
    public sealed class GameplayInfrastructureTests
    {
        [Test]
        public void StatCollectionEvaluatesFlatPercentMultiplyOverrideClampsAndSourceRemoval()
        {
            var stats = new StatCollection();
            var changes = new List<(string Key, float Value)>();
            stats.Changed += (key, value) => changes.Add((key, value));

            stats.SetBase("attack", 20f, minValue: 1f, maxValue: 200f);
            Assert.That(stats.Contains("attack"), Is.True);
            Assert.That(stats.GetBase("attack"), Is.EqualTo(20f));
            Assert.That(stats.GetValue("attack"), Is.EqualTo(20f));

            stats.AddOrReplaceModifier(new StatModifier("charm-flat", "attack", StatModifierMode.Flat, 10f, source: "charm-1"));
            stats.AddOrReplaceModifier(new StatModifier("synergy-pct", "attack", StatModifierMode.PercentAdd, 0.5f, source: "synergy"));
            stats.AddOrReplaceModifier(new StatModifier("crit-mult", "attack", StatModifierMode.PercentMultiply, 0.2f, source: "stance"));
            // (20 + 10) * (1 + 0.5) * 1.2 = 54
            Assert.That(stats.GetValue("attack"), Is.EqualTo(54f).Within(0.001f));

            stats.AddOrReplaceModifier(new StatModifier("override-low", "attack", StatModifierMode.Override, 99f, source: "curse", priority: 1));
            stats.AddOrReplaceModifier(new StatModifier("override-high", "attack", StatModifierMode.Override, 300f, source: "curse", priority: 5));
            // Clamped by maxValue = 200
            Assert.That(stats.GetValue("attack"), Is.EqualTo(200f).Within(0.001f));

            Assert.That(stats.RemoveModifiersBySource("curse"), Is.EqualTo(2));
            Assert.That(stats.GetValue("attack"), Is.EqualTo(54f).Within(0.001f));

            stats.ClearModifiers();
            Assert.That(stats.ModifierCount, Is.Zero);
            Assert.That(stats.GetValue("attack"), Is.EqualTo(20f).Within(0.001f));
            Assert.That(changes.Count, Is.GreaterThanOrEqualTo(5));
        }

        [Test]
        public void StatusEffectContainerStacksSyncsStatsDispelsByTagAndExpiresDeterministically()
        {
            var stats = new StatCollection();
            stats.SetBase("damage", 10f);
            var effects = new StatusEffectContainer(stats);

            var expired = new List<string>();
            var removed = new List<string>();
            effects.Expired += e => expired.Add(e.Spec.Id);
            effects.Removed += e => removed.Add(e.Spec.Id);

            var fury = new StatusEffectSpec(
                id: "fury",
                durationSeconds: 5.0,
                maxStacks: 3,
                stackPolicy: StatusStackPolicy.AddStackAndRefresh,
                tags: new[] { "buff", "combat" },
                modifiersPerStack: new[] { new StatModifier("dmg", "damage", StatModifierMode.PercentAdd, 0.2f) });

            var poison = new StatusEffectSpec(
                id: "poison",
                durationSeconds: 0,
                maxStacks: 1,
                stackPolicy: StatusStackPolicy.IgnoreIfPresent,
                tags: new[] { "debuff", "poison" });

            effects.Apply(fury, stacks: 1, sourceId: "parry");
            Assert.That(stats.GetValue("damage"), Is.EqualTo(12f).Within(0.001f));

            effects.Tick(2.0);
            effects.Apply(fury, stacks: 5, sourceId: "parry"); // capped at 3, refreshed to 5s
            Assert.That(effects.GetStacks("fury"), Is.EqualTo(3));
            Assert.That(stats.GetValue("damage"), Is.EqualTo(16f).Within(0.001f));

            effects.Apply(poison, sourceId: "boss");
            Assert.That(effects.Has("poison"), Is.True);
            Assert.That(effects.DispelByTag("debuff"), Is.EqualTo(1));
            Assert.That(effects.Has("poison"), Is.False);
            Assert.That(removed, Contains.Item("poison"));

            effects.Tick(5.0);
            Assert.That(effects.Has("fury"), Is.False);
            Assert.That(expired, Contains.Item("fury"));
            Assert.That(stats.GetValue("damage"), Is.EqualTo(10f).Within(0.001f));
        }

        [Test]
        public void CooldownTrackerTracksTicksReducesAndResetsDeterministically()
        {
            var cooldowns = new CooldownTracker();
            var completed = new List<string>();
            cooldowns.Completed += key => completed.Add(key);

            Assert.That(cooldowns.IsReady("dash"), Is.True);
            cooldowns.Start("dash", 4.0);
            Assert.That(cooldowns.IsReady("dash"), Is.False);
            Assert.That(cooldowns.NormalizedRemaining("dash"), Is.EqualTo(1f).Within(0.001f));

            cooldowns.Tick(1.0);
            Assert.That(cooldowns.Remaining("dash"), Is.EqualTo(3.0).Within(0.001));
            Assert.That(cooldowns.NormalizedRemaining("dash"), Is.EqualTo(0.75f).Within(0.001f));

            cooldowns.Reduce("dash", 2.0);
            Assert.That(cooldowns.Remaining("dash"), Is.EqualTo(1.0).Within(0.001));

            cooldowns.Tick(1.2);
            Assert.That(cooldowns.IsReady("dash"), Is.True);
            Assert.That(cooldowns.ActiveCount, Is.Zero);
            Assert.That(completed, Is.EqualTo(new[] { "dash" }));
        }

        [Test]
        public void NotificationQueueDeduplicatesPromotesAndClearsCleanly()
        {
            var queue = new NotificationQueue(maxPending: 2);
            var observed = new List<string>();
            queue.Changed += msg => observed.Add(msg == null ? "<none>" : msg.Title);

            Assert.That(queue.Enqueue(new NotificationMessage("Boss Defeated", "Reward claimed", NotificationSeverity.Success, 2.0, dedupKey: "win")), Is.True);
            Assert.That(queue.Enqueue(new NotificationMessage("Boss Defeated", "Dup", NotificationSeverity.Success, 2.0, dedupKey: "win")), Is.False);
            Assert.That(queue.Enqueue(new NotificationMessage("Chapter 2 Unlocked", durationSeconds: 1.5)), Is.True);
            Assert.That(queue.PendingCount, Is.EqualTo(1));

            queue.Tick(1.0);
            Assert.That(queue.Active.Title, Is.EqualTo("Boss Defeated"));
            queue.Tick(1.1);
            Assert.That(queue.Active.Title, Is.EqualTo("Chapter 2 Unlocked"));
            queue.DismissCurrent();
            Assert.That(queue.Active, Is.Null);
            Assert.That(observed, Is.EqualTo(new[] { "Boss Defeated", "Chapter 2 Unlocked", "<none>" }));
        }

        [Test]
        public void SafeAreaRulesAndFrameBudgetMonitorComputeAccurateMetrics()
        {
            SafeAreaBounds notch = SafeAreaRules.ComputeNormalizedBounds(2400, 1080, 120f, 54f, 2160f, 972f);
            Assert.That(notch.MinX, Is.EqualTo(0.05f).Within(0.0001f));
            Assert.That(notch.MinY, Is.EqualTo(0.05f).Within(0.0001f));
            Assert.That(notch.MaxX, Is.EqualTo(0.95f).Within(0.0001f));
            Assert.That(notch.MaxY, Is.EqualTo(0.95f).Within(0.0001f));
            Assert.That(SafeAreaRules.ComputeNormalizedBounds(0, 1080, 0, 0, 100, 100), Is.EqualTo(SafeAreaBounds.Full));

            var monitor = new FrameBudgetMonitor(windowSize: 20, budgetMs: 16.67);
            for (int i = 0; i < 18; i++) monitor.Record(0.012, 1024);
            monitor.Record(0.020, 2048);
            monitor.Record(0.025, 4096);

            FrameBudgetSnapshot snap = monitor.GetSnapshot();
            Assert.That(snap.SampleCount, Is.EqualTo(20));
            Assert.That(snap.OverBudgetFrames, Is.EqualTo(2));
            Assert.That(snap.P95Ms, Is.EqualTo(20.0).Within(0.01));
            Assert.That(snap.P99Ms, Is.EqualTo(25.0).Within(0.01));
            Assert.That(snap.MaxMs, Is.EqualTo(25.0).Within(0.01));
            Assert.That(snap.IsOverBudget, Is.True);
            Assert.That(snap.TotalAllocatedBytesDelta, Is.EqualTo(18 * 1024 + 2048 + 4096));
        }
    }
}
