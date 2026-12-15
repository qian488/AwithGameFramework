namespace AwithGameFrame.Core.Timing
{
    /// <summary>Both game domains stop outside the host's Running state.</summary>
    public enum GameTimeDomain
    {
        /// <summary>Game time scaled by <see cref="GameClock.TimeScale"/>.</summary>
        Scaled,
        /// <summary>Unscaled game time unaffected by <see cref="GameClock.TimeScale"/>.</summary>
        Unscaled
    }
}
