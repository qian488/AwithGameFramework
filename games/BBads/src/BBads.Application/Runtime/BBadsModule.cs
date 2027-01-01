using AwithGameFrame.Core.Hosting;

namespace BBads.Application
{
    /// <summary>Game composition entry. Add game-specific application modules as requirements emerge.</summary>
    public sealed class BBadsModule : GameModule
    {
        public override string Id => "BBads.application";
    }
}
