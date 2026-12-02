using UnityEngine;

namespace RollingRivals.Lot
{
    // The RR-drawn part of one truck, under its own "RR Truck {i}" root so each truck can be restyled on its own. For
    // now that is only the floor markings of its space: the apron (pale slab, white outline) and the buffer ring (grey
    // slab, yellow outer edge), and the truck's white body with its stripe (milestone H). The truck's floor is the vanilla
    // kitchen floor and the walls LayoutBuilder builds; the body is a skin on the walls' outside.
    public static class TruckVisual
    {
        public sealed class Materials
        {
            public Material Apron;
            public Material Ring;
            public Material White;
            public Material Yellow;
            public Identity.TruckBody.Shared Body;
        }

        private const float SlabThickness = 0.05f;
        private const float ApronTop = -0.005f;
        private const float RingTop = -0.01f;
        private const float LineInset = 0.08f;

        public static Transform Build(RrTruckSpace truck, Transform parent, Materials materials)
        {
            var root = new GameObject($"RR Truck {truck.Index}").transform;
            root.SetParent(parent, false);

            var apron = new MeshBatch();
            Slab(apron, truck.Apron.MinX - 0.5f, truck.Apron.MinY - 0.5f, truck.Apron.MaxX + 0.5f, truck.Apron.MaxY + 0.5f, ApronTop);
            var ring = new MeshBatch();
            foreach (var tile in truck.RingTiles())
            {
                Slab(ring, tile.x - 0.5f, tile.y - 0.5f, tile.x + 0.5f, tile.y + 0.5f, RingTop);
            }
            var white = new MeshBatch();
            Outline(white, truck.Apron.MinX - 0.5f + LineInset, truck.Apron.MinY - 0.5f + LineInset,
                truck.Apron.MaxX + 0.5f - LineInset, truck.Apron.MaxY + 0.5f - LineInset);
            var yellow = new MeshBatch();
            Outline(yellow, truck.Outer.MinX - 0.5f + LineInset, truck.Outer.MinY - 0.5f + LineInset,
                truck.Outer.MaxX + 0.5f - LineInset, truck.Outer.MaxY + 0.5f - LineInset);

            apron.Build(root, "Apron", materials.Apron);
            ring.Build(root, "Ring", materials.Ring);
            white.Build(root, "Apron outline", materials.White);
            yellow.Build(root, "Ring edge", materials.Yellow);
            Body(truck, root, materials);
            return root;
        }

        // Milestone H: the white body with the team's stripe on the outside of the kitchen room's vanilla walls
        // (Identity.TruckBody), recoloured and darkened from the HUD payload (Identity.TruckLook). The name is on the
        // truck's vanilla nameplate (Identity.TruckSign).
        private static void Body(RrTruckSpace truck, Transform root, Materials materials)
        {
            Vector3 centre = new Vector3((truck.Truck.MinX + truck.Truck.MaxX) / 2f, 0f, (truck.Truck.MinY + truck.Truck.MaxY) / 2f);
            // Local -z is the hatch side.
            Quaternion rotation = Quaternion.LookRotation(-truck.HatchFacing, Vector3.up);
            Vector3 right = rotation * Vector3.right;
            var spec = new Identity.TruckBody.Spec
            {
                Centre = centre,
                Rotation = rotation,
                Length = Mathf.Abs(Vector3.Dot(new Vector3(truck.Truck.Width, 0f, truck.Truck.Depth), right)),
                Width = Mathf.Abs(Vector3.Dot(new Vector3(truck.Truck.Width, 0f, truck.Truck.Depth), rotation * Vector3.forward)),
                HatchOffset = Vector3.Dot(RrTruckSpace.World(truck.HatchInside) - centre, right),
                DoorOffset = Vector3.Dot(RrTruckSpace.World(truck.DoorInside) - centre, right),
            };
            Material white = Identity.TruckLook.Copy(materials.White, $"RR Truck {truck.Index} White");
            Material stripe = Identity.TruckLook.Copy(materials.White, $"RR Truck {truck.Index} Stripe");
            Identity.TruckBody.Parts parts = Identity.TruckBody.Build(root, $"RR Truck {truck.Index} body", spec, white, stripe, materials.Body);
            Signs(truck, parts, materials.Body);
            Identity.TruckLook.Attach(parts, Identity.TruckLook.Source.Match, truck.Index, white, stripe);
        }

        // The truck's name signs (Identity.TruckSign): flat on the bottom-facing side beside the window, from above the
        // wheels to SignRiseAboveWall over that side's short wall; and, when the window is on another side, one over the window above the wall
        // top (for first-person players across the court). Their text is the name from the HUD payload (TruckLook).
        private static void Signs(RrTruckSpace truck, Identity.TruckBody.Parts parts, Identity.TruckBody.Shared m)
        {
            Rect footprint = Rect.MinMaxRect(truck.Truck.MinX - 0.5f, truck.Truck.MinY - 0.5f, truck.Truck.MaxX + 0.5f, truck.Truck.MaxY + 0.5f);
            Vector3 door = (RrTruckSpace.World(truck.DoorInside) + RrTruckSpace.World(truck.DoorOutside)) / 2f;
            Identity.TruckSign.Mounts mounts = Identity.TruckSign.For(footprint, truck.HatchFacing, truck.HatchWallMidpoint, door);
            float gap = m.WallHalf + SignGap;
            float height = m.ShortWallTop + SignRiseAboveWall - SignBottom;
            parts.Sign = Identity.TruckSign.Build(parts.Root, mounts.Bottom, Identity.TruckSign.FitScale(mounts.Bottom.Span, height), gap, SignBottom, m.Shutter);
            // The rename spot: the truck's vanilla nameplate stands (hidden) on this tile; a small sign-shaped plate on the
            // ground with a pencil stroke shows where to Act.
            Vector3 spot = Identity.CreateTruckNameplates.SignTile(truck);
            var marker = new MeshBatch();
            var stroke = new MeshBatch();
            marker.Cube(spot + new Vector3(0f, 0.008f, 0f), Quaternion.identity, new Vector3(0.6f, 0.012f, 0.32f));
            stroke.Cube(spot + new Vector3(0f, 0.016f, 0f), Quaternion.Euler(0f, 35f, 0f), new Vector3(0.36f, 0.008f, 0.05f));
            stroke.Cube(spot + new Vector3(0.17f, 0.016f, -0.11f), Quaternion.Euler(0f, 35f, 0f), new Vector3(0.06f, 0.008f, 0.05f));
            marker.Build(parts.Root.parent, "Rename spot", m.Shutter);
            stroke.Build(parts.Root.parent, "Rename spot pencil", m.Dark);
            if (mounts.HasHatch)
            {
                parts.HatchSign = Identity.TruckSign.Build(parts.Root, mounts.Hatch, Identity.TruckSign.FitScale(mounts.Hatch.Span, HatchSignHeight), gap, m.WallTop + 0.05f, m.Shutter);
            }
        }

        private const float SignGap = 0.05f;
        // Above the wheels and their wells (the user did not want the name covering the wheels).
        public const float SignBottom = 0.7f;
        // How far the sign on the bottom-facing side rises above that side's wall. That wall is short (0.805, like a
        // vanilla front wall), so the sign keeps its bottom above the wheels and stands up past the wall top: a board
        // about 0.5 high, like a vanilla nameplate's, whose top (about 1.2) stays under the tall walls' (1.45) and hides
        // only a sliver of the kitchen behind it.
        public const float SignRiseAboveWall = 0.4f;
        private const float HatchSignHeight = 0.9f;

        private static void Slab(MeshBatch batch, float x1, float z1, float x2, float z2, float top)
        {
            batch.Cube(new Vector3((x1 + x2) / 2f, top - (SlabThickness / 2f), (z1 + z2) / 2f), Quaternion.identity,
                new Vector3(x2 - x1, SlabThickness, z2 - z1));
        }

        private static void Outline(MeshBatch batch, float x1, float z1, float x2, float z2)
        {
            MatchLotView.Line(batch, x1, z1, x2, z1);
            MatchLotView.Line(batch, x2, z1, x2, z2);
            MatchLotView.Line(batch, x2, z2, x1, z2);
            MatchLotView.Line(batch, x1, z2, x1, z1);
        }
    }
}
