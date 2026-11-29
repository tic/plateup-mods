using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Match
{
    // Roadmap "Uneven teams": a truck with fewer crew than the largest crew in the match is handicapped, not left out. It
    // attracts customers at crew / largest crew (RrLines.CustomerWeight) and earns proportionally more per customer
    // served: RewardFactor = largest crew / crew, applied to the reputation of a serve (ApplyReputationEvents) and to the
    // customer's payment (SettleCustomerPayments). Both read the crews at the moment of the serve (CRrCrewSize, recounted
    // every frame by AssignCrews), so the handicap follows every crew change at once.
    public static class RrHandicap
    {
        // The largest crew among running trucks (crewed, not eliminated). 0 if none.
        public static int LargestCrew(EntityManager em)
        {
            int largest = 0;
            for (int i = 0; i < Lot.RrLot.MaxTrucks; i++)
            {
                Entity e = RrTrucks.Find(em, i);
                if (e != Entity.Null && RrTrucks.IsRunning(em, e))
                {
                    largest = Mathf.Max(largest, em.GetComponentData<CRrCrewSize>(e).Count);
                }
            }
            return largest;
        }

        // 1 for the largest crew (and for a truck with no crew, which serves nobody), 2 for a solo truck against duos.
        public static float RewardFactor(EntityManager em, int truck)
        {
            Entity e = RrTrucks.Find(em, truck);
            if (e == Entity.Null || !em.HasComponent<CRrCrewSize>(e))
            {
                return 1f;
            }
            int crew = em.GetComponentData<CRrCrewSize>(e).Count;
            int largest = LargestCrew(em);
            return crew > 0 && largest > crew ? (float)largest / crew : 1f;
        }

        // An amount scaled by the factor, rounded to whole units (crews are 1 or 2, so the factor is 1 or 2 in v1).
        public static int Scale(int amount, float factor) => Mathf.RoundToInt(amount * factor);
    }
}
