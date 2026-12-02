using ModCommon;
using TMPro;
using UnityEngine;

namespace RollingRivals.Identity
{
    // The food truck in its team's colour (roadmap "Truck identity"), drawn from primitives on every machine. Used for the
    // trucks of a match (open, around the kitchen room) and for the parked trucks of the HQ lobby (closed).
    //
    // Built in a local frame: length along +x (the cab end, with the windshield), width along z, the hatch side at -z.
    //
    // Surfacing (user feedback 2026-11-26, "too white, not enough texture differentiation"): the body panels are in the
    // team colour; a light trim band (the colour lightened), a dark skirt, dark wheel wells, panel seams, a cab end with
    // a dark windshield, side windows and a door seam, bumpers, headlights and tail lights break up the sides. The closed
    // HQ trucks' roof is a darker shade with roof furniture (an AC box, a vent hatch, rails and ribs). Every part uses the
    // game's own "Simple Flat" plastic materials (per-truck copies of "Plastic - White" recoloured through _Color0, and
    // the shared dark/glass/metal/light-grey plastics), so the trucks shade like the rest of the scene. TruckLook colours
    // them (Body: the hue, Trim: the hue lightened, Roof: the hue darkened) and darkens them all when the truck is out.
    //
    // Match trucks (user decision 2026-11-26: "walls of the truck can be a normal height, only the hatch area a shortened
    // wall"): the truck room keeps its vanilla walls, and the vanilla hatch feature (the counter-height window) and back
    // door. As vanilla draws a restaurant's front wall, the side facing the bottom of the screen (world -z, whichever way
    // the truck is turned) is a short wall (0.805) so the camera sees into the truck; the other sides are full height
    // (1.45). The skin follows each side's height (user report 2026-12-01: a full-height skin on the short side hid
    // the kitchen). The body is a thin skin on the OUTSIDE faces of those walls, as high as they
    // are (MatchLotView measures them), so inside the truck is a vanilla kitchen wall. The back (door) wall has no skin
    // at all: only the vanilla wall and the door leaves (user decision 2026-11-26). No roof (the kitchen must stay
    // visible), no awning (customers at the window clipped into it). The name is on the truck's signs (TruckSign). No
    // colliders: the vanilla walls keep theirs; in HQ LobbyView adds one box per parked truck.
    public static class TruckBody
    {
        public const float EndHeight = 1.2f;
        public const float StripeLow = 0.24f;
        public const float StripeHigh = 0.36f;
        private const float Thickness = 0.1f;
        private const float SkirtHeight = 0.1f;
        private const float WheelRadius = 0.28f;
        private const float Skin = 0.02f;
        private const float CapHeight = 0.03f;
        // The trim edge along the skin's top: outside only (the wall tops themselves stay vanilla).
        private const float CapWidth = 0.06f;
        private const float Decal = 0.008f;

        public sealed class Spec
        {
            public Vector3 Centre;
            public Quaternion Rotation = Quaternion.identity;
            public float Length = 5f;
            public float Width = 3f;
            // Local x of the hatch's middle (on the -z side) and of the back door (on the +z side; null: no door).
            public float HatchOffset;
            public float? DoorOffset;
            // HQ: every side full height, a roof, the hatch shut.
            public bool Closed;
        }

        public sealed class Shared
        {
            public Material Dark;
            public Material Glass;
            public Material Light;
            public Material Red;
            public Material Metal;
            public Material Shutter;
            // The inside of the closed trucks' walls (the body colour if unknown).
            public Material Wall;
            // The truck room's vanilla walls (MatchLotView measures them): top height and half thickness, and the top of
            // the short walls on the bottom-facing side (vanilla's "Short Wall Section", 0.805).
            public float WallTop = EndHeight;
            public float ShortWallTop = 0.805f;
            public float WallHalf = Thickness / 2f;

            public static Shared Find() => new Shared
            {
                Dark = ModUtil.FindMaterial("Plastic - Dark Grey", "Plastic - Black", "Metal - Black"),
                Glass = ModUtil.FindMaterial("Plastic - Dark Blue", "Plastic - Blue", "Plastic - Black"),
                Light = ModUtil.FindMaterial("Plastic - Yellow", "Plastic - White"),
                Red = ModUtil.FindMaterial("Plastic - Red", "Plastic - Orange"),
                Metal = ModUtil.FindMaterial("Metal - Shiny", "Metal", "Plastic - Light Grey"),
                Shutter = ModUtil.FindMaterial("Plastic - Light Grey", "Metal - Shiny", "Plastic - White"),
            };
        }

        // What TruckLook recolours: the body panels, the trim and the roof (each its own material copy), and the signs'
        // texts (TruckSign: the sign on the bottom-facing side, and the one over the window when that is another side;
        // set by TruckVisual and LobbyView).
        public sealed class Parts
        {
            public Transform Root;
            public MeshRenderer White;
            public MeshRenderer Stripe;
            public Material RoofMaterial;
            public TextMeshPro Sign;
            public TextMeshPro HatchSign;
        }

        // body: the panels' material (TruckLook gives it the hue); trim: the accents' (the hue lightened). The roof gets
        // its own copy of body.
        public static Parts Build(Transform parent, string name, Spec s, Material body, Material trim, Shared m)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.localPosition = s.Centre;
            root.localRotation = s.Rotation;

            var b = new Batches();
            float hl = s.Length / 2f;
            float hw = s.Width / 2f;
            float faceX;
            float faceZ;
            if (s.Closed)
            {
                BuildClosed(b, s);
                faceX = hl + (Thickness / 2f);
                faceZ = hw + (Thickness / 2f);
            }
            else
            {
                float off = m.WallHalf + (Skin / 2f) + 0.005f;
                BuildOpen(b, s, m, off);
                faceX = hl + off + (Skin / 2f);
                faceZ = hw + off + (Skin / 2f);
            }
            VehicleDetails(b, s, faceX, faceZ, side => Top(s, m, side), s.Closed);

            var parts = new Parts { Root = root };
            parts.White = b.Body.Build(root, "Body", body);
            parts.Stripe = b.Trim.Build(root, "Trim", trim);
            parts.RoofMaterial = TruckLook.Copy(body, $"{name} Roof");
            b.Roof.Build(root, "Roof", parts.RoofMaterial);
            b.Inner.Build(root, "Inside walls", m.Wall != null ? m.Wall : body);
            b.Dark.Build(root, "Tyres, wells and seams", m.Dark);
            b.Glass.Build(root, "Windows", m.Glass);
            b.Light.Build(root, "Headlights", m.Light);
            b.Red.Build(root, "Tail lights", m.Red);
            b.Metal.Build(root, "Hubcaps, bumper and rails", m.Metal);
            b.Shutter.Build(root, "Hatch shutter and roof box", m.Shutter);
            return parts;
        }

        // The height of the side whose outward direction is side (local, e.g. Vector3.back for the hatch side): EndHeight
        // for the closed HQ trucks; in a match the short wall's top if that side faces the bottom of the screen, else the
        // tall wall's.
        private static float Top(Spec s, Shared m, Vector3 side)
        {
            if (s.Closed)
            {
                return EndHeight;
            }
            return (s.Rotation * side).z < -0.5f ? m.ShortWallTop : m.WallTop;
        }

        private sealed class Batches
        {
            public readonly MeshBatch Body = new MeshBatch();
            public readonly MeshBatch Inner = new MeshBatch();
            public readonly MeshBatch Trim = new MeshBatch();
            public readonly MeshBatch Roof = new MeshBatch();
            public readonly MeshBatch Dark = new MeshBatch();
            public readonly MeshBatch Glass = new MeshBatch();
            public readonly MeshBatch Light = new MeshBatch();
            public readonly MeshBatch Red = new MeshBatch();
            public readonly MeshBatch Metal = new MeshBatch();
            public readonly MeshBatch Shutter = new MeshBatch();
        }

        // Everything that makes the box read as a vehicle, on the outer faces (long sides at ±faceZ, ends at ±faceX), up
        // to each side's height (top): wheels in dark wells, the cab end (+x: windshield, headlights, front bumper; side windows and a cab
        // door seam on both long sides), the rear (-x: tail lights, bumper, door seam), and panel seams.
        private static void VehicleDetails(Batches b, Spec s, float faceX, float faceZ, System.Func<Vector3, float> top, bool backSkinned)
        {
            float hl = s.Length / 2f;
            float width = 2f * faceZ;
            Quaternion axle = Quaternion.Euler(90f, 0f, 0f);
            foreach (float x in new[] { -(hl - 0.8f), hl - 0.8f })
            {
                foreach (float z in new[] { -1f, 1f })
                {
                    // The wheel well: a dark arch-shaped patch behind the wheel (not on a bare vanilla back wall).
                    if (z < 0f || backSkinned)
                    {
                        b.Dark.Cube(new Vector3(x, WheelRadius + 0.05f, z * (faceZ + 0.004f)), Quaternion.identity, new Vector3((2f * WheelRadius) + 0.16f, (2f * WheelRadius) + 0.1f, Decal));
                    }
                    b.Dark.Cylinder(new Vector3(x, WheelRadius, z * (faceZ + 0.03f)), axle, new Vector3(2f * WheelRadius, 0.05f, 2f * WheelRadius));
                    b.Metal.Cylinder(new Vector3(x, WheelRadius, z * (faceZ + 0.06f)), axle, new Vector3(0.24f, 0.01f, 0.24f));
                }
            }
            // Cab end.
            float glassTop = Mathf.Min(1.1f, top(Vector3.right) - 0.1f);
            b.Glass.Cube(new Vector3(faceX + 0.006f, glassTop - 0.22f, 0f), Quaternion.identity, new Vector3(Decal, 0.4f, width - 0.5f));
            b.Light.Cube(new Vector3(faceX + 0.02f, 0.3f, -(faceZ - 0.35f)), Quaternion.identity, new Vector3(0.04f, 0.1f, 0.22f));
            b.Light.Cube(new Vector3(faceX + 0.02f, 0.3f, faceZ - 0.35f), Quaternion.identity, new Vector3(0.04f, 0.1f, 0.22f));
            b.Metal.Cube(new Vector3(faceX + 0.05f, 0.14f, 0f), Quaternion.identity, new Vector3(0.1f, 0.12f, width + 0.06f));
            foreach (float z in backSkinned ? new[] { -1f, 1f } : new[] { -1f })
            {
                float face = z * (faceZ + 0.006f);
                float h = top(new Vector3(0f, 0f, z));
                // Side windows only on a tall wall: on a short one they would sit on the wheel well.
                if (h > 1f)
                {
                    b.Glass.Cube(new Vector3(hl - 0.55f, Mathf.Min(1.1f, h - 0.1f) - 0.2f, face), Quaternion.identity, new Vector3(0.6f, 0.34f, Decal));
                }
                b.Dark.Cube(new Vector3(hl - 1.0f, (h / 2f) + 0.05f, face), Quaternion.identity, new Vector3(0.025f, h - 0.3f, Decal));
                // Panel seams on the box.
                b.Dark.Cube(new Vector3(-(hl - 1.4f), (h / 2f) + 0.05f, face), Quaternion.identity, new Vector3(0.02f, h - 0.3f, Decal));
            }
            // Rear.
            b.Red.Cube(new Vector3(-faceX - 0.02f, 0.45f, -(faceZ - 0.3f)), Quaternion.identity, new Vector3(0.04f, 0.16f, 0.1f));
            b.Red.Cube(new Vector3(-faceX - 0.02f, 0.45f, faceZ - 0.3f), Quaternion.identity, new Vector3(0.04f, 0.16f, 0.1f));
            b.Dark.Cube(new Vector3(-faceX - 0.05f, 0.14f, 0f), Quaternion.identity, new Vector3(0.1f, 0.12f, width + 0.06f));
            float rear = top(Vector3.left);
            b.Dark.Cube(new Vector3(-faceX - 0.006f, (rear / 2f) + 0.05f, 0f), Quaternion.identity, new Vector3(Decal, rear - 0.3f, 0.025f));
        }

        // The match truck: a skin on the outside of the vanilla walls (see the class comment), off from the wall line.
        private static void BuildOpen(Batches b, Spec s, Shared m, float off)
        {
            float hl = s.Length / 2f;
            float hw = s.Width / 2f;
            float reach = hl + off + (Skin / 2f);
            float lo = s.HatchOffset - 0.5f;
            float hi = s.HatchOffset + 0.5f;
            float front = Top(s, m, Vector3.back);
            SkinAlongX(b, -reach, lo, -hw, -1f, off, front);
            SkinAlongX(b, hi, reach, -hw, -1f, off, front);
            // The back wall (opposite the hatch, the door wall) is left bare (user decision 2026-11-26: against the light
            // apron a coloured band there looked like it floated): only the vanilla wall shows, and the door leaves.
            if (s.DoorOffset.HasValue)
            {
                OpenDoors(b, s.DoorOffset.Value, hw + off + (Skin / 2f), Mathf.Min(Top(s, m, Vector3.forward), 1f));
            }
            SkinAlongZ(b, hl, 1f, hw, off, Top(s, m, Vector3.right));
            SkinAlongZ(b, -hl, -1f, hw, off, Top(s, m, Vector3.left));
        }

        // One stretch of skin on the wall line z, from x1 to x2, outside towards out1: a body-colour panel, the trim band
        // and the dark skirt on its outer face, and a trim edge along its top.
        private static void SkinAlongX(Batches b, float x1, float x2, float z, float out1, float off, float h)
        {
            float length = x2 - x1;
            if (length <= 0.01f)
            {
                return;
            }
            float cx = (x1 + x2) / 2f;
            float sz = z + (out1 * off);
            float face = sz + (out1 * ((Skin / 2f) + 0.004f));
            b.Body.Cube(new Vector3(cx, h / 2f, sz), Quaternion.identity, new Vector3(length, h, Skin));
            b.Trim.Cube(new Vector3(cx, (StripeLow + StripeHigh) / 2f, face), Quaternion.identity, new Vector3(length, StripeHigh - StripeLow, Decal));
            b.Dark.Cube(new Vector3(cx, SkirtHeight / 2f, face), Quaternion.identity, new Vector3(length, SkirtHeight, Decal));
            b.Trim.Cube(new Vector3(cx, h + (CapHeight / 2f), sz), Quaternion.identity, new Vector3(length, CapHeight, CapWidth));
        }

        private static void SkinAlongZ(Batches b, float x, float out1, float hw, float off, float h)
        {
            float width = (2f * (hw + off)) + Skin;
            float sx = x + (out1 * off);
            float face = sx + (out1 * ((Skin / 2f) + 0.004f));
            b.Body.Cube(new Vector3(sx, h / 2f, 0f), Quaternion.identity, new Vector3(Skin, h, width));
            b.Trim.Cube(new Vector3(face, (StripeLow + StripeHigh) / 2f, 0f), Quaternion.identity, new Vector3(Decal, StripeHigh - StripeLow, width));
            b.Dark.Cube(new Vector3(face, SkirtHeight / 2f, 0f), Quaternion.identity, new Vector3(Decal, SkirtHeight, width));
            b.Trim.Cube(new Vector3(sx, h + (CapHeight / 2f), 0f), Quaternion.identity, new Vector3(CapWidth, CapHeight, width));
        }

        // The HQ parked truck: closed on every side, with a roof in a darker shade and roof furniture.
        private static void BuildClosed(Batches b, Spec s)
        {
            float hl = s.Length / 2f;
            float hw = s.Width / 2f;
            SideAlongX(b, -hl, s.HatchOffset - 0.5f, -hw, -1f, EndHeight);
            SideAlongX(b, s.HatchOffset + 0.5f, hl, -hw, -1f, EndHeight);
            // The shut hatch: a sill below it, a lintel above and a grey shutter in the opening.
            SideAlongX(b, s.HatchOffset - 0.5f, s.HatchOffset + 0.5f, -hw, -1f, 0.5f);
            b.Body.Cube(new Vector3(s.HatchOffset, 1.1f, -hw), Quaternion.identity, new Vector3(1f, 0.2f, Thickness));
            b.Shutter.Cube(new Vector3(s.HatchOffset, 0.75f, -hw), Quaternion.identity, new Vector3(0.98f, 0.5f, Thickness * 0.6f));
            SideAlongX(b, -hl, hl, hw, 1f, EndHeight);
            ClosedDoors(b.Dark, b.Metal, 0f, hw, EndHeight);
            EndAlongZ(b, hl, 1f, hw);
            EndAlongZ(b, -hl, -1f, hw);

            // The roof: a darker shade of the colour, a trim edge, ribs, rails along both long edges, an AC box towards
            // the back and a vent hatch over the cab.
            float top = EndHeight + 0.08f;
            b.Roof.Cube(new Vector3(0f, EndHeight + 0.04f, 0f), Quaternion.identity, new Vector3(s.Length + Thickness, 0.08f, s.Width + Thickness));
            b.Trim.Cube(new Vector3(0f, EndHeight - 0.01f, 0f), Quaternion.identity, new Vector3(s.Length + Thickness + 0.02f, 0.04f, s.Width + Thickness + 0.02f));
            for (float x = -hl + 0.6f; x < hl - 1.2f; x += 0.6f)
            {
                b.Dark.Cube(new Vector3(x, top + 0.003f, 0f), Quaternion.identity, new Vector3(0.03f, Decal, s.Width - 0.3f));
            }
            foreach (float z in new[] { -1f, 1f })
            {
                b.Metal.Cube(new Vector3(-0.3f, top + 0.04f, z * (hw - 0.12f)), Quaternion.identity, new Vector3(s.Length - 1.4f, 0.03f, 0.04f));
                foreach (float x in new[] { -hl + 0.5f, hl - 1.1f })
                {
                    b.Metal.Cube(new Vector3(x, top + 0.02f, z * (hw - 0.12f)), Quaternion.identity, new Vector3(0.04f, 0.04f, 0.04f));
                }
            }
            b.Shutter.Cube(new Vector3(-hl + 1.3f, top + 0.12f, 0f), Quaternion.identity, new Vector3(0.9f, 0.24f, 0.8f));
            b.Dark.Cube(new Vector3(-hl + 1.3f, top + 0.245f, 0f), Quaternion.identity, new Vector3(0.6f, Decal, 0.6f));
            b.Dark.Cube(new Vector3(hl - 1.4f, top + 0.02f, 0f), Quaternion.identity, new Vector3(0.6f, 0.04f, 0.6f));
            b.Glass.Cube(new Vector3(hl - 1.4f, top + 0.045f, 0f), Quaternion.identity, new Vector3(0.5f, 0.02f, 0.5f));
        }

        // A closed truck's wall along x from x1 to x2 on the line z, height h, its outside towards out1 (+1 or -1 on z):
        // the outer half in the body colour with the trim band and the dark skirt on its outside face, the inner half plain.
        private static void SideAlongX(Batches b, float x1, float x2, float z, float out1, float h)
        {
            float length = x2 - x1;
            if (length <= 0.01f)
            {
                return;
            }
            float cx = (x1 + x2) / 2f;
            float half = Thickness / 2f;
            b.Body.Cube(new Vector3(cx, h / 2f, z + (out1 * half / 2f)), Quaternion.identity, new Vector3(length, h, half));
            b.Inner.Cube(new Vector3(cx, h / 2f, z - (out1 * half / 2f)), Quaternion.identity, new Vector3(length, h, half));
            float face = z + (out1 * (half + 0.006f));
            if (h > StripeHigh)
            {
                b.Trim.Cube(new Vector3(cx, (StripeLow + StripeHigh) / 2f, face), Quaternion.identity, new Vector3(length, StripeHigh - StripeLow, Decal));
            }
            b.Dark.Cube(new Vector3(cx, SkirtHeight / 2f, face), Quaternion.identity, new Vector3(length, SkirtHeight, Decal));
        }

        private static void EndAlongZ(Batches b, float x, float out1, float hw)
        {
            float width = (2f * hw) + Thickness;
            float half = Thickness / 2f;
            b.Body.Cube(new Vector3(x + (out1 * half / 2f), EndHeight / 2f, 0f), Quaternion.identity, new Vector3(half, EndHeight, width));
            b.Inner.Cube(new Vector3(x - (out1 * half / 2f), EndHeight / 2f, 0f), Quaternion.identity, new Vector3(half, EndHeight, width - Thickness));
            float face = x + (out1 * (half + 0.006f));
            b.Trim.Cube(new Vector3(face, (StripeLow + StripeHigh) / 2f, 0f), Quaternion.identity, new Vector3(Decal, StripeHigh - StripeLow, width));
            b.Dark.Cube(new Vector3(face, SkirtHeight / 2f, 0f), Quaternion.identity, new Vector3(Decal, SkirtHeight, width));
        }

        // The match truck's back door (the truck room's Door feature, column d, drawn by vanilla): two door leaves swung
        // 45 degrees out onto the apron from the opening's sides, each with a window and the trim band, so the opening
        // reads as the truck's back doors. Visual only.
        private static void OpenDoors(Batches b, float d, float z, float h)
        {
            const float leaf = 0.46f;
            const float t = 0.04f;
            foreach (float side in new[] { -1f, 1f })
            {
                float hinge = d + (side * 0.5f);
                Quaternion swing = Quaternion.Euler(0f, side * 45f, 0f);
                Vector3 along = swing * Vector3.forward;
                Vector3 across = swing * Vector3.right;
                var foot = new Vector3(hinge, 0f, z + 0.02f);
                var centre = foot + (along * (leaf / 2f)) + new Vector3(0f, 0.05f + ((h - 0.1f) / 2f), 0f);
                b.Body.Cube(centre, swing, new Vector3(t, h - 0.1f, leaf));
                b.Trim.Cube(new Vector3(centre.x, (StripeLow + StripeHigh) / 2f, centre.z), swing, new Vector3(t + 0.01f, StripeHigh - StripeLow, leaf));
                b.Glass.Cube(new Vector3(centre.x, h - 0.22f, centre.z) + (across * -side * 0.005f), swing, new Vector3(t + 0.01f, 0.16f, leaf * 0.6f));
                b.Metal.Cube(foot + (along * (leaf - 0.06f)) + new Vector3(0f, 0.45f, 0f), swing, new Vector3(t + 0.02f, 0.03f, 0.08f));
            }
        }

        // Closed double doors drawn on a solid back wall (the parked trucks in HQ): seams, two windows and handles, centred
        // on x.
        private static void ClosedDoors(MeshBatch dark, MeshBatch metal, float x, float z, float h)
        {
            float face = z + (Thickness / 2f) + 0.005f;
            dark.Cube(new Vector3(x, h / 2f, face), Quaternion.identity, new Vector3(0.03f, h - 0.1f, 0.01f));
            dark.Cube(new Vector3(x - 0.5f, h / 2f, face), Quaternion.identity, new Vector3(0.03f, h - 0.1f, 0.01f));
            dark.Cube(new Vector3(x + 0.5f, h / 2f, face), Quaternion.identity, new Vector3(0.03f, h - 0.1f, 0.01f));
            dark.Cube(new Vector3(x, h - 0.05f, face), Quaternion.identity, new Vector3(1.03f, 0.03f, 0.01f));
            dark.Cube(new Vector3(x - 0.25f, h - 0.3f, face), Quaternion.identity, new Vector3(0.3f, 0.2f, 0.01f));
            dark.Cube(new Vector3(x + 0.25f, h - 0.3f, face), Quaternion.identity, new Vector3(0.3f, 0.2f, 0.01f));
            metal.Cube(new Vector3(x - 0.08f, 0.55f, face + 0.01f), Quaternion.identity, new Vector3(0.04f, 0.1f, 0.02f));
            metal.Cube(new Vector3(x + 0.08f, 0.55f, face + 0.01f), Quaternion.identity, new Vector3(0.04f, 0.1f, 0.02f));
        }
    }
}
