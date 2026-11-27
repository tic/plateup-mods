using KitchenData;
using KitchenLib.Customs;
using ModCommon;
using UnityEngine;

namespace AutomationPhase2.GarbageDisposal
{
    // What a sink's pre-wash scrapes off a leftover plate. A plain Generic item: it can be held, set on counters and
    // conveyors, and dropped into any bin (vanilla AcceptIntoBin takes any item and adds one to the bin's amount, so a
    // compactor gets one layer). No dish, process or merge uses it, so it can't be served, combined or plated.
    // Model: a lumpy, half-eaten roast blob (overlapping squashed spheres in cooked-meat colours with a bit of greens)
    // with a few dark flies buzzing round it. Stays roughly within the old 0.16 x 0.1 footprint so the disposal's pile
    // (slots 0.07 apart) still stacks cleanly.
    public class FoodScrapsItem : CustomItem
    {
        private static GameObject _prefab;

        public override string UniqueNameID => "FoodScraps";
        public override ItemCategory ItemCategory => ItemCategory.Generic;
        public override ItemValue ItemValue => ItemValue.None;
        public override GameObject Prefab => _prefab != null ? _prefab : _prefab = BuildPrefab();

        private static GameObject BuildPrefab()
        {
            GameObject prefab = new GameObject("Food Scraps");
            prefab.transform.SetParent(ModUtil.PrefabContainer, false);

            Material meat = ModUtil.FindMaterial("Turkey - Cooked", "Cooked Turkey", "Meat - Cooked", "Cooked Meat",
                "Bread - Inside Cooked", "Plastic - Orange");
            Material crust = ModUtil.FindMaterial("Turkey - Skin", "Meat - Burnt", "Bread - Cooked", "Bread - Crust",
                "Plastic - Red", "Plastic - Orange");
            Material green = ModUtil.FindMaterial("Lettuce", "Plastic - Green", "Plastic - Yellow");
            Material dark = ModUtil.FindMaterial("Plastic - Black", "Metal Black", "Metal - Black", "Plastic - Dark Grey");

            Transform t = prefab.transform;
            // Main lump plus overlapping bulges for a lumpy silhouette.
            Sphere(t, "Blob", new Vector3(0f, 0.045f, 0f), new Vector3(0.15f, 0.08f, 0.12f), meat);
            Sphere(t, "Lump 1", new Vector3(0.045f, 0.06f, 0.025f), new Vector3(0.08f, 0.07f, 0.075f), crust);
            Sphere(t, "Lump 2", new Vector3(-0.05f, 0.04f, -0.02f), new Vector3(0.085f, 0.06f, 0.08f), meat);
            Sphere(t, "Lump 3", new Vector3(-0.01f, 0.075f, -0.03f), new Vector3(0.06f, 0.05f, 0.06f), crust);
            Sphere(t, "Bone", new Vector3(0.075f, 0.035f, -0.045f), new Vector3(0.035f, 0.035f, 0.035f), meat);
            Sphere(t, "Greens", new Vector3(-0.045f, 0.065f, 0.045f), new Vector3(0.06f, 0.025f, 0.045f), green)
                .transform.localRotation = Quaternion.Euler(0f, 30f, 15f);

            GameObject flies = new GameObject("Flies");
            flies.transform.SetParent(t, false);
            flies.transform.localPosition = new Vector3(0f, 0.15f, 0f);
            for (int i = 0; i < 3; i++)
            {
                GameObject fly = Sphere(flies.transform, $"Fly {i + 1}", Vector3.zero, new Vector3(0.018f, 0.014f, 0.018f), dark);
                FoodScrapsFly buzz = fly.AddComponent<FoodScrapsFly>();
                buzz.Phase = i * 2.1f;
                buzz.Radius = 0.06f + 0.015f * i;
                buzz.Speed = 2.6f + 0.7f * i;
            }
            return prefab;
        }

        // A collider-less sphere for decorative parts.
        private static GameObject Sphere(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = size;
            if (material != null)
            {
                go.GetComponent<Renderer>().sharedMaterial = material;
            }
            return go;
        }
    }

    // Client-side cosmetic: circles a fly round its parent with a vertical bob and a little jitter.
    public class FoodScrapsFly : MonoBehaviour
    {
        public float Phase;
        public float Radius = 0.06f;
        public float Speed = 3f;

        private void Update()
        {
            float time = Time.time * Speed + Phase;
            transform.localPosition = new Vector3(
                Mathf.Cos(time) * Radius + Mathf.Sin(time * 7.3f) * 0.006f,
                Mathf.Sin(time * 1.7f) * 0.025f + Mathf.Sin(time * 11f) * 0.004f,
                Mathf.Sin(time * 1.3f) * Radius);
        }
    }
}
