using System;
using System.Collections;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace MechChef
{
    // Screenshots from inside the game, so they don't depend on the window being in front.
    // - "screen": ScreenCapture.CaptureScreenshotAsTexture at end of frame (the back buffer, includes UI).
    // - "camera": renders every enabled camera, lowest depth first, into a RenderTexture. Doesn't need the back
    //   buffer, so it is the candidate for a minimized window. Which of the two works in which window state is what
    //   the Phase 0 probe measures.
    // Each result carries luminance stats so a script can tell a black or flat image from a real one.
    internal sealed class CaptureJob
    {
        public string Name;
        public string Method;
        public bool Done;
        public JObject Result = new JObject();
    }

    internal static class Capture
    {
        public static CaptureJob Start(string name, string method, bool keepOverlay = false)
        {
            CaptureJob job = new CaptureJob { Name = name, Method = method };
            // Set before this frame's OnGUI, so the frame captured at its end is drawn without the overlay.
            Overlay.Suppressed = !keepOverlay;
            Harness.Behaviour.StartCoroutine(Run(job));
            return job;
        }

        private static IEnumerator Run(CaptureJob job)
        {
            yield return new WaitForEndOfFrame();
            if (job.Method == "screen" || job.Method == "both")
            {
                job.Result["screen"] = Save(job.Name + (job.Method == "both" ? "-screen" : ""), CaptureScreen);
            }
            if (job.Method == "camera" || job.Method == "both")
            {
                job.Result["camera"] = Save(job.Name + (job.Method == "both" ? "-camera" : ""), CaptureCameras);
            }
            Overlay.Suppressed = false;
            job.Done = true;
        }

        // Fallback when end of frame never comes (e.g. the player stops rendering while minimized): render the cameras
        // right away, outside the frame.
        public static JObject CameraNow(string name) => Save(name + "-camera-direct", CaptureCameras);

        private static JObject Save(string name, Func<Texture2D> capture)
        {
            Texture2D tex = null;
            try
            {
                tex = capture();
                if (tex == null)
                {
                    return new JObject { ["ok"] = false, ["error"] = "no image" };
                }
                string dir = Path.Combine(Harness.OutDir, "screenshots");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, Sanitize(name) + ".png");
                File.WriteAllBytes(path, tex.EncodeToPNG());
                JObject stats = Stats(tex);
                stats["ok"] = true;
                stats["path"] = path;
                stats["width"] = tex.width;
                stats["height"] = tex.height;
                return stats;
            }
            catch (Exception e)
            {
                return new JObject { ["ok"] = false, ["error"] = e.Message };
            }
            finally
            {
                if (tex != null)
                {
                    UnityEngine.Object.Destroy(tex);
                }
            }
        }

        private static Texture2D CaptureScreen() => ScreenCapture.CaptureScreenshotAsTexture();

        private static Texture2D CaptureCameras()
        {
            int w = Mathf.Max(Screen.width, 64);
            int h = Mathf.Max(Screen.height, 64);
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            RenderTexture previousActive = RenderTexture.active;
            try
            {
                RenderTexture.active = rt;
                GL.Clear(true, true, Color.black);
                foreach (Camera cam in Camera.allCameras.Where(c => c.enabled && c.gameObject.activeInHierarchy).OrderBy(c => c.depth))
                {
                    RenderTexture old = cam.targetTexture;
                    cam.targetTexture = rt;
                    cam.Render();
                    cam.targetTexture = old;
                }
                RenderTexture.active = rt;
                Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                return tex;
            }
            finally
            {
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        // Mean and standard deviation of luminance (0-255) over a grid of samples. A flat image (all black, or one
        // colour) has a tiny deviation.
        private static JObject Stats(Texture2D tex)
        {
            double sum = 0;
            double sumSq = 0;
            int n = 0;
            int stepX = Mathf.Max(1, tex.width / 64);
            int stepY = Mathf.Max(1, tex.height / 64);
            for (int y = 0; y < tex.height; y += stepY)
            {
                for (int x = 0; x < tex.width; x += stepX)
                {
                    Color c = tex.GetPixel(x, y);
                    double l = ((0.2126 * c.r) + (0.7152 * c.g) + (0.0722 * c.b)) * 255.0;
                    sum += l;
                    sumSq += l * l;
                    n++;
                }
            }
            double mean = n > 0 ? sum / n : 0;
            double sd = n > 0 ? Math.Sqrt(Math.Max(0, (sumSq / n) - (mean * mean))) : 0;
            return new JObject
            {
                ["meanLuma"] = Math.Round(mean, 1),
                ["sdLuma"] = Math.Round(sd, 1),
                ["blank"] = sd < 3.0,
            };
        }

        private static string Sanitize(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(c, '_');
            }
            return name;
        }
    }
}
