using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AdvancedRestaurantMechanics.BookingDesk;
using AdvancedRestaurantMechanics.OrderDisplay;
using AdvancedRestaurantMechanics.TimeMachine;
using Kitchen;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace AdvancedRestaurantMechanics.Testing
{
    // Test hooks for MechChef's `call` command. Inert unless called. Report reads the GameObject side (what the views
    // decoded from the ArmSync / Order Display wire strings), which on a client is all there is.
    public static class ARMTest
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

        private static EntityManager Em => World.DefaultGameObjectInjectionWorld.EntityManager;

        public static string SetMoney(int amount)
        {
            using EntityQuery q = Em.CreateEntityQuery(ComponentType.ReadWrite<SMoney>());
            if (q.CalculateEntityCount() != 1)
            {
                return "no money singleton";
            }
            q.SetSingleton(new SMoney { Amount = amount });
            return $"money {amount}";
        }

        // Switches every AI Booking Desk off or on on the host, as the hold-Act toggle does (CAIBookingDeskOff).
        public static string SetDesksOff(bool off)
        {
            EntityManager em = Em;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CAIBookingDesk>());
            using NativeArray<Entity> desks = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in desks)
            {
                if (off && !em.HasComponent<CAIBookingDeskOff>(e))
                {
                    em.AddComponent<CAIBookingDeskOff>(e);
                }
                else if (!off && em.HasComponent<CAIBookingDeskOff>(e))
                {
                    em.RemoveComponent<CAIBookingDeskOff>(e);
                }
            }
            return $"{desks.Length} desks off={off}";
        }

        public static Dictionary<string, object> Report()
        {
            var r = new Dictionary<string, object>();

            TimeMachineView[] machines = Object.FindObjectsOfType<TimeMachineView>();
            r["Machines"] = machines.Length;
            r["MachineClosed"] = machines.Count(m => Get<bool>(m, "_closed"));
            r["MachineFee"] = machines.Length > 0 ? Get<int>(machines[0], "_fee") : -1;
            r["MachineLabel"] = machines.Length > 0 && machines[0].Label != null ? LabelText(machines[0].Label) : "";
            r["MachineGlowOn"] = machines.Count(m => Get<bool>(m, "_glowOn"));

            AIBookingDeskLights[] lights = Object.FindObjectsOfType<AIBookingDeskLights>();
            r["DeskLights"] = lights.Length;
            r["DesksOff"] = lights.Count(l => Get<bool?>(l, "_off") == true);
            r["DesksOn"] = lights.Count(l => Get<bool?>(l, "_off") == false);

            CustomerShade[] shades = Object.FindObjectsOfType<CustomerShade>();
            r["ShadedCustomers"] = shades.Count(s => Get<bool>(s, "_shaded"));

            OrderDisplayHudView[] huds = Object.FindObjectsOfType<OrderDisplayHudView>();
            r["OrderHuds"] = huds.Length;
            r["OrderHudVisible"] = huds.Any(h => Get<bool>(h, "_visible"));
            r["OrderHudEntries"] = huds.Length > 0 ? (Get<string[]>(huds[0], "_keys")?.Length ?? 0) : 0;
            r["OrderHudWire"] = huds.Length > 0 ? (Get<string>(huds[0], "_lastText") ?? "") : "";
            r["ScreenCount"] = GetStatic<int>(typeof(OrderDisplayScreen), "_count");
            r["ScreenName"] = GetStatic<string>(typeof(OrderDisplayScreen), "_name") ?? "";
            r["ScreenHasIcon"] = GetStatic<Sprite>(typeof(OrderDisplayScreen), "_sprite") != null;
            r["Screens"] = (GetStatic<List<OrderDisplayScreen>>(typeof(OrderDisplayScreen), "Live") ?? new List<OrderDisplayScreen>()).Count;
            return r;
        }

        private static T Get<T>(object o, string field)
        {
            object v = o.GetType().GetField(field, Any)?.GetValue(o);
            return v is T t ? t : default;
        }

        private static T GetStatic<T>(System.Type type, string field)
        {
            object v = type.GetField(field, Any)?.GetValue(null);
            return v is T t ? t : default;
        }

        private static string LabelText(Component label)
        {
            PropertyInfo text = label.GetType().GetProperty("text");
            return text?.GetValue(label) as string ?? "";
        }
    }
}
