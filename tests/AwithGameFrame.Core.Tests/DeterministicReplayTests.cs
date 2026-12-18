using System;
using AwithGameFrame.Core.Replay;
using NUnit.Framework;

namespace AwithGameFrame.Core.Tests
{
    [TestFixture]
    public class DeterministicReplayTests
    {
        [Test]
        public void DigestComputesDeterministicFingerprintsAndHashes()
        {
            string fp = DeterministicDigest.CombineFingerprint("rules-v1", "abc123");
            Assert.That(fp, Is.EqualTo("rules-v1:abc123"));
            Assert.That(DeterministicDigest.Sha256Hex("hello"),
                Is.EqualTo("2cf24dba5fb0a30e26e83b2ac5b9e29e1b161e5c1fa7425e73043362938b9824"));
            Assert.That(DeterministicDigest.Sha256Base64("hello"),
                Is.EqualTo(DeterministicDigest.Sha256Base64("hello")));
            Assert.Throws<ArgumentException>(() => DeterministicDigest.CombineFingerprint("", "abc"));
            Assert.Throws<ArgumentException>(() => DeterministicDigest.CombineFingerprint("v1", " "));
        }

        [Test]
        public void ReplayLogEnforcesCapacityAndProducesIndependentSnapshots()
        {
            var log = new ReplayLog<string>(1, "rules:1", maxFrames: 2);
            Assert.That(log.TryAppend("f1"), Is.True);
            Assert.That(log.TryAppend("f2"), Is.True);
            Assert.That(log.IsFull, Is.True);
            Assert.That(log.TryAppend("f3"), Is.False);
            Assert.That(log.Count, Is.EqualTo(2));
            Assert.That(log.DroppedCount, Is.EqualTo(1));
            Assert.That(log.IsTruncated, Is.True);
            Assert.That(log.Snapshot(), Is.EqualTo(new[] { "f1", "f2" }));
        }

        [Test]
        public void VerifierRetainsFirstDivergenceAndFormatsDiagnosticSummary()
        {
            var verifier = new DeterministicTickVerifier(0, "h0");
            Assert.That(verifier.FirstDivergence, Is.Null);

            var first = verifier.VerifyNextTick(1, "expected-h1", _ => (true, "actual-h1", null));
            Assert.That(first, Is.Not.Null);
            Assert.That(verifier.FirstDivergence, Is.SameAs(first));
            Assert.That(first.ToString(), Does.Contain("[StateMismatch]"));
            Assert.That(first.ToString(), Does.Contain("expectedTick=1"));
            Assert.That(first.ToString(), Does.Contain("expectedHash=expected-h1"));
            Assert.That(first.ToString(), Does.Contain("actualHash=actual-h1"));

            var second = verifier.VerifyNextTick(5, "expected-h5", _ => (true, "actual-h5", null));
            Assert.That(second, Is.Not.Null);
            Assert.That(verifier.FirstDivergence, Is.SameAs(first));
        }

        [Test]
        public void ContinuousVerifierDetectsTickGapInvalidInputAndStateMismatch()
        {
            var verifier = new DeterministicTickVerifier(0, "h0");

            var gap = verifier.VerifyNextTick(2, "h2", _ => (true, "h2", null));
            Assert.That(gap, Is.Not.Null);
            Assert.That(gap.Reason, Is.EqualTo("NonContinuousTick"));
            Assert.That(gap.ExpectedTick, Is.EqualTo(1));
            Assert.That(verifier.CurrentTick, Is.Zero);

            Assert.That(verifier.VerifyNextTick(1, "h1", _ => (true, "h1", null)), Is.Null);
            Assert.That(verifier.CurrentTick, Is.EqualTo(1));
            Assert.That(verifier.CurrentStateHash, Is.EqualTo("h1"));

            var invalid = verifier.VerifyNextTick(2, "h2", _ => (false, null, "InvalidControls"));
            Assert.That(invalid.Reason, Is.EqualTo("InvalidControls"));
            Assert.That(verifier.CurrentTick, Is.EqualTo(1));

            var mismatch = verifier.VerifyNextTick(2, "expected-h2", _ => (true, "actual-h2", null));
            Assert.That(mismatch.Reason, Is.EqualTo("StateMismatch"));
            Assert.That(mismatch.ExpectedHash, Is.EqualTo("expected-h2"));
            Assert.That(mismatch.ActualHash, Is.EqualTo("actual-h2"));
        }

        [Test]
        public void SparseVerifierFastForwardsTicksAndDetectsCommandRejectionAndDivergence()
        {
            int simTick = 0;
            var verifier = new DeterministicTickVerifier(0, "s0");

            Assert.That(verifier.VerifySparseTick(3, 10, "s3", () => simTick++, () => (true, $"s{simTick}", null)), Is.Null);
            Assert.That(simTick, Is.EqualTo(3));
            Assert.That(verifier.CurrentTick, Is.EqualTo(3));

            var outOfRange = verifier.VerifySparseTick(2, 10, "s2", () => simTick++, () => (true, $"s{simTick}", null));
            Assert.That(outOfRange.Reason, Is.EqualTo("TickOutOfRange"));

            var rejected = verifier.VerifySparseTick(4, 10, "s4", () => simTick++, () => (false, null, "CommandRejected"));
            Assert.That(rejected.Reason, Is.EqualTo("CommandRejected"));

            var diverged = verifier.VerifySparseTick(5, 10, "expected-s5", () => simTick++, () => (true, $"s{simTick}", null));
            Assert.That(diverged.Reason, Is.EqualTo("StateMismatch"));
            Assert.That(diverged.SimulatedTick, Is.EqualTo(5));
        }
    }
}
