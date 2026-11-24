using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenLib.References;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace AutomationPhase2.GarbageDisposal
{
    // On a leftover plate while it is being pre-washed in a sink. Progress is the real pre-wash progress (it can reach 1
    // while the scrap waits for disposal room); CItemUndergoingProcess only displays it, capped below 1. Sink is the
    // appliance it is being pre-washed in: once the plate is anywhere else, the progress is dropped.
    public struct CPreWash : IComponentData, IModComponent
    {
        public float Progress;
        public Entity Sink;
    }

    // The pre-wash phase for leftover plates in every sink except the dishwasher. See README "Garbage Disposal" and
    // docs/GAME_INTERNALS.md "Washing" and "Pre-wash".
    //
    // Mirrors vanilla ApplyItemProcesses for each leftover plate a sink holds or stores:
    // - Manual sinks only progress while a player (Items mode) or a non-transfer-only automated interactor acts on the
    //   sink. With nobody acting, the plate's CItemUndergoingProcess is left alone (CurrentChange 0, old Actor), exactly
    //   like vanilla, so DetermineApplianceApplyingProcess sees no active actor and the sink plays no sound/animation.
    //   Automatic sinks (soaking sink) progress by themselves with Actor = null.
    // - Rate is 2x the rate the plate's plain version would wash at on that sink (half the time), with the same actor
    //   count and speed modifiers.
    // - Taking the plate out resets it, as in vanilla (picking up or grabbing drops CItemUndergoingProcess).
    // At 100% the plate puts one Food Scraps into the first disposal next to the sink with room (clockwise from up),
    // waiting at 100% while none has room, then immediately becomes its plain dirty plate and the normal wash takes over.
    //
    // Ordering: after ApplyItemProcesses (its ECB has played back) and FinishCarriedProcesses, before ResolveStatusChanges
    // and DetermineApplianceApplyingProcess. Overwriting CItemUndergoingProcess there, capped below 1, means vanilla can
    // never complete a process on a leftover plate in a pre-wash sink (leftover plates have a vanilla Clean recipe of
    // their own), and the sink view only sees the pre-wash state.
    [UpdateAfter(typeof(ApplyItemProcesses))]
    [UpdateAfter(typeof(FinishCarriedProcesses))]
    [UpdateBefore(typeof(ResolveStatusChanges))]
    [UpdateBefore(typeof(DetermineApplianceApplyingProcess))]
    public class PreWashLeftoverPlates : GameSystemBase, IModSystem
    {
        private const float DisplayCap = 0.99f;

        private EntityQuery Sinks;
        private EntityQuery PreWashing;
        private Dictionary<int, int> _leftoverToPlate;
        private readonly Dictionary<int, bool> _isSink = new Dictionary<int, bool>();
        private readonly List<Entity> _leftovers = new List<Entity>();

        protected override void Initialise()
        {
            base.Initialise();
            Sinks = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadOnly<CAppliance>(),
                    ComponentType.ReadOnly<CItemHolder>(),
                    ComponentType.ReadOnly<CPosition>(),
                },
                None = new[]
                {
                    ComponentType.ReadOnly<CApplianceGhost>(),
                    ComponentType.ReadOnly<CApplianceBlueprint>(),
                    ComponentType.ReadOnly<CHeldBy>(),
                },
            });
            PreWashing = GetEntityQuery(ComponentType.ReadWrite<CPreWash>());
        }

        protected override void OnUpdate()
        {
            ResetMovedPlates();
            if (!AP2Features.IsOn(EntityManager, AP2Features.GarbageDisposal))
            {
                return;
            }
            EnsureLeftoverMap();
            float dt = Time.DeltaTime;

            using NativeArray<Entity> sinks = Sinks.ToEntityArray(Allocator.Temp);
            foreach (Entity sink in sinks)
            {
                int applianceId = EntityManager.GetComponentData<CAppliance>(sink).ID;
                if (!IsPreWashSink(applianceId))
                {
                    continue;
                }
                CollectLeftovers(sink);
                if (_leftovers.Count == 0)
                {
                    continue;
                }
                // Vanilla doesn't process anything in an inactive or blocked appliance; progress just holds.
                bool paused = Has<CIsInactive>(sink) || Has<CPreventUse>(sink);
                CPosition position = EntityManager.GetComponentData<CPosition>(sink);
                bool hasDisposal = DisposalRules.AnyNextTo(EntityManager, TileManager, position);
                int actors = CountActors(sink, out Entity firstActor);

                foreach (Entity plate in _leftovers)
                {
                    int plateId = _leftoverToPlate[EntityManager.GetComponentData<CItem>(plate).ID];
                    if (!hasDisposal || !Data.ProcessesView.GetRelevantProcess(plateId, applianceId, out ApplianceProcessPair wash))
                    {
                        // No disposal: the leftover plate can sit here but can't be washed, by us or by vanilla.
                        Drop(plate);
                        continue;
                    }

                    bool hasState = Require(plate, out CPreWash state) && state.Sink == sink;
                    if (!hasState)
                    {
                        state = new CPreWash { Sink = sink };
                    }
                    Require(plate, out CItemUndergoingProcess shown);
                    bool active = !paused && (wash.IsAutomatic || actors > 0);
                    if (!active)
                    {
                        if (!hasState)
                        {
                            // Not started yet: like vanilla, nothing on the plate until someone works the sink. Also
                            // clears any progress vanilla tried to start on the leftover's own recipe.
                            Drop(plate);
                            continue;
                        }
                        // Hold: keep the old Actor (no longer acting, so the sink is idle) and show no change.
                        shown.Process = wash.Process;
                        shown.Progress = Mathf.Min(state.Progress, DisplayCap);
                        shown.Appliance = sink;
                        shown.IsAutomatic = wash.IsAutomatic;
                        shown.IsBad = false;
                        shown.CurrentChange = 0f;
                        DisposalRules.SetOrAdd(EntityManager, plate, shown);
                        DisposalRules.SetOrAdd(EntityManager, plate, state);
                        continue;
                    }

                    float rate = 2f * wash.Speed * SpeedModifier(sink, wash.Process) * (wash.IsAutomatic ? 1f : actors);
                    state.Progress = Mathf.Clamp01(state.Progress + dt * rate);
                    if (state.Progress >= 1f && TryOutputScrap(position))
                    {
                        Convert(plate, plateId);
                        continue;
                    }

                    Entity actor = Entity.Null;
                    if (!wash.IsAutomatic)
                    {
                        // Same pick as vanilla: stay with the current actor while they keep acting.
                        actor = hasState && IsActing(sink, shown.Actor) ? shown.Actor : firstActor;
                    }
                    DisposalRules.SetOrAdd(EntityManager, plate, state);
                    DisposalRules.SetOrAdd(EntityManager, plate, new CItemUndergoingProcess
                    {
                        Process = wash.Process,
                        Progress = Mathf.Min(state.Progress, DisplayCap),
                        Actor = actor,
                        Appliance = sink,
                        IsAutomatic = wash.IsAutomatic,
                        CurrentChange = state.Progress >= 1f ? 0f : rate,
                    });
                }
            }
        }

        // Leftover plates that left the sink they were pre-washing in lose their progress, as vanilla does on pickup. This
        // also drops a FinishCarriedProcesses "special finish" (it sets Progress 1 on items picked up at 90%+), which
        // would otherwise let ResolveStatusChanges turn the leftover straight into a clean plate.
        private void ResetMovedPlates()
        {
            if (PreWashing.IsEmpty)
            {
                return;
            }
            using NativeArray<Entity> plates = PreWashing.ToEntityArray(Allocator.Temp);
            foreach (Entity plate in plates)
            {
                Entity sink = EntityManager.GetComponentData<CPreWash>(plate).Sink;
                Entity at = Entity.Null;
                if (Require(plate, out CHeldBy held) && held.Holder != Entity.Null)
                {
                    at = held.Holder;
                }
                else if (Require(plate, out CStoredBy stored))
                {
                    at = stored.Storage;
                }
                if (at != sink || sink == Entity.Null || !AP2Features.IsOn(EntityManager, AP2Features.GarbageDisposal))
                {
                    Drop(plate);
                }
            }
        }

        private void Drop(Entity plate)
        {
            if (Has<CPreWash>(plate))
            {
                EntityManager.RemoveComponent<CPreWash>(plate);
            }
            if (Has<CItemUndergoingProcess>(plate))
            {
                EntityManager.RemoveComponent<CItemUndergoingProcess>(plate);
            }
        }

        // The scraped plate becomes its plain dirty plate right away (the same EntityContext.ChangeItemType that vanilla
        // ApplyItemTypeChanges runs), so the model updates and vanilla washes it from the next frame.
        private void Convert(Entity plate, int plateId)
        {
            Drop(plate);
            new EntityContext(EntityManager).ChangeItemType(plate, plateId, false, 0, false);
            CSoundEvent.Create(EntityManager, SoundEvent.ProcessComplete);
        }

        private bool TryOutputScrap(CPosition sink)
        {
            Entity disposal = DisposalRules.FirstWithRoom(EntityManager, TileManager, sink);
            if (disposal == Entity.Null || DisposalRules.ScrapsId == 0)
            {
                return false;
            }
            EntityContext ctx = new EntityContext(EntityManager);
            Entity scrap = ctx.CreateItem(DisposalRules.ScrapsId);
            DisposalRules.Insert(EntityManager, disposal, scrap);
            return true;
        }

        // Leftover plates the sink holds (CItemHolder) or stores (CItemStored), whichever the sink uses.
        private void CollectLeftovers(Entity sink)
        {
            _leftovers.Clear();
            AddIfLeftover(EntityManager.GetComponentData<CItemHolder>(sink).HeldItem);
            if (EntityManager.HasComponent<CItemStored>(sink))
            {
                foreach (CItemStored entry in EntityManager.GetBuffer<CItemStored>(sink))
                {
                    AddIfLeftover(entry.StoredItem);
                }
            }
        }

        private void AddIfLeftover(Entity item)
        {
            if (DisposalRules.IsLive(EntityManager, item) && Require(item, out CItem data) && _leftoverToPlate.ContainsKey(data.ID)
                && !Has<CChangeItemType>(item))
            {
                _leftovers.Add(item);
            }
        }

        // Interactors working the sink the way ApplyItemProcesses counts them: players in Items mode and automated
        // interactors that aren't transfer-only (grabbers that only move items don't wash).
        private int CountActors(Entity sink, out Entity first)
        {
            first = Entity.Null;
            if (!RequireBuffer(sink, out DynamicBuffer<CBeingActedOnBy> actedOn))
            {
                return 0;
            }
            int count = 0;
            foreach (CBeingActedOnBy by in actedOn)
            {
                if (!Counts(by.Interactor))
                {
                    continue;
                }
                if (first == Entity.Null)
                {
                    first = by.Interactor;
                }
                count++;
            }
            return count;
        }

        private bool IsActing(Entity sink, Entity interactor)
        {
            if (interactor == Entity.Null || !RequireBuffer(sink, out DynamicBuffer<CBeingActedOnBy> actedOn))
            {
                return false;
            }
            foreach (CBeingActedOnBy by in actedOn)
            {
                if (by.Interactor == interactor)
                {
                    return Counts(interactor);
                }
            }
            return false;
        }

        private bool Counts(Entity interactor)
        {
            if (Require(interactor, out CIsInteractor player) && player.Mode != InteractionMode.Items)
            {
                return false;
            }
            return !(Require(interactor, out CAutomatedInteractor automated) && automated.TransferOnly);
        }

        // Appliance speed effects on the sink, as ApplyItemProcesses applies them to the wash.
        private float SpeedModifier(Entity sink, int process)
        {
            float speed = 1f;
            if (!Has<CAffectedBy.Marker>(sink) || !RequireBuffer(sink, out DynamicBuffer<CAffectedBy> affectedBy))
            {
                return speed;
            }
            foreach (CAffectedBy by in affectedBy)
            {
                if (Require(by.Entity, out CAppliesEffect effect) && effect.IsActive && Require(by.Entity, out CApplianceSpeedModifier modifier)
                    && (modifier.AffectsAllProcesses || modifier.Process == process))
                {
                    speed *= 1f + modifier.Speed;
                }
            }
            return speed;
        }

        // Every sink except the dishwasher: any appliance that can wash a plain dirty plate.
        private bool IsPreWashSink(int applianceId)
        {
            if (!_isSink.TryGetValue(applianceId, out bool isSink))
            {
                isSink = applianceId != ApplianceReferences.DishWasher
                    && Data.ProcessesView.GetRelevantProcess(ItemReferences.PlateDirty, applianceId, out ApplianceProcessPair wash)
                    && !wash.IsBad;
                _isSink[applianceId] = isSink;
            }
            return isSink;
        }

        // Leftover plates are the ExtendedDirtItem of a plain dirt item (SpawnTableDirt swaps the plain one for it), so
        // each leftover maps back to that plain item. DisposesTo (what a bin hands back) and the plain dirty plate are
        // fallbacks. Never maps a leftover to itself.
        private void EnsureLeftoverMap()
        {
            if (_leftoverToPlate != null)
            {
                return;
            }
            _leftoverToPlate = new Dictionary<int, int>();
            foreach (Item item in Data.Get<Item>())
            {
                Item leftover = item.ExtendedDirtItem;
                if (leftover != null && leftover.ID != item.ID && !_leftoverToPlate.ContainsKey(leftover.ID))
                {
                    _leftoverToPlate[leftover.ID] = item.ID;
                }
            }
            foreach (int id in new[] { ItemReferences.PlateDirtywithfood, ItemReferences.PlateDirtywithBone })
            {
                if (!_leftoverToPlate.ContainsKey(id) && Data.TryGet(id, out Item leftover))
                {
                    _leftoverToPlate[id] = leftover.DisposesTo != null && leftover.DisposesTo.ID != id ? leftover.DisposesTo.ID : ItemReferences.PlateDirty;
                }
            }
            // A plain plate is never a leftover. If some item's ExtendedDirtItem is a plain dirt item (e.g. a clean plate
            // whose ExtendedDirtItem is the plain dirty plate), that plain item would otherwise be pre-washed too: mapped
            // to something the sink can't wash, so it got dropped every frame and never washed, even right after a
            // pre-wash had turned a leftover into it. Drop every key that is also some leftover's plain item, and the
            // plain dirty plate itself.
            HashSet<int> plain = new HashSet<int>(_leftoverToPlate.Values) { ItemReferences.PlateDirty };
            foreach (int id in plain)
            {
                if (_leftoverToPlate.ContainsKey(id))
                {
                    Debug.Log($"[AP2] Pre-wash: {Name(id)} is a plain item, not a leftover");
                    _leftoverToPlate.Remove(id);
                }
            }
            // A leftover mapped to a clean item (its source was the clean plate) becomes that item's dirty version.
            foreach (int id in new List<int>(_leftoverToPlate.Keys))
            {
                if (Data.TryGet(_leftoverToPlate[id], out Item target) && target.DirtiesTo != null && target.DirtiesTo.ID != id)
                {
                    _leftoverToPlate[id] = target.DirtiesTo.ID;
                }
            }
            foreach (KeyValuePair<int, int> pair in _leftoverToPlate)
            {
                Debug.Log($"[AP2] Pre-wash: {Name(pair.Key)} -> {Name(pair.Value)}");
            }
        }

        private string Name(int id) => Data.TryGet(id, out Item item) ? item.name : id.ToString();
    }
}
