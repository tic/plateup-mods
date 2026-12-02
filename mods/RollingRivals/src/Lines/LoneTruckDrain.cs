using RollingRivals.Hatch;
using RollingRivals.Lot;
using RollingRivals.Match;
using Kitchen;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Lines
{
    // v0.2.1 (playtest 5): "when only one truck has waiting customers at the end of the day, their patience should
    // decrease faster over time". Host only. Once the day's customers have stopped coming (closing: daytime and
    // STime.TimeOfDayUnbounded >= 1, match running, not sudden death) and exactly one running truck still has a waiting
    // customer (one in its line, or a window customer that is not served or leaving), that truck's drain factor ramps
    // 1 + LoneTruckDrainRampPerSecond x seconds (game time), capped at LoneTruckDrainMax. RrPatience divides both bar
    // lengths (window and line) by Factor, so every bar of that truck drains Factor times faster; a bar keeps its
    // fraction when its length changes. Whenever the condition stops holding (a second truck gets a waiter, e.g. a lost
    // customer transferring; the lone truck empties; night) every factor is back to 1 and the ramp restarts from 1 the
    // next time it holds. Sudden death stops the clock, so closing never comes and the ramp never applies there (its own
    // patience squeeze, SRrPatienceScale, does).
    [UpdateInGroup(typeof(CustomerCreationGroup))]
    [UpdateBefore(typeof(TickLineBars))]
    public class LoneTruckDrain : RestaurantSystem, IModSystem
    {
        private static readonly float[] Factors = new float[RrLot.MaxTrucks];

        // The truck that is ramping now (-1 none) and for how long (game seconds), for logs and tests.
        public static int LoneTruck { get; private set; } = -1;
        public static float Elapsed { get; private set; }
        // Closing time has come (no more arrivals) in a running, non-sudden-death match.
        public static bool Closed { get; private set; }
        // How many running trucks have a waiting customer (as last counted).
        public static int TrucksWaiting { get; private set; }

        private readonly bool[] _waiting = new bool[RrLot.MaxTrucks];

        public static float Factor(int truck) => truck >= 0 && truck < Factors.Length ? Mathf.Max(1f, Factors[truck]) : 1f;

        protected override void OnUpdate()
        {
            int lone = -1;
            Closed = false;
            TrucksWaiting = 0;
            if (RRFeatures.IsMatch(EntityManager) && Require(out SRrMatch match) && !match.Ended && !match.SuddenDeath
                && Has<SIsDayTime>() && !Has<SGameOver>() && GetOrDefault<STime>().TimeOfDayUnbounded >= 1f)
            {
                Closed = true;
                int count = Mathf.Min(match.TruckCount, _waiting.Length);
                for (int i = 0; i < count; i++)
                {
                    _waiting[i] = RrTrucks.IsRunning(EntityManager, i) && HasWaiting(i);
                    if (_waiting[i])
                    {
                        TrucksWaiting++;
                        lone = i;
                    }
                }
                if (TrucksWaiting != 1)
                {
                    lone = -1;
                }
            }
            if (lone != LoneTruck)
            {
                if (lone >= 0)
                {
                    Debug.Log($"[RR] Lone truck: only truck {lone} has waiting customers after closing; its patience drain ramps"
                        + $" +{RrConfig.LoneTruckDrainRampPerSecond:0.00}x/s up to x{RrConfig.LoneTruckDrainMax:0.00}");
                }
                else if (LoneTruck >= 0)
                {
                    Debug.Log($"[RR] Lone truck ramp of truck {LoneTruck} ends after {Elapsed:0.0}s at x{Factor(LoneTruck):0.00}"
                        + $" ({(Closed ? $"{TrucksWaiting} trucks have waiting customers" : "service over")})");
                }
                LoneTruck = lone;
                Elapsed = 0f;
            }
            else if (lone >= 0 && !Has<SCheatNoPatienceDecrease>())
            {
                Elapsed += Time.DeltaTime;
            }
            for (int i = 0; i < Factors.Length; i++)
            {
                Factors[i] = i == lone ? Mathf.Min(RrConfig.LoneTruckDrainMax, 1f + (RrConfig.LoneTruckDrainRampPerSecond * Elapsed)) : 1f;
            }
        }

        private bool HasWaiting(int truck)
        {
            Entity truckEntity = RrTrucks.Find(EntityManager, truck);
            if (truckEntity != Entity.Null && RrLines.LineOf(EntityManager, truckEntity).Length > 0)
            {
                return true;
            }
            Entity window = RrWindow.Customer(EntityManager, truck);
            return window != Entity.Null && !Has<CRrServed>(window) && !Has<CRrLeaving>(window)
                && !Has<CGroupStartLeaving>(window) && !Has<CGroupLeaving>(window);
        }
    }

    // v0.2.1 (playtest 6): on a customer that stepped up from the line to the window (ManageLines). Fraction is the
    // window bar it starts with: min(1, its remaining line patience + StepUpPatienceBonus).
    public struct CRrStepUp : IComponentData, IModComponent
    {
        public float Fraction;
        public float LineRemaining;
    }

    // Applies CRrStepUp once the stepped-up customer's window bar starts: the first frame it has CGroupAwaitingOrder and
    // an active WaitForFood CPatience (vanilla GroupHandleReadyToOrder starts that phase full, and AssignMenuRequests adds
    // any dish ExtraTimeGranted), the bar is cut to Fraction of its start (never raised). Removed then, or as soon as the
    // customer is no longer at a window or leaves. Cards scale the bar's length (RrPatience.WindowSeconds), not this
    // fraction, so they still apply.
    [UpdateBefore(typeof(ApplyWindowPatience))]
    public class ApplyStepUpPatience : GameSystemBase, IModSystem
    {
        // The last window bar a step-up set (fraction of the bar), for tests.
        public static float LastFraction { get; private set; } = -1f;
        public static float LastLineRemaining { get; private set; } = -1f;
        public static int LastTruck { get; private set; } = -1;
        public static int Count { get; private set; }

        private EntityQuery _steppedUp;

        protected override void Initialise()
        {
            base.Initialise();
            _steppedUp = GetEntityQuery(typeof(CRrStepUp));
        }

        protected override void OnUpdate()
        {
            if (_steppedUp.IsEmpty)
            {
                return;
            }
            using NativeArray<Entity> groups = _steppedUp.ToEntityArray(Allocator.Temp);
            foreach (Entity group in groups)
            {
                if (!Has<CRrAtWindow>(group) || Has<CRrLeaving>(group) || Has<CGroupStartLeaving>(group) || Has<CGroupLeaving>(group)
                    || !Has<CPatience>(group))
                {
                    EntityManager.RemoveComponent<CRrStepUp>(group);
                    continue;
                }
                CPatience patience = EntityManager.GetComponentData<CPatience>(group);
                if (!Has<CGroupAwaitingOrder>(group) || !patience.Active || patience.Reason != PatienceReason.WaitForFood)
                {
                    continue;
                }
                CRrStepUp step = EntityManager.GetComponentData<CRrStepUp>(group);
                float start = patience.StartTime > 0f ? patience.StartTime : 1f;
                float before = patience.RemainingTime;
                patience.RemainingTime = Mathf.Min(patience.RemainingTime, step.Fraction * start);
                EntityManager.SetComponentData(group, patience);
                EntityManager.RemoveComponent<CRrStepUp>(group);
                int truck = Has<CRrCustomer>(group) ? GetComponent<CRrCustomer>(group).Truck : -1;
                LastFraction = patience.RemainingTime / start;
                LastLineRemaining = step.LineRemaining;
                LastTruck = truck;
                Count++;
                Debug.Log($"[RR] Step-up truck {truck}: line patience {step.LineRemaining:0.000} + bonus {RrConfig.StepUpPatienceBonus:0.00}"
                    + $" -> window bar {LastFraction:0.000} (was {before / start:0.000}); customer {group}");
            }
        }
    }
}
