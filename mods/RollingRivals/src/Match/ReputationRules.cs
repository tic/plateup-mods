using UnityEngine;

namespace RollingRivals.Match
{
    // The reputation numbers and the lost-customer rule (roadmap "Reputation and elimination", "Customers, lines and
    // patience"), kept free of ECS so the rules are easy to read and check. RrLines.Lose applies the transfer rule where
    // a loss is detected; ApplyReputationEvents applies the reputation change.
    public static class ReputationRules
    {
        // Serving a customer: +ReputationPerServe (1), whatever the recipe, times the uneven-teams reward factor
        // (RrHandicap.RewardFactor: 2 for a solo truck against duos), capped at MaxReputation. v0.2.1-D cards: Word of Mouth
        // adds to the step, High Stakes multiplies it (x10).
        public static int AfterServe(int reputation, float rewardFactor) =>
            Mathf.Min(RrConfig.MaxReputation, reputation + RrHandicap.Scale(
                (RrConfig.ReputationPerServe + Cards.RrCardEffects.ServeBonus) * Cards.RrCardEffects.GainMultiplier, rewardFactor));

        // v0.2.1-D Food Snobs: a fed customer still leaves angry and costs FoodSnobsPenalty (5), but never takes the truck
        // below FoodSnobsFloor (25); a truck already at or below it loses nothing.
        public static int AfterSnob(int reputation) =>
            reputation <= RrConfig.FoodSnobsFloor ? reputation : Mathf.Max(RrConfig.FoodSnobsFloor, reputation - RrConfig.FoodSnobsPenalty);

        // Losing a customer costs CustomerLostPenalty (10), or TransferredCustomerLostPenalty (5) if it had transferred in
        // from another truck's line. v0.2.1-D cards: Bad Reviews adds to it, Food Critics (x2) and High Stakes (x3) multiply
        // it, and Picky Eaters adds 2 more when the customer had ordered a variant.
        public static int LossPenalty(bool transferredIn, bool variant = false) =>
            ((transferredIn ? RrConfig.TransferredCustomerLostPenalty : RrConfig.CustomerLostPenalty) + Cards.RrCardEffects.LossBonus)
            * Cards.RrCardEffects.LossMultiplier + (variant ? Cards.RrCardEffects.VariantLossExtra : 0);

        public static int AfterLoss(int reputation, int loss) => Mathf.Max(0, reputation - loss);

        // Where a lost customer goes: a customer that has already transferred once always leaves the lot; otherwise it
        // tries another truck with chance TransferChance (35%, 25..50). roll is RrLines.Roll() (0..1). The caller still needs a
        // running truck to send it to (none: it leaves).
        // v0.2.1-D: Fickle Crowd raises the chance, Hot Potato makes it certain (the once-only limit stays).
        public static bool TriesTransfer(int priorTransfers, float roll) =>
            priorTransfers <= 0 && roll < Cards.RrCardEffects.TransferChance(RrConfig.TransferChance);

        public static bool IsEliminated(int reputation) => reputation <= 0;

        // Q-C: the match ends the moment one truck (or none) is left, even mid-day. Only contestants count (trucks that have
        // had crew): a dev match's never-crewed trucks are inert, not opponents. A solo dev match (one contestant) only
        // ends early when that truck is out.
        public static bool MatchOver(int contestants, int contestantsLeft) =>
            (contestants >= 2 && contestantsLeft <= 1) || (contestants == 1 && contestantsLeft == 0);

        // v0.2 sudden death (user decision 2026-11-30: "the same drop off should apply to patience"): patience falls
        // linearly from 100% to SuddenDeathMidPatience (50%) over SuddenDeathRampSeconds (5 min), then to
        // SuddenDeathMinPatience (15%) by twice that (10 min), and stays there, so serving becomes impossible.
        public static float SuddenDeathPatienceScale(float elapsed)
        {
            float ramp = Mathf.Max(1f, RrConfig.SuddenDeathRampSeconds);
            float mid = RrConfig.SuddenDeathMidPatience;
            float min = Mathf.Min(mid, RrConfig.SuddenDeathMinPatience);
            return elapsed < ramp ? Mathf.Lerp(1f, mid, elapsed / ramp) : Mathf.Lerp(mid, min, (elapsed - ramp) / ramp);
        }
    }
}
