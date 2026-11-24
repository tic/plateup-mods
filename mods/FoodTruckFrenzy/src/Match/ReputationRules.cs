using UnityEngine;

namespace FoodTruckFrenzy.Match
{
    public enum WalkAwayOutcome
    {
        // Walk to another live truck and queue there with a fresh patience bar.
        GoToAnotherTruck,
        // Leave the lot.
        Leave,
    }

    // The reputation numbers, kept free of ECS so the rules are easy to read and check.
    public static class ReputationRules
    {
        // Q-B: the first truck whose queue a customer gives up on loses FirstWalkAwayPenalty (10) and the customer
        // walks to another truck. The second truck loses SecondWalkAwayPenalty (5) and the customer leaves, even if
        // more trucks remain.
        public static WalkAwayOutcome OnQueuePatienceExpired(int priorWalkAways, int otherLiveTrucks, out int reputationLoss)
        {
            if (priorWalkAways <= 0)
            {
                reputationLoss = FtfConfig.FirstWalkAwayPenalty;
                return otherLiveTrucks > 0 ? WalkAwayOutcome.GoToAnotherTruck : WalkAwayOutcome.Leave;
            }
            reputationLoss = priorWalkAways == 1 ? FtfConfig.SecondWalkAwayPenalty : 0;
            return WalkAwayOutcome.Leave;
        }

        public static int AfterServe(int reputation) => Mathf.Min(FtfConfig.MaxReputation, reputation + FtfConfig.ReputationPerServe);

        public static int AfterLoss(int reputation, int loss) => Mathf.Max(0, reputation - loss);

        public static bool IsEliminated(int reputation) => reputation <= 0;

        // Q-C: the match ends the moment one truck (or none) is left, even mid-day.
        public static bool MatchOver(int truckCount, int liveTrucks) => truckCount >= 2 && liveTrucks <= 1;
    }
}
