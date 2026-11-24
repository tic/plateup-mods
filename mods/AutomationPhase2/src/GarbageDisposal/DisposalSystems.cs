using System.Collections.Generic;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace AutomationPhase2.GarbageDisposal
{
    // Lets players stack Food Scraps onto a disposal whose top slot is taken. An empty disposal is handled by the vanilla
    // AcceptIntoHolder, limited to Food Scraps by CItemHolderOnlySpecificItem.
    public class AcceptIntoDisposal : TransferAcceptSystem, IModSystem
    {
        private EntityQuery Proposals;

        protected override void Initialise()
        {
            base.Initialise();
            Proposals = GetEntityQuery(ComponentType.ReadWrite<CItemTransferProposal>());
            RequireForUpdate(Proposals);
        }

        protected override void OnUpdate()
        {
            if (!AP2Features.IsOn(EntityManager, AP2Features.GarbageDisposal))
            {
                return;
            }
            DisposalRules.RegisterWithResolver(World, this);

            using NativeArray<Entity> proposals = Proposals.ToEntityArray(Allocator.Temp);
            foreach (Entity e in proposals)
            {
                CItemTransferProposal proposal = EntityManager.GetComponentData<CItemTransferProposal>(e);
                if (proposal.Status == ItemTransferStatus.Pruned
                    || (proposal.Flags & TransferFlags.RequireMerge) != 0
                    || proposal.ItemType != DisposalRules.ScrapsId
                    || !Has<CGarbageDisposal>(proposal.Destination)
                    || !Require(proposal.Destination, out CItemHolder holder)
                    || !DisposalRules.IsLive(EntityManager, holder.HeldItem)
                    || DisposalRules.FreeSlots(EntityManager, proposal.Destination) <= 0)
                {
                    continue;
                }
                Accept(e, TransferFlags.Storage);
            }
        }

        public override void AcceptTransfer(Entity proposal, Entity acceptance, EntityContext ctx, out Entity return_item)
        {
            return_item = default;
            if (Require(proposal, out CItemTransferProposal transfer) && RequireBuffer(transfer.Destination, out DynamicBuffer<CItemStored> stored))
            {
                stored.Add(transfer.Item);
                ctx.Set(transfer.Item, new CStoredBy { Storage = transfer.Destination });
            }
        }
    }

    // Lets conveyors and grabbers stack Food Scraps onto an occupied disposal. Vanilla PushItems only pushes into an empty
    // holder. Same approach as PushPlatesIntoPlateReturn.
    [UpdateAfter(typeof(PushItems))]
    [UpdateBefore(typeof(GrabItems))]
    public class PushScrapsIntoDisposal : GameSystemBase, IModSystem
    {
        private EntityQuery Pushers;
        private readonly Dictionary<Entity, float> Progress = new Dictionary<Entity, float>();

        protected override void Initialise()
        {
            base.Initialise();
            Pushers = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadWrite<CConveyCooldown>(),
                    ComponentType.ReadOnly<CConveyPushItems>(),
                    ComponentType.ReadWrite<CItemHolder>(),
                    ComponentType.ReadOnly<CPosition>(),
                },
                None = new[] { ComponentType.ReadOnly<CDisableAutomation>() },
            });
            RequireForUpdate(Pushers);
        }

        protected override void OnUpdate()
        {
            if (!AP2Features.IsOn(EntityManager, AP2Features.GarbageDisposal))
            {
                return;
            }

            float dt = Time.DeltaTime * (HasStatus(KitchenData.RestaurantStatus.HalloweenTrickSlowConveyors) ? 0.5f : 1f);
            using NativeArray<Entity> pushers = Pushers.ToEntityArray(Allocator.Temp);
            foreach (Entity pusher in pushers)
            {
                if (!TryGetTarget(pusher, out Entity disposal, out Entity scrap))
                {
                    Progress.Remove(pusher);
                    continue;
                }
                CConveyPushItems push = EntityManager.GetComponentData<CConveyPushItems>(pusher);
                Progress.TryGetValue(pusher, out float progress);
                progress += dt;
                if (progress < push.Delay)
                {
                    Progress[pusher] = progress;
                    continue;
                }
                Progress.Remove(pusher);

                EntityManager.SetComponentData(pusher, new CItemHolder());
                if (Has<CHeldBy>(scrap))
                {
                    EntityManager.RemoveComponent<CHeldBy>(scrap);
                }
                DisposalRules.Insert(EntityManager, disposal, scrap);
                CConveyCooldown cooldown = EntityManager.GetComponentData<CConveyCooldown>(pusher);
                cooldown.Remaining = cooldown.Total;
                EntityManager.SetComponentData(pusher, cooldown);
            }
        }

        private bool TryGetTarget(Entity pusher, out Entity disposal, out Entity scrap)
        {
            disposal = Entity.Null;
            scrap = EntityManager.GetComponentData<CItemHolder>(pusher).HeldItem;
            CConveyPushItems push = EntityManager.GetComponentData<CConveyPushItems>(pusher);
            if (!push.Push || push.State == CConveyPushItems.ConveyState.Grab
                || EntityManager.GetComponentData<CConveyCooldown>(pusher).Remaining > 0f
                || !Require(scrap, out CItem item) || item.ID != DisposalRules.ScrapsId)
            {
                return false;
            }

            CPosition position = EntityManager.GetComponentData<CPosition>(pusher);
            Orientation orientation = Orientation.Up;
            if (Require(pusher, out CConveyPushRotatable rotatable) && rotatable.Target != Orientation.Null)
            {
                orientation = rotatable.Target;
            }
            Vector3 tile = position.Position + position.Rotation.RotateOrientation(orientation).ToOffset() * (push.Reversed ? -1 : 1);
            if (!TileManager.CanReach(position.Position, tile))
            {
                return false;
            }
            Entity occupant = TileManager.GetOccupant(tile);
            if (!DisposalRules.IsPlacedDisposal(EntityManager, occupant)
                || Has<CPreventItemTransfer>(occupant)
                || !Require(occupant, out CItemHolder top) || !DisposalRules.IsLive(EntityManager, top.HeldItem)
                || DisposalRules.FreeSlots(EntityManager, occupant) <= 0)
            {
                return false;
            }
            disposal = occupant;
            return true;
        }
    }

    // Drops storage entries and held references that point at items which no longer exist (after a reload, as with the
    // Plate Return), so they don't block slots.
    public class PruneDisposals : GameSystemBase, IModSystem
    {
        private EntityQuery Disposals;

        protected override void Initialise()
        {
            base.Initialise();
            Disposals = GetEntityQuery(ComponentType.ReadOnly<CGarbageDisposal>(), ComponentType.ReadWrite<CItemHolder>(), ComponentType.ReadWrite<CItemStored>());
            RequireForUpdate(Disposals);
        }

        protected override void OnUpdate()
        {
            if (!AP2Features.IsOn(EntityManager, AP2Features.GarbageDisposal))
            {
                return;
            }
            using NativeArray<Entity> disposals = Disposals.ToEntityArray(Allocator.Temp);
            foreach (Entity disposal in disposals)
            {
                DynamicBuffer<CItemStored> stored = EntityManager.GetBuffer<CItemStored>(disposal);
                for (int i = stored.Length - 1; i >= 0; i--)
                {
                    if (!DisposalRules.IsLive(EntityManager, stored[i].StoredItem))
                    {
                        stored.RemoveAt(i);
                    }
                }
                Entity held = EntityManager.GetComponentData<CItemHolder>(disposal).HeldItem;
                if (held != Entity.Null && !EntityManager.Exists(held))
                {
                    EntityManager.SetComponentData(disposal, new CItemHolder());
                }
            }
        }
    }
}
