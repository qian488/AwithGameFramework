using Test.Client.Combat;
using UnityEngine;

namespace Test.Client.Verification
{
    internal static class VerificationBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterHooks()
        {
            TestVerificationHooks.IsPassEvidenceRequested = () => PassEvidence.Requested;
            TestVerificationHooks.OnCombatShowcaseStarted = showcase =>
                showcase.gameObject.AddComponent<PassEvidence>().Initialize(showcase);
            TestVerificationHooks.OnRainPassCampInitialized = camp =>
            {
                if (RainPassCamp.Argument("-contract-evidence") != null ||
                    RainPassCamp.Argument("-scores-evidence") != null ||
                    RainPassCamp.Argument("-contract-replay-evidence") != null)
                {
                    camp.gameObject.AddComponent<ContractDownloadEvidence>().Run(camp);
                }

                if (RainPassCamp.Argument("-settings-evidence") != null)
                {
                    camp.gameObject.AddComponent<PlayerSettingsEvidence>().Run(camp);
                }

                if (RainPassCamp.Argument("-leaderboard-evidence") != null)
                {
                    camp.gameObject.AddComponent<LeaderboardEvidence>().Run(camp);
                }

                if (RainPassCamp.Argument("-expedition-evidence") != null)
                {
                    camp.gameObject.AddComponent<ExpeditionEvidence>().Run(camp);
                }
            };
        }
    }
}
