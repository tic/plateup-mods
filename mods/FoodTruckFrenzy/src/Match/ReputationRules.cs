using UnityEngine;

namespace FoodTruckFrenzy.Match
{
    // The reputation numbers and the lost-customer rule (roadmap "Reputation and elimination", "Customers, lines and
    // patience"), kept free of ECS so the rules are easy to read and check. FtfLines.Lose applies the transfer rule where
    // a loss is detected; ApplyReputationEvents applies the reputation change.
    public static class ReputationRules
    {
        // Serving a customer: +ReputationPerServe (1), whatever the recipe, times the uneven-teams reward factor
        // (FtfHandicap.RewardFactor: 2 for a solo truck against duos), capped at MaxReputation.
        public static int AfterServe(int reputation, float rewardFactor) =>
            Mathf.Min(FtfConfig.MaxReputation, reputation + FtfHandicap.Scale(FtfConfig.ReputationPerServe, rewardFactor));

        // Losing a customer costs CustomerLostPenalty (10), or TransferredCustomerLostPenalty (5) if it had transferred in
        // from another truck's line.
        public static int LossPenalty(bool transferredIn) =>
            transferredIn ? FtfConfig.TransferredCustomerLostPenalty : FtfConfig.CustomerLostPenalty;

        public static int AfterLoss(int reputation, int loss) => Mathf.Max(0, reputation - loss);

        // Where a lost customer goes: a customer that has already transferred once always leaves the lot; otherwise it
        // tries another truck with chance TransferChance (35%, 25..50). roll is FtfLines.Roll() (0..1). The caller still needs a
        // running truck to send it to (none: it leaves).
        public static bool TriesTransfer(int priorTransfers, float roll) => priorTransfers <= 0 && roll < FtfConfig.TransferChance;

        public static bool IsEliminated(int reputation) => reputation <= 0;

        // Q-C: the match ends the moment one truck (or none) is left, even mid-day. Only contestants count (trucks that have
        // had crew): a dev match's never-crewed trucks are inert, not opponents. A solo dev match (one contestant) only
        // ends early when that truck is out.
        public static bool MatchOver(int contestants, int contestantsLeft) =>
            (contestants >= 2 && contestantsLeft <= 1) || (contestants == 1 && contestantsLeft == 0);

        // Sudden death: patience shrinks by a fixed step every StepSeconds of service, never below the minimum.
        public static float SuddenDeathPatienceScale(float elapsed) =>
            Mathf.Max(FtfConfig.SuddenDeathMinPatience,
                1f - (FtfConfig.SuddenDeathPatienceStep * Mathf.Floor(elapsed / FtfConfig.SuddenDeathStepSeconds)));
    }
}
