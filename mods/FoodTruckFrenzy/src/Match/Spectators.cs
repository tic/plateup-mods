using System.Reflection;
using FoodTruckFrenzy.Lot;
using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Match
{
    // Spectating (roadmap "Reputation and elimination", "Disconnects and late joiners"): the players of an eliminated
    // truck, and anyone who joins after the roster closed, can't interact with anything until the match ends.
    //  - Make: the held thing goes (an appliance is put down in the player's truck, anything else is destroyed), vanilla
    //    CIsInteractor is removed (KC AttemptInteraction only makes attempts, pings included, for players that have it;
    //    ManagePlayerCanPickUp, ApplyItemProcesses and Mop tolerate its absence; UpdatePlayerView doesn't need it) and the
    //    player's view becomes vanilla's crane (ViewType.PlayerCrane + CRemoveView, what RM SetCraneStatus does). Vanilla
    //    has no free camera; the crane is its bird's-eye cursor, and the fixed camera already frames the whole lot.
    //    SetCraneStatus only touches players with CIsInteractor, so it never turns a spectator back.
    //  - Restore: CIsInteractor back with its old values, the normal player view, CFtfSpectator removed.
    // Milestones G and H use these for their own rules.
    public static class FtfSpectators
    {
        public static bool IsSpectator(EntityManager em, Entity player) => em.HasComponent<CFtfSpectator>(player);

        public static void Make(EntityManager em, TileManager tiles, Entity player, FtfSpectateReason reason, FtfTruckSpace truck)
        {
            if (em.HasComponent<CFtfSpectator>(player) || !em.HasComponent<CIsInteractor>(player))
            {
                return;
            }
            DropHeld(em, tiles, player, truck);
            CIsInteractor interactor = em.GetComponentData<CIsInteractor>(player);
            em.AddComponentData(player, new CFtfSpectator
            {
                InteractionOffset = interactor.InteractionOffset,
                InteractionRadius = interactor.InteractionRadius,
                Mode = (int)interactor.Mode,
                Reason = reason,
            });
            em.RemoveComponent<CIsInteractor>(player);
            SetView(em, player, ViewType.PlayerCrane);
            Debug.Log($"[FTF] Player {em.GetComponentData<CPlayer>(player).ID} spectates ({reason})");
        }

        public static void Restore(EntityManager em, Entity player)
        {
            if (!em.HasComponent<CFtfSpectator>(player))
            {
                return;
            }
            CFtfSpectator old = em.GetComponentData<CFtfSpectator>(player);
            var interactor = new CIsInteractor
            {
                InteractionOffset = old.InteractionOffset,
                InteractionRadius = old.InteractionRadius,
                Mode = (InteractionMode)old.Mode,
            };
            if (em.HasComponent<CIsInteractor>(player))
            {
                em.SetComponentData(player, interactor);
            }
            else
            {
                em.AddComponentData(player, interactor);
            }
            em.RemoveComponent<CFtfSpectator>(player);
            SetView(em, player, ViewType.Player);
            Debug.Log($"[FTF] Player {em.GetComponentData<CPlayer>(player).ID} no longer spectates");
        }

        private static void SetView(EntityManager em, Entity player, ViewType type)
        {
            if (!em.HasComponent<CRequiresView>(player))
            {
                return;
            }
            CRequiresView view = em.GetComponentData<CRequiresView>(player);
            view.Type = type;
            em.SetComponentData(player, view);
            if (!em.HasComponent<CRemoveView>(player))
            {
                em.AddComponent<CRemoveView>(player);
            }
        }

        private static void DropHeld(EntityManager em, TileManager tiles, Entity player, FtfTruckSpace truck)
        {
            if (!em.HasComponent<CItemHolder>(player))
            {
                return;
            }
            Entity held = em.GetComponentData<CItemHolder>(player).HeldItem;
            if (held == Entity.Null || !em.Exists(held))
            {
                return;
            }
            if (em.HasComponent<CHeldAppliance>(held) && HeldAppliances.PutDown(em, tiles, held, player, truck))
            {
                return;
            }
            em.SetComponentData(player, default(CItemHolder));
            em.DestroyEntity(held);
            Debug.Log($"[FTF] Player {em.GetComponentData<CPlayer>(player).ID}'s held item removed (spectating)");
        }
    }

    // Puts an appliance a player is carrying down in the player's truck (start of day: vanilla StartNewDay would refuse to
    // start while one is carried; spectating). Done like RM CreateItemReturns: CHeldAppliance and CHeldBy removed, the
    // view rebuilt as an appliance (CRemoveView), CPosition and TileManager occupancy set, the player's hands emptied.
    // The tile: where the player stands if it is a free truck or apron tile that is not reserved (MoveLettersIntoTrucks.
    // Reserved: the walkway, hatch row, ready pad), else the first such free tile on the apron, then in the truck.
    // Also used for an appliance whose carrier disconnected (ReturnCarriedAppliances): then there is no player.
    public static class HeldAppliances
    {
        public static bool PutDown(EntityManager em, TileManager tiles, Entity appliance, Entity player, FtfTruckSpace truck)
        {
            bool live = player != Entity.Null && em.Exists(player) && em.HasComponent<CPlayer>(player);
            string who = live ? $"player {em.GetComponentData<CPlayer>(player).ID}" : "a player who left";
            Vector3 at = live ? em.GetComponentData<CPosition>(player).Position : new Vector3(float.MaxValue, 0f, 0f);
            LayoutPosition? tile = truck != null ? FreeTile(tiles, truck, new LayoutPosition(Mathf.RoundToInt(at.x), Mathf.RoundToInt(at.z))) : null;
            if (tile == null)
            {
                Debug.LogWarning($"[FTF] No free tile in truck {(truck != null ? truck.Index : -1)} for the appliance {who} carries; it stays carried into the day");
                return false;
            }
            Vector3 pos = FtfTruckSpace.World(tile.Value);
            em.RemoveComponent<CHeldAppliance>(appliance);
            em.RemoveComponent<CHeldBy>(appliance);
            em.AddComponent<CRemoveView>(appliance);
            em.SetComponentData(appliance, new CRequiresView { Type = ViewType.Appliance });
            em.SetComponentData(appliance, new CPosition(pos));
            tiles.SetOccupant(pos, appliance);
            if (live)
            {
                em.SetComponentData(player, default(CItemHolder));
            }
            Debug.Log($"[FTF] Appliance carried by {who} put down at ({tile.Value.x},{tile.Value.y}) in truck {truck.Index}");
            return true;
        }

        // Tiles are tried in the truck's own frame (TruckTiles.InFrameOrder: the apron's front row from its left end, as for
        // a truck facing the front of the screen), whichever way the truck faces. The shop's tiles (its letter tiles and reroll
        // trigger) are kept for the very last: an appliance put down on a letter tile pushes the next night's letter elsewhere
        // and leaves the appliance where players expect a letter (run 20261126-143921, a truck facing -x).
        private static LayoutPosition? FreeTile(TileManager tiles, FtfTruckSpace truck, LayoutPosition standing)
        {
            var reserved = MoveLettersIntoTrucks.Reserved(truck);
            var shop = new System.Collections.Generic.HashSet<LayoutPosition>(truck.ShopTiles) { truck.RerollTile };
            bool Free(LayoutPosition p) => tiles.GetOccupant(FtfTruckSpace.World(p)) == Entity.Null;
            bool Usable(LayoutPosition p) => (truck.Truck.Contains(p) || truck.Apron.Contains(p)) && !reserved.Contains(p)
                && !shop.Contains(p) && Free(p);
            if (Usable(standing))
            {
                return standing;
            }
            foreach (LayoutPosition p in TruckTiles.InFrameOrder(truck, truck.Apron))
            {
                if (Usable(p))
                {
                    return p;
                }
            }
            foreach (LayoutPosition p in TruckTiles.InFrameOrder(truck, truck.Truck))
            {
                if (Usable(p))
                {
                    return p;
                }
            }
            // Every unreserved tile is taken: a reserved one (walkway, ready pad) rather than none, but never the hatch
            // or the tile behind it, where the crew serves. Not the ring: vanilla clears it at the start of the day. The apron's
            // back row (the ready pad) comes first, so the tile outside the back door, the only way between kitchen and apron,
            // is taken last.
            foreach (LayoutPosition p in TruckTiles.InFrameOrder(truck, truck.Apron, backFirst: true))
            {
                if (!shop.Contains(p) && Free(p))
                {
                    return p;
                }
            }
            foreach (LayoutPosition p in TruckTiles.InFrameOrder(truck, truck.Truck))
            {
                if (!p.Equals(truck.HatchInside) && !p.Equals(truck.HatchStand) && Free(p))
                {
                    return p;
                }
            }
            // Last of all, a shop tile.
            foreach (LayoutPosition p in truck.ShopTiles)
            {
                if (Free(p))
                {
                    return p;
                }
            }
            return null;
        }
    }

    // A player who disconnects while carrying something: vanilla RemovePlayers tags the held thing CReturnItem and
    // destroys the player, then RM CreateItemReturns puts it on the first free tile from the layout's min corner, which on
    // the FTF lot is the customer area, out of every team's reach. In a match an appliance goes back to its carrier's truck
    // instead (CFtfCarriedBy, refreshed every frame by TrackCarriedAppliances; truck 0 if unknown) and anything else (food,
    // a plate) is destroyed, from a prefix on CreateItemReturns.OnUpdate, so it always happens first. (Kitchen.FranchiseMode
    // has a type of the same name, so the patch finds the restaurant one by assembly-qualified name.)
    public class TrackCarriedAppliances : RestaurantSystem, IModSystem
    {
        private EntityQuery _carried;

        protected override void Initialise()
        {
            base.Initialise();
            _carried = GetEntityQuery(typeof(CHeldAppliance), typeof(CHeldBy));
        }

        protected override void OnUpdate()
        {
            if (_carried.IsEmpty || !Require(out SFtfMatch match))
            {
                return;
            }
            using NativeArray<Entity> carried = _carried.ToEntityArray(Allocator.Temp);
            foreach (Entity appliance in carried)
            {
                Entity holder = EntityManager.GetComponentData<CHeldBy>(appliance).Holder;
                if (EntityManager.Exists(holder) && Require(holder, out CFtfCrew crew) && crew.MatchId == match.MatchId && crew.Truck >= 0)
                {
                    Set(appliance, new CFtfCarriedBy { Truck = crew.Truck });
                }
            }
        }
    }

    [HarmonyPatch]
    public static class ReturnCarriedAppliances
    {
        public static MethodBase TargetMethod() =>
            AccessTools.Method(System.Type.GetType("Kitchen.CreateItemReturns, Kitchen.RestaurantMode"), "OnUpdate");

        // False (vanilla skipped) once nothing is left for it: vanilla's OnUpdate was already scheduled for this frame by
        // its RequireForUpdate, and with its query emptied it would use Entity.Null (ItemReturns.First()) and throw.
        public static bool Prefix(ComponentSystemBase __instance)
        {
            EntityManager em = __instance.EntityManager;
            if (!FTFFeatures.IsMatch(em))
            {
                return true;
            }
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<CReturnItem>());
            if (!query.IsEmpty)
            {
                FtfLot lot = FtfLot.Host(em);
                TileManager tiles = __instance.World.GetExistingSystem<TileManager>();
                using NativeArray<Entity> returns = query.ToEntityArray(Allocator.Temp);
                foreach (Entity item in returns)
                {
                    if (em.HasComponent<CHeldAppliance>(item))
                    {
                        int truck = em.HasComponent<CFtfCarriedBy>(item) ? em.GetComponentData<CFtfCarriedBy>(item).Truck : 0;
                        if (tiles != null && HeldAppliances.PutDown(em, tiles, item, Entity.Null, lot?.Truck(truck)))
                        {
                            em.RemoveComponent<CReturnItem>(item);
                        }
                        continue;
                    }
                    em.DestroyEntity(item);
                    Debug.Log("[FTF] Item carried by a player who left removed");
                }
            }
            using EntityQuery left = em.CreateEntityQuery(ComponentType.ReadOnly<CReturnItem>(), ComponentType.ReadOnly<CHeldBy>());
            return !left.IsEmpty;
        }
    }

    // Keeps spectators in step with the match, in any scene:
    //  - during a running match, a player whose truck is eliminated, or who joined after the roster closed (CFtfCrew
    //    Truck -1), becomes a spectator;
    //  - once the match has ended (results), or with no match at all (HQ, a later run, a quit to lobby), every spectator is
    //    restored. Player entities persist through scene changes (CPersistThroughSceneChanges), so without this a player
    //    would reach the HQ unable to interact.
    public class ManageSpectators : GenericSystemBase, IModSystem
    {
        private EntityQuery _candidates;
        private EntityQuery _spectators;

        protected override void Initialise()
        {
            base.Initialise();
            _candidates = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CPlayer), typeof(CFtfCrew), typeof(CIsInteractor), typeof(CPosition) },
                None = new ComponentType[] { typeof(CFtfSpectator), typeof(CJoiningPlayer) },
            });
            _spectators = GetEntityQuery(typeof(CPlayer), typeof(CFtfSpectator));
        }

        protected override void OnUpdate()
        {
            bool running = Require(out SFtfMatch match) && !match.Ended && FTFFeatures.IsMatch(EntityManager);
            if (!running)
            {
                if (!_spectators.IsEmpty)
                {
                    using NativeArray<Entity> spectators = _spectators.ToEntityArray(Allocator.Temp);
                    foreach (Entity p in spectators)
                    {
                        FtfSpectators.Restore(EntityManager, p);
                    }
                }
                return;
            }
            if (_candidates.IsEmpty)
            {
                return;
            }
            FtfLot lot = FtfLot.Host(EntityManager);
            using NativeArray<Entity> players = _candidates.ToEntityArray(Allocator.Temp);
            foreach (Entity p in players)
            {
                CFtfCrew crew = EntityManager.GetComponentData<CFtfCrew>(p);
                if (crew.MatchId != match.MatchId)
                {
                    continue;
                }
                if (crew.Truck < 0)
                {
                    FtfSpectators.Make(EntityManager, TileManager, p, FtfSpectateReason.JoinedMidMatch, null);
                    continue;
                }
                Entity truck = FtfTrucks.Find(EntityManager, crew.Truck);
                if (truck != Entity.Null && FtfTrucks.IsEliminated(EntityManager, truck))
                {
                    FtfSpectators.Make(EntityManager, TileManager, p, FtfSpectateReason.Eliminated, lot?.Truck(crew.Truck));
                }
            }
        }
    }
}
