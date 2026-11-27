using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenLib.Customs;
using KitchenLib.Utils;
using KitchenMods;
using ModCommon;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RestaurantsOfTexas.EightPlayers
{
    // The HQ bed with a second bed stacked on top. Same properties as the vanilla bed, so it behaves like one.
    public class BunkBedAppliance : CustomAppliance
    {
        public override string UniqueNameID => "BunkBed";

        public override List<(Locale, ApplianceInfo)> InfoList => new List<(Locale, ApplianceInfo)>
        {
            (Locale.English, LocalisationBuilder.NewBuilder<ApplianceInfo>()
                .SetName("Bunk Bed")
                .SetDescription("Sleeps two")
                .SetSections(new List<Appliance.Section>())
                .SetTags(new List<string>())),
        };

        public override bool IsPurchasable => false;

        public override void AttachDependentProperties(GameData gameData, GameDataObject gameDataObject)
        {
            if (Prefab == null)
            {
                Prefab = BuildPrefab(gameData);
            }
            base.AttachDependentProperties(gameData, gameDataObject);
            if (gameDataObject is Appliance bunk && gameData.TryGet(AssetReference.Bed, out Appliance bed))
            {
                bunk.Properties = new List<IApplianceProperty>(bed.Properties);
            }
        }

        // A copy of the bed's meshes, raised one bunk up, plus four corner posts.
        private static GameObject BuildPrefab(GameData gameData)
        {
            GameObject prefab = ModUtil.ClonePrefab(gameData, AssetReference.Bed, "Bunk Bed");
            Transform root = prefab.transform;
            Vector3 raise = new Vector3(0f, 0.85f, 0f);
            MeshRenderer[] renderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
            Bounds frame = MeasureBed(root, renderers);
            Debug.Log($"[RoT] Bunk Bed: vanilla bed bounds (root-local) min={frame.min:F3} max={frame.max:F3}");
            foreach (MeshRenderer renderer in renderers)
            {
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null)
                {
                    continue;
                }
                GameObject copy = new GameObject("Upper " + renderer.name);
                copy.transform.SetParent(root, false);
                copy.transform.localPosition = root.InverseTransformPoint(renderer.transform.position) + raise;
                copy.transform.localRotation = Quaternion.Inverse(root.rotation) * renderer.transform.rotation;
                copy.transform.localScale = renderer.transform.lossyScale;
                copy.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                copy.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
            }
            Material wood = ModUtil.FindMaterial("Wood - Default", "Wood", "Wood - Dark");
            // Posts sit on the true corners of the frame (head and foot), from the floor to above the upper bunk.
            const float post = 0.08f;
            float half = post / 2f;
            float top = Mathf.Max(frame.max.y + raise.y, 1.6f);
            float x0 = frame.min.x + half, x1 = frame.max.x - half;
            float z0 = frame.min.z + half, z1 = frame.max.z - half;
            foreach (float x in new[] { x0, x1 })
            {
                foreach (float z in new[] { z0, z1 })
                {
                    ModUtil.Box(root, "Post", new Vector3(x, top / 2f, z), new Vector3(post, top, post), wood);
                }
            }
            // Cross rails across both short ends (head and foot) under the upper bunk, so it reads as supported.
            bool longAlongZ = frame.size.z >= frame.size.x;
            float railY = frame.min.y + raise.y + 0.05f;
            foreach (float end in longAlongZ ? new[] { z0, z1 } : new[] { x0, x1 })
            {
                Vector3 centre = longAlongZ ? new Vector3(frame.center.x, railY, end) : new Vector3(end, railY, frame.center.z);
                Vector3 size = longAlongZ ? new Vector3(frame.size.x, 0.06f, post) : new Vector3(post, 0.06f, frame.size.z);
                ModUtil.Box(root, "Rail", centre, size, wood);
            }
            return prefab;
        }

        // Combined bounds of the bed's meshes in the prefab root's local space.
        private static Bounds MeasureBed(Transform root, MeshRenderer[] renderers)
        {
            bool any = false;
            Bounds result = new Bounds(Vector3.zero, Vector3.zero);
            foreach (MeshRenderer renderer in renderers)
            {
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null)
                {
                    continue;
                }
                Bounds b = filter.sharedMesh.bounds;
                Matrix4x4 toRoot = root.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3(
                        (i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                    Vector3 p = toRoot.MultiplyPoint3x4(corner);
                    if (!any)
                    {
                        result = new Bounds(p, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        result.Encapsulate(p);
                    }
                }
            }
            if (!any)
            {
                result = new Bounds(new Vector3(0f, 0.4f, 0f), new Vector3(0.92f, 0.8f, 0.92f));
            }
            return result;
        }
    }

    // When the 5th player (index 4) is in the HQ, bedroom 1's bed becomes a bunk bed; the 6th converts bedroom 2, and
    // so on to the 8th. When that player leaves, the bunk goes back to a vanilla bed. A converted bedroom is shared:
    // its bed, outfit station and occupancy sign belong to whichever of its two players is closer, so either can
    // change outfit or colour there. Follows the host's preference, because no run exists in the HQ.
    [UpdateAfter(typeof(AssignBedrooms))]
    public class BunkBeds : FranchiseSystem, IModSystem
    {
        private EntityQuery _players;
        private EntityQuery _bedroomParts;
        private EntityQuery _proxies;

        protected override void Initialise()
        {
            base.Initialise();
            _players = GetEntityQuery(typeof(CPlayer), typeof(CPosition));
            _bedroomParts = GetEntityQuery(typeof(CBedroomPart), typeof(COwnedByPlayer));
            _proxies = GetEntityQuery(typeof(CInteractionProxy));
        }

        protected override void OnUpdate()
        {
            if (Mod.BunkBed == null)
            {
                return;
            }
            bool enabled = RoTFeatures.Set.GetPreference(RoTFeatures.EightPlayers);
            int bunkId = Mod.BunkBed.ID;

            Dictionary<int, Entity> playerByIndex = new Dictionary<int, Entity>();
            using (NativeArray<Entity> players = _players.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity player in players)
                {
                    playerByIndex[GetComponent<CPlayer>(player).Index] = player;
                }
            }

            using NativeArray<Entity> parts = _bedroomParts.ToEntityArray(Allocator.Temp);
            List<Vector3> bedrooms = LobbyPositionAnchors.Bedrooms;
            for (int room = 0; room < PlayerLimit.Raised - PlayerLimit.Vanilla && room < bedrooms.Count; room++)
            {
                bool wantBunk = enabled && playerByIndex.ContainsKey(PlayerLimit.Vanilla + room);
                Entity bed = FindBed(parts, room, bunkId, out int currentId);
                if (bed != Entity.Null && currentId != 0)
                {
                    int wantedId = wantBunk ? bunkId : AssetReference.Bed;
                    if (currentId != wantedId)
                    {
                        SwapBed(bed, room, wantedId);
                    }
                }
                if (wantBunk)
                {
                    ShareRoom(parts, room, bedrooms[room], playerByIndex);
                }
            }
        }

        private Entity FindBed(NativeArray<Entity> parts, int room, int bunkId, out int id)
        {
            foreach (Entity e in parts)
            {
                if (GetComponent<CBedroomPart>(e).Room != room)
                {
                    continue;
                }
                id = ApplianceId(e);
                if (id == AssetReference.Bed || id == bunkId)
                {
                    return e;
                }
            }
            id = 0;
            return Entity.Null;
        }

        // A freshly swapped bed only has CCreateAppliance until the game builds it.
        private int ApplianceId(Entity e)
        {
            if (Require(e, out CAppliance appliance))
            {
                return appliance.ID;
            }
            return Require(e, out CCreateAppliance create) ? create.ID : 0;
        }

        private void SwapBed(Entity old, int room, int applianceId)
        {
            CPosition position = GetComponent<CPosition>(old);
            Entity bed = Create(applianceId, position.Position, Vector3.forward);
            EntityManager.AddComponentData(bed, new CBedroomPart { Room = room });
            EntityManager.AddComponentData(bed, new COwnedByPlayer { Player = GetComponent<COwnedByPlayer>(old).Player });
            EntityManager.AddComponentData(bed, default(CColourByOwner));

            // The bed is used through an interaction proxy on the tile in front of it.
            using (NativeArray<Entity> proxies = _proxies.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in proxies)
                {
                    CInteractionProxy proxy = GetComponent<CInteractionProxy>(e);
                    if (proxy.Target == old)
                    {
                        proxy.Target = bed;
                        SetComponent(e, proxy);
                    }
                }
            }
            EntityManager.DestroyEntity(old);
        }

        // AssignBedrooms gives every part of bedroom N to player index N each frame. For a bunk room, hand the parts
        // to whichever of its two players is closer to the room.
        private void ShareRoom(NativeArray<Entity> parts, int room, Vector3 anchor, Dictionary<int, Entity> playerByIndex)
        {
            Entity owner = Entity.Null;
            float best = float.MaxValue;
            foreach (int index in new[] { room, PlayerLimit.Vanilla + room })
            {
                if (!playerByIndex.TryGetValue(index, out Entity player))
                {
                    continue;
                }
                float distance = Vector3.Distance(GetComponent<CPosition>(player).Position, anchor);
                if (distance < best)
                {
                    best = distance;
                    owner = player;
                }
            }
            foreach (Entity e in parts)
            {
                if (EntityManager.Exists(e) && GetComponent<CBedroomPart>(e).Room == room)
                {
                    SetComponent(e, new COwnedByPlayer { Player = owner });
                }
            }
        }
    }
}
