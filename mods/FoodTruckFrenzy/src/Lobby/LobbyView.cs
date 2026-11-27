using System.Reflection;
using FoodTruckFrenzy.Identity;
using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using ModCommon;
using TMPro;
using UnityEngine;

namespace FoodTruckFrenzy.Lobby
{
    // The lobby's client side, built with the parking lot's look (ParkingLotView) on every machine from the floor plan the
    // host sent: the four parked trucks (TruckBody, closed, coloured by TruckLook from the lobby payload) and a box collider
    // per truck on the fence layer (player movement is client-side, so blocking needs a collider on every machine). The
    // zones, cards, pedestals, paint stations and signs are host entities with vanilla views.
    public static class LobbyView
    {
        // The lot rectangle (world, tile edges) of this machine's HQ, for the zone-text patch below, valid while the lot's
        // view (its root) exists: the match lot overlaps the same coordinates.
        private static Rect _lotRect;
        private static Transform _lotRoot;
        // A parked truck's sign: flat on its bottom-facing wall beside the shut hatch (TruckSign), just outside the wall's
        // half thickness, its board from SignBottom up to just under the roof.
        private const float SignGap = 0.07f;
        private const float SignBottom = Lot.TruckVisual.SignBottom;

        public static void Build(LayoutBlueprint bp, ParkingLotLayout.Plan plan, Transform root, int layer)
        {
            ParkingLotLayout.WorldRect(plan, out Vector3 min, out Vector3 max);
            _lotRect = Rect.MinMaxRect(min.x, min.z, max.x, max.z);
            _lotRoot = root;
            if (!LobbyLayout.TryCreate(bp, plan, out LobbyLayout layout, out string why))
            {
                Debug.Log($"[FTF] Lobby view: no parked trucks ({why})");
                return;
            }
            Material white = ModUtil.FindMaterial("Plastic - White", "Paint - White");
            TruckBody.Shared shared = TruckBody.Shared.Find();
            for (int k = 0; k < LobbyLayout.ParkedTrucks; k++)
            {
                var spec = new TruckBody.Spec
                {
                    Centre = layout.TruckCentres[k],
                    Rotation = layout.TruckRotation,
                    Length = LobbyLayout.TruckLength,
                    Width = LobbyLayout.TruckWidth,
                    Closed = true,
                };
                Material body = TruckLook.Copy(white, $"FTF Parked Truck {k} White");
                Material stripe = TruckLook.Copy(white, $"FTF Parked Truck {k} Stripe");
                TruckBody.Parts parts = TruckBody.Build(root, $"FTF Parked Truck {k}", spec, body, stripe, shared);
                // The sign: the same vanilla Nameplate as a match truck's, against the side facing the bottom of the screen.
                Vector3 c = parts.Root.position;
                Vector3 extent = parts.Root.rotation * new Vector3(LobbyLayout.TruckLength / 2f, 0f, LobbyLayout.TruckWidth / 2f);
                Rect footprint = Rect.MinMaxRect(c.x - Mathf.Abs(extent.x), c.z - Mathf.Abs(extent.z), c.x + Mathf.Abs(extent.x), c.z + Mathf.Abs(extent.z));
                Vector3 hatchFacing = parts.Root.rotation * Vector3.back;
                Vector3 hatchWall = c + (hatchFacing * (LobbyLayout.TruckWidth / 2f));
                TruckSign.Mount mount = TruckSign.For(footprint, hatchFacing, hatchWall).Bottom;
                parts.Sign = TruckSign.Build(parts.Root, mount, TruckSign.FitScale(mount.Span, TruckBody.EndHeight - SignBottom - 0.05f), SignGap, SignBottom, shared.Shutter);
                TruckLook.Attach(parts, TruckLook.Source.Lobby, k, body, stripe);
                var blocker = new GameObject("Parked truck collider") { layer = layer };
                blocker.transform.SetParent(parts.Root, false);
                blocker.transform.localPosition = new Vector3(0f, 1f, 0f);
                blocker.AddComponent<BoxCollider>().size = new Vector3(LobbyLayout.TruckLength, 2f, LobbyLayout.TruckWidth);
            }
            HideStartTextOnLobbyZones.HideAll();
            Debug.Log($"[FTF] Lobby view built: {LobbyLayout.ParkedTrucks} parked trucks, collider layer {LayerMask.LayerToName(layer)}");
        }

        public static bool InLot(Vector3 world) => _lotRoot != null && _lotRect.Contains(new Vector2(world.x, world.z));
    }

    // Vanilla's GroupSelector prefab carries the HQ start pad's text (FM StartGameTextView, a subview of the selector view).
    // FM StartGameTextView.UpdateView only feeds the start pad itself (CLinkedView + SBeginGameSelector + CGroupSelector),
    // so on a lobby zone the subview keeps the prefab's own text. On every machine, a selector view whose bounds lie in
    // the lot (a lobby zone) gets its start-text renderers switched off, once per view (ZoneTextHidden): when the view
    // first gets its data, and for views that already had it when the lot view was built (LobbyView.Build calls
    // HideAll, for a client joining an HQ in progress).
    [HarmonyPatch(typeof(GroupSelectorView), "UpdateData")]
    public static class HideStartTextOnLobbyZones
    {
        private static readonly FieldInfo TextField = AccessTools.Field(typeof(StartGameTextView), "Text");
        private static readonly FieldInfo DataField = AccessTools.Field(typeof(GroupSelectorView), "Data");
        private static bool _logged;

        public static void Postfix(GroupSelectorView __instance, GroupSelectorView.ViewData view_data) => Hide(__instance, view_data.Bounds.center);

        public static void HideAll()
        {
            foreach (GroupSelectorView view in Object.FindObjectsOfType<GroupSelectorView>())
            {
                if (DataField?.GetValue(view) is GroupSelectorView.ViewData data)
                {
                    Hide(view, data.Bounds.center);
                }
            }
        }

        private static void Hide(GroupSelectorView view, Vector3 centre)
        {
            if (!LobbyView.InLot(centre) || view.GetComponent<ZoneTextHidden>() != null)
            {
                return;
            }
            view.gameObject.AddComponent<ZoneTextHidden>();
            int hidden = 0;
            foreach (StartGameTextView text in view.GetComponentsInChildren<StartGameTextView>(true))
            {
                if (TextField?.GetValue(text) is TextMeshPro tmp && tmp.enabled)
                {
                    tmp.enabled = false;
                    hidden++;
                }
            }
            if (!_logged)
            {
                _logged = true;
                Debug.Log($"[FTF] Lobby zone view: {hidden} vanilla start text(s) hidden");
            }
        }
    }

    // On a lobby zone's selector view whose start text has been switched off.
    internal sealed class ZoneTextHidden : MonoBehaviour
    {
    }
}

namespace FoodTruckFrenzy.Lobby
{
    // The lobby's two signs are vanilla nameplates, whose text is sized for a restaurant's front door. On every machine,
    // a nameplate view standing in the lot (only the lobby's signs do) is drawn SignScale times larger so the host's
    // settings and the lobby's status read from the HQ camera. Visual only; the appliance keeps its tile.
    [HarmonyPatch(typeof(NameplateView), "UpdateData")]
    public static class LargerLobbySigns
    {
        private const float SignScale = 1.7f;

        public static void Postfix(NameplateView __instance)
        {
            Transform root = __instance.transform.root == __instance.transform ? __instance.transform : __instance.transform.parent;
            if (root != null && LobbyView.InLot(root.position) && root.localScale.x < SignScale)
            {
                root.localScale = Vector3.one * SignScale;
            }
        }
    }
}
