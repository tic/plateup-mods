using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ChefsEyeView.Eye;
using Cinemachine;
using Kitchen;
using UnityEngine;

namespace ChefsEyeView.Testing
{
    // Stage 0 measurements that the decompiled code can't answer (scene and prefab data): the vanilla camera and
    // brain, every camera, the local chef's rigidbody/colliders/renderer heights, wall and appliance heights.
    // Each line is also logged with the [CEV] prefix.
    public static class CEVProbe
    {
        public static List<string> Run()
        {
            List<string> lines = new List<string>();
            try
            {
                Cameras(lines);
                Chef(lines);
                Walls(lines);
                Appliances(lines);
                Rendering(lines);
            }
            catch (System.Exception e)
            {
                lines.Add("probe failed: " + e);
            }
            foreach (string line in lines)
            {
                Debug.Log($"{Mod.LogPrefix} Probe: {line}");
            }
            return lines;
        }

        private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        private static string V(Vector3 v) => $"({F(v.x)}, {F(v.y)}, {F(v.z)})";

        private static void Cameras(List<string> lines)
        {
            UnityEngine.Camera main = UnityEngine.Camera.main;
            foreach (UnityEngine.Camera cam in UnityEngine.Camera.allCameras)
            {
                lines.Add($"camera '{cam.name}' main={cam == main} depth={F(cam.depth)} pos={V(cam.transform.position)} euler={V(cam.transform.eulerAngles)} "
                    + $"fov={F(cam.fieldOfView)} ortho={cam.orthographic} near={F(cam.nearClipPlane)} far={F(cam.farClipPlane)} clear={cam.clearFlags} "
                    + $"bg={cam.backgroundColor} target={(cam.targetTexture != null ? cam.targetTexture.width + "x" + cam.targetTexture.height : "screen")} "
                    + $"components=[{string.Join(", ", cam.GetComponents<Component>().Select(c => c.GetType().Name))}]");
            }
            CinemachineBrain brain = main != null ? main.GetComponent<CinemachineBrain>() : null;
            if (brain != null)
            {
                lines.Add($"brain update={brain.m_UpdateMethod} blendUpdate={brain.m_BlendUpdateMethod} defaultBlend={brain.m_DefaultBlend.m_Style} {F(brain.m_DefaultBlend.m_Time)}s "
                    + $"customBlends={(brain.m_CustomBlends != null ? brain.m_CustomBlends.name : "none")} live={(brain.ActiveVirtualCamera != null ? brain.ActiveVirtualCamera.Name : "none")}");
            }
            else
            {
                lines.Add("brain: none on the main camera");
            }
            CinemachineVirtualCamera vanilla = EyeCamera.VanillaVcam;
            if (vanilla == null && Session.GameCreator != null)
            {
                vanilla = HarmonyLib.AccessTools.Field(typeof(GameCreator), "CinemachineCamera")?.GetValue(Session.GameCreator) as CinemachineVirtualCamera;
            }
            if (vanilla != null)
            {
                lines.Add($"vanilla vcam '{vanilla.name}' priority={vanilla.Priority} pos={V(vanilla.transform.position)} euler={V(vanilla.transform.eulerAngles)} "
                    + $"lens fov={F(vanilla.m_Lens.FieldOfView)} near={F(vanilla.m_Lens.NearClipPlane)} far={F(vanilla.m_Lens.FarClipPlane)} "
                    + $"state pos={V(vanilla.State.FinalPosition)} euler={V(vanilla.State.FinalOrientation.eulerAngles)}");
            }
            if (EyeCamera.Vcam != null)
            {
                lines.Add($"eye vcam priority={EyeCamera.Vcam.Priority} enabled={EyeCamera.Vcam.enabled}");
            }
            lines.Add($"mirrors={Object.FindObjectsOfType<Mirror>().Length}");
        }

        private static void Chef(List<string> lines)
        {
            foreach (PlayerView view in Object.FindObjectsOfType<PlayerView>())
            {
                Transform root = EyeCamera.MovingTransform(view);
                lines.Add($"player view id={EyeCamera.PlayerIdOf(view)} name='{view.name}' viewPos={V(view.transform.position)} root='{(root != null ? root.name : "?")}' rootIsView={root == view.transform}");
                foreach (Rigidbody body in view.GetComponentsInChildren<Rigidbody>(true))
                {
                    lines.Add($"  rigidbody '{body.name}' interpolation={body.interpolation} mass={F(body.mass)} drag={F(body.drag)} kinematic={body.isKinematic} detect={body.collisionDetectionMode}");
                }
                foreach (Collider collider in view.GetComponentsInChildren<Collider>(true))
                {
                    string shape = collider is CapsuleCollider c ? $"capsule r={F(c.radius)} h={F(c.height)} centre={V(c.center)}"
                        : collider is SphereCollider s ? $"sphere r={F(s.radius)} centre={V(s.center)}"
                        : collider is BoxCollider b ? $"box size={V(b.size)} centre={V(b.center)}"
                        : collider.GetType().Name;
                    lines.Add($"  collider '{collider.name}' {shape} trigger={collider.isTrigger} worldBounds={V(collider.bounds.size)}");
                }
                float baseY = root != null ? root.position.y : view.transform.position.y;
                List<Renderer> renderers = view.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).ToList();
                if (renderers.Count > 0)
                {
                    Bounds all = renderers[0].bounds;
                    foreach (Renderer r in renderers)
                    {
                        all.Encapsulate(r.bounds);
                    }
                    lines.Add($"  renderers={renderers.Count} total height above root={F(all.max.y - baseY)} size={V(all.size)}");
                    foreach (Renderer r in renderers.OrderByDescending(r => r.bounds.max.y).Take(12))
                    {
                        lines.Add($"  renderer '{r.name}' ({r.GetType().Name}) bottom={F(r.bounds.min.y - baseY)} top={F(r.bounds.max.y - baseY)} shadow={r.shadowCastingMode}");
                    }
                }
            }
        }

        private static void Walls(List<string> lines)
        {
            LayoutView layout = Object.FindObjectOfType<LayoutView>();
            if (layout == null || layout.Builder == null)
            {
                lines.Add("walls: no layout view");
                return;
            }
            LayoutPrefabSet prefabs = layout.Builder.Prefabs;
            if (prefabs != null)
            {
                lines.Add($"layout prefabs wall='{Name(prefabs.WallPrefab)}' short='{Name(prefabs.ShortWallPrefab)}' hatch='{Name(prefabs.HatchPrefab)}' fence='{Name(prefabs.FencePrefab)}'");
            }
            foreach (IGrouping<string, Wall> group in layout.Builder.Walls.Where(w => w.Collider != null).GroupBy(w => w.Collider.gameObject.name + (w.IsExternal ? " (external)" : " (internal)")))
            {
                Wall sample = group.First();
                Renderer[] renderers = sample.Collider.GetComponentsInChildren<Renderer>(true);
                float top = renderers.Length > 0 ? renderers.Max(r => r.bounds.max.y) : -1f;
                lines.Add($"wall '{group.Key}' count={group.Count()} renderTop={F(top)} colliderSize={V(sample.Collider.size)} colliderTop={F(sample.Collider.bounds.max.y)}");
            }
            foreach (Door door in layout.Builder.Doors.Take(3))
            {
                if (door.DoorGameObject != null)
                {
                    Renderer[] renderers = door.DoorGameObject.GetComponentsInChildren<Renderer>(true);
                    lines.Add($"door '{door.DoorGameObject.name}' renderTop={F(renderers.Length > 0 ? renderers.Max(r => r.bounds.max.y) : -1f)}");
                }
            }
        }

        private static string Name(GameObject go) => go != null ? go.name : "null";

        private static void Appliances(List<string> lines)
        {
            HashSet<string> seen = new HashSet<string>();
            foreach (ApplianceView view in Object.FindObjectsOfType<ApplianceView>())
            {
                if (!seen.Add(view.name) || seen.Count > 12)
                {
                    continue;
                }
                Renderer[] renderers = view.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).ToArray();
                float top = renderers.Length > 0 ? renderers.Max(r => r.bounds.max.y) : -1f;
                lines.Add($"appliance '{view.name}' at {V(view.transform.position)} renderTop={F(top)}");
            }
        }

        private static void Rendering(List<string> lines)
        {
            object pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            string shadowDistance = pipeline?.GetType().GetProperty("shadowDistance")?.GetValue(pipeline)?.ToString() ?? "?";
            lines.Add($"pipeline={(pipeline != null ? pipeline.GetType().Name : "builtin")} shadowDistance={shadowDistance} fog={RenderSettings.fog} "
                + $"quality={QualitySettings.names[QualitySettings.GetQualityLevel()]} fixedDelta={F(Time.fixedDeltaTime)} skybox={(RenderSettings.skybox != null ? RenderSettings.skybox.name : "none")}");
        }
    }
}
