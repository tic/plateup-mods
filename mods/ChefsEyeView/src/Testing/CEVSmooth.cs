using System;
using System.Collections.Generic;
using System.Globalization;
using ChefsEyeView.Eye;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace ChefsEyeView.Testing
{
    // Frame-pacing recorder for the "stutter while looking around" investigation and the fp-smooth regression scenario.
    //
    // Start(seconds, yawRate) records one sample per rendered frame (from beginCameraRendering of the main camera, so
    // the camera already has its final pose for that frame) and, while first person is live, turns the look at a
    // constant yawRate deg/s (EyeCamera.TestYawRate), the stand-in for a perfectly steady mouse. Result() then reports:
    // - frame pacing: dt median / p99 / max and hitches (dt over 1.6x the median and 6 ms above it), with what CEV did
    //   on the frames around each hitch (CEVPerf flags, CEV ms, GC collections);
    // - GC: collections and managed bytes allocated per second (sum of positive GC.GetTotalMemory steps);
    // - CEV's own cost per frame (EyeCamera tick, render tweaks, IMGUI overlay);
    // - camera yaw per frame against the commanded rate x deltaTime;
    // - eye smoothness while walking: eye speed per frame (|camera position step| / deltaTime) against the chef's speed
    //   between its last two physics positions. A correctly interpolated eye has ratio 1 every frame (within a step).
    // Test-only; nothing calls it in normal play.
    public static class CEVSmooth
    {
        private const int MaxFrames = 30000;
        private const float HitchFactor = 1.6f;
        private const float HitchMinExtraMs = 6f;
        private const float MovingSpeed = 1f;
        private const float SpeedDeviation = 0.25f;

        private struct Frame
        {
            public float Time;
            public float Dt;
            public float GameDt;
            public int Steps;
            public float Yaw;
            public Vector3 Cam;
            public Vector3 Root;
            public float RefSpeed;
            public int Gc;
            public long Mem;
            public double CevMs;
            public string CevSplit;
            public int Flags;
            public bool Live;
        }

        private static readonly Frame[] _frames = new Frame[MaxFrames];
        private static readonly List<(float Time, Vector3 Pos)> _physics = new List<(float, Vector3)>();
        private static int _count;
        private static bool _registered;
        private static bool _recording;
        private static float _end;
        private static float _yawRate;
        private static float _lastFixed;
        private static int _lastFrame = -1;
        private static string _label = "";

        public static string Start(float seconds, float yawRate, string label)
        {
            if (!_registered)
            {
                _registered = true;
                RenderPipelineManager.beginCameraRendering += Sample;
            }
            _count = 0;
            _physics.Clear();
            _label = label ?? "";
            _yawRate = yawRate;
            _end = Time.unscaledTime + seconds;
            _lastFixed = Time.fixedTime;
            CEVPerf.TickTicks = CEVPerf.RenderTicks = CEVPerf.GuiTicks = 0;
            CEVPerf.Flags = 0;
            CEVPerf.Enabled = true;
            EyeCamera.TestYawRate = yawRate;
            _recording = true;
            return $"recording {seconds} s at {yawRate} deg/s ({_label})";
        }

        public static bool Recording => _recording;

        private static void Stop()
        {
            _recording = false;
            CEVPerf.Enabled = false;
            EyeCamera.TestYawRate = 0f;
        }

        private static void Sample(ScriptableRenderContext context, UnityEngine.Camera camera)
        {
            if (!_recording || camera == null || camera != UnityEngine.Camera.main || Time.frameCount == _lastFrame)
            {
                return;
            }
            _lastFrame = Time.frameCount;
            if (Time.unscaledTime >= _end || _count >= MaxFrames)
            {
                Stop();
                return;
            }
            Transform root = EyeCamera.Root;
            Vector3 rootPos = root != null ? root.position : Vector3.zero;
            int steps = Mathf.RoundToInt((Time.fixedTime - _lastFixed) / Mathf.Max(0.001f, Time.fixedDeltaTime));
            _lastFixed = Time.fixedTime;
            if (steps > 0)
            {
                _physics.Add((Time.fixedTime, rootPos));
            }
            // The speed of the physics segment the eye is crossing now (between the last two physics positions): a
            // correctly interpolated eye moves at exactly this speed.
            float refSpeed = 0f;
            int n = _physics.Count;
            if (n >= 2 && _physics[n - 1].Time > _physics[n - 2].Time)
            {
                Vector3 d = _physics[n - 1].Pos - _physics[n - 2].Pos;
                d.y = 0f;
                refSpeed = d.magnitude / (_physics[n - 1].Time - _physics[n - 2].Time);
            }
            if (_physics.Count > 64)
            {
                _physics.RemoveRange(0, 32);
            }
            _frames[_count++] = new Frame
            {
                Time = Time.unscaledTime,
                Dt = Time.unscaledDeltaTime,
                GameDt = Time.deltaTime,
                Steps = steps,
                Yaw = camera.transform.eulerAngles.y,
                Cam = camera.transform.position,
                Root = rootPos,
                RefSpeed = refSpeed,
                Gc = GC.CollectionCount(0),
                Mem = GC.GetTotalMemory(false),
                CevMs = CEVPerf.Ms(CEVPerf.TickTicks + CEVPerf.RenderTicks + CEVPerf.GuiTicks),
                CevSplit = CEVPerf.Ms(CEVPerf.TickTicks + CEVPerf.RenderTicks + CEVPerf.GuiTicks) > 2.0
                    ? $"tick {CEVPerf.Ms(CEVPerf.TickTicks):0.0} render {CEVPerf.Ms(CEVPerf.RenderTicks):0.0} gui {CEVPerf.Ms(CEVPerf.GuiTicks):0.0}"
                    : null,
                Flags = CEVPerf.Flags,
                Live = EyeCamera.Active && EyeCamera.EyeWeight >= 0.999f,
            };
            CEVPerf.TickTicks = CEVPerf.RenderTicks = CEVPerf.GuiTicks = 0;
            CEVPerf.Flags = 0;
        }

        public sealed class Hitch
        {
            public float At;
            public float DtMs;
            public int GcHere;
            public int GcBefore;
            public double CevMsBefore;
            public string CevSplitBefore;
            public string FlagsBefore;
            public string FlagsHere;
        }

        public sealed class Report
        {
            public string Label;
            public bool StillRecording;
            public int Frames;
            public float Seconds;
            public float Fps;
            public float DtMedianMs;
            public float DtP99Ms;
            public float DtMaxMs;
            public int Hitches;
            public float HitchesPerMinute;
            public int HitchesWithGc;
            public int GcCollections;
            public float AllocKBPerSecond;
            public double CevMsMean;
            public double CevMsMax;
            public float CevMaxAt;
            public string CevMaxSplit;
            public int CevFramesOver2Ms;
            public int LiveFrames;
            public float YawRate;
            public float YawMaxErrorDeg;
            public int YawFramesOffBy05;
            public int MovingFrames;
            public float EyeSpeedRatioMin;
            public float EyeSpeedRatioMax;
            public float EyeSpeedMeanAbsDev;
            public int EyeSpeedFramesOff;
            public float EyeSpeedFramesOffPct;
            public string StepsPattern;
            public string EyeRatioSample;
            public string Settings;
            public List<Hitch> HitchList = new List<Hitch>();
        }

        public static Report Result()
        {
            Report r = new Report { Label = _label, StillRecording = _recording, Frames = Math.Max(0, _count - 1), YawRate = _yawRate };
            r.Settings = Settings();
            if (_count < 3)
            {
                return r;
            }
            // Frame 0 only gives the "previous" values.
            List<float> dts = new List<float>();
            for (int i = 1; i < _count; i++)
            {
                dts.Add(_frames[i].Dt * 1000f);
            }
            List<float> sorted = new List<float>(dts);
            sorted.Sort();
            float median = sorted[sorted.Count / 2];
            r.DtMedianMs = median;
            r.DtP99Ms = sorted[Math.Min(sorted.Count - 1, (int)(sorted.Count * 0.99f))];
            r.DtMaxMs = sorted[sorted.Count - 1];
            r.Seconds = _frames[_count - 1].Time - _frames[0].Time;
            r.Fps = r.Frames / Mathf.Max(0.001f, r.Seconds);
            r.GcCollections = _frames[_count - 1].Gc - _frames[0].Gc;
            long allocated = 0;
            double cevSum = 0;
            float devSum = 0f;
            float ratioMin = float.MaxValue, ratioMax = 0f;
            System.Text.StringBuilder steps = new System.Text.StringBuilder();
            System.Text.StringBuilder ratios = new System.Text.StringBuilder();
            for (int i = 1; i < _count; i++)
            {
                Frame f = _frames[i];
                Frame p = _frames[i - 1];
                long dm = f.Mem - p.Mem;
                if (dm > 0)
                {
                    allocated += dm;
                }
                cevSum += f.CevMs;
                if (f.CevMs > r.CevMsMax)
                {
                    r.CevMsMax = f.CevMs;
                    r.CevMaxAt = f.Time - _frames[0].Time;
                    r.CevMaxSplit = $"{f.CevSplit} flags {FlagNames(f.Flags)}";
                }
                r.CevFramesOver2Ms += f.CevMs > 2.0 ? 1 : 0;

                float dtMs = f.Dt * 1000f;
                if (dtMs > median * HitchFactor && dtMs > median + HitchMinExtraMs)
                {
                    r.Hitches++;
                    bool gc = f.Gc != p.Gc || (i >= 2 && p.Gc != _frames[i - 2].Gc);
                    r.HitchesWithGc += gc ? 1 : 0;
                    if (r.HitchList.Count < 40)
                    {
                        r.HitchList.Add(new Hitch
                        {
                            At = f.Time - _frames[0].Time,
                            DtMs = dtMs,
                            GcHere = f.Gc - p.Gc,
                            GcBefore = i >= 2 ? p.Gc - _frames[i - 2].Gc : 0,
                            CevMsBefore = p.CevMs,
                            CevSplitBefore = p.CevSplit,
                            FlagsBefore = FlagNames(p.Flags),
                            FlagsHere = FlagNames(f.Flags),
                        });
                    }
                }

                if (!f.Live || !p.Live)
                {
                    continue;
                }
                r.LiveFrames++;
                if (_yawRate != 0f)
                {
                    float err = Mathf.Abs(Mathf.DeltaAngle(p.Yaw, f.Yaw) - (_yawRate * f.GameDt));
                    r.YawMaxErrorDeg = Mathf.Max(r.YawMaxErrorDeg, err);
                    r.YawFramesOffBy05 += err > 0.5f ? 1 : 0;
                }
                Vector3 step = f.Cam - p.Cam;
                step.y = 0f;
                if (f.RefSpeed >= MovingSpeed && p.RefSpeed >= MovingSpeed && f.GameDt > 0f)
                {
                    float ratio = step.magnitude / f.GameDt / f.RefSpeed;
                    r.MovingFrames++;
                    devSum += Mathf.Abs(ratio - 1f);
                    ratioMin = Mathf.Min(ratioMin, ratio);
                    ratioMax = Mathf.Max(ratioMax, ratio);
                    r.EyeSpeedFramesOff += Mathf.Abs(ratio - 1f) > SpeedDeviation ? 1 : 0;
                    if (r.MovingFrames <= 40)
                    {
                        steps.Append(f.Steps);
                        ratios.Append(ratio.ToString("0.00", CultureInfo.InvariantCulture)).Append(' ');
                    }
                }
            }
            r.CevMsMean = cevSum / r.Frames;
            r.AllocKBPerSecond = allocated / 1024f / Mathf.Max(0.001f, r.Seconds);
            r.HitchesPerMinute = r.Hitches * 60f / Mathf.Max(0.001f, r.Seconds);
            if (r.MovingFrames > 0)
            {
                r.EyeSpeedRatioMin = ratioMin;
                r.EyeSpeedRatioMax = ratioMax;
                r.EyeSpeedMeanAbsDev = devSum / r.MovingFrames;
                r.EyeSpeedFramesOffPct = 100f * r.EyeSpeedFramesOff / r.MovingFrames;
            }
            r.StepsPattern = steps.ToString();
            r.EyeRatioSample = ratios.ToString();
            Debug.Log($"{Mod.LogPrefix} Smooth [{r.Label}]: {r.Frames} frames, {r.Fps:0.0} fps, dt median {r.DtMedianMs:0.0} p99 {r.DtP99Ms:0.0} max {r.DtMaxMs:0.0} ms, "
                + $"hitches {r.Hitches} ({r.HitchesWithGc} with GC), GC {r.GcCollections}, alloc {r.AllocKBPerSecond:0} KB/s, CEV {r.CevMsMean:0.00} ms mean {r.CevMsMax:0.0} max ({r.CevMaxSplit}), "
                + $"yaw err max {r.YawMaxErrorDeg:0.00}, eye ratio {r.EyeSpeedRatioMin:0.00}-{r.EyeSpeedRatioMax:0.00} off {r.EyeSpeedFramesOffPct:0}% of {r.MovingFrames}; {r.Settings}");
            return r;
        }

        private static string FlagNames(int flags)
        {
            if (flags == 0)
            {
                return "";
            }
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            Add(sb, flags, CEVPerf.ScanPlayers, "scanPlayers");
            Add(sb, flags, CEVPerf.DevUiScan, "devUiScan");
            Add(sb, flags, CEVPerf.BodyRefresh, "bodyRefresh");
            Add(sb, flags, CEVPerf.ViewCacheRefresh, "viewCache");
            Add(sb, flags, CEVPerf.HudScan, "hudScan");
            Add(sb, flags, CEVPerf.IconRender, "iconRender");
            Add(sb, flags, CEVPerf.StateLog, "stateLog");
            return sb.ToString();
        }

        private static void Add(System.Text.StringBuilder sb, int flags, int bit, string name)
        {
            if ((flags & bit) != 0)
            {
                sb.Append(name).Append(' ');
            }
        }

        private static string Settings()
        {
            string input;
            try
            {
                input = InputSystem.settings != null ? InputSystem.settings.updateMode.ToString() : "?";
            }
            catch (Exception e)
            {
                input = "? " + e.GetType().Name;
            }
            return $"input={input} incrementalGC={UnityEngine.Scripting.GarbageCollector.isIncremental} vSync={QualitySettings.vSyncCount} "
                + $"targetFps={Application.targetFrameRate} fixedDt={Time.fixedDeltaTime} maxDt={Time.maximumDeltaTime} focused={Application.isFocused}";
        }
    }
}
