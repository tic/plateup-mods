using System;
using System.Collections.Generic;
using Controllers;
using Kitchen;
using KitchenData;
using KitchenMods;
using MessagePack;
using ModCommon;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace AdvancedRestaurantMechanics.BookingDesk
{
    // On an AI Booking Desk that has been switched off. Absent = on (the default). Saved with the desk, so it survives
    // days and save/reload.
    public struct CAIBookingDeskOff : IComponentData, IModComponent
    {
    }

    // Hold Act (HoldSeconds) on an AI Booking Desk toggles it on/off, in prep and during service. In prep, tap Act stays
    // the vanilla rotation; during service a tap does nothing (vanilla does nothing there either, see below).
    //
    // Same pattern as AutomationPhase2's GrabberHoldAct, reimplemented here so ARM doesn't depend on AP2. In prep the
    // player is in InteractionMode.Appliances, where vanilla RotateAppliances rotates on the Act press; during service
    // they're in InteractionMode.Items. AllowAnyMode lets this system see both. It runs first
    // (HighPriorityInteractionGroup) and claims every Act attempt on the desk (press and held frames). A press whose Act
    // is still down (CInputData) after HoldSeconds toggles; one released earlier is settled as a tap, which rotates
    // exactly like RotateAppliances in prep and is a no-op in service (RotateAppliance checks SIsNightTime). Looking away
    // mid-hold stops the hold from toggling (held frames on another target don't advance it); the release then settles it
    // as a tap.
    //
    // Service tap: the desk's only ECS property is CAIBookingDesk (the vanilla booking desk's CBookingDesk /
    // CTakesDuration interaction is not copied; only its prefab model is cloned), so no vanilla Items-mode system acts
    // on it and there's nothing to double-trigger. Runs on the host from each player's networked CInputData /
    // CAttemptingInteraction, so it works for every player and device.
    [UpdateInGroup(typeof(HighPriorityInteractionGroup))]
    public class ToggleAIBookingDesk : InteractionSystem, IModSystem
    {
        public const float HoldSeconds = 0.4f;

        private struct Pending
        {
            public Entity Target;
            public float Start;
            public bool Fired;
        }

        private readonly Dictionary<Entity, Pending> _pending = new Dictionary<Entity, Pending>();

        protected override bool AllowAnyMode => true;

        protected override bool RequirePress => false;

        protected override bool IsPossible(ref InteractionData data) =>
            ARMFeatures.IsOn(EntityManager, ARMFeatures.AIBookingDesk)
            && Has<CAIBookingDesk>(data.Target) && !Has<CApplianceGhost>(data.Target) && !Has<CApplianceBlueprint>(data.Target);

        protected override void Perform(ref InteractionData data)
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (!data.Attempt.IsHeld)
            {
                Settle(data.Interactor);
                _pending[data.Interactor] = new Pending { Target = data.Target, Start = now };
                return;
            }
            if (!_pending.TryGetValue(data.Interactor, out Pending p) || p.Fired || p.Target != data.Target || now - p.Start < HoldSeconds)
            {
                return;
            }
            p.Fired = true;
            _pending[data.Interactor] = p;
            Toggle(data.Target);
        }

        // Before this frame's interactions: a pending press whose Act is no longer down has ended.
        protected override bool BeforeRun()
        {
            if (_pending.Count == 0)
            {
                return true;
            }
            List<Entity> done = null;
            foreach (KeyValuePair<Entity, Pending> kv in _pending)
            {
                if (EntityManager.Exists(kv.Key) && Require(kv.Key, out CInputData input)
                    && (input.State.InteractAction == ButtonState.Pressed || input.State.InteractAction == ButtonState.Held))
                {
                    continue;
                }
                (done ??= new List<Entity>()).Add(kv.Key);
            }
            if (done != null)
            {
                foreach (Entity player in done)
                {
                    Settle(player);
                }
            }
            return true;
        }

        private void Settle(Entity player)
        {
            if (_pending.TryGetValue(player, out Pending p))
            {
                _pending.Remove(player);
                if (!p.Fired)
                {
                    RotateAppliance(p.Target);
                }
            }
        }

        private void Toggle(Entity desk)
        {
            bool turningOn = Has<CAIBookingDeskOff>(desk);
            if (turningOn)
            {
                EntityManager.RemoveComponent<CAIBookingDeskOff>(desk);
            }
            else
            {
                EntityManager.AddComponent<CAIBookingDeskOff>(desk);
            }
            CSoundEvent.Create(EntityManager, turningOn ? SoundEvent.ProcessComplete : SoundEvent.PlayerItemDrop);
            Debug.Log($"[ARM] AI Booking Desk switched {(turningOn ? "on" : "off")}");
        }

        // Same checks and result as vanilla RotateAppliances.Perform.
        private void RotateAppliance(Entity e)
        {
            if (!EntityManager.Exists(e) || !Has<SIsNightTime>() || !Require(e, out CPosition pos)
                || Has<CMustHaveWall>(e) || Has<CFixedRotation>(e) || !Has<CAppliance>(e))
            {
                return;
            }
            EntityManager.SetComponentData(e, new CPosition
            {
                Position = pos.Position,
                Rotation = math.mul(quaternion.RotateY((float)Math.PI / 2f), pos.Rotation),
            });
        }
    }

    // Sends each AI Booking Desk view its on/off state, so every client lights or darkens the robot's eyes.
    public class SendAIBookingDeskState : IncrementalViewSystemBase<AIBookingDeskStateViewData>, IModSystem
    {
        private EntityQuery Desks;

        protected override void Initialise()
        {
            base.Initialise();
            Desks = GetEntityQuery(ComponentType.ReadOnly<CAIBookingDesk>(), ComponentType.ReadOnly<CLinkedView>());
        }

        protected override void OnUpdate()
        {
            using NativeArray<Entity> desks = Desks.ToEntityArray(Allocator.Temp);
            foreach (Entity e in desks)
            {
                SendUpdate(EntityManager.GetComponentData<CLinkedView>(e).Identifier,
                    new AIBookingDeskStateViewData { Off = Has<CAIBookingDeskOff>(e) });
            }
        }
    }

    [MessagePackObject(false)]
    public struct AIBookingDeskStateViewData : ISpecificViewData, IViewData.ICheckForChanges<AIBookingDeskStateViewData>
    {
        [Key(0)]
        public bool Off;

        public IUpdatableObject GetRelevantSubview(IObjectView view)
        {
            GameObject go = view?.GameObject;
            if (go == null)
            {
                return null;
            }
            AIBookingDeskLights lights = go.GetComponent<AIBookingDeskLights>();
            return lights != null ? lights : go.AddComponent<AIBookingDeskLights>();
        }

        public bool IsChangedFrom(AIBookingDeskStateViewData check) => Off != check.Off;
    }

    // Client-side: on = blue eyes and red antenna ball (as built); off = both dark grey.
    public class AIBookingDeskLights : MonoBehaviour, IUpdatableObject
    {
        private static readonly string[] Lit = { "EyeL", "EyeR", "AntennaTip" };

        private readonly List<(Renderer Renderer, Material On)> _lights = new List<(Renderer, Material)>();
        private Material _offMaterial;

        public void UpdateData(IViewData data)
        {
            if (!(data is AIBookingDeskStateViewData state))
            {
                return;
            }
            if (_offMaterial == null)
            {
                _offMaterial = ModUtil.FindMaterial("Plastic - Dark Grey", "Plastic - Black");
                foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
                {
                    if (Array.IndexOf(Lit, r.gameObject.name) >= 0)
                    {
                        _lights.Add((r, r.sharedMaterial));
                    }
                }
            }
            foreach ((Renderer r, Material on) in _lights)
            {
                if (r != null)
                {
                    r.sharedMaterial = state.Off && _offMaterial != null ? _offMaterial : on;
                }
            }
        }
    }
}
