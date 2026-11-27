using System.Collections.Generic;
using FoodTruckFrenzy.Hud;
using FoodTruckFrenzy.Lobby;
using TMPro;
using UnityEngine;

namespace FoodTruckFrenzy.Identity
{
    // Keeps one truck body's colour, sign text (HQ) and "out" look in step with what this machine was told (every machine, client
    // side only):
    //  - a match truck reads the HUD payload (FtfHudClient.State: hue, name, state 'o' when eliminated), which the host
    //    builds from CFtfTruckLook / CFtfTruckName;
    //  - a parked HQ truck reads the lobby payload (FtfLobbyClient).
    // Colours (TruckBody): the body panels in the truck's hue, the trim the hue lightened, the roof the hue darkened. An
    // eliminated truck goes dark: all three turn dark grey (this replaces milestone E's translucent box). Until the first
    // payload the body is light grey. Each body owns copies of its materials.
    public sealed class TruckLook : MonoBehaviour
    {
        public enum Source
        {
            Match,
            Lobby,
        }

        private static readonly List<TruckLook> Live = new List<TruckLook>();
        private static readonly Color Unknown = new Color(0.8f, 0.8f, 0.8f);
        private static readonly Color DarkWhite = new Color(0.22f, 0.22f, 0.24f);
        private static readonly Color DarkTrim = new Color(0.33f, 0.33f, 0.35f);
        private static readonly Color DarkRoof = new Color(0.17f, 0.17f, 0.19f);
        private static bool _loggedShader;

        public Source From;
        public int Index;
        public Material White;
        public Material Stripe;
        public Color WhiteColour = Color.white;
        public TruckBody.Parts Parts;

        private int _hue = -2;
        private string _name = "";
        private bool _dark;


        public int HueShown => _hue;
        public string NameShown => _name;
        public bool Dark => _dark;

        public static TruckLook Attach(TruckBody.Parts parts, Source from, int index, Material white, Material stripe)
        {
            TruckLook look = parts.Root.gameObject.AddComponent<TruckLook>();
            look.From = from;
            look.Index = index;
            look.White = white;
            look.Stripe = stripe;
            look.Parts = parts;
            look.WhiteColour = white != null ? ColourOf(white) : Color.white;
            if (!_loggedShader && white != null)
            {
                _loggedShader = true;
                Debug.Log($"[FTF] Truck body material {white.name}: shader {white.shader.name}, _Color0 {(white.HasProperty("_Color0") ? "yes" : "no")},"
                    + $" _Color {(white.HasProperty("_Color") ? "yes" : "no")}");
            }
            return look;
        }

        // A copy of source to recolour per truck.
        public static Material Copy(Material source, string name)
        {
            Material m = source != null ? new Material(source) : new Material(Shader.Find("Standard"));
            m.name = name;
            return m;
        }

        public static void SetColour(Material m, Color c)
        {
            if (m == null)
            {
                return;
            }
            if (m.HasProperty("_Color0"))
            {
                m.SetColor("_Color0", c);
            }
            if (m.HasProperty("_Color"))
            {
                m.SetColor("_Color", c);
            }
        }

        private static Color ColourOf(Material m) =>
            m.HasProperty("_Color0") ? m.GetColor("_Color0") : m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;

        private void OnEnable() => Live.Add(this);

        private void OnDisable() => Live.Remove(this);

        private void OnDestroy()
        {
            if (White != null)
            {
                Destroy(White);
            }
            if (Stripe != null)
            {
                Destroy(Stripe);
            }
            if (Parts?.RoofMaterial != null)
            {
                Destroy(Parts.RoofMaterial);
            }
        }

        private void Update()
        {
            int hue = -1;
            string name = "";
            bool dark = false;
            if (From == Source.Lobby)
            {
                hue = FtfLobbyClient.Hue(Index);
            }
            else if (FtfHudClient.State != null)
            {
                foreach (HudTruck t in FtfHudClient.State.Trucks)
                {
                    if (t.Index == Index)
                    {
                        hue = t.Hue;
                        name = t.Name ?? "";
                        dark = t.State == 'o';
                    }
                }
            }
            if (hue == _hue && name == _name && dark == _dark)
            {
                return;
            }
            bool logLook = hue != _hue || name != _name;
            if (dark && !_dark)
            {
                Debug.Log($"[FTF] Truck {Index} goes dark on this machine");
            }
            _hue = hue;
            _name = name;
            _dark = dark;
            Color body = hue < 0 ? Unknown : TruckColours.Of(hue);
            Color trim = Color.Lerp(body, Color.white, 0.7f);
            Color roof = Color.Lerp(body, Color.black, 0.25f);
            SetColour(White, dark ? DarkWhite : body);
            SetColour(Stripe, dark ? DarkTrim : trim);
            SetColour(Parts?.RoofMaterial, dark ? DarkRoof : roof);
            SetName(name, body);
            if (logLook && hue >= 0)
            {
                Debug.Log($"[FTF] {(From == Source.Lobby ? "Parked truck" : "Truck")} {Index} look on this machine: stripe {hue} ({TruckColours.Name(hue)})"
                    + $"{(name.Length > 0 ? $", name '{name}'" : "")}");
            }
        }

        // The truck's signs (TruckSign): a match truck's show its name from the HUD payload; a parked HQ truck's shows its
        // colour (parked trucks have no name until the match starts). In a match the vanilla nameplate (the rename target)
        // is hidden once the name first arrives, in case its view was made before the lot's (HideMatchNameplates).
        private void SetName(string name, Color board)
        {
            string text = From == Source.Lobby ? (_hue >= 0 ? $"{TruckColours.Name(_hue)} truck" : "") : name;
            if (Parts?.Sign != null)
            {
                Parts.Sign.text = text;
            }
            if (Parts?.HatchSign != null)
            {
                Parts.HatchSign.text = text;
            }
            if (From == Source.Match && name.Length > 0)
            {
                HideMatchNameplates.HideAll();
            }
        }

        public sealed class LookReport
        {
            public string source;
            public int index;
            public int hue;
            public string colour;
            public float r;
            public float g;
            public float b;
            public string name;
            public string nameDrawn;
            public bool dark;
        }

        // Test hook (the harness's "call FoodTruckFrenzy.Identity.TruckLook.Report"): every truck body on this machine and
        // what it shows.
        public static List<LookReport> Report()
        {
            var list = new List<LookReport>();
            foreach (TruckLook l in Live)
            {
                Color c = l.White != null ? ColourOf(l.White) : Color.clear;
                list.Add(new LookReport
                {
                    source = l.From.ToString(),
                    index = l.Index,
                    hue = l._hue,
                    colour = l._hue >= 0 ? TruckColours.Name(l._hue) : "",
                    r = c.r,
                    g = c.g,
                    b = c.b,
                    name = l._name,
                    nameDrawn = l.Parts?.Sign != null ? l.Parts.Sign.text : "",
                    dark = l._dark,
                });
            }
            list.Sort((a, b) => a.source != b.source ? string.CompareOrdinal(a.source, b.source) : a.index.CompareTo(b.index));
            return list;
        }
    }
}
