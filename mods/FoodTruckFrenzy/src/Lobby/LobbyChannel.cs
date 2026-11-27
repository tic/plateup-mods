using System.Collections.Generic;
using System.Globalization;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;

namespace FoodTruckFrenzy.Lobby
{
    // What this machine knows about the HQ lobby, from the host's lobby payload: each parked truck's stripe colour (the
    // only lobby state that no vanilla view carries; zones, cards and signs ride vanilla views). Every machine, the host
    // included (its view gets the payload through LocalViewRouter, the code a remote client runs after deserialising).
    public static class FtfLobbyClient
    {
        public const string Version = "FTFL1";

        private static readonly int[] HuesReceived = { -1, -1, -1, -1 };

        // Hue of parked truck i, or -1 before the host's first payload (or with no lobby).
        public static int Hue(int truck) => truck >= 0 && truck < HuesReceived.Length ? HuesReceived[truck] : -1;

        public static string Encode(int[] hues)
        {
            if (hues == null)
            {
                return Version;
            }
            return Version + ";" + string.Join(",", System.Array.ConvertAll(hues, h => h.ToString(CultureInfo.InvariantCulture)));
        }

        public static void Receive(string text)
        {
            for (int i = 0; i < HuesReceived.Length; i++)
            {
                HuesReceived[i] = -1;
            }
            if (string.IsNullOrEmpty(text) || !text.StartsWith(Version, System.StringComparison.Ordinal))
            {
                return;
            }
            int semicolon = text.IndexOf(';');
            if (semicolon < 0)
            {
                return;
            }
            string[] parts = text.Substring(semicolon + 1).Split(',');
            for (int i = 0; i < parts.Length && i < HuesReceived.Length; i++)
            {
                HuesReceived[i] = int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int h) ? h : -1;
            }
        }
    }

    // Host: sends the lobby payload (FtfLobbyClient.Encode) to every machine's FtfLobbyView, in vanilla
    // AchievementDistributionView.ViewData (a vanilla MessagePack type; mod view types arrive as null on clients), on change
    // and again once a second for views created late. The same pattern as SendFtfHud. Without a lobby (any other scene) it
    // sends the bare version tag once.
    public class SendLobbyChannel : ViewSystemBase, IModSystem
    {
        private const float ResendEvery = 1f;

        private readonly Dictionary<ViewIdentifier, (string Text, float At)> _sent = new Dictionary<ViewIdentifier, (string, float)>();
        private static readonly string NoLobby = FtfLobbyClient.Encode(null);
        private readonly int[] _hues = { -1, -1, -1, -1 };
        private string _text;
        private EntityQuery _views;
        private EntityQuery _trucks;

        protected override void Initialise()
        {
            base.Initialise();
            _views = GetEntityQuery(ComponentType.ReadOnly<SFtfLobbyChannel>(), ComponentType.ReadOnly<CLinkedView>());
            _trucks = GetEntityQuery(ComponentType.ReadOnly<CFtfParkedTruck>());
        }

        protected override void OnUpdate()
        {
            if (_views.IsEmpty)
            {
                return;
            }
            string text = NoLobby;
            if (!_trucks.IsEmpty)
            {
                bool changed = _text == null;
                using NativeArray<CFtfParkedTruck> trucks = _trucks.ToComponentDataArray<CFtfParkedTruck>(Allocator.Temp);
                foreach (CFtfParkedTruck t in trucks)
                {
                    if (t.Index >= 0 && t.Index < _hues.Length && _hues[t.Index] != t.Hue)
                    {
                        _hues[t.Index] = t.Hue;
                        changed = true;
                    }
                }
                // Encoded only when a colour changed.
                _text = changed ? FtfLobbyClient.Encode(_hues) : _text;
                text = _text;
            }
            else
            {
                _text = null;
            }
            bool resend = !_trucks.IsEmpty;
            float now = UnityEngine.Time.realtimeSinceStartup;
            using NativeArray<Entity> views = _views.ToEntityArray(Allocator.Temp);
            foreach (Entity e in views)
            {
                ViewIdentifier id = EntityManager.GetComponentData<CLinkedView>(e).Identifier;
                if (!_sent.TryGetValue(id, out (string Text, float At) last) || last.Text != text || (resend && now - last.At > ResendEvery))
                {
                    SendUpdate(id, new AchievementDistributionView.ViewData { Achievement = text });
                    _sent[id] = (text, now);
                }
            }
        }
    }

    // Every machine's end of the lobby channel. Draws nothing itself: the parked trucks' TruckLook reads FtfLobbyClient.
    public class FtfLobbyView : UpdatableObjectView<AchievementDistributionView.ViewData>
    {
        public const string ViewTypeName = "FoodTruckFrenzy.Lobby";

        protected override void UpdateData(AchievementDistributionView.ViewData data)
        {
            FtfLobbyClient.Receive(data.Achievement);
        }
    }
}
