using System.Collections.Generic;
using Kitchen;
using KitchenData;
using Unity.Entities;
using UnityEngine;

namespace AutomationPhase2.PlateReturn
{
    // Finds and removes dirty plates on a table set. Plates can be finished items (CItem), creation requests that
    // CreateNewItems hasn't processed yet (CCreateItem), or entries still queued in the table's CDirtItem buffer.
    public static class TablePlates
    {
        public struct Plate
        {
            public Entity Part;
            public Entity Item;
            public int ItemID;
            public bool InHolder;
            // Still in the table's CDirtItem buffer, waiting for SpawnTableDirt; Item is Entity.Null, Part is the table.
            public bool Pending;
        }

        public static List<Plate> Find(EntityManager em, Entity table, bool leftoversRoll)
        {
            List<Plate> plates = new List<Plate>();
            if (!em.Exists(table) || !em.HasComponent<CTableSetParts>(table))
            {
                return plates;
            }

            DynamicBuffer<CTableSetParts> parts = em.GetBuffer<CTableSetParts>(table);
            for (int p = 0; p < parts.Length; p++)
            {
                Entity part = parts[p].Entity;
                // Stacking table parts keep the top plate in their CItemHolder and the rest in CItemStored.
                if (em.HasComponent<CItemHolder>(part))
                {
                    Entity held = em.GetComponentData<CItemHolder>(part).HeldItem;
                    if (TryGetItemId(em, held, out int heldId) && PlateReturnRules.IsAcceptedPlate(heldId))
                    {
                        plates.Add(new Plate { Part = part, Item = held, ItemID = heldId, InHolder = true });
                    }
                }
                if (em.HasComponent<CItemStored>(part))
                {
                    DynamicBuffer<CItemStored> stored = em.GetBuffer<CItemStored>(part);
                    for (int s = 0; s < stored.Length; s++)
                    {
                        Entity item = stored[s].StoredItem;
                        if (TryGetItemId(em, item, out int storedId) && PlateReturnRules.IsAcceptedPlate(storedId))
                        {
                            plates.Add(new Plate { Part = part, Item = item, ItemID = storedId });
                        }
                    }
                }
            }

            if (em.HasComponent<CDirtItem>(table))
            {
                DynamicBuffer<CDirtItem> dirt = em.GetBuffer<CDirtItem>(table);
                for (int d = 0; d < dirt.Length; d++)
                {
                    int id = ResolveDirtItem(dirt[d].ID, leftoversRoll);
                    if (PlateReturnRules.IsAcceptedPlate(id))
                    {
                        plates.Add(new Plate { Part = table, ItemID = id, Pending = true });
                    }
                }
            }
            return plates;
        }

        public static void Remove(EntityManager em, Plate plate)
        {
            if (plate.Pending)
            {
                DynamicBuffer<CDirtItem> dirt = em.GetBuffer<CDirtItem>(plate.Part);
                for (int i = 0; i < dirt.Length; i++)
                {
                    // The queued ID may be the plain plate even if the leftovers roll turned it into a leftovers plate.
                    if (dirt[i].ID == plate.ItemID || ExtendedDirtId(dirt[i].ID) == plate.ItemID)
                    {
                        dirt.RemoveAt(i);
                        return;
                    }
                }
                return;
            }
            if (plate.InHolder)
            {
                em.SetComponentData(plate.Part, new CItemHolder());
            }
            else
            {
                DynamicBuffer<CItemStored> stored = em.GetBuffer<CItemStored>(plate.Part);
                for (int i = stored.Length - 1; i >= 0; i--)
                {
                    if (stored[i].StoredItem == plate.Item)
                    {
                        stored.RemoveAt(i);
                    }
                }
            }
            em.DestroyEntity(plate.Item);
        }

        // Diagnostic dump of a table: pending dirt and each part's held/stored items.
        public static string Describe(EntityManager em, Entity table)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append($"table {table.Index} spawnDirtPending={em.HasComponent<CTableSpawnDirt>(table)}");
            if (em.HasComponent<CDirtItem>(table))
            {
                sb.Append(" dirtQueue=[");
                foreach (CDirtItem d in em.GetBuffer<CDirtItem>(table))
                {
                    sb.Append(d.ID).Append(' ');
                }
                sb.Append(']');
            }
            if (em.HasComponent<CTableSetParts>(table))
            {
                DynamicBuffer<CTableSetParts> parts = em.GetBuffer<CTableSetParts>(table);
                for (int p = 0; p < parts.Length; p++)
                {
                    Entity part = parts[p].Entity;
                    sb.Append($" part{p}({part.Index})");
                    if (em.HasComponent<CItemHolder>(part))
                    {
                        sb.Append($" held={DescribeItem(em, em.GetComponentData<CItemHolder>(part).HeldItem)}");
                    }
                    if (em.HasComponent<CItemStored>(part))
                    {
                        sb.Append(" stored=[");
                        foreach (CItemStored s in em.GetBuffer<CItemStored>(part))
                        {
                            sb.Append(DescribeItem(em, s.StoredItem)).Append(' ');
                        }
                        sb.Append(']');
                    }
                }
            }
            return sb.ToString();
        }

        public static string DescribeItem(EntityManager em, Entity item)
        {
            if (item == Entity.Null)
            {
                return "-";
            }
            if (!em.Exists(item))
            {
                return "dead";
            }
            return TryGetItemId(em, item, out int id)
                ? (em.HasComponent<CItem>(item) ? id.ToString() : $"queued:{id}")
                : $"?{item.Index}";
        }

        public static bool TryGetItemId(EntityManager em, Entity item, out int id)
        {
            id = 0;
            if (item == Entity.Null || !em.Exists(item))
            {
                return false;
            }
            if (em.HasComponent<CItem>(item))
            {
                id = em.GetComponentData<CItem>(item).ID;
                return true;
            }
            if (em.HasComponent<CCreateItem>(item))
            {
                id = em.GetComponentData<CCreateItem>(item).ID;
                return true;
            }
            return false;
        }

        // Same leftovers roll SpawnTableDirt applies when it turns CDirtItem entries into plates.
        private static int ResolveDirtItem(int id, bool leftoversRoll)
        {
            if (leftoversRoll && Random.value < 0.5f)
            {
                int extended = ExtendedDirtId(id);
                if (extended != 0)
                {
                    return extended;
                }
            }
            return id;
        }

        private static int ExtendedDirtId(int id)
        {
            return GameData.Main.TryGet<Item>(id, out Item item) && item.ExtendedDirtItem != null ? item.ExtendedDirtItem.ID : 0;
        }
    }
}
