using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AwithGameFrame.Networking
{
    /// <summary>Indicates the outcome of attempting to commit a keyed receipt to a <see cref="SequencedReceiptLedger{TReceipt}"/>.</summary>
    public enum ReceiptCommitStatus
    {
        /// <summary>A new receipt was appended and persisted to the ledger.</summary>
        Committed,
        /// <summary>An existing receipt with the same key matched the request and was replayed.</summary>
        Duplicate,
        /// <summary>An existing receipt with the same key did not match the request.</summary>
        Conflict
    }

    /// <summary>Serializes and deduplicates appends for a single owner of a durable receipt stream.</summary>
    public sealed class SequencedReceiptLedger<TReceipt> where TReceipt : class
    {
        private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        private readonly Dictionary<string, TReceipt> byKey = new Dictionary<string, TReceipt>(StringComparer.Ordinal);
        private readonly Func<TReceipt, string> getKey;
        private readonly Func<IReadOnlyList<TReceipt>, CancellationToken, Task> persistAsync;
        private IReadOnlyList<TReceipt> snapshot;

        /// <summary>Opens the stream from its existing receipts in commit order.</summary>
        public SequencedReceiptLedger(IEnumerable<TReceipt> receipts, Func<TReceipt, string> getKey,
            Func<IReadOnlyList<TReceipt>, CancellationToken, Task> persistAsync)
        {
            this.getKey = getKey ?? throw new ArgumentNullException(nameof(getKey));
            this.persistAsync = persistAsync ?? throw new ArgumentNullException(nameof(persistAsync));
            if (receipts == null) throw new ArgumentNullException(nameof(receipts));
            var initial = new List<TReceipt>();
            foreach (TReceipt receipt in receipts)
            {
                if (receipt == null) throw new ArgumentException("A saved receipt is null.", nameof(receipts));
                string key = getKey(receipt);
                if (string.IsNullOrEmpty(key) || byKey.ContainsKey(key))
                    throw new ArgumentException("Saved receipt keys must be present and unique.", nameof(receipts));
                byKey.Add(key, receipt);
                initial.Add(receipt);
            }
            snapshot = initial.AsReadOnly();
        }

        /// <summary>Returns a stable snapshot. Treat receipt objects as immutable.</summary>
        public IReadOnlyList<TReceipt> Snapshot => Volatile.Read(ref snapshot);

        /// <summary>Replays a matching receipt or assigns the next one-based position and persists the append.</summary>
        public async Task<(ReceiptCommitStatus Status, TReceipt Receipt)> CommitAsync(string key,
            Func<TReceipt, bool> matchesRequest, Func<long, TReceipt> createReceipt, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("A receipt key is required.", nameof(key));
            if (matchesRequest == null) throw new ArgumentNullException(nameof(matchesRequest));
            if (createReceipt == null) throw new ArgumentNullException(nameof(createReceipt));
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (byKey.TryGetValue(key, out var existing))
                    return matchesRequest(existing) ? (ReceiptCommitStatus.Duplicate, existing) :
                        (ReceiptCommitStatus.Conflict, null);

                var current = Snapshot;
                var receipt = createReceipt(current.Count + 1L);
                if (receipt == null || !string.Equals(getKey(receipt), key, StringComparison.Ordinal))
                    throw new InvalidOperationException("The new receipt must have the requested key.");

                var entries = new TReceipt[current.Count + 1];
                for (int i = 0; i < current.Count; i++) entries[i] = current[i];
                entries[current.Count] = receipt;
                var next = Array.AsReadOnly(entries);
                await persistAsync(next, cancellationToken).ConfigureAwait(false);

                byKey.Add(key, receipt);
                Volatile.Write(ref snapshot, next);
                return (ReceiptCommitStatus.Committed, receipt);
            }
            finally { gate.Release(); }
        }
    }
}
