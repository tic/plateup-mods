using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateReturn
{
    // Returns placed by earlier builds of the mod were storage-only (no CItemHolder, non-stack CItemStorage), and saves
    // keep that layout. Upgrade them in place to the current holder + stack layout from PlateReturnAppliance.
    public class UpgradePlateReturnLayout : GameSystemBase, IModSystem
    {
        private EntityQuery OldReturns;

        protected override void Initialise()
        {
            base.Initialise();
            OldReturns = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadOnly<CPlateReturn>(),
                    ComponentType.ReadWrite<CItemStorage>(),
                },
                None = new[]
                {
                    ComponentType.ReadOnly<CItemHolder>(),
                    ComponentType.ReadOnly<CApplianceGhost>(),
                    ComponentType.ReadOnly<CApplianceBlueprint>(),
                },
            });
            RequireForUpdate(OldReturns);
        }

        protected override void OnUpdate()
        {
            using NativeArray<Entity> returns = OldReturns.ToEntityArray(Allocator.Temp);
            foreach (Entity plateReturn in returns)
            {
                EntityManager.AddComponentData(plateReturn, new CItemHolder());
                EntityManager.SetComponentData(plateReturn, new CItemStorage
                {
                    Capacity = PlateReturnRules.Capacity - 1,
                    IsStack = true,
                    PreventManualCycling = true,
                });
                Debug.Log($"[PlateReturn] Upgraded return {plateReturn.Index} to the holder + stack layout");
            }
        }
    }
}
