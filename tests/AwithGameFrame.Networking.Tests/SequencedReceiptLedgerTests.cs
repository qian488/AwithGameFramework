using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Networking;
using NUnit.Framework;

namespace AwithGameFrame.Core.Tests
{
    public class SequencedReceiptLedgerTests
    {
        [Test]
        public async Task ConcurrentRetryUsesCommittedReceiptAndKeepsPriorSnapshot()
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var writing = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            IReadOnlyList<Receipt> saved = null;
            int writes = 0;
            var ledger = new SequencedReceiptLedger<Receipt>(Array.Empty<Receipt>(), receipt => receipt.Key,
                async (receipts, token) =>
                {
                    writes++;
                    writing.TrySetResult(true);
                    await release.Task.WaitAsync(token);
                    saved = receipts;
                });
            var first = ledger.CommitAsync("result", receipt => receipt.Score == 20,
                sequence => new Receipt("result", 20, sequence), deadline.Token);
            await writing.Task.WaitAsync(deadline.Token);
            var previousSnapshot = ledger.Snapshot;
            var repeated = ledger.CommitAsync("result", receipt => receipt.Score == 20,
                _ => throw new InvalidOperationException("A duplicate does not create a new receipt."), deadline.Token);
            Assert.That(previousSnapshot, Is.Empty);
            release.TrySetResult(true);

            var committed = await first.WaitAsync(deadline.Token);
            var duplicate = await repeated.WaitAsync(deadline.Token);
            Assert.That(committed.Status, Is.EqualTo(ReceiptCommitStatus.Committed));
            Assert.That(committed.Receipt.Sequence, Is.EqualTo(1));
            Assert.That(duplicate, Is.EqualTo((ReceiptCommitStatus.Duplicate, committed.Receipt)));
            Assert.That(previousSnapshot, Is.Empty);
            Assert.That(ledger.Snapshot, Is.EqualTo(saved));
            Assert.That(writes, Is.EqualTo(1));

            var reopened = new SequencedReceiptLedger<Receipt>(saved, receipt => receipt.Key,
                (_, _) => throw new InvalidOperationException("Replay and conflict do not write."));
            var restored = await reopened.CommitAsync("result", receipt => receipt.Score == 20, _ => null, deadline.Token);
            var conflict = await reopened.CommitAsync("result", receipt => receipt.Score == 40, _ => null, deadline.Token);
            Assert.That(restored, Is.EqualTo(duplicate));
            Assert.That(conflict.Status, Is.EqualTo(ReceiptCommitStatus.Conflict));
        }

        [Test]
        public async Task FailedWriteCanBeRetriedWithTheSameSequence()
        {
            var existing = new Receipt("previous", 10, 1);
            int writes = 0;
            var ledger = new SequencedReceiptLedger<Receipt>(new[] { existing }, receipt => receipt.Key,
                (_, _) => ++writes == 1 ? Task.FromException(new IOException("write failed")) : Task.CompletedTask);
            Task<(ReceiptCommitStatus Status, Receipt Receipt)> CommitAsync() =>
                ledger.CommitAsync("next", receipt => receipt.Score == 20,
                    sequence => new Receipt("next", 20, sequence), CancellationToken.None);

            Assert.ThrowsAsync<IOException>(async () => await CommitAsync());
            Assert.That(ledger.Snapshot, Is.EqualTo(new[] { existing }));
            var retry = await CommitAsync();
            Assert.That(retry.Status, Is.EqualTo(ReceiptCommitStatus.Committed));
            Assert.That(retry.Receipt.Sequence, Is.EqualTo(2));
        }

        private sealed record Receipt(string Key, int Score, long Sequence);
    }
}
