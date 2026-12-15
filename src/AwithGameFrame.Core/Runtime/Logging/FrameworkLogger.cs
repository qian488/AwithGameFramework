using System;

namespace AwithGameFrame.Core.Logging
{
    /// <summary>Writes framework diagnostics through the configured host sink.</summary>
    public static class FrameworkLogger
    {
        /// <summary>Writes a debug-level diagnostic message.</summary>
        public static void Debug(string message, LogCategory category = LogCategory.Core) =>
            Write(LogLevel.Debug, category, message);

        /// <summary>Writes an informational diagnostic message.</summary>
        public static void Info(string message, LogCategory category = LogCategory.Core) =>
            Write(LogLevel.Info, category, message);

        /// <summary>Writes a warning-level diagnostic message.</summary>
        public static void Warn(string message, LogCategory category = LogCategory.Core) =>
            Write(LogLevel.Warn, category, message);

        /// <summary>Writes an error-level diagnostic message.</summary>
        public static void Error(string message, LogCategory category = LogCategory.Core) =>
            Write(LogLevel.Error, category, message);

        /// <summary>Writes an error-level message together with the formatted exception details.</summary>
        public static void LogException(string message, Exception exception) =>
            Error(message + Environment.NewLine + exception);

        private static void Write(LogLevel level, LogCategory category, string message) =>
            LoggingHost.Output(level, $"[{category}] {message}", null);
    }
}
