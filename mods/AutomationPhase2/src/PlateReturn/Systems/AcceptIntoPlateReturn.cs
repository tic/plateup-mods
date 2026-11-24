using System.Collections.Generic;
using System.Reflection;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace AutomationPhase2.PlateReturn
{
    // Lets players add plates to a Plate Return whose top slot (CItemHolder) is already occupied, following
    // PlateReturnRules.CanAccept and counting slots reserved by customers walking over. An empty return is handled by
    // the vanilla AcceptIntoHolder (one item of anything, like a counter). Modelled on the vanilla AcceptIntoStorage.
    public class AcceptIntoPlateReturn : TransferAcceptSystem, IModSystem
    {
        private EntityQuery Proposals;
        private EntityQuery Couriers;

        protected override void Initialise()
        {
            base.Initialise();
            Proposals = GetEntityQuery(ComponentType.ReadWrite<CItemTransferProposal>());
            Couriers = GetEntityQuery(ComponentType.ReadOnly<CPlateReturnCourier>());
            RequireForUpdate(Proposals);
        }

        protected override void OnUpdate()
        {
            if (!AP2Features.IsOn(EntityManager, AP2Features.PlateReturn))
            {
                return;
            }

            EnsureRegisteredWithResolver();

            using NativeArray<Entity> proposals = Proposals.ToEntityArray(Allocator.Temp);
            foreach (Entity e in proposals)
            {
                CItemTransferProposal proposal = EntityManager.GetComponentData<CItemTransferProposal>(e);
                if (proposal.Status == ItemTransferStatus.Pruned
                    || (proposal.Flags & TransferFlags.RequireMerge) != 0
                    || !Has<CPlateReturn>(proposal.Destination)
                    || !Require(proposal.Destination, out CItemHolder holder)
                    || !PlateReturnRules.IsLive(EntityManager, holder.HeldItem)
                    || !PlateReturnRules.CanAccept(EntityManager, Couriers, proposal.Destination, proposal.ItemType))
                {
                    continue;
                }
                Accept(e, TransferFlags.Storage);
            }
        }

        // ResolveTransfers builds its system lookup once in PostInitialisation, before mod systems exist, so an
        // acceptance from this system is otherwise dropped with "Failed to find both resolvers". Add ourselves.
        private void EnsureRegisteredWithResolver()
        {
            ResolveTransfers resolver = World.GetExistingSystem<ResolveTransfers>();
            if (resolver == null)
            {
                return;
            }
            FieldInfo field = typeof(ResolveTransfers).GetField("AcceptTransfers", BindingFlags.Instance | BindingFlags.NonPublic);
            if (field?.GetValue(resolver) is Dictionary<SystemReference, IAcceptTransfers> acceptors && !acceptors.ContainsKey(this))
            {
                acceptors[this] = this;
                Debug.Log("[PlateReturn] Registered AcceptIntoPlateReturn with ResolveTransfers");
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
}
