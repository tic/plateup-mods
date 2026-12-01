using ModCommon;
using RollingRivals.Lobby;
using UnityEngine;

namespace RollingRivals.Lot
{
    // v0.2 (playtest 1: "the map needs more texturing and surroundings, the gray lot where the game takes place is drab"):
    // the match lot's surroundings, every machine, visual only (no colliders, nothing on a tile the game uses):
    //  - the lot's asphalt gets a few lighter and darker patches (worn and resurfaced asphalt);
    //  - a raised curb round the lot, broken at the customer entrance, and a pale sidewalk outside it on the left, right
    //    and far sides;
    //  - parking bays (white lines) on the asphalt beyond the sidewalks left and right;
    //  - the street along the front: a dashed yellow middle line;
    //  - beyond the sidewalks, trees and bushes (the vanilla Tree/Bush appliance prefabs, as in the HQ lot), lamp posts,
    //    benches and picnic tables, in a fixed pattern.
    // Nothing is placed on the street band customers walk along from their spawn to the entrance (the front rows).
    public static class LotDressing
    {
        private const float CurbHeight = 0.1f;
        private const float CurbWidth = 0.2f;
        private const float Sidewalk = 1.5f;
        private const float PaintY = 0.004f;

        public static string Build(Transform root, RrLot lot, Material asphalt, Material white, Material yellow)
        {
            var holder = new GameObject("Dressing").transform;
            holder.SetParent(root, false);
            Material concrete = ModUtil.FindMaterial("Plastic - Light Grey", "Plastic - White");
            Material dark = ParkingLotView.Tinted(asphalt, new Color(0.17f, 0.17f, 0.19f), "RR Asphalt Patch Dark");
            Material light = ParkingLotView.Tinted(asphalt, new Color(0.33f, 0.33f, 0.35f), "RR Asphalt Patch Light");
            Material metal = ModUtil.FindMaterial("Metal - Dark", "Metal - Black", "Plastic - Dark Grey");
            Material lamp = ModUtil.FindMaterial("Plastic - Yellow", "Plastic - White");
            Material wood = ModUtil.FindMaterial("Wood - Default", "Wood - Light", "Wood") ?? ParkingLotView.Tinted(asphalt, new Color(0.55f, 0.38f, 0.22f), "RR Wood");
            Material leafMat = ModUtil.FindMaterial("Plant", "Plastic - Dark Green", "Plastic - Green");
            Material barkMat = ModUtil.FindMaterial("Wood - Dark", "Wood - Default", "Wood");

            float x1 = lot.Bounds.MinX - 0.5f;
            float x2 = lot.Bounds.MaxX + 0.5f;
            float z1 = lot.Bounds.MinY - 0.5f;
            float z2 = lot.Bounds.MaxY + 0.5f;
            float door = lot.FrontDoor.x;

            // Patches on the lot itself, at fixed pseudo-random spots, flat on the asphalt (under the paint).
            var darkPatches = new MeshBatch();
            var lightPatches = new MeshBatch();
            int patches = Mathf.Max(4, (lot.Bounds.Width * lot.Bounds.Depth) / 40);
            for (int i = 0; i < patches; i++)
            {
                float px = Mathf.Lerp(x1 + 1f, x2 - 1f, ParkingLotView.Hash(i + 7));
                float pz = Mathf.Lerp(z1 + 1f, z2 - 1f, ParkingLotView.Hash(i + 71));
                var size = new Vector3(0.8f + (ParkingLotView.Hash(i + 131) * 2.2f), 0.004f, 0.6f + (ParkingLotView.Hash(i + 197) * 1.6f));
                (i % 2 == 0 ? darkPatches : lightPatches).Cube(new Vector3(px, 0.001f, pz), Quaternion.Euler(0f, ParkingLotView.Hash(i + 257) * 30f, 0f), size);
            }
            darkPatches.Build(holder, "Asphalt patches dark", dark);
            lightPatches.Build(holder, "Asphalt patches light", light);

            // Curb round the lot, open for 3 tiles at the entrance; sidewalks outside it on the left, right and far sides.
            var curb = new MeshBatch();
            float c = CurbWidth / 2f;
            Strip(curb, x1 - c, z1 - c, door - 1.5f, z1 - c, CurbWidth, CurbHeight);
            Strip(curb, door + 1.5f, z1 - c, x2 + c, z1 - c, CurbWidth, CurbHeight);
            Strip(curb, x2 + c, z1 - c, x2 + c, z2 + c, CurbWidth, CurbHeight);
            Strip(curb, x2 + c, z2 + c, x1 - c, z2 + c, CurbWidth, CurbHeight);
            Strip(curb, x1 - c, z2 + c, x1 - c, z1 - c, CurbWidth, CurbHeight);
            curb.Build(holder, "Curb", concrete);
            var walk = new MeshBatch();
            float s = Sidewalk / 2f;
            Strip(walk, x1 - CurbWidth - s, z1, x1 - CurbWidth - s, z2 + CurbWidth + Sidewalk, Sidewalk, 0.05f);
            Strip(walk, x2 + CurbWidth + s, z1, x2 + CurbWidth + s, z2 + CurbWidth + Sidewalk, Sidewalk, 0.05f);
            Strip(walk, x1 - CurbWidth, z2 + CurbWidth + s, x2 + CurbWidth, z2 + CurbWidth + s, Sidewalk, 0.05f);
            walk.Build(holder, "Sidewalk", concrete);

            // Parking bays beyond the side sidewalks: lines across, every 1.5 units, from the front rows' top up.
            var bays = new MeshBatch();
            float bayDepth = 2.2f;
            float leftIn = x1 - CurbWidth - Sidewalk - 0.3f;
            float rightIn = x2 + CurbWidth + Sidewalk + 0.3f;
            int bayCount = 0;
            for (float z = z1 + 2f; z <= z2 + 0.01f; z += 1.5f)
            {
                Strip(bays, leftIn - bayDepth, z, leftIn, z, 0.07f, 0.006f, PaintY);
                Strip(bays, rightIn, z, rightIn + bayDepth, z, 0.07f, 0.006f, PaintY);
                bayCount++;
            }
            Strip(bays, leftIn, z1 + 2f, leftIn, z2, 0.07f, 0.006f, PaintY);
            Strip(bays, rightIn, z1 + 2f, rightIn, z2, 0.07f, 0.006f, PaintY);
            bays.Build(holder, "Parking bays", white);

            // The street along the front: a dashed middle line.
            var street = new MeshBatch();
            float streetZ = z1 - 3f;
            for (float x = x1 - 20f; x < x2 + 20f; x += 1.6f)
            {
                Strip(street, x, streetZ, x + 0.8f, streetZ, 0.08f, 0.006f, PaintY);
            }
            street.Build(holder, "Street line", yellow);

            // Props beyond the sidewalks and parking bays: trees and bushes along the far side, lamp posts on the sidewalks,
            // benches and picnic tables on the left and right beyond the bays.
            var leaves = new MeshBatch();
            var bark = new MeshBatch();
            var poles = new MeshBatch();
            var lights = new MeshBatch();
            var planks = new MeshBatch();
            var plantHolder = new GameObject("Plants").transform;
            plantHolder.SetParent(holder, false);
            GameObject treePrefab = ParkingLotView.AppliancePrefab(ParkingLotView.TreeApplianceId);
            GameObject bushPrefab = ParkingLotView.AppliancePrefab(ParkingLotView.BushApplianceId);
            int trees = 0;
            float farZ = z2 + CurbWidth + Sidewalk + 0.9f;
            int i2 = 0;
            for (float x = x1 - 6f; x <= x2 + 6f; x += 1.7f, i2++)
            {
                float jitter = ParkingLotView.Hash(i2 + 401) - 0.5f;
                bool tree = (i2 % 2) == 0;
                var pos = new Vector3(x + (jitter * 0.5f), 0f, farZ + (tree ? 1.2f : 0f) + (jitter * 0.3f));
                Plant(tree ? treePrefab : bushPrefab, tree, plantHolder, pos, i2, leaves, bark);
                trees++;
            }
            foreach (float side in new[] { leftIn - bayDepth - 1.5f, rightIn + bayDepth + 1.5f })
            {
                int k = 0;
                for (float z = z1 + 3f; z <= z2 + 2f; z += 2.6f, k++)
                {
                    var pos = new Vector3(side + ((ParkingLotView.Hash(k + 613) - 0.5f) * 0.6f), 0f, z);
                    Plant(k % 3 == 0 ? treePrefab : bushPrefab, k % 3 == 0, plantHolder, pos, k + 900, leaves, bark);
                    trees++;
                }
            }
            int lamps = 0;
            foreach (float lx in new[] { x1 - CurbWidth - Sidewalk + 0.3f, x2 + CurbWidth + Sidewalk - 0.3f })
            {
                for (float z = z1 + 2.5f; z <= z2; z += 5f)
                {
                    Lamp(poles, lights, new Vector3(lx, 0f, z));
                    lamps++;
                }
            }
            int benches = 0;
            float benchX = leftIn - bayDepth - 3.2f;
            float tableX = rightIn + bayDepth + 3.2f;
            for (float z = z1 + 4.2f; z <= z2 - 1f; z += 5.2f)
            {
                Bench(planks, poles, new Vector3(benchX, 0f, z));
                PicnicTable(planks, new Vector3(tableX, 0f, z));
                benches++;
            }
            leaves.Build(plantHolder, "Leaves", leafMat);
            bark.Build(plantHolder, "Bark", barkMat);
            poles.Build(holder, "Poles", metal);
            lights.Build(holder, "Lamps", lamp);
            planks.Build(holder, "Benches and tables", wood);
            return $"{patches} asphalt patches, curb and sidewalks, {bayCount} parking bays a side, street line, {trees} plants, {lamps} lamp posts,"
                + $" {benches} benches and {benches} picnic tables";
        }

        private static void Plant(GameObject prefab, bool tree, Transform parent, Vector3 pos, int seed, MeshBatch leaves, MeshBatch bark)
        {
            float scale = 0.85f + (ParkingLotView.Hash(seed + 101) * 0.3f);
            Quaternion rot = Quaternion.Euler(0f, ParkingLotView.Hash(seed + 211) * 360f, 0f);
            if (prefab != null && ParkingLotView.Prop(prefab, parent, pos, rot, scale))
            {
                return;
            }
            if (tree)
            {
                bark.Primitive(PrimitiveType.Cylinder, pos + new Vector3(0f, 0.5f * scale, 0f), rot, new Vector3(0.18f, 0.5f, 0.18f) * scale);
                leaves.Primitive(PrimitiveType.Sphere, pos + new Vector3(0f, 1.35f * scale, 0f), rot, new Vector3(1.1f, 1.0f, 1.1f) * scale);
            }
            else
            {
                leaves.Primitive(PrimitiveType.Sphere, pos + new Vector3(0f, 0.3f * scale, 0f), rot, new Vector3(0.8f, 0.6f, 0.8f) * scale);
            }
        }

        private static void Lamp(MeshBatch poles, MeshBatch lights, Vector3 at)
        {
            poles.Primitive(PrimitiveType.Cylinder, at + new Vector3(0f, 1.2f, 0f), Quaternion.identity, new Vector3(0.08f, 1.2f, 0.08f));
            poles.Cube(at + new Vector3(0f, 2.4f, 0f), Quaternion.identity, new Vector3(0.35f, 0.08f, 0.35f));
            lights.Cube(at + new Vector3(0f, 2.33f, 0f), Quaternion.identity, new Vector3(0.28f, 0.06f, 0.28f));
        }

        private static void Bench(MeshBatch planks, MeshBatch legs, Vector3 at)
        {
            planks.Cube(at + new Vector3(0f, 0.42f, 0f), Quaternion.identity, new Vector3(0.45f, 0.06f, 1.4f));
            planks.Cube(at + new Vector3(-0.22f, 0.7f, 0f), Quaternion.identity, new Vector3(0.06f, 0.35f, 1.4f));
            foreach (float dz in new[] { -0.6f, 0.6f })
            {
                legs.Cube(at + new Vector3(0f, 0.2f, dz), Quaternion.identity, new Vector3(0.4f, 0.4f, 0.06f));
            }
        }

        private static void PicnicTable(MeshBatch planks, Vector3 at)
        {
            planks.Cube(at + new Vector3(0f, 0.72f, 0f), Quaternion.identity, new Vector3(0.8f, 0.06f, 1.5f));
            foreach (float dx in new[] { -0.6f, 0.6f })
            {
                planks.Cube(at + new Vector3(dx, 0.42f, 0f), Quaternion.identity, new Vector3(0.3f, 0.05f, 1.5f));
            }
            foreach (float dz in new[] { -0.55f, 0.55f })
            {
                planks.Cube(at + new Vector3(0f, 0.36f, dz), Quaternion.Euler(0f, 0f, 0f), new Vector3(1.4f, 0.06f, 0.08f));
                planks.Cube(at + new Vector3(0f, 0.36f, dz), Quaternion.identity, new Vector3(0.08f, 0.72f, 0.08f));
            }
        }

        // A straight box from (ax, az) to (bx, bz), width across, height up, its base at y.
        private static void Strip(MeshBatch batch, float ax, float az, float bx, float bz, float width, float height, float y = 0f)
        {
            var a = new Vector3(ax, 0f, az);
            var b = new Vector3(bx, 0f, bz);
            Vector3 d = b - a;
            float length = d.magnitude;
            if (length < 0.001f)
            {
                return;
            }
            Quaternion rot = Quaternion.LookRotation(d / length, Vector3.up);
            batch.Cube(((a + b) / 2f) + new Vector3(0f, y + (height / 2f), 0f), rot, new Vector3(width, height, length));
        }
    }
}
