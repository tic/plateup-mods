using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace AutomationPhase2.TrashGrabbing
{
    // Lets grabbers pull the trash bag out of a full bin. Vanilla GrabItems only pulls from a CItemHolder or a
    // CItemProvider, and bins are neither. This mirrors GrabItems.AttemptGrabFromProvider: an empty, idle grabber
    // facing away from a full bin takes the bin's bag (CApplianceBin.EmptyBinItem) and empties the bin, as the vanilla
    // TakeFromBin interaction does. Bins with no bag item (the compactor) are skipped, so modded bins work as long as
    // they set EmptyBinItem.
    [UpdateAfter(typeof(PushItems))]
    [UpdateBefore(typeof(GrabItems))]
    public class GrabTrashBags : GameSystemBase, IModSystem
    {
        private EntityQuery Grabbers;

        protected override void Initialise()
        {
            base.Initialise();
            Grabbers = GetEntityQuery(new QueryHelper()
                .All(typeof(CConveyCooldown), typeof(CConveyPushItems), typeof(CItemHolder), typeof(CPosition))
                .None(typeof(CDisableAutomation)));
            RequireForUpdate(Grabbers);
        }

        protected override void OnUpdate()
        {
            if (!AP2Features.IsOn(EntityManager, AP2Features.TrashGrabbing))
            {
                return;
            }

            using EntityContext ctx = EntityContext.WithTemporaryBuffer(EntityManager);
            using NativeArray<Entity> grabbers = Grabbers.ToEntityArray(Allocator.Temp);
            foreach (Entity grabber in grabbers)
            {
                CConveyPushItems grab = EntityManager.GetComponentData<CConveyPushItems>(grabber);
                CConveyCooldown cooldown = EntityManager.GetComponentData<CConveyCooldown>(grabber);
                if (!grab.Grab || grab.State != CConveyPushItems.ConveyState.None || cooldown.Remaining > 0f
                    || EntityManager.GetComponentData<CItemHolder>(grabber).HeldItem != Entity.Null)
                {
                    continue;
                }

                CPosition position = EntityManager.GetComponentData<CPosition>(grabber);
                Vector3 source = position.Forward(-1f) + position.Position;
                if (!TileManager.CanReach(position.Position, source))
                {
                    continue;
                }
                Entity bin = TileManager.GetOccupant(source);
                if (bin == Entity.Null || !Require(bin, out CApplianceBin binData)
                    || binData.EmptyBinItem == 0 || binData.CurrentAmount < binData.Capacity
                    || Has<CPreventItemTransfer>(bin) || Has<CPreventUse>(bin))
                {
                    continue;
                }
                // Smart grabbers set to something else leave the bag alone.
                if (grab.GrabSpecificType && grab.SpecificType != 0 && grab.SpecificType != binData.EmptyBinItem)
                {
                    continue;
                }

                Entity bag = ctx.CreateItem(binData.EmptyBinItem);
                ctx.UpdateHolder(bag, grabber);
                binData.CurrentAmount = 0;
                ctx.Set(bin, binData);
                grab.Progress = 0f;
                grab.State = CConveyPushItems.ConveyState.Grab;
                ctx.Set(grabber, grab);
            }
        }
    }
}
