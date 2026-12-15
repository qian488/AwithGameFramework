using System;
using System.Threading.Tasks;

namespace AwithGameFrame.Core.Timing
{
    /// <summary>Owns one scheduled timer. Dispose cancels pending work; observe Completion for failures.</summary>
    public sealed class TimerHandle : IDisposable
    {
        private readonly TimerScheduler scheduler;
        private readonly TimerScheduler.Entry entry;

        internal TimerHandle(TimerScheduler scheduler, TimerScheduler.Entry entry)
        {
            this.scheduler = scheduler;
            this.entry = entry;
        }

        /// <summary>Task that completes when the timer finishes, is cancelled, or faults.</summary>
        public Task Completion => entry.Completion.Task;
        /// <summary>Whether the timer has completed, been cancelled, or faulted.</summary>
        public bool IsCompleted => Completion.IsCompleted;

        /// <summary>A one-shot callback which has already started cannot be cancelled retroactively.</summary>
        public bool Cancel() => scheduler.Cancel(entry, default);
        /// <summary>Cancels the timer handle.</summary>
        public void Dispose() => Cancel();
    }
}
