using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using HarmonyLib;
using Kitchen;
using KitchenData;
using Newtonsoft.Json.Linq;
using Platforms;
using UnityEngine;

namespace MechChef
{
    // Core of the harness: command-line options, boot, the per-frame main-thread pump, log capture, ready and
    // heartbeat files. Everything that touches the game runs on the main thread from Tick (a GameCreator.Update
    // postfix, which runs every frame from boot on, also at the main menu where no ECS world exists yet).
    public static class Harness
    {
        public const string Prefix = "[HARNESS]";

        public static bool Active { get; private set; }
        public static int Port { get; private set; } = 47811;
        public static string OutDir { get; private set; }
        public static bool Mute { get; private set; } = true;

        public static bool Ready { get; private set; }
        public static int Frame { get; private set; }

        private static CommandServer _server;
        private static Commands _commands;
        private static GameObject _host;
        private static float _nextHeartbeat;
        private static float _readyCandidateSince = -1f;

        // Captured log, for wait_log and error counting. Written from any thread (logMessageReceivedThreaded).
        private static readonly object LogLock = new object();
        private static readonly List<LogLine> LogLines = new List<LogLine>();

        public struct LogLine
        {
            public int Index;
            public LogType Type;
            public string Text;
            public float Time;
        }

        public static HarnessBehaviour Behaviour { get; private set; }

        public static void Boot()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-harness") < 0)
            {
                return;
            }
            Active = true;
            for (int i = 0; i < args.Length - 1; i++)
            {
                switch (args[i])
                {
                    case "-harness-port":
                        Port = int.Parse(args[i + 1], CultureInfo.InvariantCulture);
                        break;
                    case "-harness-out":
                        OutDir = args[i + 1];
                        break;
                    case "-harness-mute":
                        Mute = args[i + 1] != "0";
                        break;
                }
            }
            if (string.IsNullOrEmpty(OutDir))
            {
                OutDir = Path.Combine(Application.persistentDataPath, "MechChef");
            }
            Directory.CreateDirectory(OutDir);

            Application.logMessageReceivedThreaded += OnLog;
            Debug.Log($"{Prefix} Active. runInBackground was {Application.runInBackground}; port {Port}; out {OutDir}");
            Application.runInBackground = true;

            // Never let a harness problem become a "failed mod" error screen: log it and stay inactive.
            try
            {
                Patches.Install(new Harmony(Mod.MOD_GUID));
                _commands = new Commands();
                _server = new CommandServer(Port, _commands);
                _server.Start();
            }
            catch (Exception e)
            {
                Debug.LogError($"{Prefix} Boot failed, harness disabled: {e}");
                File.WriteAllText(Path.Combine(OutDir, "boot-error.txt"), e.ToString());
                Active = false;
            }
        }

        private static void OnLog(string condition, string stackTrace, LogType type)
        {
            lock (LogLock)
            {
                string text = condition;
                if (type == LogType.Exception && !string.IsNullOrEmpty(stackTrace))
                {
                    text = condition + "\n" + stackTrace;
                }
                LogLines.Add(new LogLine { Index = LogLines.Count, Type = type, Text = text, Time = SafeRealtime() });
            }
        }

        private static float _lastRealtime;

        private static float SafeRealtime() => _lastRealtime;

        public static int LogCount
        {
            get
            {
                lock (LogLock)
                {
                    return LogLines.Count;
                }
            }
        }

        public static List<LogLine> LogSince(int index)
        {
            lock (LogLock)
            {
                if (index < 0)
                {
                    index = 0;
                }
                return index >= LogLines.Count ? new List<LogLine>() : LogLines.GetRange(index, LogLines.Count - index);
            }
        }

        public static bool IsError(LogLine line) => line.Type == LogType.Exception || line.Type == LogType.Error || line.Type == LogType.Assert;

        // Called every frame from the GameCreator.Update postfix.
        public static void Tick()
        {
            if (!Active)
            {
                return;
            }
            Frame++;
            _lastRealtime = Time.realtimeSinceStartup;
            try
            {
                EnsureHost();
                if (Mute)
                {
                    AudioListener.volume = 0f;
                }
                UpdateReady();
                _commands.Tick();
                Heartbeat();
            }
            catch (Exception e)
            {
                Debug.LogError($"{Prefix} Tick failed: {e}");
            }
        }

        private static void EnsureHost()
        {
            if (_host != null)
            {
                return;
            }
            _host = new GameObject("MechChef");
            UnityEngine.Object.DontDestroyOnLoad(_host);
            Behaviour = _host.AddComponent<HarnessBehaviour>();
        }

        // Ready = the platform is up, GameData is built and the game has sat at its boot entry point (splash, main menu
        // or mod error screen) for a second.
        private static void UpdateReady()
        {
            if (Ready)
            {
                return;
            }
            bool up = Platform.Current != null && GameData.Main != null && Session.GameCreator != null;
            if (!up)
            {
                _readyCandidateSince = -1f;
                return;
            }
            if (_readyCandidateSince < 0f)
            {
                _readyCandidateSince = Time.realtimeSinceStartup;
                return;
            }
            if (Time.realtimeSinceStartup - _readyCandidateSince < 1f)
            {
                return;
            }
            Ready = true;
            JObject info = new JObject
            {
                ["pid"] = System.Diagnostics.Process.GetCurrentProcess().Id,
                ["port"] = Port,
                ["frame"] = Frame,
                ["realtime"] = Time.realtimeSinceStartup,
                ["unity"] = Application.unityVersion,
                ["game"] = Application.version,
                ["runInBackground"] = Application.runInBackground,
            };
            File.WriteAllText(Path.Combine(OutDir, "ready.json"), info.ToString());
            Debug.Log($"{Prefix} ready port={Port} realtime={Time.realtimeSinceStartup:0.0}");
        }

        // Written from the main thread only, so if the player loop stops (window in background without
        // runInBackground, minimized, ...) the file stops changing. The runner reads it to tell.
        private static void Heartbeat()
        {
            if (Time.realtimeSinceStartup < _nextHeartbeat)
            {
                return;
            }
            _nextHeartbeat = Time.realtimeSinceStartup + 0.5f;
            JObject hb = new JObject
            {
                ["frame"] = Frame,
                ["realtime"] = Time.realtimeSinceStartup,
                ["utc"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                ["focused"] = Application.isFocused,
                ["ready"] = Ready,
                ["scene"] = GameInfo.CurrentScene.ToString(),
                ["gameTime"] = Game.GameTotalTime(),
                ["screen"] = $"{Screen.width}x{Screen.height}",
            };
            string path = Path.Combine(OutDir, "heartbeat.json");
            try
            {
                File.WriteAllText(path + ".tmp", hb.ToString());
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
                File.Move(path + ".tmp", path);
            }
            catch (IOException)
            {
                // The runner may be reading it; next heartbeat retries.
            }
        }

        public static void Shutdown()
        {
            _server?.Stop();
        }
    }

    // Coroutine host for end-of-frame screenshots. Created lazily from Tick (not in OnPostActivate) and kept across
    // scene loads.
    public class HarnessBehaviour : MonoBehaviour
    {
        private void OnApplicationQuit()
        {
            Harness.Shutdown();
        }

        private void OnGUI()
        {
            Overlay.Draw();
        }
    }
}
