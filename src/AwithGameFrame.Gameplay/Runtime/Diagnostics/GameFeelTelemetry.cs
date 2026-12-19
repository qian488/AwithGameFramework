using System;
using System.Collections.Generic;
using System.Globalization;

namespace AwithGameFrame.Gameplay.Diagnostics
{
    /// <summary>Objective game-feel, readability, camera comfort, and performance acceptance ceilings.</summary>
    public sealed class GameFeelThresholds
    {
        /// <summary>Initializes game-feel thresholds with sensible interactive-action defaults.</summary>
        public GameFeelThresholds(
            double maxP95InputLatencyMs = 50.0,
            double minTelegraphLeadMs = 180.0,
            double maxTelegraphLeadMs = 1200.0,
            double maxCameraOcclusionRatio = 0.02,
            double maxCameraAngularJumpDegrees = 35.0,
            double maxP95FrameMs = 20.0,
            int maxConcurrentAudioVoices = 24)
        {
            if (maxP95InputLatencyMs <= 0) throw new ArgumentOutOfRangeException(nameof(maxP95InputLatencyMs));
            if (minTelegraphLeadMs < 0) throw new ArgumentOutOfRangeException(nameof(minTelegraphLeadMs));
            if (maxTelegraphLeadMs < minTelegraphLeadMs) throw new ArgumentOutOfRangeException(nameof(maxTelegraphLeadMs));
            if (maxCameraOcclusionRatio < 0 || maxCameraOcclusionRatio > 1) throw new ArgumentOutOfRangeException(nameof(maxCameraOcclusionRatio));
            if (maxCameraAngularJumpDegrees <= 0) throw new ArgumentOutOfRangeException(nameof(maxCameraAngularJumpDegrees));
            if (maxP95FrameMs <= 0) throw new ArgumentOutOfRangeException(nameof(maxP95FrameMs));
            if (maxConcurrentAudioVoices <= 0) throw new ArgumentOutOfRangeException(nameof(maxConcurrentAudioVoices));

            MaxP95InputLatencyMs = maxP95InputLatencyMs;
            MinTelegraphLeadMs = minTelegraphLeadMs;
            MaxTelegraphLeadMs = maxTelegraphLeadMs;
            MaxCameraOcclusionRatio = maxCameraOcclusionRatio;
            MaxCameraAngularJumpDegrees = maxCameraAngularJumpDegrees;
            MaxP95FrameMs = maxP95FrameMs;
            MaxConcurrentAudioVoices = maxConcurrentAudioVoices;
        }

        /// <summary>Gets the maximum acceptable 95th-percentile input-to-response latency in milliseconds.</summary>
        public double MaxP95InputLatencyMs { get; }

        /// <summary>Gets the minimum readable attack/event telegraph lead time in milliseconds.</summary>
        public double MinTelegraphLeadMs { get; }

        /// <summary>Gets the maximum telegraph lead time before pacing feels sluggish, in milliseconds.</summary>
        public double MaxTelegraphLeadMs { get; }

        /// <summary>Gets the maximum fraction of camera frames allowed to be occluded by geometry.</summary>
        public double MaxCameraOcclusionRatio { get; }

        /// <summary>Gets the maximum non-cut per-frame camera angular delta in degrees.</summary>
        public double MaxCameraAngularJumpDegrees { get; }

        /// <summary>Gets the maximum acceptable 95th-percentile frame time in milliseconds.</summary>
        public double MaxP95FrameMs { get; }

        /// <summary>Gets the maximum simultaneous active audio voices before risking clipping.</summary>
        public int MaxConcurrentAudioVoices { get; }
    }

    /// <summary>Immutable game-feel telemetry evaluation report.</summary>
    public sealed class GameFeelReport
    {
        /// <summary>Initializes a game-feel evaluation report.</summary>
        public GameFeelReport(
            int inputSampleCount,
            double p95InputLatencyMs,
            int telegraphSampleCount,
            double minTelegraphLeadMs,
            double maxTelegraphLeadMs,
            int cameraSampleCount,
            double cameraOcclusionRatio,
            double maxCameraAngularJumpDegrees,
            int frameSampleCount,
            double frameP95Ms,
            int peakAudioVoices,
            IReadOnlyList<string> violations)
        {
            InputSampleCount = inputSampleCount;
            P95InputLatencyMs = p95InputLatencyMs;
            TelegraphSampleCount = telegraphSampleCount;
            MinTelegraphLeadMs = minTelegraphLeadMs;
            MaxTelegraphLeadMs = maxTelegraphLeadMs;
            CameraSampleCount = cameraSampleCount;
            CameraOcclusionRatio = cameraOcclusionRatio;
            MaxCameraAngularJumpDegrees = maxCameraAngularJumpDegrees;
            FrameSampleCount = frameSampleCount;
            FrameP95Ms = frameP95Ms;
            PeakAudioVoices = peakAudioVoices;
            Violations = violations ?? Array.Empty<string>();
        }

        /// <summary>Gets the number of recorded input-response latency samples.</summary>
        public int InputSampleCount { get; }

        /// <summary>Gets the 95th-percentile input-to-response latency in milliseconds.</summary>
        public double P95InputLatencyMs { get; }

        /// <summary>Gets the number of recorded telegraph lead-time samples.</summary>
        public int TelegraphSampleCount { get; }

        /// <summary>Gets the shortest observed telegraph lead time in milliseconds.</summary>
        public double MinTelegraphLeadMs { get; }

        /// <summary>Gets the longest observed telegraph lead time in milliseconds.</summary>
        public double MaxTelegraphLeadMs { get; }

        /// <summary>Gets the number of recorded camera comfort samples.</summary>
        public int CameraSampleCount { get; }

        /// <summary>Gets the fraction of sampled camera frames where the subject was occluded.</summary>
        public double CameraOcclusionRatio { get; }

        /// <summary>Gets the largest non-cut per-frame camera angular jump in degrees.</summary>
        public double MaxCameraAngularJumpDegrees { get; }

        /// <summary>Gets the number of recorded frame-budget samples.</summary>
        public int FrameSampleCount { get; }

        /// <summary>Gets the 95th-percentile frame time in milliseconds.</summary>
        public double FrameP95Ms { get; }

        /// <summary>Gets the peak simultaneous audio voice count observed.</summary>
        public int PeakAudioVoices { get; }

        /// <summary>Gets the list of violated game-feel assertions.</summary>
        public IReadOnlyList<string> Violations { get; }

        /// <summary>Gets a value indicating whether all evaluated game-feel checks passed.</summary>
        public bool Passed => Violations.Count == 0;

        /// <summary>Formats this report as a single Markdown table row.</summary>
        public string ToMarkdownRow(string label)
        {
            string status = Passed ? "PASS" : "FAIL (" + string.Join("; ", Violations) + ")";
            return string.Format(
                CultureInfo.InvariantCulture,
                "| {0} | {1:F1}ms ({2}) | {3:F0}-{4:F0}ms ({5}) | {6:P1} / {7:F1}° ({8}) | {9:F2}ms | {10} | {11} |",
                label ?? string.Empty,
                P95InputLatencyMs,
                InputSampleCount,
                MinTelegraphLeadMs,
                MaxTelegraphLeadMs,
                TelegraphSampleCount,
                CameraOcclusionRatio,
                MaxCameraAngularJumpDegrees,
                CameraSampleCount,
                FrameP95Ms,
                PeakAudioVoices,
                status);
        }
    }

    /// <summary>
    /// Engine-independent collector that translates subjective game-feel properties (input latency,
    /// telegraph readability, camera occlusion/snaps, frame P95, and audio voice headroom) into
    /// quantifiable assertions for automated playtesting.
    /// </summary>
    public sealed class GameFeelTelemetryMonitor
    {
        private readonly List<double> _inputLatenciesMs = new List<double>();
        private readonly List<double> _telegraphLeadsMs = new List<double>();
        private readonly FrameBudgetMonitor _frameBudget;
        private int _cameraSamples;
        private int _cameraOccludedSamples;
        private double _maxCameraAngularJump;
        private int _peakAudioVoices;

        /// <summary>Initializes a telemetry monitor with an optional rolling frame-budget window size.</summary>
        public GameFeelTelemetryMonitor(int frameWindowSize = 240, double frameBudgetMs = 16.67)
        {
            _frameBudget = new FrameBudgetMonitor(frameWindowSize, frameBudgetMs);
        }

        /// <summary>Records one observed input-to-visual/state response latency in milliseconds.</summary>
        public void RecordInputResponse(double latencyMs)
        {
            if (double.IsNaN(latencyMs) || double.IsInfinity(latencyMs) || latencyMs < 0)
                throw new ArgumentOutOfRangeException(nameof(latencyMs));
            _inputLatenciesMs.Add(latencyMs);
        }

        /// <summary>Records one attack or hazard telegraph lead time in milliseconds.</summary>
        public void RecordTelegraphLead(double leadMs)
        {
            if (double.IsNaN(leadMs) || double.IsInfinity(leadMs) || leadMs < 0)
                throw new ArgumentOutOfRangeException(nameof(leadMs));
            _telegraphLeadsMs.Add(leadMs);
        }

        /// <summary>Records one camera comfort sample including geometry occlusion and per-frame angular delta.</summary>
        public void RecordCameraSample(bool occluded, double angularDeltaDegrees, bool isCut = false)
        {
            if (double.IsNaN(angularDeltaDegrees) || double.IsInfinity(angularDeltaDegrees) || angularDeltaDegrees < 0)
                throw new ArgumentOutOfRangeException(nameof(angularDeltaDegrees));

            _cameraSamples++;
            if (occluded) _cameraOccludedSamples++;
            if (!isCut && angularDeltaDegrees > _maxCameraAngularJump)
                _maxCameraAngularJump = angularDeltaDegrees;
        }

        /// <summary>Records one rendered frame duration in seconds and active audio voice count.</summary>
        public void RecordFrame(double frameSeconds, int activeAudioVoices = 0)
        {
            if (activeAudioVoices < 0)
                throw new ArgumentOutOfRangeException(nameof(activeAudioVoices));

            _frameBudget.Record(frameSeconds);
            if (activeAudioVoices > _peakAudioVoices)
                _peakAudioVoices = activeAudioVoices;
        }

        /// <summary>Clears all collected telemetry samples.</summary>
        public void Reset()
        {
            _inputLatenciesMs.Clear();
            _telegraphLeadsMs.Clear();
            _frameBudget.Reset();
            _cameraSamples = 0;
            _cameraOccludedSamples = 0;
            _maxCameraAngularJump = 0.0;
            _peakAudioVoices = 0;
        }

        /// <summary>Evaluates all recorded telemetry against <paramref name="thresholds"/> (or default thresholds).</summary>
        public GameFeelReport Evaluate(GameFeelThresholds thresholds = null)
        {
            GameFeelThresholds limits = thresholds ?? new GameFeelThresholds();
            var violations = new List<string>();

            double p95Input = 0.0;
            if (_inputLatenciesMs.Count > 0)
            {
                double[] sorted = _inputLatenciesMs.ToArray();
                Array.Sort(sorted);
                p95Input = Percentile(sorted, 0.95);
                if (p95Input > limits.MaxP95InputLatencyMs)
                    violations.Add(string.Format(CultureInfo.InvariantCulture, "InputP95 {0:F1}ms > {1:F1}ms", p95Input, limits.MaxP95InputLatencyMs));
            }

            double minLead = 0.0;
            double maxLead = 0.0;
            if (_telegraphLeadsMs.Count > 0)
            {
                minLead = double.MaxValue;
                maxLead = double.MinValue;
                for (int i = 0; i < _telegraphLeadsMs.Count; i++)
                {
                    double lead = _telegraphLeadsMs[i];
                    if (lead < minLead) minLead = lead;
                    if (lead > maxLead) maxLead = lead;
                }

                if (minLead < limits.MinTelegraphLeadMs)
                    violations.Add(string.Format(CultureInfo.InvariantCulture, "MinTelegraph {0:F0}ms < {1:F0}ms", minLead, limits.MinTelegraphLeadMs));
                if (maxLead > limits.MaxTelegraphLeadMs)
                    violations.Add(string.Format(CultureInfo.InvariantCulture, "MaxTelegraph {0:F0}ms > {1:F0}ms", maxLead, limits.MaxTelegraphLeadMs));
            }

            double occlusionRatio = _cameraSamples > 0 ? (double)_cameraOccludedSamples / _cameraSamples : 0.0;
            if (_cameraSamples > 0)
            {
                if (occlusionRatio > limits.MaxCameraOcclusionRatio)
                    violations.Add(string.Format(CultureInfo.InvariantCulture, "CamOcclusion {0:P1} > {1:P1}", occlusionRatio, limits.MaxCameraOcclusionRatio));
                if (_maxCameraAngularJump > limits.MaxCameraAngularJumpDegrees)
                    violations.Add(string.Format(CultureInfo.InvariantCulture, "CamSnap {0:F1}deg > {1:F1}deg", _maxCameraAngularJump, limits.MaxCameraAngularJumpDegrees));
            }

            FrameBudgetSnapshot frameSnapshot = _frameBudget.GetSnapshot();
            if (frameSnapshot.SampleCount > 0 && frameSnapshot.P95Ms > limits.MaxP95FrameMs)
                violations.Add(string.Format(CultureInfo.InvariantCulture, "FrameP95 {0:F2}ms > {1:F2}ms", frameSnapshot.P95Ms, limits.MaxP95FrameMs));

            if (_peakAudioVoices > limits.MaxConcurrentAudioVoices)
                violations.Add(string.Format(CultureInfo.InvariantCulture, "PeakAudio {0} > {1}", _peakAudioVoices, limits.MaxConcurrentAudioVoices));

            return new GameFeelReport(
                _inputLatenciesMs.Count,
                p95Input,
                _telegraphLeadsMs.Count,
                minLead,
                maxLead,
                _cameraSamples,
                occlusionRatio,
                _maxCameraAngularJump,
                frameSnapshot.SampleCount,
                frameSnapshot.P95Ms,
                _peakAudioVoices,
                violations);
        }

        private static double Percentile(double[] sorted, double p)
        {
            int index = (int)Math.Ceiling(p * sorted.Length) - 1;
            if (index < 0) index = 0;
            if (index >= sorted.Length) index = sorted.Length - 1;
            return sorted[index];
        }
    }
}
