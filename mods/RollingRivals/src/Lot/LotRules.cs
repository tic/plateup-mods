using System.Collections.Generic;
using RollingRivals.Match;
using Kitchen;
using Kitchen.Layouts;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Lot
{
    // Host half of confinement: a player standing outside their own truck + apron + ring is put back on their truck's
    // spawn tile, in setup and in service. That covers spawning (vanilla MovePlayersToStartRestaurant and
    // MoveUnplacedPlayers put everyone at the front door, in the customer area), reloads and reconnects.
    //
    // v0.2 (playtest 1, the shared dumpster): players may leave their area (RrConfig.ConfinePlayers, off by default), so
    // they can reach the dumpster and, for now, other trucks. Then only a player entity that has never stood in its own
    // area yet is put there (spawning, reconnects); after that it walks freely.
    //
    // Player movement is client-authoritative: each client moves its own players (PlayerView, PlayerWalkingComponent's
    // Rigidbody) and sends the position up (PlayerView.ResponseData); UpdatePlayerView copies it into CPosition unless
    // the host set CPosition.ForceSnap, which UpdateViewPositions then sends down as a forced position. So this system can
    // always win, but only after the fact. What stops a player walking out in the first place is the invisible wall
    // MatchLotView builds around every team area on every machine. Runs after vanilla EnforcePlayerBounds, which on its
    // own would send stray players to the front door.
    [UpdateAfter(typeof(EnforcePlayerBounds))]
    [UpdateAfter(typeof(AssignCrews))]
    public class ConfinePlayers : RestaurantSystem, IModSystem
    {
        private const float LogInterval = 5f;

        // Last snap-back log time per CPlayer.ID while a player stays outside (player entities get new IDs at every save, so
        // keying by Entity grew without bound). Cleared when the player is back inside, so every excursion is logged.
        private readonly Dictionary<int, float> _lastLog = new Dictionary<int, float>();
        private readonly HashSet<Entity> _placed = new HashSet<Entity>();
        private int _placedMatch = -1;
        private EntityQuery _players;

        protected override void Initialise()
        {
            base.Initialise();
            // Spectators (crane view, no interaction) may go anywhere on the lot.
            _players = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CPlayer), typeof(CPosition), typeof(CRrCrew) },
                None = new ComponentType[] { typeof(CRrSpectator) },
            });
        }

        protected override void OnUpdate()
        {
            if (!Require(out SRrMatch match))
            {
                return;
            }
            RrLot lot = RrLot.Host(EntityManager);
            if (lot == null)
            {
                return;
            }
            if (_placedMatch != match.MatchId)
            {
                _placedMatch = match.MatchId;
                _placed.Clear();
            }
            bool confine = RrConfig.ConfinePlayers;
            using NativeArray<Entity> players = _players.ToEntityArray(Allocator.Temp);
            foreach (Entity e in players)
            {
                if (!confine && _placed.Contains(e))
                {
                    continue;
                }
                CRrCrew crew = EntityManager.GetComponentData<CRrCrew>(e);
                RrTruckSpace space = crew.MatchId == match.MatchId ? lot.Truck(crew.Truck) : null;
                if (space == null)
                {
                    continue;
                }
                CPosition pos = EntityManager.GetComponentData<CPosition>(e);
                var tile = new LayoutPosition(Mathf.RoundToInt(pos.Position.x), Mathf.RoundToInt(pos.Position.z));
                int playerId = EntityManager.GetComponentData<CPlayer>(e).ID;
                if (space.Outer.Contains(tile))
                {
                    // Back inside: the next excursion is logged again at once.
                    _lastLog.Remove(playerId);
                    _placed.Add(e);
                    continue;
                }
                EntityManager.SetComponentData(e, new CPosition(RrTruckSpace.World(space.Spawn), pos.Rotation));
                float now = UnityEngine.Time.unscaledTime;
                if (!_lastLog.TryGetValue(playerId, out float last) || now - last > LogInterval)
                {
                    _lastLog[playerId] = now;
                    Debug.Log($"[RR] Player {playerId} was outside truck {crew.Truck}'s area at"
                        + $" ({pos.Position.x:0.0},{pos.Position.z:0.0}); moved to ({space.Spawn.x},{space.Spawn.y})");
                }
            }
        }
    }

    // Letters (parcels and blueprint letters, CLetter) must sit where their team can open them. Since milestone F every
    // vanilla parcel is dropped in a match (DropVanillaParcels: each truck's kit comes unpacked) and each truck's
    // blueprint letters are delivered to its own apron (TruckShops), so this is the safety net for letters that land
    // badly: an RR test parcel (CRrOwned), a shop letter whose tile was taken, a refresh letter.
    //
    // A letter's owner is the truck named by CRrOwned, else the truck whose area it stands in (RrOwnership). A letter
    // with no owner (outside every truck's area: a vanilla post on the street, another mod's) is destroyed. A letter is
    // checked once: it stays if it is in its owner's area (truck, apron or ring), not on a reserved tile (Reserved; a
    // blueprint letter may also stand on one of its truck's shop tiles), alone on its tile, and has a free orthogonal
    // neighbour in the same room and area a player can stand on; otherwise it is moved, in a fixed order (position, then
    // entity index), to the first free tile (TruckTiles.FreeTile) that passes the same test. Either way it is then tagged
    // CRrLetterSettled, and so is any letter a player picks up. A settled letter is only moved again if it is outside its
    // owner's area: a parcel a player carries and puts down (anywhere, the hatch row included) stays where they put it, and
    // a settled parcel isn't moved when an appliance later takes its last free side.
    public class MoveLettersIntoTrucks : NightSystem, IModSystem
    {
        private EntityQuery _letters;
        private EntityQuery _carried;
        private bool _warned;

        protected override void Initialise()
        {
            base.Initialise();
            _letters = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CLetter), typeof(CPosition) },
                None = new ComponentType[] { typeof(CHeldBy), typeof(CHeldAppliance) },
            });
            _carried = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CLetter) },
                Any = new ComponentType[] { typeof(CHeldBy), typeof(CHeldAppliance) },
                None = new ComponentType[] { typeof(CRrLetterSettled) },
            });
        }

        // Tiles of a truck's area nothing may be delivered onto, so they stay a walkway every delivered tile opens onto:
        //  - in the kitchen, every row but the back one (the hatch row, where the crew works the hatch: in game, parcels
        //    the inside drop left beside the hatch could not be opened by MechChef's scripted player from any
        //    side, cause not found; and the hatch stand / spawn row), plus the back door tile;
        //  - on the apron, the door tile, the shop stand and the whole back row, which holds the blueprint cabinet, the
        //    back stand and the research desk (v0.2); and the reroll trigger's ring tile (v0.2.1).
        // So parcels land on the kitchen's back row and the apron's front row, each tile next to a reserved one.
        public static HashSet<LayoutPosition> Reserved(RrTruckSpace truck)
        {
            var reserved = new HashSet<LayoutPosition>
            {
                truck.BackStand, truck.CabinetTile, truck.DeskTile, truck.DoorOutside, truck.HatchInside, truck.HatchStand, truck.Spawn, truck.DoorInside, truck.ShopStand, truck.RerollTile,
            };
            // Rows in the truck's frame (RrTruckSpace.LocalOf(p).y): the kitchen's back row and the apron's back row are
            // the deepest of each.
            int kitchenBack = truck.LocalOf(truck.DoorInside).y;
            int apronBack = truck.LocalOf(truck.BackStand).y;
            foreach (LayoutPosition p in truck.Truck.Tiles())
            {
                if (truck.LocalOf(p).y < kitchenBack)
                {
                    reserved.Add(p);
                }
            }
            foreach (LayoutPosition p in truck.Apron.Tiles())
            {
                if (truck.LocalOf(p).y == apronBack)
                {
                    reserved.Add(p);
                }
            }
            return reserved;
        }

        protected override void OnUpdate()
        {
            if (_letters.IsEmpty || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            if (!_carried.IsEmpty)
            {
                EntityManager.AddComponent<CRrLetterSettled>(_carried);
            }
            RrLot lot = RrLot.Host(EntityManager);
            if (lot == null || lot.TruckCount == 0)
            {
                return;
            }
            Dictionary<LayoutPosition, int> occupied = TruckTiles.Occupancy(EntityManager);
            using NativeArray<Entity> letters = _letters.ToEntityArray(Allocator.Temp);
            List<(Entity Letter, RrTruckSpace Owner, LayoutPosition At)> stray = null;
            foreach (Entity e in letters)
            {
                Vector3 pos = EntityManager.GetComponentData<CPosition>(e).Position;
                LayoutPosition at = TruckTiles.Tile(pos);
                if ((Has<CLetterAppliance>(e) || Has<CLetterIngredient>(e)) && !Has<CRrOwned>(e))
                {
                    // A vanilla parcel: DropVanillaParcels removes it.
                    continue;
                }
                RrTruckSpace owner = lot.Truck(RrOwnership.TruckOf(EntityManager, lot, e));
                if (owner == null)
                {
                    string what = Has<CLetterBlueprint>(e) ? "blueprint letter" : "parcel";
                    Debug.Log($"[RR] Unowned {what} at ({at.x},{at.y}) removed: it is outside every truck's area");
                    TruckTiles.Occupy(occupied, at, -1);
                    if (TileManager.GetOccupant(pos) == e)
                    {
                        TileManager.SetOccupant(pos, Entity.Null);
                    }
                    EntityManager.DestroyEntity(e);
                    continue;
                }
                bool inArea = lot.Locate(pos, out _) == owner.Index;
                bool settled = Has<CRrLetterSettled>(e);
                bool shopTile = Has<CLetterBlueprint>(e) && System.Array.IndexOf(owner.ShopTiles, at) >= 0;
                bool goodTile = (shopTile || !Reserved(owner).Contains(at)) && occupied[at] <= 1
                    && TruckTiles.HasFreeSide(TileManager, owner, at, occupied);
                if (inArea && (settled || goodTile))
                {
                    if (!settled)
                    {
                        EntityManager.AddComponent<CRrLetterSettled>(e);
                    }
                    continue;
                }
                (stray ??= new List<(Entity, RrTruckSpace, LayoutPosition)>()).Add((e, owner, at));
            }
            if (stray == null)
            {
                _warned = false;
                return;
            }
            stray.Sort((a, b) => a.At.y != b.At.y ? a.At.y.CompareTo(b.At.y) : a.At.x != b.At.x ? a.At.x.CompareTo(b.At.x) : a.Letter.Index.CompareTo(b.Letter.Index));

            var moved = new Dictionary<int, int>();
            int left = 0;
            foreach ((Entity e, RrTruckSpace owner, LayoutPosition from) in stray)
            {
                LayoutPosition? tile = TruckTiles.FreeTile(TileManager, owner, occupied);
                if (tile == null)
                {
                    left++;
                    continue;
                }
                CPosition pos = EntityManager.GetComponentData<CPosition>(e);
                EntityManager.SetComponentData(e, new CPosition(RrTruckSpace.World(tile.Value), pos.Rotation));
                EntityManager.AddComponent<CRrLetterSettled>(e);
                TruckTiles.Occupy(occupied, from, -1);
                TruckTiles.Occupy(occupied, tile.Value, 1);
                if (TileManager.GetOccupant(RrTruckSpace.World(from)) == e)
                {
                    TileManager.SetOccupant(RrTruckSpace.World(from), Entity.Null);
                }
                TileManager.SetOccupant(RrTruckSpace.World(tile.Value), e);
                moved.TryGetValue(owner.Index, out int n);
                moved[owner.Index] = n + 1;
                Debug.Log($"[RR] Parcel/letter moved from ({from.x},{from.y}) to ({tile.Value.x},{tile.Value.y}) in truck {owner.Index}'s area");
            }
            foreach (KeyValuePair<int, int> m in moved)
            {
                Debug.Log($"[RR] Moved {m.Value} parcels/letters into truck {m.Key}'s area");
            }
            if (left == 0)
            {
                _warned = false;
            }
            else if (!_warned)
            {
                _warned = true;
                Debug.LogWarning($"[RR] No free tile left in the owning truck's area for {left} parcels/letters; they stay where they are");
            }
        }
    }

    // Which truck something in the lot belongs to (milestone F): the truck CRrOwned names, else the truck whose area
    // (truck, apron or ring) its position is in, else -1. Used for letters, reroll triggers, shop views and payments.
    public static class RrOwnership
    {
        public static int TruckOf(EntityManager em, RrLot lot, Entity e)
        {
            if (em.HasComponent<CRrOwned>(e))
            {
                return em.GetComponentData<CRrOwned>(e).Truck;
            }
            if (lot == null || !em.HasComponent<CPosition>(e))
            {
                return -1;
            }
            return lot.Locate(em.GetComponentData<CPosition>(e).Position, out _);
        }
    }
}
