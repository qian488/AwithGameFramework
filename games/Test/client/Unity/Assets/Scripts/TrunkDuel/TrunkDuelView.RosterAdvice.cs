using System.Collections.Generic;
using System.Diagnostics;
using Test.Application.TrunkDuel;
using Test.Domain.TrunkDuel;

namespace Test.Client.TrunkDuel
{
    public sealed partial class TrunkDuelView
    {
        private readonly TrunkDuelRosterSwap[] squadOptions = new TrunkDuelRosterSwap[2];
        private readonly TrunkDuelRosterSwap[] bestByRole = new TrunkDuelRosterSwap[4];
        private IEnumerator<TrunkDuelRosterSwap> squadSearch;
        private bool showingSquadComparison;

        private void ToggleCampaignSquadComparison()
        {
            if (campaignBattle?.CanCompareRoster != true || ProgressionOpen) return;
            if (showingSquadComparison)
            {
                ClearSquadComparison();
                Render();
                return;
            }

            showingSquadComparison = true;
            squadSearch = campaignBattle.EvaluateRosterSwaps().GetEnumerator();
            Render();
        }

        private void TickSquadComparison()
        {
            if (squadSearch == null) return;
            if (campaignBattle?.CanCompareRoster != true)
            {
                ClearSquadComparison();
                return;
            }

            long started = Stopwatch.GetTimestamp();
            while (squadSearch.MoveNext())
            {
                TrunkDuelRosterSwap option = squadSearch.Current;
                var role = TrunkDuelExtendedCatalog.GetHero(option.IncomingHeroId).HeroClass;
                int index = (int)role;
                if (option.IsBetterThan(bestByRole[index])) bestByRole[index] = option;
                if (Stopwatch.GetTimestamp() - started >= FormationAdviceBudget) return;
            }

            squadSearch.Dispose();
            squadSearch = null;
            foreach (TrunkDuelRosterSwap option in bestByRole)
            {
                if (option == null) continue;
                if (option.IsBetterThan(squadOptions[0]))
                {
                    squadOptions[1] = squadOptions[0];
                    squadOptions[0] = option;
                }
                else if (option.IsBetterThan(squadOptions[1]))
                {
                    squadOptions[1] = option;
                }
            }
            Render();
            if (squadOptions[0] != null && input.currentSelectedGameObject == board.CompareSquadButton.gameObject)
                FocusControl(board.FirstSquadOptionButton.gameObject);
        }

        private void ApplyCampaignSquadOption(int index)
        {
            if (!showingSquadComparison || squadSearch != null || campaignBattle == null ||
                !campaignBattle.TrySwapRosterAndRetry(squadOptions[index], out TrunkDuelCampaignBattle retry)) return;

            campaignOverlay.SaveSquadChange();
            EnterCampaignBattle(retry, keepScout: false);
            feedback = "Squad changed. The suggested deployment is on the board. Choose Ready to test it.";
            Render();
        }

        private void ClearSquadComparison()
        {
            squadSearch?.Dispose();
            squadSearch = null;
            showingSquadComparison = false;
            System.Array.Clear(squadOptions, 0, squadOptions.Length);
            System.Array.Clear(bestByRole, 0, bestByRole.Length);
        }
    }
}
