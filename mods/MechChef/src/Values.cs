using System;
using System.Collections;
using System.Globalization;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace MechChef
{
    // Turns component values into JSON by walking public and private instance fields. Unity math types become small
    // objects ({x,y,z}), entities "index:version", fixed strings their text. Depth-limited, no properties (Unity types'
    // properties such as Vector3.normalized recurse forever in a naive serializer).
    internal static class Values
    {
        private const int MaxDepth = 4;

        public static JToken ToJson(object value, int depth = 0)
        {
            if (value == null)
            {
                return JValue.CreateNull();
            }
            switch (value)
            {
                case string s:
                    return s;
                case bool b:
                    return b;
                case float f:
                    return Round(f);
                case double d:
                    return Math.Round(d, 4);
                case int i:
                    return i;
                case long l:
                    return l;
                case uint u:
                    return u;
                case short sh:
                    return sh;
                case byte by:
                    return by;
                case Enum en:
                    return en.ToString();
                case Vector2 v2:
                    return new JObject { ["x"] = Round(v2.x), ["y"] = Round(v2.y) };
                case Vector3 v3:
                    return Vec(v3);
                case float2 f2:
                    return new JObject { ["x"] = Round(f2.x), ["y"] = Round(f2.y) };
                case float3 f3:
                    return Vec(new Vector3(f3.x, f3.y, f3.z));
                case Quaternion q:
                    return new JObject { ["yaw"] = Round(q.eulerAngles.y) };
                case quaternion mq:
                    return new JObject { ["yaw"] = Round(((Quaternion)mq).eulerAngles.y) };
                case Color c:
                    return new JObject { ["r"] = Round(c.r), ["g"] = Round(c.g), ["b"] = Round(c.b), ["a"] = Round(c.a) };
                case Entity e:
                    return e == Entity.Null ? "null" : e.Index.ToString(CultureInfo.InvariantCulture) + ":" + e.Version.ToString(CultureInfo.InvariantCulture);
                case Bounds bo:
                    return new JObject { ["center"] = Vec(bo.center), ["size"] = Vec(bo.size) };
            }
            Type t = value.GetType();
            if (t.Name.StartsWith("FixedString", StringComparison.Ordinal))
            {
                return value.ToString();
            }
            // KitchenData.ItemList (an item's components): a fixed-size buffer underneath; show the item names.
            if (t.Name == "ItemList" && t.GetProperty("Count")?.GetValue(value) is int count)
            {
                PropertyInfo indexer = t.GetProperty("Item", new[] { typeof(int) });
                JArray names = new JArray();
                for (int k = 0; k < count && indexer != null; k++)
                {
                    int id = (int)indexer.GetValue(value, new object[] { k });
                    names.Add(Game.GdoName(id) ?? id.ToString(CultureInfo.InvariantCulture));
                }
                return names;
            }
            if (depth >= MaxDepth)
            {
                return value.ToString();
            }
            // Dictionaries (e.g. test hooks returning Dictionary<string, object>) become objects keyed by the key text, so
            // checks can use "Key" paths.
            if (value is IDictionary dict)
            {
                JObject o = new JObject();
                foreach (DictionaryEntry entry in dict)
                {
                    o[Convert.ToString(entry.Key, System.Globalization.CultureInfo.InvariantCulture)] = ToJson(entry.Value, depth + 1);
                }
                return o;
            }
            if (value is IEnumerable list && !t.IsValueType)
            {
                JArray arr = new JArray();
                int n = 0;
                foreach (object item in list)
                {
                    if (n++ >= 64)
                    {
                        arr.Add("...");
                        break;
                    }
                    arr.Add(ToJson(item, depth + 1));
                }
                return arr;
            }
            if (t.IsPrimitive)
            {
                return Convert.ToString(value, CultureInfo.InvariantCulture);
            }
            JObject obj = new JObject();
            foreach (FieldInfo field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (field.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false))
                {
                    continue;
                }
                object fv;
                try
                {
                    fv = field.GetValue(value);
                }
                catch (Exception)
                {
                    continue;
                }
                obj[field.Name] = ToJson(fv, depth + 1);
            }
            return obj;
        }

        public static JObject Vec(Vector3 v) => new JObject { ["x"] = Round(v.x), ["y"] = Round(v.y), ["z"] = Round(v.z) };

        private static double Round(float f) => float.IsNaN(f) || float.IsInfinity(f) ? 0 : Math.Round(f, 3);
    }
}
