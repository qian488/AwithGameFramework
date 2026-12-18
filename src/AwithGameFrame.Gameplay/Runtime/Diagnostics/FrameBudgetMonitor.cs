using System;

namespace AwithGameFrame.Gameplay.Diagnostics
{
    /// <summary>Immutable frame-time and allocation budget snapshot computed over a rolling window.</summary>
    public sealed class FrameBudgetSnapshot
    {
        /// <summary>Initializes a frame budget snapshot.</summary>
        public FrameBudgetSnapshot(
            int sampleCount,
            double averageMs,
            double p95Ms,
            double p99Ms,
            double maxMs,
            double averageFps,
            long totalAllocatedBytesDelta,
            int overBudgetFrames,
            double budgetMs)
        {
            SampleCount = sampleCount;
            AverageMs = averageMs;
            P95Ms = p95Ms;
            P99Ms = p99Ms;
            MaxMs = maxMs;
            AverageFps = averageFps;
            TotalAllocatedBytesDelta = totalAllocatedBytesDelta;
            OverBudgetFrames = overBudgetFrames;
            BudgetMs = budgetMs;
        }

        /// <summary>Gets the number of recorded frames included in this window.</summary>
        public int SampleCount { get; }

        /// <summary>Gets the mean frame time in milliseconds.</summary>
        public double AverageMs { get; }

        /// <summary>Gets the 95th-percentile frame time in milliseconds.</summary>
        public double P95Ms { get; }

        /// <summary>Gets the 99th-percentile frame time in milliseconds.</summary>
        public double P99Ms { get; }

        /// <summary>Gets the worst recorded frame time in milliseconds within the window.</summary>
        public double MaxMs { get; }

        /// <summary>Gets the mean frames per second derived from <see cref="AverageMs"/>.</summary>
        public double AverageFps { get; }

        /// <summary>Gets the cumulative positive managed allocation bytes delta across the window.</summary>
        public long TotalAllocatedBytesDelta { get; }

        /// <summary>Gets the number of frames in the window that exceeded <see cref="BudgetMs"/>.</summary>
        public int OverBudgetFrames { get; }

        /// <summary>Gets the target frame-time budget in milliseconds.</summary>
        public double BudgetMs { get; }

        /// <summary>Gets a value indicating whether the 95th-percentile frame time exceeds <see cref="BudgetMs"/>.</summary>
        public bool IsOverBudget => SampleCount > 0 && P95Ms > BudgetMs;
    }

    /// <summary>
    /// Zero-per-frame-allocation rolling frame-time and managed-allocation budget monitor for long-run stability checks.
    /// </summary>
    public sealed class FrameBudgetMonitor
    {
        private readonly double[] _frameMs;
        private readonly long[] _allocDeltas;
        private readonly double[] _scratch;
        private int _cursor;
        private int _count;

        /// <summary>Initializes a monitor with a rolling sample window and target frame budget in milliseconds.</summary>
        public FrameBudgetMonitor(int windowSize = 120, double budgetMs = 16.67)
        {
            if (windowSize <= 0) throw new ArgumentOutOfRangeException(nameof(windowSize));
            if (double.IsNaN(budgetMs) || double.IsInfinity(budgetMs) || budgetMs <= 0)
                throw new ArgumentOutOfRangeException(nameof(budgetMs));

            BudgetMs = budgetMs;
            _frameMs = new double[windowSize];
            _allocDeltas = new long[windowSize];
            _scratch = new double[windowSize];
        }

        /// <summary>Gets the target per-frame time budget in milliseconds.</summary>
        public double BudgetMs { get; }

        /// <summary>Gets the configured rolling window size.</summary>
        public int WindowSize => _frameMs.Length;

        /// <summary>Gets the number of recorded samples currently in the window.</summary>
        public int SampleCount => _count;

        /// <summary>Records one frame duration in seconds and an optional managed allocation delta in bytes.</summary>
        public void Record(double frameSeconds, long allocatedBytesDelta = 0)
        {
            if (double.IsNaN(frameSeconds) || double.IsInfinity(frameSeconds) || frameSeconds < 0)
                throw new ArgumentOutOfRangeException(nameof(frameSeconds));

            _frameMs[_cursor] = frameSeconds * 1000.0;
            _allocDeltas[_cursor] = allocatedBytesDelta > 0 ? allocatedBytesDelta : 0;
            _cursor = (_cursor + 1) % _frameMs.Length;
            if (_count < _frameMs.Length) _count++;
        }

        /// <summary>Clears all recorded samples.</summary>
        public void Reset()
        {
            _cursor = 0;
            _count = 0;
        }

        /// <summary>Computes a summary snapshot over the currently recorded window.</summary>
        public FrameBudgetSnapshot GetSnapshot()
        {
            if (_count == 0)
                return new FrameBudgetSnapshot(0, 0, 0, 0, 0, 0, 0, 0, BudgetMs);

            double sum = 0;
            long allocSum = 0;
            int overBudget = 0;
            for (int i = 0; i < _count; i++)
            {
                double ms = _frameMs[i];
                _scratch[i] = ms;
                sum += ms;
                allocSum += _allocDeltas[i];
                if (ms > BudgetMs) overBudget++;
            }

            Array.Sort(_scratch, 0, _count);
            double avg = sum / _count;
            double p95 = Percentile(_scratch, _count, 0.95);
            double p99 = Percentile(_scratch, _count, 0.99);
            double max = _scratch[_count - 1];
            double fps = avg > 0.0001 ? 1000.0 / avg : 0;
            return new FrameBudgetSnapshot(_count, avg, p95, p99, max, fps, allocSum, overBudget, BudgetMs);
        }

        private static double Percentile(double[] sorted, int count, double p)
        {
            int index = (int)Math.Ceiling(p * count) - 1;
            if (index < 0) index = 0;
            if (index >= count) index = count - 1;
            return sorted[index];
        }
    }
}
