using System.Collections.Generic;
using FoodTruckFrenzy.Match;
using FoodTruckFrenzy.ToGo;
using Kitchen;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Identity
{
    // Test hooks for milestone H (the harness's "call FoodTruckFrenzy.Identity.IdentityTestHooks.<Method>").
    public static class IdentityTestHooks
    {
        public sealed class TruckReport
        {
            public int index;
            public int dish;
            public string name;
            public bool nameFromList;
            public int hue;
            public bool nameplate;
            public float nameplateX;
            public float nameplateZ;
            public string nameplateText;
            public bool nameplateInteractive;
        }

        // Host: every truck's dish, name (and whether it comes from its dish's pun list), stripe and nameplate.
        public static List<TruckReport> Trucks()
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            var list = new List<TruckReport>();
            if (!FtfMatchRecord.TryGet(em, out SFtfMatch match))
            {
                return list;
            }
            var plates = new Dictionary<int, Entity>();
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CFtfNameplate>()))
            using (NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    plates[em.GetComponentData<CFtfNameplate>(e).Truck] = e;
                }
            }
            for (int i = 0; i < match.TruckCount; i++)
            {
                Entity truck = FtfTrucks.Find(em, i);
                if (truck == Entity.Null)
                {
                    continue;
                }
                int dish = em.GetComponentData<CFtfTruck>(truck).Dish;
                string name = FtfTrucks.Name(em, truck, i);
                var r = new TruckReport { index = i, dish = dish, name = name, nameFromList = TruckNames.IsListed(dish, name), hue = FtfTrucks.Hue(em, truck, i) };
                if (plates.TryGetValue(i, out Entity plate))
                {
                    Vector3 p = em.GetComponentData<CPosition>(plate).Position;
                    r.nameplate = true;
                    r.nameplateX = p.x;
                    r.nameplateZ = p.z;
                    r.nameplateText = em.HasComponent<CRenameRestaurant>(plate) ? em.GetComponentData<CRenameRestaurant>(plate).Name.ToString() : null;
                    r.nameplateInteractive = em.HasComponent<CIsInteractive>(plate);
                }
                list.Add(r);
            }
            return list;
        }

        public sealed class Summary
        {
            public int trucks;
            public bool namesDistinct;
            public bool namesFromLists;
            public int nameplates;
            public int nameplatesInteractive;
            public bool nameplatesShowNames;
            public bool nameplatesAtSignTiles;
            // This machine's truck bodies: the name on their sign (TruckSign) equals the host's, stripe equals the hue's
            // colour.
            public int bodies;
            public bool bodiesShowNames;
            public bool bodiesShowHues;
            // Every truck's rename spot (its hidden nameplate): on its ring, not its window tile, not a line place, not
            // on or next to the tile outside its back door, not on its apron. Problems are listed.
            public bool renameSpotsOk;
            public string renameSpotProblems = "";
        }

        // Host and this machine together: the checks a scenario makes over every truck at once.
        public static Summary Check()
        {
            List<TruckReport> trucks = Trucks();
            var s = new Summary { trucks = trucks.Count, namesDistinct = true, namesFromLists = true, nameplatesShowNames = true, nameplatesAtSignTiles = true };
            var seen = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            Lot.FtfLot lot = Lot.FtfLot.Host(World.DefaultGameObjectInjectionWorld.EntityManager);
            foreach (TruckReport t in trucks)
            {
                s.namesDistinct &= seen.Add(t.name);
                s.namesFromLists &= t.nameFromList;
                if (t.nameplate)
                {
                    s.nameplates++;
                    s.nameplatesInteractive += t.nameplateInteractive ? 1 : 0;
                    s.nameplatesShowNames &= t.nameplateText == t.name;
                    Lot.FtfTruckSpace space = lot?.Truck(t.index);
                    Vector3 sign = space != null ? CreateTruckNameplates.SignTile(space) : new Vector3(float.NaN, 0f, float.NaN);
                    s.nameplatesAtSignTiles &= Mathf.Approximately(t.nameplateX, sign.x) && Mathf.Approximately(t.nameplateZ, sign.z);
                }
            }
            s.bodiesShowNames = true;
            s.bodiesShowHues = true;
            foreach (TruckLook.LookReport look in TruckLook.Report())
            {
                if (look.source != TruckLook.Source.Match.ToString())
                {
                    continue;
                }
                s.bodies++;
                TruckReport t = trucks.Find(x => x.index == look.index);
                s.bodiesShowNames &= t != null && look.nameDrawn == t.name;
                Color c = TruckColours.Of(t?.hue ?? -1);
                s.bodiesShowHues &= t != null && look.hue == t.hue && Mathf.Abs(look.r - c.r) < 0.02f && Mathf.Abs(look.g - c.g) < 0.02f && Mathf.Abs(look.b - c.b) < 0.02f;
            }
            var problems = new List<string>();
            if (lot != null)
            {
                foreach (Lot.FtfTruckSpace space in lot.Trucks)
                {
                    Vector3 spot = CreateTruckNameplates.SignTile(space);
                    var p = new Kitchen.Layouts.LayoutPosition(Mathf.RoundToInt(spot.x), Mathf.RoundToInt(spot.z));
                    if (space.AreaAt(p) != Lot.FtfArea.Ring)
                    {
                        problems.Add($"truck {space.Index}: not on its ring ({space.AreaAt(p)})");
                    }
                    if (p.Equals(space.WindowTile))
                    {
                        problems.Add($"truck {space.Index}: on the window tile");
                    }
                    if (Mathf.Abs(p.x - space.DoorOutside.x) + Mathf.Abs(p.y - space.DoorOutside.y) <= 1)
                    {
                        problems.Add($"truck {space.Index}: at the back door");
                    }
                    if (space.Apron.Contains(p))
                    {
                        problems.Add($"truck {space.Index}: on the apron");
                    }
                    int places = Lines.FtfLines.Capacity(lot, space);
                    for (int k = 0; k < places; k++)
                    {
                        Vector3 slot = Lines.FtfLines.Slot(lot, space, k);
                        if (Mathf.RoundToInt(slot.x) == p.x && Mathf.RoundToInt(slot.z) == p.y)
                        {
                            problems.Add($"truck {space.Index}: on line place {k}");
                        }
                    }
                }
            }
            s.renameSpotsOk = problems.Count == 0;
            s.renameSpotProblems = string.Join("; ", problems);
            return s;
        }

        // Host: answers truck's nameplate as a client's text box would (KM NameplateView.HandleNewName sends
        // NameplateView.ResponseData to the host's NameplateView.UpdateView, which applies it to that nameplate's entity).
        // The harness can't type into vanilla's text box, so this injects the answer at the same point.
        public static string SubmitRename(int truck, string name)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            EntityManager em = world.EntityManager;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CFtfNameplate>(), ComponentType.ReadOnly<CLinkedView>());
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                if (em.GetComponentData<CFtfNameplate>(e).Truck != truck)
                {
                    continue;
                }
                if (!(world.GetExistingSystem<NameplateView.UpdateView>() is IHandleStateUpdates handler))
                {
                    return "no NameplateView.UpdateView";
                }
                handler.HandleStateUpdate(em.GetComponentData<CLinkedView>(e).Identifier, new NameplateView.ResponseData { NewName = name });
                return "ok";
            }
            return "no nameplate view for truck " + truck;
        }

        public sealed class ToGoReport
        {
            public bool clientMatch;
            public int traysShown;
            public int platesHidden;
            public int dispensersShown;
            public int traysApplied;
            public int dispensersApplied;
        }

        // This machine: the to-go look as drawn now.
        public static ToGoReport ToGo()
        {
            var r = new ToGoReport { clientMatch = ClientMatch.Active, traysApplied = ToGoBoxArt.Trays, dispensersApplied = ToGoBoxArt.Dispensers };
            foreach (Transform t in Object.FindObjectsOfType<Transform>())
            {
                if (t.name == "FTF To-go tray" && t.gameObject.activeInHierarchy)
                {
                    r.traysShown++;
                    foreach (Renderer rend in t.parent.GetComponentsInChildren<Renderer>(true))
                    {
                        if (!rend.enabled && !rend.transform.IsChildOf(t))
                        {
                            r.platesHidden++;
                        }
                    }
                }
                else if (t.name == "FTF To-go dispenser" && t.gameObject.activeInHierarchy)
                {
                    r.dispensersShown++;
                }
            }
            return r;
        }
    }
}
