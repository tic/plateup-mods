using System.Collections.Generic;
using Kitchen;
using KitchenData;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Lobby
{
    // Test hooks for the HQ lobby (the harness's "call RollingRivals.Lobby.LobbyTestHooks.LobbyReport" and "SelectorViews"), host side: every
    // place a scenario needs (zones, pedestals, paint stations, table places) and the state it checks, read from the live
    // entities, not from what the lobby meant to build.
    public static class LobbyTestHooks
    {
        public sealed class Point
        {
            public float x;
            public float z;
        }

        public sealed class TruckReport
        {
            public int index;
            public int hue;
            public int members;
            public int playerA;
            public int playerB;
            public int dish;
            public float fill;
            public Point zone;
            // Two standing spots inside the zone, a tile apart.
            public Point standA;
            public Point standB;
            public float zoneMinX;
            public float zoneMaxX;
            public float zoneMinZ;
            public float zoneMaxZ;
            public Point pedestal;
            public int pedestalDish;
            public int pedestalTruckTag;
            public Point paint;
        }

        public sealed class SlotReport
        {
            public int dish;
            public string name;
            public Point at;
            public bool holdsItsCard;
        }

        public sealed class SignReport
        {
            public string kind;
            public string text;
            public bool interactive;
        }

        public sealed class Report
        {
            public bool built;
            public bool disabled;
            public bool launched;
            public float progress;
            public string status;
            public int cards;
            public int cardsHome;
            public int cardsHeld;
            public int cardsOnPedestals;
            public List<TruckReport> trucks = new List<TruckReport>();
            public List<SlotReport> slots = new List<SlotReport>();
            public List<SignReport> signs = new List<SignReport>();
        }

        public static Report LobbyReport()
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            var r = new Report();
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SRrLobby>()))
            {
                if (q.CalculateEntityCount() != 1)
                {
                    return r;
                }
                SRrLobby lobby = q.GetSingleton<SRrLobby>();
                r.built = true;
                r.disabled = lobby.Disabled;
                r.launched = lobby.Launched;
                r.progress = lobby.Progress;
                r.status = lobby.Status.ToString();
            }
            var pedestals = new Dictionary<int, Entity>();
            var paints = new Dictionary<int, Entity>();
            foreach (Entity e in All(em, ComponentType.ReadOnly<CRrTruckPedestal>()))
            {
                pedestals[em.GetComponentData<CRrTruckPedestal>(e).Truck] = e;
            }
            foreach (Entity e in All(em, ComponentType.ReadOnly<CRrPaintStation>()))
            {
                paints[em.GetComponentData<CRrPaintStation>(e).Truck] = e;
            }
            foreach (Entity e in All(em, ComponentType.ReadOnly<CRrParkedTruck>(), ComponentType.ReadOnly<CGroupSelector>()))
            {
                CRrParkedTruck t = em.GetComponentData<CRrParkedTruck>(e);
                CGroupSelector g = em.GetComponentData<CGroupSelector>(e);
                Bounds b = g.Bounds;
                var report = new TruckReport
                {
                    index = t.Index,
                    hue = t.Hue,
                    members = t.Members,
                    playerA = t.PlayerA,
                    playerB = t.PlayerB,
                    dish = t.Dish,
                    fill = g.Progress,
                    zone = new Point { x = b.center.x, z = b.center.z },
                    standA = new Point { x = b.center.x, z = b.center.z - 0.6f },
                    standB = new Point { x = b.center.x, z = b.center.z + 0.6f },
                    zoneMinX = b.min.x,
                    zoneMaxX = b.max.x,
                    zoneMinZ = b.min.z,
                    zoneMaxZ = b.max.z,
                };
                if (pedestals.TryGetValue(t.Index, out Entity p))
                {
                    report.pedestal = At(em, p);
                    Entity card = em.GetComponentData<CItemHolder>(p).HeldItem;
                    report.pedestalDish = card != Entity.Null && em.HasComponent<CDishChoice>(card) ? em.GetComponentData<CDishChoice>(card).Dish : 0;
                    report.pedestalTruckTag = card != Entity.Null && em.HasComponent<CRrCardOnTruck>(card) ? em.GetComponentData<CRrCardOnTruck>(card).Truck : -1;
                }
                if (paints.TryGetValue(t.Index, out Entity s))
                {
                    report.paint = At(em, s);
                }
                r.trucks.Add(report);
            }
            r.trucks.Sort((a, b) => a.index.CompareTo(b.index));
            foreach (Entity e in All(em, ComponentType.ReadOnly<CRrRecipeSlot>()))
            {
                Entity held = em.HasComponent<CItemHolder>(e) ? em.GetComponentData<CItemHolder>(e).HeldItem : Entity.Null;
                int dish = em.GetComponentData<CRrRecipeSlot>(e).Dish;
                r.slots.Add(new SlotReport
                {
                    dish = dish,
                    name = GameData.Main.TryGet(dish, out Dish d) ? d.Name : "",
                    at = At(em, e),
                    holdsItsCard = held != Entity.Null && em.HasComponent<CHome>(held) && em.GetComponentData<CHome>(held).Holder == e,
                });
            }
            r.slots.Sort((a, b) => a.at.z != b.at.z ? a.at.z.CompareTo(b.at.z) : b.at.x.CompareTo(a.at.x));
            foreach (Entity card in All(em, ComponentType.ReadOnly<CRrRecipeCard>(), ComponentType.ReadOnly<CHeldBy>()))
            {
                r.cards++;
                Entity holder = em.GetComponentData<CHeldBy>(card).Holder;
                if (em.HasComponent<CHome>(card) && em.GetComponentData<CHome>(card).Holder == holder)
                {
                    r.cardsHome++;
                }
                else if (holder != Entity.Null && em.Exists(holder) && em.HasComponent<CPlayer>(holder))
                {
                    r.cardsHeld++;
                }
                else if (holder != Entity.Null && em.Exists(holder) && em.HasComponent<CRrTruckPedestal>(holder))
                {
                    r.cardsOnPedestals++;
                }
            }
            foreach (Entity e in All(em, ComponentType.ReadOnly<CRrLobbySign>()))
            {
                r.signs.Add(new SignReport
                {
                    kind = em.GetComponentData<CRrLobbySign>(e).Kind.ToString(),
                    text = em.HasComponent<CRenameRestaurant>(e) ? em.GetComponentData<CRenameRestaurant>(e).Name.ToString() : null,
                    interactive = em.HasComponent<CIsInteractive>(e),
                });
            }
            r.signs.Sort((a, b) => string.CompareOrdinal(a.kind, b.kind));
            return r;
        }

        public sealed class SelectorViewReport
        {
            public float x;
            public float z;
            public float progress;
            public bool fillDrawn;
            public bool borderDrawn;
            public int startTexts;
            public int startTextsShown;
        }

        private static readonly System.Reflection.FieldInfo SelectorData = HarmonyLib.AccessTools.Field(typeof(GroupSelectorView), "Data");
        private static readonly System.Reflection.FieldInfo SelectorFill = HarmonyLib.AccessTools.Field(typeof(GroupSelectorView), "Progress");
        private static readonly System.Reflection.FieldInfo SelectorBorder = HarmonyLib.AccessTools.Field(typeof(GroupSelectorView), "Border");
        private static readonly System.Reflection.FieldInfo StartText = HarmonyLib.AccessTools.Field(typeof(StartGameTextView), "Text");

        // Test hook (this machine's views): every vanilla start-pad view (GroupSelectorView): where it is, the fill it was
        // sent, whether its fill and border are drawn (milestone A: ShutterProbe once hid the HQ pad's fill), and how many
        // vanilla start texts it carries and shows (none on a lobby zone, HideStartTextOnLobbyZones).
        public static List<SelectorViewReport> SelectorViews()
        {
            var list = new List<SelectorViewReport>();
            foreach (GroupSelectorView view in Object.FindObjectsOfType<GroupSelectorView>())
            {
                var data = (GroupSelectorView.ViewData)SelectorData.GetValue(view);
                var report = new SelectorViewReport
                {
                    x = data.Bounds.center.x,
                    z = data.Bounds.center.z,
                    progress = data.Progress,
                    fillDrawn = Drawn(SelectorFill.GetValue(view) as Behaviour),
                    borderDrawn = Drawn(SelectorBorder.GetValue(view) as Behaviour),
                };
                foreach (StartGameTextView text in view.GetComponentsInChildren<StartGameTextView>(true))
                {
                    report.startTexts++;
                    if (StartText.GetValue(text) is Renderer r ? r.enabled && r.gameObject.activeInHierarchy
                        : StartText.GetValue(text) is Behaviour b && Drawn(b))
                    {
                        report.startTextsShown++;
                    }
                }
                list.Add(report);
            }
            list.Sort((a, b) => a.z.CompareTo(b.z));
            return list;
        }

        private static bool Drawn(Behaviour b) => b != null && b.enabled && b.gameObject.activeInHierarchy;

        private static Point At(EntityManager em, Entity e)
        {
            Vector3 p = em.HasComponent<CPosition>(e) ? em.GetComponentData<CPosition>(e).Position : Vector3.zero;
            return new Point { x = p.x, z = p.z };
        }

        private static List<Entity> All(EntityManager em, params ComponentType[] types)
        {
            using EntityQuery q = em.CreateEntityQuery(types);
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            return new List<Entity>(entities);
        }
    }
}
