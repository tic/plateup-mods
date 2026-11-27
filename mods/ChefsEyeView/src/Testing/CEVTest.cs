using System.Collections.Generic;
using ChefsEyeView.Eye;
using ChefsEyeView.Inputs;
using Kitchen;
using KitchenData;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace ChefsEyeView.Testing
{
    // Public static hooks for the test harness's "call" command (no reference to the harness). They stand in for
    // the mouse and the toggle key, and read back what the camera and the host's interaction targeting are doing.
    // Harmless in normal play: nothing calls them.
    public static class CEVTest
    {
        private static Vector3? _mark;

        public static string SetUserOn(bool on)
        {
            EyeCamera.UserOn = on;
            return $"userOn={on}";
        }

        // Look angles in degrees (yaw 0 = world +z, 90 = +x; pitch up positive). Kept across activation.
        public static string SetLook(float yaw, float pitch)
        {
            EyeCamera.KeepYawOnActivate = true;
            EyeCamera.Yaw = Mathf.Repeat(yaw, 360f);
            EyeCamera.Pitch = Mathf.Clamp(pitch, EyeCamera.MinPitch, EyeCamera.MaxPitch);
            return $"yaw={EyeCamera.Yaw} pitch={EyeCamera.Pitch}";
        }

        // Turns the look toward a world point (x, z) from where the first-person chef stands.
        public static string AimAt(float x, float z, float pitch)
        {
            Transform root = EyeCamera.Root;
            if (root == null)
            {
                return "no first-person chef";
            }
            float yaw = Mathf.Atan2(x - root.position.x, z - root.position.z) * Mathf.Rad2Deg;
            return SetLook(yaw, pitch);
        }

        // Opens vanilla's "abandon restaurant" popup, as a QuitSection request from the first-person player would. It
        // captures every player's input, like any popup; used to check the HUD hides under popups.
        public static string OpenTestPopup()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            PlayerManager manager = world != null && world.IsCreated ? world.GetExistingSystem<PlayerManager>() : null;
            if (manager == null || EyeCamera.PlayerId == 0)
            {
                return "no player manager or first-person player";
            }
            manager.HandleNewInputData(new UserInputUpdate
            {
                SourceIdentifier = Controllers.InputSourceIdentifier.Identifier,
                Data = new Controllers.InputUpdateEvent { User = EyeCamera.PlayerId, State = new Controllers.InputState { Request = Controllers.GameStateRequest.QuitSection } },
            });
            return "requested";
        }

        // Removes every popup entity (host), closing what OpenTestPopup opened.
        public static string CloseTestPopups()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            System.Type popup = HarmonyLib.AccessTools.TypeByName("Kitchen.CPopup");
            if (world == null || !world.IsCreated || popup == null)
            {
                return "no world or CPopup type";
            }
            using EntityQuery query = world.EntityManager.CreateEntityQuery(new ComponentType(popup));
            int count = query.CalculateEntityCount();
            world.EntityManager.DestroyEntity(query);
            return $"closed {count}";
        }

        // Sets the appliance at tile (x, z) on fire on the host (vanilla CIsOnFire), so the client-side fire alert can be
        // checked without waiting for food to burn.
        public static string IgniteAppliance(float x, float z)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return "no world";
            }
            EntityManager em = world.EntityManager;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<CAppliance>(), ComponentType.ReadOnly<CPosition>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                Vector3 p = em.GetComponentData<CPosition>(e).Position;
                if (Mathf.RoundToInt(p.x) == Mathf.RoundToInt(x) && Mathf.RoundToInt(p.z) == Mathf.RoundToInt(z) && !em.HasComponent<CIsOnFire>(e))
                {
                    em.AddComponent<CIsOnFire>(e);
                    return $"ignited {GdoName(em.GetComponentData<CAppliance>(e).ID)}";
                }
            }
            return "no appliance there";
        }

        // World position (x, z) of the first appliance view whose name contains any of the comma-separated terms.
        public static Vector3 FindAppliance(string terms)
        {
            string[] parts = terms.Split(',');
            foreach (ApplianceView view in Object.FindObjectsOfType<ApplianceView>())
            {
                string name = GdoName(ApplianceDataRef(view).ApplianceID);
                foreach (string part in parts)
                {
                    if (name.IndexOf(part.Trim(), System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return view.transform.position;
                    }
                }
            }
            return new Vector3(999f, 0f, 999f);
        }

        private static readonly HarmonyLib.AccessTools.FieldRef<ProgressView, GameObject> WarningRef =
            HarmonyLib.AccessTools.FieldRefAccess<ProgressView, GameObject>("WarningIndicator");

        private static readonly HarmonyLib.AccessTools.FieldRef<ApplianceView, ApplianceView.ViewData> ApplianceDataRef =
            HarmonyLib.AccessTools.FieldRefAccess<ApplianceView, ApplianceView.ViewData>("Data");

        // Eye height above the chef's feet; a negative value restores the default.
        public static string SetEyeHeight(float height)
        {
            EyeCamera.EyeHeightOverride = height < 0f ? (float?)null : height;
            return $"eye={EyeCamera.EyeHeight}";
        }

        // Holds (true) or releases (false) the overhead peek, as the Tab / RB binding does.
        public static string SetPeek(bool on)
        {
            EyeCamera.TestPeek = on;
            return $"peek={on}";
        }

        public static string SetFeature(string key, bool on)
        {
            foreach (ModCommon.Feature feature in CEVFeatures.Set.All)
            {
                if (feature.Key == key)
                {
                    CEVFeatures.Set.SetPreference(feature, on);
                    return $"{key}={on}";
                }
            }
            return $"no feature {key}";
        }

        public sealed class ExtrasReport
        {
            public bool Peeking;
            public bool MarkerVisible;
            public int MarkerTileX;
            public int MarkerTileZ;
            public float MarkerHeight;
            public string MarkerShader;
            public Color CameraBackground;
            public int TurnedIndicators;
            public int PlacedHeldItems;
            public float BlendSeconds;
            public int Tickets;
            public bool QueueTicket;
            public int QueueTickets;
            public int Alerts;
            public List<string> AlertLabels = new List<string>();
            public int IconsRendered;
            public List<string> TicketLines = new List<string>();
            public string MarkerSource;
            public string MarkerTiles;
            public Vector3 MarkerTile;
            public int PlacedTools;
            public float EyeWeight;
            public bool HudVisible;
            public bool InputBlocked;
            public float SentMagnitude;
            public bool RemoteWouldWalk;
            public float RemoteDeadzone;
            // Rail BURNING alerts, and vanilla progress bars currently showing their warning sign (they must match).
            public int BurningAlerts;
            public int VanillaBurnWarnings;
            public bool BurningMatchesVanilla;
        }

        // Stage 2-4 state: peek, target marker, sky colour, render tweaks, and the ticket rail as text.
        public static ExtrasReport Extras()
        {
            ChefsEyeView.Hud.ViewScan.Tick(force: true);
            UnityEngine.Camera cam = UnityEngine.Camera.main;
            Cinemachine.CinemachineBrain brain = cam != null ? cam.GetComponent<Cinemachine.CinemachineBrain>() : null;
            ExtrasReport report = new ExtrasReport
            {
                Peeking = EyeCamera.Peeking,
                MarkerVisible = TargetMarker.Visible,
                MarkerTileX = TargetMarker.Tile.x,
                MarkerTileZ = TargetMarker.Tile.y,
                MarkerHeight = TargetMarker.Height,
                MarkerShader = TargetMarker.ShaderName,
                CameraBackground = cam != null ? cam.backgroundColor : Color.clear,
                TurnedIndicators = RenderTweaks.LastIndicatorCount,
                PlacedHeldItems = RenderTweaks.LastHeldCount,
                BlendSeconds = brain != null ? brain.m_DefaultBlend.m_Time : -1f,
                Tickets = ChefsEyeView.Hud.ViewScan.Tickets.Count,
                QueueTicket = ChefsEyeView.Hud.ViewScan.Queue != null,
                QueueTickets = ChefsEyeView.Hud.ViewScan.Queues.Count,
                Alerts = ChefsEyeView.Hud.ViewScan.Alerts.Count,
                IconsRendered = ChefsEyeView.Hud.DishIcons.Rendered,
                MarkerSource = TargetMarker.Source,
                MarkerTiles = TargetMarker.Tiles,
                MarkerTile = new Vector3(TargetMarker.Tile.x, 0f, TargetMarker.Tile.y),
                PlacedTools = RenderTweaks.LastToolCount,
                EyeWeight = EyeCamera.EyeWeight,
                HudVisible = EyeCamera.HudVisible,
                InputBlocked = EyeCamera.InputBlocked,
                SentMagnitude = ChefsEyeView.Inputs.SentMovement.LastSent.magnitude,
                RemoteWouldWalk = ChefsEyeView.Inputs.SentMovement.RemoteWouldWalk,
                RemoteDeadzone = ChefsEyeView.Inputs.SentMovement.RemoteDeadzone,
            };
            foreach (ChefsEyeView.Hud.Alert alert in ChefsEyeView.Hud.ViewScan.Alerts)
            {
                report.AlertLabels.Add(alert.Label);
                report.BurningAlerts += alert.Label == "BURNING" ? 1 : 0;
            }
            foreach (ProgressView view in Object.FindObjectsOfType<ProgressView>())
            {
                GameObject warning = WarningRef(view);
                if (view.gameObject.activeInHierarchy && warning != null && warning.activeSelf)
                {
                    report.VanillaBurnWarnings++;
                }
            }
            report.BurningMatchesVanilla = report.BurningAlerts == report.VanillaBurnWarnings;
            foreach (ChefsEyeView.Hud.Ticket t in ChefsEyeView.Hud.ViewScan.Tickets)
            {
                List<string> dishes = new List<string>();
                foreach (ChefsEyeView.Hud.OwedDish d in t.Owed)
                {
                    dishes.Add(d.Hidden ? "?" : ChefsEyeView.Hud.DishIcons.Name(d.ItemID));
                }
                report.TicketLines.Add($"{ChefsEyeView.Hud.ViewScan.PhaseLabel(t.Reason)} patience={(t.HasPatience ? t.Patience.ToString("0.00") : "-")} "
                    + $"urgent={t.Urgent} at ({t.Position.x:0.0},{t.Position.z:0.0}) owed=[{string.Join(", ", dishes)}]");
            }
            return report;
        }

        public sealed class ViewSourceReport
        {
            public bool HasRegistry;
            public List<string> Lines = new List<string>();
            // Views FindObjectsOfType sees that the registry pass misses (must be 0), and the total it sees.
            public int Missing;
            public int Found;
        }

        // ViewCache reads the game's view registry instead of FindObjectsOfType; this checks it sees the same views.
        public static ViewSourceReport ViewSourceCheck()
        {
            ViewSourceReport report = new ViewSourceReport { HasRegistry = ViewCache.EntityViews() != null };
            ViewCache.Tick(force: true);
            Compare(report, "CustomerIndicatorView", Object.FindObjectsOfType<CustomerIndicatorView>(), ViewCache.Customers);
            Compare(report, "ProgressView", Object.FindObjectsOfType<ProgressView>(), ViewCache.Progress);
            Compare(report, "PlayerPingView", Object.FindObjectsOfType<PlayerPingView>(), ViewCache.Pings);
            Compare(report, "EventIndicatorView", Object.FindObjectsOfType<EventIndicatorView>(), ViewCache.Events);
            Compare(report, "ItemCollectionView", Object.FindObjectsOfType<ItemCollectionView>(), ViewCache.Collections);
            Compare(report, "ApplianceView", Object.FindObjectsOfType<ApplianceView>(), ViewCache.Appliances);
            List<PlayerView> players = new List<PlayerView>();
            ViewCache.FindViews(players);
            Compare(report, "PlayerView", Object.FindObjectsOfType<PlayerView>(), players);
            return report;
        }

        private static void Compare<T>(ViewSourceReport report, string name, T[] found, List<T> cached) where T : Object
        {
            HashSet<T> set = new HashSet<T>(cached);
            int missing = 0;
            foreach (T t in found)
            {
                missing += set.Contains(t) ? 0 : 1;
            }
            report.Missing += missing;
            report.Found += found.Length;
            report.Lines.Add($"{name}: find {found.Length}, registry {cached.Count}, missing {missing}");
        }

        // Switches the eye to the first version's (judder-prone) smoothing, to show fp-smooth's metric catches it.
        public static string SetLegacySmoothing(bool on)
        {
            EyeCamera.TestLegacySmoothing = on;
            return $"legacySmoothing={on}";
        }

        // Treat the first-person player as a keyboard and mouse player in a focused window (cursor lock and hiding).
        public static string SetMouseLook(bool on)
        {
            EyeCamera.TestMouseLook = on;
            return $"mouseLook={on}";
        }

        private static Controllers.InputLock.Lock? _menuLock;

        // Takes (true) or releases (false) a global input lock on this machine's input source, the lock a local menu
        // (pause menu) takes while it is open.
        public static string SetMenuLock(bool on)
        {
            if (!(Controllers.InputSourceIdentifier.DefaultInputSource is Controllers.BaseInputSource source))
            {
                return "no input source";
            }
            if (on && _menuLock == null)
            {
                _menuLock = source.SetLock(Controllers.PlayerLockState.PauseAll);
            }
            else if (!on && _menuLock != null)
            {
                source.ReleaseLock(_menuLock.Value);
                _menuLock = null;
            }
            return $"menuLock={_menuLock != null} globalLocked={source.GlobalLock.IsLocked}";
        }

        public sealed class CursorReport
        {
            public bool Visible;
            public string LockState;
            public bool CevLocked;
            public bool Active;
            public bool InputBlocked;
            public bool Focused;
            // What vanilla's MouseUI rule gives right now (mouse moved in the last 10 s); off first person, Visible
            // must equal it.
            public bool VanillaVisible;
            public bool MatchesVanilla;
        }

        private static readonly HarmonyLib.AccessTools.FieldRef<Controllers.MouseUI, float> LastMoveTimeRef =
            HarmonyLib.AccessTools.FieldRefAccess<Controllers.MouseUI, float>("LastMoveTime");

        public static CursorReport Cursor()
        {
            Controllers.MouseUI mouse = Controllers.MouseUI.Main;
            CursorReport report = new CursorReport
            {
                Visible = UnityEngine.Cursor.visible,
                LockState = UnityEngine.Cursor.lockState.ToString(),
                CevLocked = CursorControl.Locked,
                Active = EyeCamera.Active,
                InputBlocked = EyeCamera.InputBlocked,
                Focused = Application.isFocused,
                VanillaVisible = mouse != null && Time.realtimeSinceStartup - LastMoveTimeRef(mouse) < 10f,
            };
            report.MatchesVanilla = report.Visible == report.VanillaVisible;
            return report;
        }

        public static string SetSnapFacing(bool on)
        {
            CEVSettings.SnapFacing = on;
            return $"snap={on}";
        }

        public sealed class StateReport
        {
            public bool FeatureOn;
            public bool UserOn;
            public bool Active;
            public string Reason;
            public string Scene;
            public bool Prep;
            public int LocalPlayers;
            public int PlayerId;
            public float Yaw;
            public float Pitch;
            public float BodyYaw;
            public float EyeHeight;
            public Vector3 ChefPos;
            public float ChefYaw;
            public Vector3 CameraPos;
            public float CameraYaw;
            public float CameraPitch;
            public float CameraFov;
            public float CameraNear;
            public string LiveVcam;
            public int HiddenRenderers;
            public int SkippedRenderers;
            public bool CursorLocked;
            public Vector2 LastSent;
            public Vector3 LastMovementVector;
        }

        public static StateReport State()
        {
            UnityEngine.Camera cam = UnityEngine.Camera.main;
            Transform root = EyeCamera.Root;
            Cinemachine.CinemachineBrain brain = cam != null ? cam.GetComponent<Cinemachine.CinemachineBrain>() : null;
            return new StateReport
            {
                FeatureOn = CEVFeatures.FirstPersonOn,
                UserOn = EyeCamera.UserOn,
                Active = EyeCamera.Active,
                Reason = EyeCamera.Reason,
                Scene = GameInfo.CurrentScene.ToString(),
                Prep = GameInfo.IsPreparationTime,
                LocalPlayers = EyeCamera.LocalPlayers,
                PlayerId = EyeCamera.PlayerId,
                Yaw = EyeCamera.Yaw,
                Pitch = EyeCamera.Pitch,
                BodyYaw = EyeCamera.BodyYaw,
                EyeHeight = EyeCamera.EyeHeight,
                ChefPos = root != null ? root.position : Vector3.zero,
                ChefYaw = root != null ? root.eulerAngles.y : -1f,
                CameraPos = cam != null ? cam.transform.position : Vector3.zero,
                CameraYaw = cam != null ? cam.transform.eulerAngles.y : -1f,
                CameraPitch = cam != null ? -Mathf.DeltaAngle(0f, cam.transform.eulerAngles.x) : 0f,
                CameraFov = cam != null ? cam.fieldOfView : 0f,
                CameraNear = cam != null ? cam.nearClipPlane : 0f,
                LiveVcam = brain != null && brain.ActiveVirtualCamera != null ? brain.ActiveVirtualCamera.Name : "none",
                HiddenRenderers = BodyHider.Count,
                SkippedRenderers = BodyHider.Skipped,
                CursorLocked = CursorControl.Locked,
                LastSent = SentMovement.LastSent,
                LastMovementVector = WalkingPatch.LastMovementVector,
            };
        }

        public sealed class TargetReport
        {
            public bool Found;
            public string Type;
            public string Result;
            public Vector3 PlayerPos;
            public float PlayerYaw;
            public Vector3 InputMovement;
            public Vector3 Location;
            // Direction from the chef to the host's target point, in degrees like the look yaw.
            public float LocationYaw;
            public float LocationDistance;
            // |LocationYaw - look yaw| in degrees (0..180): 0 means the host aims where the camera looks. While the chef
            // moves, Location is from the host's previous frame, so this drifts by a few degrees; use InputErrorFromLook.
            public float ErrorFromLook;
            // |direction of the movement the host received - look yaw|, or -1 when the host received no movement.
            public float InputErrorFromLook = -1f;
            public bool HasTarget;
            public Vector3 TargetPos;
            public string TargetName;
            public string Held;
        }

        // The host's view of the first-person player's (or the only player's) current interaction attempt.
        public static TargetReport Target()
        {
            TargetReport report = new TargetReport();
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return report;
            }
            EntityManager em = world.EntityManager;
            Entity player = FindPlayer(em);
            if (player == Entity.Null)
            {
                return report;
            }
            CPosition pos = em.GetComponentData<CPosition>(player);
            Quaternion rotation = pos.Rotation;
            report.PlayerPos = pos.Position;
            report.PlayerYaw = rotation.eulerAngles.y;
            if (em.HasComponent<CInputData>(player))
            {
                Vector2 m = em.GetComponentData<CInputData>(player).State.Movement;
                report.InputMovement = new Vector3(m.x, 0f, m.y);
                if (m.sqrMagnitude > 0.0001f)
                {
                    float inputYaw = Mathf.Atan2(m.x, m.y) * Mathf.Rad2Deg;
                    report.InputErrorFromLook = Mathf.Abs(Mathf.DeltaAngle(inputYaw, EyeCamera.BodyYaw));
                }
            }
            if (em.HasComponent<CItemHolder>(player))
            {
                Entity held = em.GetComponentData<CItemHolder>(player).HeldItem;
                report.Held = held != Entity.Null && em.HasComponent<CItem>(held) ? GdoName(em.GetComponentData<CItem>(held).ID) : null;
            }
            if (!em.HasComponent<CAttemptingInteraction>(player))
            {
                return report;
            }
            CAttemptingInteraction attempt = em.GetComponentData<CAttemptingInteraction>(player);
            report.Found = true;
            report.Type = attempt.Type.ToString();
            report.Result = attempt.Result.ToString();
            report.Location = attempt.Location;
            Vector3 offset = report.Location - report.PlayerPos;
            offset.y = 0f;
            report.LocationDistance = offset.magnitude;
            report.LocationYaw = Mathf.Repeat(Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg, 360f);
            if (report.LocationYaw >= 359.95f)
            {
                report.LocationYaw = 0f;
            }
            report.ErrorFromLook = Mathf.Abs(Mathf.DeltaAngle(report.LocationYaw, EyeCamera.BodyYaw));
            Entity target = attempt.Target;
            if (target != Entity.Null && em.Exists(target))
            {
                report.HasTarget = true;
                if (em.HasComponent<CPosition>(target))
                {
                    report.TargetPos = em.GetComponentData<CPosition>(target).Position;
                }
                if (em.HasComponent<CAppliance>(target))
                {
                    report.TargetName = GdoName(em.GetComponentData<CAppliance>(target).ID);
                }
            }
            return report;
        }

        public sealed class DeltaReport
        {
            public Vector3 Start;
            public Vector3 End;
            public float Distance;
            // Direction of travel in degrees like the look yaw (0 = +z, 90 = +x).
            public float Heading;
            // Heading relative to the look yaw, -180..180: 0 forward, 90 right, -90 left, +-180 back.
            public float HeadingRelativeToLook;
        }

        public static string MarkPosition()
        {
            _mark = PlayerPosition();
            return _mark.HasValue ? $"mark {_mark.Value}" : "no player";
        }

        public static DeltaReport DeltaSinceMark()
        {
            Vector3? end = PlayerPosition();
            if (!_mark.HasValue || !end.HasValue)
            {
                return new DeltaReport();
            }
            Vector3 d = end.Value - _mark.Value;
            d.y = 0f;
            float heading = Mathf.Repeat(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 360f);
            return new DeltaReport
            {
                Start = _mark.Value,
                End = end.Value,
                Distance = d.magnitude,
                Heading = heading,
                HeadingRelativeToLook = Mathf.DeltaAngle(EyeCamera.BodyYaw, heading),
            };
        }

        public static List<string> Probe() => CEVProbe.Run();

        private static Vector3? PlayerPosition()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return null;
            }
            Entity player = FindPlayer(world.EntityManager);
            return player == Entity.Null ? (Vector3?)null : (Vector3)world.EntityManager.GetComponentData<CPosition>(player).Position;
        }

        // The first-person player if there is one, else the first local-looking player (lowest ID).
        private static Entity FindPlayer(EntityManager em)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<CPlayer>(), ComponentType.ReadOnly<CPosition>());
            using NativeArray<Entity> players = query.ToEntityArray(Allocator.Temp);
            int wanted = EyeCamera.PlayerId;
            if (wanted == 0)
            {
                foreach (PlayerView view in Object.FindObjectsOfType<PlayerView>())
                {
                    if (EyeCamera.MovingTransform(view) != null && EyeCamera.PlayerIdOf(view) != 0
                        && HarmonyLib.AccessTools.Field(typeof(PlayerView), "IsMyPlayer")?.GetValue(view) is bool mine && mine)
                    {
                        wanted = EyeCamera.PlayerIdOf(view);
                        break;
                    }
                }
            }
            foreach (Entity e in players)
            {
                if (em.GetComponentData<CPlayer>(e).ID == wanted)
                {
                    return e;
                }
            }
            return Entity.Null;
        }

        private static string GdoName(int id) =>
            GameData.Main != null && GameData.Main.TryGet(id, out GameDataObject gdo, false) && gdo != null ? gdo.name : id.ToString();
    }
}
