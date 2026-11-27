using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenLib.Customs;
using KitchenLib.References;
using KitchenLib.Utils;
using KitchenMods;
using MessagePack;
using ModCommon;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace AdvancedRestaurantMechanics.BookingDesk
{
    public struct CAIBookingDesk : IApplianceProperty, IAttachableProperty, IComponentData, IModComponent
    {
    }

    // On a customer group the AI Booking Desk brought in. FeePerCustomer is fixed at booking time; Paid flips once the
    // group arrives (loses CGroupArrive) and the fee has been taken.
    public struct CARMBookedGroup : IComponentData, IModComponent
    {
        public int Fee;
        public bool Paid;
    }

    public class AIBookingDeskAppliance : CustomAppliance
    {
        // Every vanilla desk. The AI Booking Desk is added to each one's Upgrades, so the Research Desk can turn any of
        // their blueprints into it (ImproveBlueprintAfterDuration picks a random entry of Appliance.Upgrades).
        private static readonly int[] Desks =
        {
            ApplianceReferences.BookingDesk,
            ApplianceReferences.BlueprintCopyDesk,
            ApplianceReferences.BlueprintDiscountDesk,
            ApplianceReferences.BlueprintUpgradeDesk,
            ApplianceReferences.BlueprintOrderingDesk,
        };

        public override string UniqueNameID => "AIBookingDesk";

        public override List<(Locale, ApplianceInfo)> InfoList => new List<(Locale, ApplianceInfo)>
        {
            (Locale.English, LocalisationBuilder.NewBuilder<ApplianceInfo>()
                .SetName("AI Booking Desk")
                .SetDescription("Books customers by itself to keep one group waiting outside")
                .SetSections(new List<Appliance.Section>
                {
                    new Appliance.Section
                    {
                        Title = "Fee",
                        Description = "Each booked customer costs 1 coin, plus 1 more every 5 days. Stops booking if you can't pay",
                    },
                    new Appliance.Section
                    {
                        Title = "Rushed",
                        Description = "Booked customers are grey and have 15% less patience",
                    },
                })
                .SetTags(new List<string>())),
        };

        public override List<IApplianceProperty> Properties => new List<IApplianceProperty> { new CAIBookingDesk() };

        // Sold like the vanilla desk upgrades: a free Office blueprint that only shows up as an upgrade offer.
        public override bool IsPurchasable => false;
        public override bool IsPurchasableAsUpgrade => true;
        public override PriceTier PriceTier => PriceTier.Free;
        public override RarityTier RarityTier => RarityTier.Common;
        public override ShoppingTags ShoppingTags => ShoppingTags.Office;

        public override void AttachDependentProperties(GameData gameData, GameDataObject gameDataObject)
        {
            if (Prefab == null)
            {
                Prefab = BuildPrefab(gameData);
            }
            if (gameDataObject is Appliance self)
            {
                foreach (int id in Desks)
                {
                    if (gameData.TryGet(id, out Appliance desk) && !desk.Upgrades.Contains(self))
                    {
                        desk.Upgrades.Add(self);
                    }
                }
            }
            base.AttachDependentProperties(gameData, gameDataObject);
        }

        private static GameObject BuildPrefab(GameData gameData)
        {
            // The vanilla booking desk, minus its phone, plus a fax machine and a robot head (the robot emoji: grey
            // head, round blue eyes, grille mouth, ear bolts, antenna with a red ball). +Z is the front of the model.
            GameObject prefab = ModUtil.ClonePrefab(gameData, ApplianceReferences.BookingDesk, "AI Booking Desk");
            HidePhone(prefab.transform);
            float top = DeskTop(prefab.transform);

            Material white = ModUtil.FindMaterial("Plastic - White");
            Material dark = ModUtil.FindMaterial("Plastic - Dark Grey", "Plastic - Black");
            Material black = ModUtil.FindMaterial("Plastic - Black", "Metal - Black");
            Material metal = ModUtil.FindMaterial("Metal - Shiny", "Metal", "Plastic - White");
            Material eye = ModUtil.FindMaterial("Plastic - Blue", "Plastic - White");
            Material red = ModUtil.FindMaterial("Plastic - Red", "Plastic - Orange");

            // Fax machine, front right of the desk top.
            Transform fax = Group(prefab.transform, "Fax", new Vector3(0.2f, top, 0.12f));
            ModUtil.Box(fax, "Body", new Vector3(0f, 0.06f, 0f), new Vector3(0.32f, 0.12f, 0.26f), white);
            ModUtil.Box(fax, "Keypad", new Vector3(0.08f, 0.121f, 0.05f), new Vector3(0.12f, 0.01f, 0.1f), dark);
            ModUtil.Box(fax, "Slot", new Vector3(0f, 0.08f, 0.131f), new Vector3(0.24f, 0.02f, 0.01f), black);
            GameObject tray = ModUtil.Box(fax, "Paper", new Vector3(-0.04f, 0.17f, -0.1f), new Vector3(0.2f, 0.01f, 0.16f), white);
            tray.transform.localRotation = Quaternion.Euler(-35f, 0f, 0f);
            ModUtil.Box(fax, "Printout", new Vector3(0f, 0.07f, 0.17f), new Vector3(0.18f, 0.005f, 0.1f), white)
                .transform.localRotation = Quaternion.Euler(20f, 0f, 0f);

            // Robot head, back left, on a short neck.
            Transform robot = Group(prefab.transform, "Robot", new Vector3(-0.17f, top, -0.12f));
            ModUtil.Box(robot, "Neck", new Vector3(0f, 0.04f, 0f), new Vector3(0.1f, 0.08f, 0.1f), dark);
            ModUtil.Box(robot, "Head", new Vector3(0f, 0.22f, 0f), new Vector3(0.3f, 0.26f, 0.26f), metal);
            Primitive(robot, PrimitiveType.Sphere, "EyeL", new Vector3(-0.07f, 0.25f, 0.13f), new Vector3(0.07f, 0.07f, 0.03f), eye);
            Primitive(robot, PrimitiveType.Sphere, "EyeR", new Vector3(0.07f, 0.25f, 0.13f), new Vector3(0.07f, 0.07f, 0.03f), eye);
            ModUtil.Box(robot, "Mouth", new Vector3(0f, 0.16f, 0.131f), new Vector3(0.16f, 0.04f, 0.01f), dark);
            for (int i = -1; i <= 1; i++)
            {
                ModUtil.Box(robot, $"Tooth{i + 1}", new Vector3(i * 0.04f, 0.16f, 0.137f), new Vector3(0.01f, 0.04f, 0.005f), metal);
            }
            Primitive(robot, PrimitiveType.Cylinder, "EarL", new Vector3(-0.165f, 0.22f, 0f), new Vector3(0.07f, 0.015f, 0.07f), dark)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            Primitive(robot, PrimitiveType.Cylinder, "EarR", new Vector3(0.165f, 0.22f, 0f), new Vector3(0.07f, 0.015f, 0.07f), dark)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            ModUtil.Box(robot, "Antenna", new Vector3(0f, 0.39f, 0f), new Vector3(0.02f, 0.08f, 0.02f), dark);
            Primitive(robot, PrimitiveType.Sphere, "AntennaTip", new Vector3(0f, 0.445f, 0f), new Vector3(0.05f, 0.05f, 0.05f), red);
            return prefab;
        }

        // The booking desk prefab's hierarchy isn't readable offline, so the phone is found by name at load. The full
        // hierarchy is logged once so the name list can be corrected if the phone stays visible.
        private static readonly string[] PhoneNames = { "phone", "handset", "receiver" };

        private static void HidePhone(Transform root)
        {
            int hidden = 0;
            System.Text.StringBuilder log = new System.Text.StringBuilder("[ARM] Booking desk prefab hierarchy:");
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                log.Append("\n  ").Append(t.name);
                string lower = t.name.ToLowerInvariant();
                foreach (string n in PhoneNames)
                {
                    if (lower.Contains(n) && t != root)
                    {
                        t.gameObject.SetActive(false);
                        hidden++;
                        log.Append(" (hidden)");
                        break;
                    }
                }
            }
            Debug.Log(log.ToString());
            if (hidden == 0)
            {
                Debug.LogWarning("[ARM] AI Booking Desk: no phone found in the booking desk prefab");
            }
        }

        // Highest point of the active meshes (in the prefab's local space), so the add-ons sit on the desk top.
        private static float DeskTop(Transform root)
        {
            float top = float.MinValue;
            Matrix4x4 toRoot = root.worldToLocalMatrix;
            foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || !IsActiveUnder(mf.transform, root))
                {
                    continue;
                }
                Bounds b = mf.sharedMesh.bounds;
                Matrix4x4 m = toRoot * mf.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    top = Mathf.Max(top, m.MultiplyPoint3x4(corner).y);
                }
            }
            return top > 0.3f && top < 1.5f ? top : 0.9f;
        }

        // The prefab lives under an inactive container, so activeInHierarchy is always false; check activeSelf up to the root.
        private static bool IsActiveUnder(Transform t, Transform root)
        {
            for (; t != null && t != root; t = t.parent)
            {
                if (!t.gameObject.activeSelf)
                {
                    return false;
                }
            }
            return true;
        }

        private static Transform Group(Transform parent, string name, Vector3 position)
        {
            Transform t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = position;
            return t;
        }

        private static GameObject Primitive(Transform parent, PrimitiveType type, string name, Vector3 position, Vector3 size, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = size;
            if (material != null)
            {
                go.GetComponent<Renderer>().sharedMaterial = material;
            }
            return go;
        }
    }

    public static class AIBookingRules
    {
        public const float PatienceMultiplier = 0.85f;

        // ceil(day / 5) coins per customer: day 1-5 cost 1, day 6-10 cost 2.
        public static int FeePerCustomer(int day) => Mathf.Max(1, Mathf.CeilToInt(day / 5f));

        // Only the timed patience phases. Queue patience is separate (UpdateQueuePatience) and Thinking/Eating are
        // durations rather than patience, so they are left alone.
        public static PatienceValues Rushed(PatienceValues values)
        {
            values.Seating *= PatienceMultiplier;
            values.Service *= PatienceMultiplier;
            values.WaitForFood *= PatienceMultiplier;
            values.GetFoodDelivered *= PatienceMultiplier;
            return values;
        }
    }

    // While a placed AI Booking Desk that is switched on (no CAIBookingDeskOff) exists, pulls the next scheduled group in whenever no group is walking up or
    // queueing outside. Unlike the vanilla booking desk it doesn't skip the clock forward: it creates the group now and
    // removes its slot from the schedule, so the day's total customers are unchanged.
    public class AIBookCustomers : GameSystemBase, IModSystem
    {
        private EntityQuery Desks;
        private EntityQuery Scheduled;
        private EntityQuery Outside;

        protected override void Initialise()
        {
            base.Initialise();
            Desks = GetEntityQuery(ComponentType.ReadOnly<CAIBookingDesk>(), ComponentType.ReadOnly<CAppliance>());
            Scheduled = GetEntityQuery(ComponentType.ReadOnly<CScheduledCustomer>());
            Outside = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<CCustomerGroup>() },
                Any = new[] { ComponentType.ReadOnly<CGroupArrive>(), ComponentType.ReadOnly<CGroupQueue>() },
            });
        }

        protected override void OnUpdate()
        {
            if (!ARMFeatures.IsOn(EntityManager, ARMFeatures.AIBookingDesk) || !Has<SIsDayTime>() || Has<SPracticeMode>()
                || !Outside.IsEmptyIgnoreFilter || !TryGetPlacedDesk(out Entity desk) || !Require(out SMoney money) || !Require(out STime time))
            {
                return;
            }

            using NativeArray<Entity> scheduled = Scheduled.ToEntityArray(Allocator.Temp);
            Entity next = Entity.Null;
            CScheduledCustomer nextData = default;
            foreach (Entity e in scheduled)
            {
                CScheduledCustomer s = EntityManager.GetComponentData<CScheduledCustomer>(e);
                if (s.TimeOfDay >= time.TimeOfDayUnbounded && (next == Entity.Null || s.TimeOfDay < nextData.TimeOfDay))
                {
                    next = e;
                    nextData = s;
                }
            }
            if (next == Entity.Null)
            {
                return;
            }

            int perCustomer = AIBookingRules.FeePerCustomer(GetOrDefault<SDay>().Day);
            int fee = perCustomer * nextData.GroupSize;
            if (money.Amount < fee)
            {
                return;
            }

            int typeId = Require(next, out CCustomerType type) ? type.Type : 0;
            CreateCustomerGroup creator = World.GetExistingSystem<CreateCustomerGroup>();
            if (creator == null || !Data.TryGet(typeId, out CustomerType customerType))
            {
                return;
            }

            Entity group = creator.NewGroup(customerType, nextData.GroupSize, nextData.IsCat);
            EntityManager.DestroyEntity(next);

            CCustomerSettings settings = EntityManager.GetComponentData<CCustomerSettings>(group);
            settings.BasePatience = AIBookingRules.Rushed(settings.BasePatience);
            settings.Patience = AIBookingRules.Rushed(settings.Patience);
            EntityManager.SetComponentData(group, settings);
            EntityManager.AddComponentData(group, new CARMBookedGroup { Fee = fee });
            Debug.Log($"[ARM] AI Booking Desk booked a group of {nextData.GroupSize}, fee {fee} on arrival");
            CallInBonus(desk, money);
        }

        // Mirrors vanilla BringNextCustomerAfterDuration (the booking desk): the phone ring, then 3 + day/2 coins paid
        // straight away with the delivery chime, a money popup over the desk and a money-tracker entry under the desk's
        // appliance ID. Vanilla has no per-group tag for this; the bonus is paid at call time. Sound events and the popup
        // are view entities, so every client hears/sees them.
        private void CallInBonus(Entity desk, SMoney money)
        {
            CSoundEvent.Create(EntityManager, SoundEvent.BookingDeskRing);
            int bonus = 3 + GetOrDefault<SDay>().Day / 2;
            if (bonus <= 0)
            {
                return;
            }
            CSoundEvent.Create(EntityManager, SoundEvent.ItemDelivered);
            Vector3 position = EntityManager.GetComponentData<CPosition>(desk).Position;
            Entity popup = EntityManager.CreateEntity();
            EntityManager.AddComponentData(popup, new CMoneyPopup { Change = bonus });
            EntityManager.AddComponentData(popup, new CPosition(position));
            EntityManager.AddComponentData(popup, new CLifetime(1f));
            EntityManager.AddComponentData(popup, new CRequiresView { Type = ViewType.MoneyPopup });
            MoneyTracker.AddEvent(new EntityContext(EntityManager), EntityManager.GetComponentData<CAppliance>(desk).ID, bonus);
            money.Amount += bonus;
            Set(money);
        }

        private bool TryGetPlacedDesk(out Entity desk)
        {
            desk = Entity.Null;
            using NativeArray<Entity> desks = Desks.ToEntityArray(Allocator.Temp);
            foreach (Entity e in desks)
            {
                if (ModUtil.IsPlaced(EntityManager, e) && !Has<CAIBookingDeskOff>(e))
                {
                    desk = e;
                    return true;
                }
            }
            return false;
        }
    }

    // Charges a booked group's fee once it has arrived (GroupHandleArrive swaps CGroupArrive for CGroupQueue). Capped
    // at the money on hand so it never goes negative; the booking check already made sure it was affordable then.
    public class ChargeAIBookingFee : GameSystemBase, IModSystem
    {
        private EntityQuery Booked;

        protected override void Initialise()
        {
            base.Initialise();
            Booked = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadWrite<CARMBookedGroup>() },
                None = new[] { ComponentType.ReadOnly<CGroupArrive>() },
            });
        }

        protected override void OnUpdate()
        {
            if (!ARMFeatures.IsOn(EntityManager, ARMFeatures.AIBookingDesk) || !Require(out SMoney money))
            {
                return;
            }
            using NativeArray<Entity> groups = Booked.ToEntityArray(Allocator.Temp);
            foreach (Entity e in groups)
            {
                CARMBookedGroup booked = EntityManager.GetComponentData<CARMBookedGroup>(e);
                if (booked.Paid)
                {
                    continue;
                }
                int charged = Mathf.Min(booked.Fee, money.Amount);
                money.Amount -= charged;
                booked.Paid = true;
                EntityManager.SetComponentData(e, booked);
                Debug.Log($"[ARM] Charged AI Booking Desk fee {charged} (due {booked.Fee})");
                Set(money);
            }
        }
    }

    // Tells each client which customer views to shade grey. Customer colour is baked into the customer prefab and
    // CustomerView.ViewData carries nothing about it, so this sends an ISpecificViewData to the customer's own view; the
    // client's LocalViewRouter hands it to whatever GetRelevantSubview returns, which adds the shading component on demand.
    public class ShadeBookedCustomers : IncrementalViewSystemBase<CustomerShadeViewData>, IModSystem
    {
        private EntityQuery Customers;

        protected override void Initialise()
        {
            base.Initialise();
            Customers = GetEntityQuery(ComponentType.ReadOnly<CCustomer>(), ComponentType.ReadOnly<CBelongsToGroup>(),
                ComponentType.ReadOnly<CLinkedView>());
        }

        protected override void OnUpdate()
        {
            if (!ARMFeatures.IsOn(EntityManager, ARMFeatures.AIBookingDesk))
            {
                return;
            }
            using NativeArray<Entity> customers = Customers.ToEntityArray(Allocator.Temp);
            foreach (Entity e in customers)
            {
                Entity group = EntityManager.GetComponentData<CBelongsToGroup>(e).Group;
                if (group == Entity.Null || !EntityManager.Exists(group) || !Has<CARMBookedGroup>(group))
                {
                    continue;
                }
                SendUpdate(EntityManager.GetComponentData<CLinkedView>(e).Identifier, new CustomerShadeViewData { Shaded = true });
            }
        }
    }

    [MessagePackObject(false)]
    public struct CustomerShadeViewData : ISpecificViewData, IViewData.ICheckForChanges<CustomerShadeViewData>
    {
        [Key(0)]
        public bool Shaded;

        public IUpdatableObject GetRelevantSubview(IObjectView view)
        {
            GameObject go = view?.GameObject;
            if (go == null)
            {
                return null;
            }
            CustomerShade shade = go.GetComponent<CustomerShade>();
            return shade != null ? shade : go.AddComponent<CustomerShade>();
        }

        public bool IsChangedFrom(CustomerShadeViewData check) => Shaded != check.Shaded;
    }

    // Client-side: blends every renderer of a booked customer toward grey. Re-scans now and then so cosmetics that load
    // after the first update (hats) get shaded too.
    public class CustomerShade : MonoBehaviour, IUpdatableObject
    {
        private const float Amount = 0.6f;
        private static readonly int[] ColourProperties = { Shader.PropertyToID("_Color0"), Shader.PropertyToID("_Color") };
        private static readonly Color Grey = new Color(0.5f, 0.5f, 0.5f, 1f);

        private readonly HashSet<int> _done = new HashSet<int>();
        private bool _shaded;
        private float _nextScan;

        public void UpdateData(IViewData data)
        {
            if (data is CustomerShadeViewData shade)
            {
                _shaded = shade.Shaded;
                _nextScan = 0f;
            }
        }

        private void Update()
        {
            if (!_shaded || Time.time < _nextScan)
            {
                return;
            }
            _nextScan = Time.time + 1f;
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (!_done.Add(renderer.GetInstanceID()))
                {
                    continue;
                }
                foreach (Material material in renderer.materials)
                {
                    foreach (int property in ColourProperties)
                    {
                        if (material.HasProperty(property))
                        {
                            Color c = material.GetColor(property);
                            material.SetColor(property, Color.Lerp(c, new Color(Grey.r, Grey.g, Grey.b, c.a), Amount));
                        }
                    }
                }
            }
        }
    }
}
