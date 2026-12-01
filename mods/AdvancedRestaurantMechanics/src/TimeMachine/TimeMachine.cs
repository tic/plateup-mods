using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenLib.Customs;
using KitchenLib.References;
using KitchenLib.Utils;
using KitchenMods;
using ModCommon;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace AdvancedRestaurantMechanics.TimeMachine
{
    // Running is set while the microwave is closed and the 10 second countdown (CTakesDuration) is going.
    public struct CTimeMachine : IApplianceProperty, IAttachableProperty, IComponentData, IModComponent
    {
        public bool Running;
    }

    public class TimeMachineAppliance : CustomAppliance
    {
        public const float RewindSeconds = 10f;

        public override string UniqueNameID => "TimeMachine";

        // Burn-style countdown bar. No ShowWhenEmpty, so it is hidden while idle (locked, Remaining == Total).
        public static CDisplayDuration Display => new CDisplayDuration { Process = ProcessReferences.SteepTea, IsBad = true, ShowWhenEmpty = false };

        public override List<(Locale, ApplianceInfo)> InfoList => new List<(Locale, ApplianceInfo)>
        {
            (Locale.English, LocalisationBuilder.NewBuilder<ApplianceInfo>()
                .SetName("Time Machine")
                .SetDescription("Restarts the day")
                .SetSections(new List<Appliance.Section>
                {
                    new Appliance.Section
                    {
                        Title = "Rewind",
                        Description = "Interact during service to restart the day after 10 seconds. Interact again to cancel",
                    },
                    new Appliance.Section
                    {
                        Title = "Rising Cost",
                        Description = $"Costs {TimeMachineLedger.FeeStep}, +{TimeMachineLedger.FeeStep} each use",
                    },
                })
                .SetTags(new List<string>())),
        };

        public override List<IApplianceProperty> Properties => new List<IApplianceProperty>
        {
            new CTimeMachine(),
            // IsLocked keeps vanilla's UpdateTakesDuration from starting the countdown on its own; LockTimeMachine
            // keeps it locked unless Running. Process 0 isn't a real process, so the bar would show the "$split$"
            // placeholder icon (a ">" chevron). IsBad gives vanilla's burn style (yellow-to-red flashing bar with the
            // warning icon); SteepTea is the vanilla process whose Icon is <sprite name="clock">, so the bar shows a
            // clock instead of Cook's flame.
            new CTakesDuration { Total = RewindSeconds, Remaining = RewindSeconds, Active = false, Manual = false, IsLocked = true },
            Display,
        };

        // Vanilla Teleporter (not in KitchenLib's ApplianceReferences under a stable name).
        public const int TeleporterId = 459840623;

        // Like the Teleporter, never in the shop: only the Research Desk makes it, from a Teleporter blueprint.
        public override bool IsPurchasable => false;
        public override PriceTier PriceTier => PriceTier.ExtremelyExpensive;
        public override int PurchaseCostOverride => 1000;
        public override RarityTier RarityTier => RarityTier.Rare;
        public override ShoppingTags ShoppingTags => ShoppingTags.Misc;

        public override void AttachDependentProperties(GameData gameData, GameDataObject gameDataObject)
        {
            if (Prefab == null)
            {
                Prefab = TimeMachineModel.Build(gameData);
            }
            base.AttachDependentProperties(gameData, gameDataObject);
            // Research cycle with the vanilla Teleporter: the Research Desk can turn either blueprint into the other
            // (Appliance.Upgrades; ImproveBlueprintAfterDuration picks a random entry). Linked after the base call,
            // which may set this object's Upgrades.
            if (gameDataObject is Appliance self && gameData.TryGet(TeleporterId, out Appliance teleporter))
            {
                if (!teleporter.Upgrades.Contains(self))
                {
                    teleporter.Upgrades.Add(self);
                }
                if (!self.Upgrades.Contains(teleporter))
                {
                    self.Upgrades.Add(teleporter);
                }
            }
        }
    }

    // Interact during service. While idle (microwave open) this closes it and starts the countdown, if the restaurant
    // can pay the fee. While running it cancels: the microwave opens again and nothing happens.
    //
    // The money check is in Perform, not IsPossible: vanilla only highlights an appliance (and only lets Act reach it)
    // when some interaction's IsPossible is true, so gating on money made an unaffordable machine look dead - no
    // highlight, no reaction. A rejected press is logged with its reason.
    public class UseTimeMachine : InteractionSystem, IModSystem
    {
        protected override bool IsPossible(ref InteractionData data)
        {
            if (!Has<CTimeMachine>(data.Target))
            {
                return false;
            }
            string reason = null;
            if (!Has<CTakesDuration>(data.Target))
            {
                reason = "missing CTakesDuration (old save entity; FixStaleTimeMachines should add it)";
            }
            else if (!(Has<SIsDayTime>() || Has<SPracticeMode>()))
            {
                reason = "only usable during service or practice";
            }
            else if (!ARMFeatures.IsOn(EntityManager, ARMFeatures.TimeMachine))
            {
                reason = "the Time Machine feature is off for this run";
            }
            if (reason != null && data.ShouldAct)
            {
                Debug.Log($"[ARM] Time Machine Act ignored: {reason}");
            }
            return reason == null;
        }

        protected override void Perform(ref InteractionData data)
        {
            CTimeMachine machine = EntityManager.GetComponentData<CTimeMachine>(data.Target);
            CTakesDuration duration = EntityManager.GetComponentData<CTakesDuration>(data.Target);
            // Practice mode is a dry run: no rewind and no fee, so no money check.
            if (!machine.Running && !Has<SPracticeMode>() && ARMFeatures.TryGetLock(EntityManager, out SARMFeatures lockData))
            {
                int fee = TimeMachineLedger.NextFee(lockData.RunId);
                int have = Require(out SMoney money) ? money.Amount : 0;
                if (have < fee)
                {
                    Debug.Log($"[ARM] Time Machine Act ignored: the next use costs {fee}, the restaurant has {have}");
                    return;
                }
            }
            machine.Running = !machine.Running;
            duration.Total = TimeMachineAppliance.RewindSeconds;
            duration.Remaining = TimeMachineAppliance.RewindSeconds;
            duration.Active = machine.Running;
            duration.IsLocked = !machine.Running;
            duration.Manual = false;
            EntityManager.SetComponentData(data.Target, machine);
            EntityManager.SetComponentData(data.Target, duration);
        }
    }

    // When the countdown finishes, re-check that a rewind is still allowed and affordable, record the use and the unpaid
    // fee in the ledger and restart the day (the same CRestartDayEvent DevTools uses). The fee is charged after the
    // reload by ChargeTimeMachineFee. A countdown still going when the day ends is cancelled. In practice mode a finished
    // countdown just resets: no rewind, no fee.
    //
    // Vanilla UpdateTakesDuration restarts (Active = true, Remaining = Total) every unlocked CTakesDuration each frame,
    // so the countdown is held with IsLocked instead of Active. DisableDurationLock clears IsLocked at the start of the
    // DurationLocks group every frame, so this system runs inside that group and locks the duration unless Running.
    // Completion is handled here too, so a finished countdown is seen (and the lock re-applied) before vanilla can
    // restart it.
    [UpdateInGroup(typeof(DurationLocks))]
    public class CompleteTimeMachine : GameSystemBase, IModSystem
    {
        private EntityQuery Machines;

        protected override void Initialise()
        {
            base.Initialise();
            Machines = GetEntityQuery(ComponentType.ReadWrite<CTimeMachine>(), ComponentType.ReadWrite<CTakesDuration>());
        }

        protected override void OnUpdate()
        {
            using NativeArray<Entity> machines = Machines.ToEntityArray(Allocator.Temp);
            foreach (Entity e in machines)
            {
                CTimeMachine machine = EntityManager.GetComponentData<CTimeMachine>(e);
                CTakesDuration duration = EntityManager.GetComponentData<CTakesDuration>(e);
                if (!machine.Running)
                {
                    Lock(e, duration);
                    continue;
                }
                bool practice = Has<SPracticeMode>();
                bool allowed = (Has<SIsDayTime>() || practice) && ModUtil.IsPlaced(EntityManager, e)
                    && ARMFeatures.TryGetLock(EntityManager, out SARMFeatures lockData)
                    && FeatureSet.IsOn(lockData.Bits, ARMFeatures.TimeMachine);
                if (allowed && duration.Remaining > 0f)
                {
                    continue;
                }

                machine.Running = false;
                EntityManager.SetComponentData(e, machine);
                Lock(e, duration);
                if (allowed && !practice)
                {
                    Rewind();
                    return;
                }
            }
        }

        private void Lock(Entity e, CTakesDuration duration)
        {
            duration.IsLocked = true;
            duration.Active = false;
            duration.Remaining = duration.Total;
            duration.CurrentChange = 0f;
            EntityManager.SetComponentData(e, duration);
        }

        private void Rewind()
        {
            ARMFeatures.TryGetLock(EntityManager, out SARMFeatures lockData);
            int fee = TimeMachineLedger.NextFee(lockData.RunId);
            if (!Require(out SMoney money) || money.Amount < fee)
            {
                Debug.Log($"[ARM] Time Machine finished but the restaurant can't pay {fee}; nothing happens");
                return;
            }
            TimeMachineLedger.RecordUse(lockData.RunId, fee);
            EntityManager.CreateEntity(typeof(CRestartDayEvent), typeof(CDoNotPersist));
            Debug.Log($"[ARM] Time Machine used; restarting the day, fee {fee} due after the reload");
        }
    }

    // Appliance entities keep the components they were created with, so a Time Machine saved by an older build can lack
    // the countdown components. Add any that are missing, in the current idle state.
    public class FixStaleTimeMachines : GameSystemBase, IModSystem
    {
        private EntityQuery Machines;
        private bool _checkedProcess;

        protected override void Initialise()
        {
            base.Initialise();
            Machines = GetEntityQuery(ComponentType.ReadWrite<CTimeMachine>());
        }

        protected override void OnUpdate()
        {
            if (!_checkedProcess)
            {
                _checkedProcess = true;
                if (GameData.Main.TryGet<Process>(TimeMachineAppliance.Display.Process, out Process process))
                {
                    if (process.Icon == null || !process.Icon.Contains("clock"))
                    {
                        Debug.LogWarning($"[ARM] Time Machine bar process icon is '{process.Icon}', not the clock sprite");
                    }
                    if (process.DrawBadProcessAsMinor)
                    {
                        Debug.LogWarning("[ARM] Time Machine bar process draws bad progress as minor; no warning icon");
                    }
                }
                else
                {
                    Debug.LogWarning("[ARM] Time Machine bar process not found in game data");
                }
            }
            using NativeArray<Entity> machines = Machines.ToEntityArray(Allocator.Temp);
            foreach (Entity e in machines)
            {
                if (Has<CTakesDuration>(e))
                {
                    // Older builds used a shorter countdown; bring idle entities to the current length.
                    CTakesDuration duration = EntityManager.GetComponentData<CTakesDuration>(e);
                    if (duration.Total != TimeMachineAppliance.RewindSeconds && !EntityManager.GetComponentData<CTimeMachine>(e).Running)
                    {
                        duration.Total = TimeMachineAppliance.RewindSeconds;
                        duration.Remaining = TimeMachineAppliance.RewindSeconds;
                        EntityManager.SetComponentData(e, duration);
                        Debug.Log("[ARM] Time Machine: updated an old entity's countdown length");
                    }
                }
                if (!Has<CTakesDuration>(e))
                {
                    EntityManager.AddComponentData(e, new CTakesDuration
                    {
                        Total = TimeMachineAppliance.RewindSeconds,
                        Remaining = TimeMachineAppliance.RewindSeconds,
                        IsLocked = true,
                    });
                    EntityManager.SetComponentData(e, new CTimeMachine { Running = false });
                    Debug.Log("[ARM] Time Machine: added missing CTakesDuration to an old entity");
                }
                // Entities saved by older builds can have a CDisplayDuration with Process 0 (the "$split$" chevron) or
                // without IsBad; bring them to the current display.
                CDisplayDuration want = TimeMachineAppliance.Display;
                if (!Has<CDisplayDuration>(e))
                {
                    EntityManager.AddComponentData(e, want);
                    Debug.Log("[ARM] Time Machine: added missing CDisplayDuration to an old entity");
                }
                else
                {
                    CDisplayDuration have = EntityManager.GetComponentData<CDisplayDuration>(e);
                    if (have.Process != want.Process || have.IsBad != want.IsBad || have.ShowWhenEmpty != want.ShowWhenEmpty)
                    {
                        EntityManager.SetComponentData(e, want);
                        Debug.Log("[ARM] Time Machine: updated an old entity's CDisplayDuration");
                    }
                }
            }
        }
    }

    // Charges the unpaid Time Machine fee once the restaurant has been loaded again. Only after a load, so the fee is
    // never taken from the world that is about to be thrown away.
    public class ChargeTimeMachineFee : GameSystemBase, IModSystem
    {
        private bool _loaded;

        public override void AfterLoading(SaveSystemType system_type)
        {
            base.AfterLoading(system_type);
            _loaded = true;
        }

        protected override void OnUpdate()
        {
            if (!_loaded || !Has<SKitchenMarker>() || !ARMFeatures.TryGetLock(EntityManager, out SARMFeatures lockData)
                || !Require(out SMoney money))
            {
                return;
            }
            _loaded = false;
            int fee = TimeMachineLedger.PendingFee(lockData.RunId);
            if (fee <= 0)
            {
                return;
            }
            // The check at use time was against the money held then; after the reload the restaurant has its
            // start-of-day money, which can be lower. Never go below zero.
            int charged = Mathf.Min(fee, money.Amount);
            Set(new SMoney { Amount = money.Amount - charged });
            TimeMachineLedger.ClearPending(lockData.RunId);
            Debug.Log($"[ARM] Charged Time Machine fee {charged} (due {fee})");
        }
    }
}
