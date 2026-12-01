using System;
using System.Collections.Generic;
using System.Linq;
using Kitchen;
using KitchenData;
using Newtonsoft.Json.Linq;
using Unity.Entities;
using UnityEngine;

namespace MechChef
{
    // spawn_appliance: places an appliance the way vanilla opens a parcel (CCreateAppliance + CPosition, tile claimed).
    // appliance_info: GameData facts about appliances (price, shop flags, research upgrades, English blueprint text).
    internal sealed partial class Commands
    {
        private void RegisterApplianceCommands()
        {
            _handlers["spawn_appliance"] = SpawnAppliance;
            _handlers["appliance_info"] = ApplianceInfoCommand;
            _handlers["find_free_tile"] = FindFreeTile;
        }

        internal static Appliance ResolveAppliance(JToken token)
        {
            if (token == null)
            {
                return null;
            }
            if (token.Type == JTokenType.Integer)
            {
                return GameData.Main.TryGet(token.Value<int>(), out Appliance byId) ? byId : null;
            }
            string name = token.ToString();
            Appliance best = null;
            foreach (Appliance a in GameData.Main.Get<Appliance>())
            {
                string display = DisplayName(a);
                if (string.Equals(a.name, name, StringComparison.OrdinalIgnoreCase) || string.Equals(display, name, StringComparison.OrdinalIgnoreCase))
                {
                    if (best == null || a.IsPurchasable || a.IsPurchasableAsUpgrade)
                    {
                        best = a;
                    }
                }
            }
            return best;
        }

        private static string DisplayName(Appliance a)
        {
            try
            {
                return a.Info?.Get(Locale.English)?.Name ?? a.Name;
            }
            catch (Exception)
            {
                return a.Name;
            }
        }

        private Result SpawnAppliance(JObject a)
        {
            if (!Game.HasWorld)
            {
                return Result.Fail("no game world");
            }
            Appliance appliance = ResolveAppliance(a["appliance"]);
            if (appliance == null)
            {
                return Result.Fail($"no appliance '{a["appliance"]}'");
            }
            JArray pos = a["pos"] as JArray;
            if (pos == null || pos.Count < 2)
            {
                return Result.Fail("pos [x, z] required");
            }
            Vector3 p = new Vector3(pos[0].Value<float>(), 0f, pos[1].Value<float>());
            float yaw = a.Value<float?>("yaw") ?? 0f;
            EntityManager em = Game.EM;
            TileManager tiles = Game.World.GetExistingSystem<TileManager>();
            if (a.Value<bool?>("replace") == true && tiles != null)
            {
                Entity old = tiles.GetOccupant(p);
                if (old != Entity.Null && em.Exists(old))
                {
                    em.DestroyEntity(old);
                }
            }
            Entity e = em.CreateEntity();
            em.AddComponentData(e, new CCreateAppliance { ID = appliance.ID });
            em.AddComponentData(e, new CPosition(p, Quaternion.Euler(0f, yaw, 0f)));
            tiles?.SetOccupant(p, e);
            return Result.Success(new JObject { ["id"] = appliance.ID, ["name"] = appliance.name, ["entity"] = e.Index, ["pos"] = new JArray(p.x, p.z) });
        }

        private Result ApplianceInfoCommand(JObject a)
        {
            JArray result = new JArray();
            JToken names = a["appliances"];
            if (names == null)
            {
                return Result.Fail("appliances [names or IDs] required");
            }
            foreach (JToken token in names)
            {
                Appliance app = ResolveAppliance(token);
                if (app == null)
                {
                    result.Add(new JObject { ["query"] = token, ["found"] = false });
                    continue;
                }
                JObject o = new JObject
                {
                    ["query"] = token,
                    ["found"] = true,
                    ["id"] = app.ID,
                    ["name"] = app.name,
                    ["displayName"] = DisplayName(app),
                    ["price"] = app.PurchaseCost,
                    ["priceTier"] = app.PriceTier.ToString(),
                    ["purchasable"] = app.IsPurchasable,
                    ["purchasableAsUpgrade"] = app.IsPurchasableAsUpgrade,
                    ["rarity"] = app.RarityTier.ToString(),
                    ["upgrades"] = new JArray(app.Upgrades.Where(u => u != null).Select(u => (JToken)u.name)),
                    ["upgradeIds"] = new JArray(app.Upgrades.Where(u => u != null).Select(u => (JToken)u.ID)),
                    // "|name|name|" with GDO names and IDs, for `matches` checks.
                    ["upgradesText"] = "|" + string.Join("|", app.Upgrades.Where(u => u != null).Select(u => $"{u.name}#{u.ID}")) + "|",
                };
                try
                {
                    ApplianceInfo info = app.Info?.Get(Locale.English);
                    if (info != null)
                    {
                        o["description"] = info.Description;
                        o["sections"] = new JArray(info.Sections.Select(s => (JToken)new JObject { ["title"] = s.Title, ["description"] = s.Description }));
                    }
                }
                catch (Exception e)
                {
                    o["infoError"] = e.Message;
                }
                result.Add(o);
            }
            // Keyed copy too, so checks can say e.g. "byName.Plate Return.price".
            JObject byName = new JObject();
            foreach (JObject o in result.OfType<JObject>().Where(o => o.Value<bool>("found")))
            {
                byName[o.Value<string>("query")] = o;
            }
            return Result.Success(new JObject { ["appliances"] = result, ["byName"] = byName });
        }
    
        // find_free_tile {minAbs?, room?, near? [x, z], avoid? [[x, z], ...]}: an empty indoor floor tile (vanilla
        // TileManager.IsSuitableEmptyTile, no features, not outside) inside the layout bounds. minAbs: max(|x|, |z|) must
        // be at least this. room: RoomType name (e.g. "Dining", "Kitchen"). Picks the tile nearest `near`, else the
        // one furthest from the centre. avoid: tiles to skip (e.g. ones a previous step is about to fill).
        private Result FindFreeTile(JObject a)
        {
            if (!Game.HasWorld)
            {
                return Result.Fail("no game world");
            }
            EntityManager em = Game.EM;
            TileManager tiles = Game.World.GetExistingSystem<TileManager>();
            List<Entity> layouts = Game.All(ComponentType.ReadOnly<SLayout>(), ComponentType.ReadOnly<CBounds>());
            if (tiles == null || layouts.Count == 0)
            {
                return Result.Fail("no layout");
            }
            Bounds b = em.GetComponentData<CBounds>(layouts[0]).Bounds;
            float minAbs = a.Value<float?>("minAbs") ?? 0f;
            string room = a.Value<string>("room");
            JArray nearArr = a["near"] as JArray;
            Vector3? near = nearArr != null && nearArr.Count >= 2 ? new Vector3(nearArr[0].Value<float>(), 0f, nearArr[1].Value<float>()) : (Vector3?)null;
            HashSet<(int, int)> avoid = new HashSet<(int, int)>();
            if (a["avoid"] is JArray avoidArr)
            {
                foreach (JToken t in avoidArr)
                {
                    avoid.Add((Mathf.RoundToInt(t[0].Value<float>()), Mathf.RoundToInt(t[1].Value<float>())));
                }
            }
            Vector3 best = default;
            float bestScore = float.MaxValue;
            int candidates = 0;
            for (int x = Mathf.CeilToInt(b.min.x); x <= Mathf.FloorToInt(b.max.x); x++)
            {
                for (int z = Mathf.CeilToInt(b.min.z); z <= Mathf.FloorToInt(b.max.z); z++)
                {
                    Vector3 p = new Vector3(x, 0f, z);
                    if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) < minAbs || avoid.Contains((x, z)) || !tiles.IsSuitableEmptyTile(p, false, false, false))
                    {
                        continue;
                    }
                    if (!string.IsNullOrEmpty(room) && !string.Equals(tiles.GetTile(p).Type.ToString(), room, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    candidates++;
                    float score = near.HasValue ? Vector3.Distance(p, near.Value) : -Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = p;
                    }
                }
            }
            if (candidates == 0)
            {
                return Result.Fail("no free tile matches");
            }
            return Result.Success(new JObject
            {
                ["pos"] = new JArray(best.x, best.z),
                ["x"] = best.x,
                ["z"] = best.z,
                ["room"] = tiles.GetTile(best).Type.ToString(),
                ["candidates"] = candidates,
            });
        }
    }
}
