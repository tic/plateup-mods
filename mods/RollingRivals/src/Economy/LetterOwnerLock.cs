using HarmonyLib;
using Kitchen;
using KitchenMods;
using RollingRivals.Lot;
using RollingRivals.Match;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Economy
{
    // v0.2 (playtest 1: "blueprints should only be applicable to the specific truck they are issued to"). A blueprint
    // letter belongs to the truck it was issued to: CRrOwned { Truck }, set when RR makes it (TruckShopPicker) and by
    // TagLetterOwners for any letter made another way (vanilla OpenLetter turns a closed letter into a new opened one;
    // RetrieveBlueprint takes one out of a Blueprint Cabinet). Only that truck's crew may:
    //  - open it (OpenLetter) or pick it up (PickUpAndDropAppliance): LetterOwnerLock.Denies, Harmony postfixes below;
    //  - buy it or use the truck's reroll trigger, which spend the truck's money: ShopAffordability makes them inactive
    //    while anyone else is acting on them, and the purchase prefix (PayForBlueprintsFromTruck) waits too.
    // Once bought the letter becomes the appliance in the buyer's hands and the tag is dropped (UntagBoughtLetters), so
    // the appliance is an ordinary one again.
    public static class LetterOwnerLock
    {
        public static bool IsLetter(EntityManager em, Entity e) =>
            em.HasComponent<CLetterBlueprint>(e) || em.HasComponent<CApplianceBlueprint>(e);

        // The truck the player crews this match, or -1.
        public static int CrewTruck(EntityManager em, Entity player) =>
            player != Entity.Null && em.Exists(player) && em.HasComponent<CRrCrew>(player) ? em.GetComponentData<CRrCrew>(player).Truck : -1;

        // The player may not open, carry or buy this letter: it is another truck's.
        public static bool Denies(EntityManager em, Entity player, Entity target)
        {
            if (target == Entity.Null || !em.Exists(target) || !em.HasComponent<CRrOwned>(target) || !IsLetter(em, target) || !RRFeatures.IsMatch(em))
            {
                return false;
            }
            int owner = em.GetComponentData<CRrOwned>(target).Truck;
            return CrewTruck(em, player) != owner;
        }

        // Everyone acting on e crews truck (true if nobody is acting).
        public static bool OnlyCrewActing(EntityManager em, Entity e, int truck)
        {
            if (!em.HasComponent<CBeingActedOnBy>(e))
            {
                return true;
            }
            DynamicBuffer<CBeingActedOnBy> actors = em.GetBuffer<CBeingActedOnBy>(e);
            for (int i = 0; i < actors.Length; i++)
            {
                if (CrewTruck(em, actors[i].Interactor) != truck)
                {
                    return false;
                }
            }
            return true;
        }

        private static float _lastLog = -10f;

        public static void LogRefused(string what, Entity player, int owner)
        {
            // A held button refuses every frame: one line a second.
            if (Time.realtimeSinceStartup - _lastLog > 1f)
            {
                _lastLog = Time.realtimeSinceStartup;
                Debug.Log($"[RR] {what} refused: the letter is truck {owner}'s (player {player.Index})");
            }
        }
    }

    // Tags every untagged blueprint letter with its truck: the crew holding it, else the truck whose area it stands in.
    public class TagLetterOwners : GameSystemBase, IModSystem
    {
        private EntityQuery _untagged;
        private EntityQuery _bought;

        protected override void Initialise()
        {
            base.Initialise();
            _untagged = GetEntityQuery(new EntityQueryDesc
            {
                Any = new ComponentType[] { typeof(CLetterBlueprint), typeof(CApplianceBlueprint) },
                None = new ComponentType[] { typeof(CRrOwned) },
            });
            _bought = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CRrOwned) },
                None = new ComponentType[] { typeof(CLetter), typeof(CLetterBlueprint), typeof(CApplianceBlueprint) },
            });
        }

        protected override void OnUpdate()
        {
            if ((_untagged.IsEmpty && _bought.IsEmpty) || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            if (!_bought.IsEmpty)
            {
                // UntagBoughtLetters: a bought letter is now an appliance (PurchaseAfterDuration removed its blueprint).
                EntityManager.RemoveComponent<CRrOwned>(_bought);
            }
            if (_untagged.IsEmpty)
            {
                return;
            }
            RrLot lot = RrLot.Host(EntityManager);
            using NativeArray<Entity> letters = _untagged.ToEntityArray(Allocator.Temp);
            foreach (Entity e in letters)
            {
                int truck = Has<CHeldBy>(e) ? LetterOwnerLock.CrewTruck(EntityManager, GetComponent<CHeldBy>(e).Holder) : -1;
                if (truck < 0 && Has<CPosition>(e) && lot != null)
                {
                    truck = lot.Locate(GetComponent<CPosition>(e).Position, out _);
                }
                if (truck >= 0)
                {
                    EntityManager.AddComponentData(e, new CRrOwned { Truck = truck });
                }
            }
        }
    }

    [HarmonyPatch(typeof(OpenLetter), "IsPossible")]
    public static class OpenLetterOwnerOnly
    {
        public static void Postfix(OpenLetter __instance, ref InteractionData data, ref bool __result)
        {
            if (__result && LetterOwnerLock.Denies(__instance.EntityManager, data.Interactor, data.Target))
            {
                __result = false;
                LetterOwnerLock.LogRefused("Opening a blueprint letter", data.Interactor, __instance.EntityManager.GetComponentData<CRrOwned>(data.Target).Truck);
            }
        }
    }

    [HarmonyPatch(typeof(PickUpAndDropAppliance), "IsPossible")]
    public static class PickUpLetterOwnerOnly
    {
        public static void Postfix(PickUpAndDropAppliance __instance, ref InteractionData data, ref bool __result)
        {
            if (__result && LetterOwnerLock.Denies(__instance.EntityManager, data.Interactor, data.Target))
            {
                __result = false;
                LetterOwnerLock.LogRefused("Picking up a blueprint letter", data.Interactor, __instance.EntityManager.GetComponentData<CRrOwned>(data.Target).Truck);
            }
        }
    }
}
