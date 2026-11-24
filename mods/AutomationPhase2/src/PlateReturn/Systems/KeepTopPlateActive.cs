using System.Collections.Generic;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace AutomationPhase2.PlateReturn
{
    // Housekeeping for Plate Returns: clears entries pointing at items that no longer exist, and logs every change to a
    // return's contents (held top item | stored items) while we diagnose behaviour in game.
    public class KeepTopPlateActive : GameSystemBase, IModSystem
    {
        private EntityQuery PlateReturns;
        private readonly Dictionary<Entity, string> LastContents = new Dictionary<Entity, string>();

        protected override void Initialise()
        {
            base.Initialise();
            PlateReturns = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadOnly<CPlateReturn>(),
                    ComponentType.ReadWrite<CItemHolder>(),
                    ComponentType.ReadOnly<CItemStored>(),
                },
                None = new[]
                {
                    ComponentType.ReadOnly<CApplianceGhost>(),
                    ComponentType.ReadOnly<CApplianceBlueprint>(),
                },
            });
            RequireForUpdate(PlateReturns);
        }

        protected override void OnUpdate()
        {
            if (!AP2Features.IsOn(EntityManager, AP2Features.PlateReturn))
            {
                return;
            }

            using NativeArray<Entity> returns = PlateReturns.ToEntityArray(Allocator.Temp);
            foreach (Entity plateReturn in returns)
            {
                Entity held = EntityManager.GetComponentData<CItemHolder>(plateReturn).HeldItem;
                DynamicBuffer<CItemStored> stored = EntityManager.GetBuffer<CItemStored>(plateReturn);
                LogIfChanged(plateReturn, held, stored);
                PruneDeadEntries(plateReturn, stored);

                // Same for the held top item: a dead reference would block the slot grabbers and conveyors use.
                if (held != Entity.Null && !EntityManager.Exists(held))
                {
                    EntityManager.SetComponentData(plateReturn, new CItemHolder());
                    Debug.Log($"[PlateReturn] Return {plateReturn.Index}: cleared dead held item");
                }
            }
        }

        // Stored plates don't survive a save/reload (or get destroyed elsewhere), but their CItemStored entries do.
        // Left in place, those dead entries fill slots and, having no item ID, make the return look like it holds a
        // non-plate item, so nothing can be added.
        private void PruneDeadEntries(Entity plateReturn, DynamicBuffer<CItemStored> stored)
        {
            int removed = 0;
            for (int i = stored.Length - 1; i >= 0; i--)
            {
                Entity item = stored[i].StoredItem;
                if (item == Entity.Null || !EntityManager.Exists(item))
                {
                    stored.RemoveAt(i);
                    removed++;
                }
            }
            if (removed > 0)
            {
                Debug.Log($"[PlateReturn] Return {plateReturn.Index}: removed {removed} dead storage entr{(removed == 1 ? "y" : "ies")}");
            }
        }

        private void LogIfChanged(Entity plateReturn, Entity held, DynamicBuffer<CItemStored> stored)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append(TablePlates.DescribeItem(EntityManager, held)).Append(" |");
            foreach (CItemStored entry in stored)
            {
                sb.Append(' ').Append(TablePlates.DescribeItem(EntityManager, entry.StoredItem));
            }
            string contents = sb.ToString();
            if (!LastContents.TryGetValue(plateReturn, out string last) || last != contents)
            {
                LastContents[plateReturn] = contents;
                Debug.Log($"[PlateReturn] Return {plateReturn.Index} contents: [{contents}]");
            }
        }
    }
}
