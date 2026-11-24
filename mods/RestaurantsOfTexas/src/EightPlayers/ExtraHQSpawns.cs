using System.Collections.Generic;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RestaurantsOfTexas.EightPlayers
{
    // The HQ has 4 bedrooms (CreateBedrooms loops i < 4). It places each player whose index matches a bedroom and adds
    // a spawn marker per bedroom. Players 5-8 (index 4-7) would get no marker and spawn at the origin. Give them a
    // spot in bedroom (index - 4), one tile below that bedroom's own spawn, so two players share each bedroom.
    // BunkBeds turns that bedroom's bed into a bunk bed and shares the room's furniture between the two.
    public class ExtraHQSpawns : FranchiseFirstFrameSystem, IModSystem
    {
        private EntityQuery _players;

        protected override void Initialise()
        {
            base.Initialise();
            _players = GetEntityQuery(typeof(CPlayer), typeof(CPosition));
        }

        protected override void OnUpdate()
        {
            if (!RoTFeatures.Set.GetPreference(RoTFeatures.EightPlayers))
            {
                return;
            }
            List<Vector3> bedrooms = LobbyPositionAnchors.Bedrooms;
            using NativeArray<Entity> players = _players.ToEntityArray(Allocator.Temp);
            for (int index = PlayerLimit.Vanilla; index < PlayerLimit.Raised; index++)
            {
                Vector3 spot = bedrooms[(index - PlayerLimit.Vanilla) % bedrooms.Count] + new Vector3(-1f, 0f, -1f);
                Entity marker = EntityManager.CreateEntity(typeof(CPlayerSpawnLocation));
                EntityManager.SetComponentData(marker, new CPlayerSpawnLocation { Index = index, Location = spot });
                foreach (Entity player in players)
                {
                    if (EntityManager.GetComponentData<CPlayer>(player).Index == index)
                    {
                        EntityManager.SetComponentData(player, new CPosition(spot));
                    }
                }
            }
        }
    }
}
