using AwithGameFrame.Core.Hosting;

namespace ParticleLab.Application
{
    /// <summary>Game composition entry. Add game-specific application modules as requirements emerge.</summary>
    public sealed class ParticleLabModule : GameModule
    {
        public override string Id => "ParticleLab.application";
    }
}
