using AwithGameFrame.Core.Hosting;

namespace TrunkDuel.Application
{
    /// <summary>Game composition entry. Add game-specific application modules as requirements emerge.</summary>
    public sealed class TrunkDuelModule : GameModule
    {
        public override string Id => "TrunkDuel.application";
    }
}
