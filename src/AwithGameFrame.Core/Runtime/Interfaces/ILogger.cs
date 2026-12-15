using System;
using AwithGameFrame.Core.Logging;

namespace AwithGameFrame.Core
{
    /// <summary>
    /// 日志系统接口
    /// 为不同的日志实现提供统一抽象
    /// </summary>
    public interface ILogger
    {
        /// <summary>
        /// 输出指定级别和分类的日志消息
        /// </summary>
        void Log(LogLevel level, string category, string message);

        /// <summary>
        /// 输出带异常信息的日志消息
        /// </summary>
        void LogException(LogLevel level, string category, string message, Exception exception);

        /// <summary>
        /// 设置最低输出日志级别
        /// </summary>
        void SetLogLevel(LogLevel level);

        /// <summary>
        /// 获取当前最低输出日志级别
        /// </summary>
        LogLevel GetLogLevel();
    }
}
