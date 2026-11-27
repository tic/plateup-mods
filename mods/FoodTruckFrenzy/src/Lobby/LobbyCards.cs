using System.Collections.Generic;
using FoodTruckFrenzy.Identity;
using Kitchen;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Lobby
{
    // Where recipe cards may go (host, vanilla's item transfer pipeline). KC TakeFromHolder proposes holder -> player and
    // player -> holder transfers (CItemTransferProposal, with CInteractionTransferProposal naming the player);
    // ItemTransferEarlyPrune is where vanilla vetoes them (KC PruneByLocks sets Status = Pruned and PrunedBy). Pruned:
    //  - a card going anywhere but a player, a truck pedestal or its own table pedestal (CHome): no vanilla destination
    //    (dish shelf, office dish pedestal, counters, bins), so a card can't be lost or used to pick the run's dish;
    //  - anything that isn't an FTF card going onto a lobby pedestal (vanilla dish papers, map items).
    // Anyone may take any card, from the table or from any truck's pedestal (user decision 2026-11-26: no owners).
    // A pedestal holds one item (vanilla CItemHolder); Grab with a card on a full truck pedestal swaps, as vanilla does.
    // Only acts while the lobby exists, so it costs nothing elsewhere.
    [UpdateInGroup(typeof(ItemTransferEarlyPrune))]
    public class LobbyCardRules : GenericSystemBase, IModSystem
    {
        private EntityQuery _proposals;
        private readonly HashSet<string> _logged = new HashSet<string>();

        protected override void Initialise()
        {
            base.Initialise();
            _proposals = GetEntityQuery(typeof(CItemTransferProposal));
        }

        protected override void OnUpdate()
        {
            if (!Has<SFtfLobby>() || _proposals.IsEmpty)
            {
                return;
            }
            using NativeArray<Entity> proposals = _proposals.ToEntityArray(Allocator.Temp);
            foreach (Entity e in proposals)
            {
                CItemTransferProposal p = EntityManager.GetComponentData<CItemTransferProposal>(e);
                if (p.Status == ItemTransferStatus.Pruned)
                {
                    continue;
                }
                string reason = Veto(p);
                if (reason == null)
                {
                    continue;
                }
                p.Status = ItemTransferStatus.Pruned;
                p.PrunedBy = this;
                EntityManager.SetComponentData(e, p);
                if (_logged.Add(reason))
                {
                    Debug.Log($"[FTF] Lobby: card move refused ({reason})");
                }
            }
        }

        private string Veto(CItemTransferProposal p)
        {
            bool card = Has<CFtfRecipeCard>(p.Item);
            if (!card)
            {
                return Has<CFtfTruckPedestal>(p.Destination) || Has<CFtfRecipeSlot>(p.Destination) ? "only recipe cards go on lobby pedestals" : null;
            }
            bool home = Require(p.Item, out CHome h) && h.Holder == p.Destination;
            if (!Has<CPlayer>(p.Destination) && !Has<CFtfTruckPedestal>(p.Destination) && !home)
            {
                return "a card goes back to its own place on the table or onto a truck's pedestal";
            }
            return null;
        }
    }

    // Keeps recipe cards from being lost (host). Cards have no owner (user decision 2026-11-26): a card on a truck
    // pedestal stays there when the player who put it there leaves; anyone may move it. A card goes home to its table
    // place only when it would otherwise be lost:
    //  - in the hand of a player who disconnects: KC RemovePlayers tags it CReturnItem and destroys the player in the same
    //    frame, so KC HolderHelpers.GoHome can't be used (it writes CItemHolder on the dead holder); moved home by hand;
    //  - if FM CreateItemReturns got there first, the card sits in a vanilla ItemReturnAppliance: moved home and that
    //    (now empty) appliance destroyed (seen in game: this is the path a disconnect takes);
    //  - its holder no longer exists.
    // Also logs a card's arrival on a truck pedestal once (CFtfCardOnTruck).
    public class LobbyCardHomes : FranchiseSystem, IModSystem
    {
        private EntityQuery _cards;

        protected override void Initialise()
        {
            base.Initialise();
            _cards = GetEntityQuery(typeof(CFtfRecipeCard), typeof(CHeldBy), typeof(CHome));
            RequireSingletonForUpdate<SFtfLobby>();
        }

        protected override void OnUpdate()
        {
            if (GetSingleton<SFtfLobby>().Launched)
            {
                return;
            }
            using NativeArray<Entity> cards = _cards.ToEntityArray(Allocator.Temp);
            foreach (Entity card in cards)
            {
                Entity holder = EntityManager.GetComponentData<CHeldBy>(card).Holder;
                Entity home = EntityManager.GetComponentData<CHome>(card).Holder;
                if (Has<CReturnItem>(card))
                {
                    SendHome(card, holder, home, "its carrier left the game");
                    continue;
                }
                if (holder == Entity.Null || !EntityManager.Exists(holder))
                {
                    SendHome(card, Entity.Null, home, "its holder is gone");
                    continue;
                }
                if (Require(holder, out CAppliance appliance) && appliance.ID == AssetReference.ItemReturnAppliance)
                {
                    SendHome(card, holder, home, "vanilla put it in an item return");
                    EntityManager.DestroyEntity(holder);
                    continue;
                }
                if (Require(holder, out CFtfTruckPedestal pedestal))
                {
                    if (!Require(card, out CFtfCardOnTruck on) || on.Truck != pedestal.Truck)
                    {
                        Set(card, new CFtfCardOnTruck { Truck = pedestal.Truck });
                        Debug.Log($"[FTF] Lobby: {Dish(card)} put on truck {pedestal.Truck}'s pedestal");
                    }
                }
                else if (Has<CFtfCardOnTruck>(card))
                {
                    EntityManager.RemoveComponent<CFtfCardOnTruck>(card);
                }
            }
        }

        private void SendHome(Entity card, Entity holder, Entity home, string why)
        {
            if (holder != Entity.Null && EntityManager.Exists(holder) && Require(holder, out CItemHolder h) && h.HeldItem == card)
            {
                Set(holder, default(CItemHolder));
            }
            if (home == Entity.Null || !EntityManager.Exists(home))
            {
                Debug.LogWarning($"[FTF] Lobby: {Dish(card)} has no table place to go back to; destroyed");
                EntityManager.DestroyEntity(card);
                return;
            }
            Set(home, (CItemHolder)card);
            Set(card, (CHeldBy)home);
            EntityManager.RemoveComponent<CReturnItem>(card);
            EntityManager.RemoveComponent<CFtfCardOnTruck>(card);
            Debug.Log($"[FTF] Lobby: {Dish(card)} went back to the table ({why})");
        }

        private string Dish(Entity card) =>
            Require(card, out CDishChoice c) && GameData.Main.TryGet(c.Dish, out Dish d) ? d.Name : "a recipe card";
    }

    // The paint station (KC ChangeColour's feel: Act +1 hue step, Grab -1): steps its truck's stripe to the next colour
    // at least two steps from every other parked truck's (Identity.TruckColours.Next), so no two trucks look alike.
    // IsPossible only checks the target, so the station highlights like any appliance.
    public class CycleTruckStripe : InteractionSystem, IModSystem
    {
        private EntityQuery _trucks;
        private CFtfPaintStation _station;

        protected override bool AllowActOrGrab => true;

        protected override void Initialise()
        {
            base.Initialise();
            _trucks = GetEntityQuery(typeof(CFtfParkedTruck));
        }

        protected override bool IsPossible(ref InteractionData data) => Require(data.Target, out _station);

        protected override void Perform(ref InteractionData data)
        {
            int step = data.Attempt.Type == InteractionType.Act ? 1 : -1;
            using NativeArray<Entity> entities = _trucks.ToEntityArray(Allocator.Temp);
            var hues = new int[LobbyLayout.ParkedTrucks];
            Entity target = Entity.Null;
            foreach (Entity e in entities)
            {
                CFtfParkedTruck t = EntityManager.GetComponentData<CFtfParkedTruck>(e);
                if (t.Index >= 0 && t.Index < hues.Length)
                {
                    hues[t.Index] = t.Hue;
                    target = t.Index == _station.Truck ? e : target;
                }
            }
            if (target == Entity.Null)
            {
                return;
            }
            CFtfParkedTruck truck = EntityManager.GetComponentData<CFtfParkedTruck>(target);
            int next = TruckColours.Next(truck.Hue, step, hues, truck.Index);
            Debug.Log($"[FTF] Lobby: truck {truck.Index}'s stripe {truck.Hue} ({TruckColours.Name(truck.Hue)}) -> {next} ({TruckColours.Name(next)})");
            truck.Hue = next;
            EntityManager.SetComponentData(target, truck);
        }
    }
}
