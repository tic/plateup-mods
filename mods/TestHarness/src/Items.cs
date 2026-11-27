using System;
using System.Collections.Generic;
using Kitchen;
using KitchenData;
using Newtonsoft.Json.Linq;
using Unity.Entities;

namespace TestHarness
{
    // create_item: makes an item with the game's own item factory (ItemExtensions.CreateItem / CreateItemGroup, what
    // CreateNewItems and the cooking processes use) and puts it in a holder via UpdateHolder.
    //   item: GDO name or ID of a plain item, or
    //   order: {component, where?} -> the first customer group with that component (fields matching "where") that is
    //          waiting for an item; the item is copied from its unsatisfied, non-side request (CWaitingForItem.Item's
    //          CItem, components included), i.e. exactly what the customer ordered.
    //   destination: player: n (hands; must be empty), or holder: {component, where?, index?}.
    internal sealed partial class Commands
    {
        private static Entity FindEntity(JObject spec, out string error)
        {
            error = null;
            string component = spec.Value<string>("component");
            Type t = component == null ? null : Game.FindComponentType(component);
            if (t == null)
            {
                error = $"unknown component type '{component}'";
                return Entity.Null;
            }
            JObject where = spec["where"] as JObject;
            int index = spec.Value<int?>("index") ?? 0;
            List<Entity> matches = new List<Entity>();
            System.Reflection.MethodInfo get = typeof(EntityManager).GetMethod("GetComponentData").MakeGenericMethod(t);
            // with: extra component type names the entity must also have.
            List<Type> with = new List<Type>();
            if (spec["with"] is JArray withNames)
            {
                foreach (JToken n in withNames)
                {
                    Type wt = Game.FindComponentType(n.ToString());
                    if (wt == null)
                    {
                        error = $"unknown component type '{n}'";
                        return Entity.Null;
                    }
                    with.Add(wt);
                }
            }
            foreach (Entity e in Game.All(ComponentType.ReadOnly(t)))
            {
                if (with.Exists(w => !Game.EM.HasComponent(e, ComponentType.ReadOnly(w))))
                {
                    continue;
                }
                if (where != null && !Game.IsZeroSized(t))
                {
                    JToken data = Values.ToJson(get.Invoke(Game.EM, new object[] { e }));
                    bool ok = true;
                    foreach (KeyValuePair<string, JToken> kv in where)
                    {
                        JToken v = data[kv.Key];
                        if (v == null || !string.Equals(v.ToString(), kv.Value.ToString(), StringComparison.OrdinalIgnoreCase))
                        {
                            ok = false;
                        }
                    }
                    if (!ok)
                    {
                        continue;
                    }
                }
                matches.Add(e);
            }
            if (matches.Count <= index)
            {
                error = $"{matches.Count} entities with {component} match";
                return Entity.Null;
            }
            return matches[index];
        }

        private static int ResolveItemId(JToken token)
        {
            if (token.Type == JTokenType.Integer)
            {
                return token.Value<int>();
            }
            string name = token.ToString();
            Item best = null;
            foreach (Item item in GameData.Main.Get<Item>())
            {
                if (string.Equals(item.name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return item.ID;
                }
                if (item.name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 && (best == null || item.name.Length < best.name.Length))
                {
                    best = item;
                }
            }
            return best?.ID ?? 0;
        }

        private Result CreateItem(JObject a)
        {
            if (!Game.HasWorld)
            {
                return Result.Fail("no game world");
            }
            EntityManager em = Game.EM;
            EntityContext ctx = new EntityContext(em);
            JObject info = new JObject();

            // Destination first, so nothing is created if it's wrong.
            Entity holder;
            if (a["player"] != null)
            {
                ScriptedPlayer sp = Player(a, out Result perr);
                if (sp == null)
                {
                    return perr;
                }
                if (!ScriptedPlayers.TryGetEntity(sp, out holder))
                {
                    return Result.Fail("player has no entity");
                }
            }
            else if (a["holder"] is JObject hs)
            {
                holder = FindEntity(hs, out string herr);
                if (holder == Entity.Null)
                {
                    return Result.Fail("holder: " + herr);
                }
            }
            else
            {
                return Result.Fail("create_item needs player or holder");
            }
            if (!em.HasComponent<CItemHolder>(holder))
            {
                return Result.Fail("destination has no CItemHolder");
            }
            if (em.GetComponentData<CItemHolder>(holder).HeldItem != Entity.Null && !(a.Value<bool?>("replace") ?? false))
            {
                return Result.Fail("destination already holds an item (pass replace: true to destroy it)");
            }

            Entity item;
            if (a["order"] is JObject os)
            {
                Entity group = FindEntity(os, out string gerr);
                if (group == Entity.Null)
                {
                    return Result.Fail("order: " + gerr);
                }
                if (!em.HasComponent<CWaitingForItem>(group))
                {
                    return Result.Fail("that group has no CWaitingForItem (not ordering yet?)");
                }
                CItem? template = null;
                foreach (CWaitingForItem w in em.GetBuffer<CWaitingForItem>(group))
                {
                    if (!w.Satisfied && !w.IsSide)
                    {
                        template = w.Item != Entity.Null && em.Exists(w.Item) && em.HasComponent<CItem>(w.Item)
                            ? em.GetComponentData<CItem>(w.Item)
                            : (CItem)w.ItemID;
                        break;
                    }
                }
                if (template == null)
                {
                    return Result.Fail("the group has no unsatisfied main request");
                }
                CItem c = template.Value;
                item = c.IsGroup ? ctx.CreateItemGroup(c.ID, c.Items) : ctx.CreateItem(c.ID);
                info["fromOrder"] = Values.ToJson(group);
                info["components"] = Values.ToJson(c.Items);
            }
            else if (a["item"] != null)
            {
                int id = ResolveItemId(a["item"]);
                if (id == 0 || !GameData.Main.TryGet(id, out Item _, warn_if_fail: false))
                {
                    return Result.Fail($"no item '{a["item"]}'");
                }
                item = ctx.CreateItem(id);
            }
            else
            {
                return Result.Fail("create_item needs item or order");
            }

            Entity old = em.GetComponentData<CItemHolder>(holder).HeldItem;
            if (old != Entity.Null && em.Exists(old))
            {
                em.DestroyEntity(old);
            }
            ctx.UpdateHolder(item, holder);
            int created = em.GetComponentData<CItem>(item).ID;
            info["item"] = Values.ToJson(item);
            info["id"] = created;
            info["name"] = Game.GdoName(created);
            info["holder"] = Values.ToJson(holder);
            return Result.Success(info);
        }
    }
}
