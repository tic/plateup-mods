using System.Collections.Generic;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Match
{
    // Creates the match singleton and one entity per truck the first time an FTF run is loaded. A reload finds both in
    // the save and does nothing.
    public class CreateFtfMatch : GameSystemBase, IModSystem
    {
        protected override void OnUpdate()
        {
            if (!Has<SKitchenMarker>() || Has<SFtfMatch>() || !FTFFeatures.IsMatch(EntityManager))
            {
                return;
            }
            int count = FtfConfig.TruckCount;
            Set(new SFtfMatch { TruckCount = count, Ended = false, Winner = -1 });
            for (int i = 0; i < count; i++)
            {
                Entity truck = EntityManager.CreateEntity();
                EntityManager.AddComponentData(truck, new CFtfTruck { Index = i });
                EntityManager.AddComponentData(truck, new CFtfReputation { Value = FtfConfig.StartingReputation });
            }
            Debug.Log($"[FTF] Match started with {count} trucks at {FtfConfig.StartingReputation} reputation");
        }
    }

    // Applies served and walk-away events to truck reputation and to the customer.
    public class ApplyReputationEvents : GameSystemBase, IModSystem
    {
        private EntityQuery Trucks;
        private EntityQuery Served;
        private EntityQuery WalkAways;

        protected override void Initialise()
        {
            base.Initialise();
            Trucks = GetEntityQuery(typeof(CFtfTruck), typeof(CFtfReputation));
            Served = GetEntityQuery(typeof(CFtfServedEvent));
            WalkAways = GetEntityQuery(typeof(CFtfWalkAwayEvent));
        }

        protected override void OnUpdate()
        {
            if (Served.IsEmpty && WalkAways.IsEmpty)
            {
                return;
            }
            Dictionary<int, Entity> trucks = TruckLookup();

            using (NativeArray<CFtfServedEvent> served = Served.ToComponentDataArray<CFtfServedEvent>(Allocator.Temp))
            {
                foreach (CFtfServedEvent e in served)
                {
                    if (trucks.TryGetValue(e.Truck, out Entity truck) && !Has<CFtfEliminated>(truck))
                    {
                        CFtfReputation rep = EntityManager.GetComponentData<CFtfReputation>(truck);
                        rep.Value = ReputationRules.AfterServe(rep.Value);
                        EntityManager.SetComponentData(truck, rep);
                    }
                }
            }
            EntityManager.DestroyEntity(Served);

            using (NativeArray<CFtfWalkAwayEvent> walkAways = WalkAways.ToComponentDataArray<CFtfWalkAwayEvent>(Allocator.Temp))
            {
                foreach (CFtfWalkAwayEvent e in walkAways)
                {
                    ApplyWalkAway(e, trucks);
                }
            }
            EntityManager.DestroyEntity(WalkAways);
        }

        private void ApplyWalkAway(CFtfWalkAwayEvent e, Dictionary<int, Entity> trucks)
        {
            bool hasCustomer = e.Customer != Entity.Null && EntityManager.Exists(e.Customer) && Has<CFtfCustomer>(e.Customer);
            CFtfCustomer customer = hasCustomer ? EntityManager.GetComponentData<CFtfCustomer>(e.Customer) : new CFtfCustomer { Truck = e.Truck, WalkAways = e.PriorWalkAways };

            List<int> others = new List<int>();
            foreach (KeyValuePair<int, Entity> pair in trucks)
            {
                if (pair.Key != customer.Truck && !Has<CFtfEliminated>(pair.Value))
                {
                    others.Add(pair.Key);
                }
            }

            WalkAwayOutcome outcome = ReputationRules.OnQueuePatienceExpired(customer.WalkAways, others.Count, out int loss);
            if (trucks.TryGetValue(customer.Truck, out Entity truck) && !Has<CFtfEliminated>(truck))
            {
                CFtfReputation rep = EntityManager.GetComponentData<CFtfReputation>(truck);
                rep.Value = ReputationRules.AfterLoss(rep.Value, loss);
                EntityManager.SetComponentData(truck, rep);
            }
            Debug.Log($"[FTF] Walk-away #{customer.WalkAways + 1} from truck {customer.Truck}: -{loss} reputation, {outcome}");

            if (!hasCustomer)
            {
                return;
            }
            if (outcome == WalkAwayOutcome.GoToAnotherTruck)
            {
                // Uniform for now. Weighting by approachability and line length comes with per-truck queues (M3).
                customer.Truck = others[Random.Range(0, others.Count)];
                customer.WalkAways++;
                EntityManager.SetComponentData(e.Customer, customer);
            }
            else
            {
                customer.WalkAways++;
                EntityManager.SetComponentData(e.Customer, customer);
                EntityManager.AddComponent<CFtfLeaving>(e.Customer);
            }
        }

        private Dictionary<int, Entity> TruckLookup()
        {
            Dictionary<int, Entity> lookup = new Dictionary<int, Entity>();
            using NativeArray<Entity> entities = Trucks.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                lookup[EntityManager.GetComponentData<CFtfTruck>(e).Index] = e;
            }
            return lookup;
        }
    }

    // Eliminates trucks at 0 reputation and ends the match when one truck (or none) is left (Q-C: immediately, even
    // mid-day).
    [UpdateAfter(typeof(ApplyReputationEvents))]
    public class EliminateTrucksAndEndMatch : GameSystemBase, IModSystem
    {
        private EntityQuery Trucks;

        protected override void Initialise()
        {
            base.Initialise();
            Trucks = GetEntityQuery(typeof(CFtfTruck), typeof(CFtfReputation));
        }

        protected override void OnUpdate()
        {
            if (!Require(out SFtfMatch match) || match.Ended)
            {
                return;
            }
            int live = 0;
            int lastLive = -1;
            using (NativeArray<Entity> trucks = Trucks.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity truck in trucks)
                {
                    int index = EntityManager.GetComponentData<CFtfTruck>(truck).Index;
                    if (!Has<CFtfEliminated>(truck))
                    {
                        if (ReputationRules.IsEliminated(EntityManager.GetComponentData<CFtfReputation>(truck).Value))
                        {
                            EntityManager.AddComponent<CFtfEliminated>(truck);
                            Debug.Log($"[FTF] Truck {index} eliminated");
                            continue;
                        }
                        live++;
                        lastLive = index;
                    }
                }
            }
            if (!ReputationRules.MatchOver(match.TruckCount, live))
            {
                return;
            }
            match.Ended = true;
            match.Winner = live == 1 ? lastLive : -1;
            Set(match);
            Debug.Log($"[FTF] Match over. Winner: {(match.Winner >= 0 ? "truck " + match.Winner : "none")}");
            // Interim end screen: the vanilla game-over flow. An FTF results screen replaces it in M4.
            if (!Has<SGameOver>())
            {
                Entity gameOver = EntityManager.CreateEntity(typeof(SGameOver), typeof(CGamePauseBlock));
                EntityManager.SetComponentData(gameOver, new SGameOver { Reason = LossReason.Patience });
            }
        }
    }

    // Vanilla lives don't exist in FTF: reputation replaces them. Drops life-loss events before the vanilla handler sees
    // them. Until per-truck queues exist (M3), the vanilla shared queue still runs, and its lost customers simply cost
    // nothing.
    [UpdateBefore(typeof(HandleLifeLoseEvent))]
    public class SuppressVanillaLives : GameSystemBase, IModSystem
    {
        private EntityQuery Events;

        protected override void Initialise()
        {
            base.Initialise();
            Events = GetEntityQuery(typeof(CLoseLifeEvent));
        }

        protected override void OnUpdate()
        {
            if (!Events.IsEmpty && FTFFeatures.IsMatch(EntityManager))
            {
                EntityManager.DestroyEntity(Events);
            }
        }
    }
}
