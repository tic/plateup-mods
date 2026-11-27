using Kitchen;
using KitchenLib.DevUI;
using KitchenLib.References;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace AutomationPhase2.PlateReturn
{
    // Tab in KitchenLib's DevUI (Ctrl+Shift+T) for Plate Return-specific testing. Spawning blueprints and restarting
    // the day live in the DevTools mod.
    public class PlateReturnDevMenu : BaseUI
    {
        public PlateReturnDevMenu()
        {
            ButtonName = "Plate Return";
        }

        public override void Setup()
        {
            GUILayout.Label("Host only, during a run (prep phase or day).");
            if (GUILayout.Button("Add a dirty plate to every Plate Return"))
            {
                AddPlateToAllReturns(ItemReferences.PlateDirty);
            }
            if (GUILayout.Button("Add a leftovers plate to every Plate Return"))
            {
                AddPlateToAllReturns(ItemReferences.PlateDirtywithfood);
            }
        }

        private static void AddPlateToAllReturns(int itemId)
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<CPlateReturn>(), ComponentType.ReadOnly<CItemStored>());
            using NativeArray<Entity> returns = query.ToEntityArray(Allocator.Temp);
            foreach (Entity plateReturn in returns)
            {
                if (!PlateReturnRules.IsPlacedReturn(em, plateReturn))
                {
                    continue;
                }
                int stored = PlateReturnRules.Items(em, plateReturn).Count;
                if (stored >= PlateReturnRules.Capacity)
                {
                    Debug.Log($"[PlateReturn] Return {plateReturn.Index} is full ({stored})");
                    continue;
                }
                Entity item = em.CreateEntity();
                em.AddComponentData(item, new CCreateItem { ID = itemId });
                em.AddComponentData(item, new CStoredBy { Storage = plateReturn });
                em.GetBuffer<CItemStored>(plateReturn).Add(new CItemStored { StoredItem = item });
                Debug.Log($"[PlateReturn] Added plate to return {plateReturn.Index}, now {stored + 1}");
            }
            Debug.Log($"[PlateReturn] {returns.Length} Plate Return(s) in world");
        }
    }
}
