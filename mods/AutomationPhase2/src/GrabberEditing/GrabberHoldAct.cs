using System;
using System.Collections.Generic;
using Controllers;
using Kitchen;
using KitchenMods;
using Unity.Entities;
using Unity.Mathematics;

namespace AutomationPhase2.GrabberEditing
{
    // Grabber editing in prep is on hold-Act; tap-Act stays the vanilla appliance rotation.
    //
    // In prep players are in InteractionMode.Appliances, where vanilla RotateAppliances rotates the targeted appliance
    // on an Act press. This system runs first (HighPriorityInteractionGroup) and claims every Act attempt (press and
    // held frames) on an editable grabber, so vanilla doesn't rotate on press. Then:
    //   - Act held for HoldSeconds: edit the grabber (smart grabber: open the picker; rotating grabber: cycle its output
    //     Left -> Up -> Right, like InteractRotatePush in practice mode).
    //   - Act released before that: rotate the appliance here, exactly as RotateAppliances would have.
    // Everything runs on the host from each player's networked CInputData / CAttemptingInteraction, so it works for every
    // player (local or online) and every device, with no new input action to sync. See docs/GAME_INTERNALS.md.
    [UpdateInGroup(typeof(HighPriorityInteractionGroup))]
    public class GrabberHoldAct : InteractionSystem, IModSystem
    {
        public const float HoldSeconds = 0.4f;

        private struct Pending
        {
            public Entity Target;
            public float Start;
            public bool Fired;
        }

        private readonly Dictionary<Entity, Pending> _pending = new Dictionary<Entity, Pending>();

        protected override InteractionMode RequiredMode => InteractionMode.Appliances;

        // Run on held frames too, not only the press.
        protected override bool RequirePress => false;

        protected override bool IsPossible(ref InteractionData data)
        {
            if (!Has<SIsNightTime>() || Has<CApplianceGhost>(data.Target) || Has<CApplianceBlueprint>(data.Target))
            {
                return false;
            }
            return IsSmartEditable(data.Target) || IsRotatingEditable(data.Target);
        }

        protected override void Perform(ref InteractionData data)
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (!data.Attempt.IsHeld)
            {
                // A fresh press. An earlier unfinished press on another grabber is settled first (as a tap).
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
            Edit(data.Interactor, data.Target);
        }

        // Runs every frame before the interaction pass: a pending press whose Act is no longer down was a tap.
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

        private bool IsSmartEditable(Entity e) =>
            AP2Features.IsOn(EntityManager, AP2Features.SmartGrabberPicker)
            && Require(e, out CConveyPushItems push) && push.GrabSpecificType;

        private bool IsRotatingEditable(Entity e) =>
            AP2Features.IsOn(EntityManager, AP2Features.GrabberEditing)
            && Require(e, out CConveyPushRotatable rot) && rot.Target != Orientation.Null;

        private void Edit(Entity player, Entity grabber)
        {
            if (IsSmartEditable(grabber))
            {
                OpenPicker(player, grabber);
            }
            else if (IsRotatingEditable(grabber))
            {
                CycleOutput(grabber);
            }
        }

        private void CycleOutput(Entity grabber)
        {
            CConveyPushRotatable rot = EntityManager.GetComponentData<CConveyPushRotatable>(grabber);
            rot.Target = rot.Target.RotateCW();
            if (rot.Target == Orientation.Down)
            {
                rot.Target = Orientation.Left;
            }
            EntityManager.SetComponentData(grabber, rot);
        }

        // Ignored while another player's picker is open (until PickerState.Timeout).
        private void OpenPicker(Entity player, Entity grabber)
        {
            if (!Require(player, out CPlayer cPlayer))
            {
                return;
            }
            float now = UnityEngine.Time.realtimeSinceStartup;
            SSmartGrabberPicker state = PickerState.Get(EntityManager);
            if (state.Player != 0 && now - state.OpenedAt <= PickerState.Timeout)
            {
                return;
            }
            PickerState.Set(EntityManager, new SSmartGrabberPicker
            {
                Session = state.Session + 1,
                Player = cPlayer.ID,
                Grabber = grabber,
                OpenedAt = now,
            });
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
}
