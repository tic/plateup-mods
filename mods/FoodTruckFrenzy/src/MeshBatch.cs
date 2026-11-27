using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoodTruckFrenzy
{
    // Collects primitive instances and merges them into one mesh without colliders. Used by the HQ parking lot and the
    // match lot views, which draw everything from primitives (one mesh per material).
    internal sealed class MeshBatch
    {
        private static Mesh _cube;
        private static Mesh _cylinder;
        private static readonly Dictionary<PrimitiveType, Mesh> Meshes = new Dictionary<PrimitiveType, Mesh>();
        private readonly List<CombineInstance> _parts = new List<CombineInstance>();

        public void Cube(Vector3 position, Quaternion rotation, Vector3 scale)
        {
            if (_cube == null)
            {
                _cube = PrimitiveMesh(PrimitiveType.Cube);
            }
            Add(_cube, position, rotation, scale);
        }

        public void Cylinder(Vector3 position, Quaternion rotation, Vector3 scale)
        {
            if (_cylinder == null)
            {
                _cylinder = PrimitiveMesh(PrimitiveType.Cylinder);
            }
            Add(_cylinder, position, rotation, scale);
        }

        public void Primitive(PrimitiveType type, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            if (!Meshes.TryGetValue(type, out Mesh mesh) || mesh == null)
            {
                mesh = PrimitiveMesh(type);
                Meshes[type] = mesh;
            }
            Add(mesh, position, rotation, scale);
        }

        private void Add(Mesh mesh, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            _parts.Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(position, rotation, scale) });
        }

        // The merged mesh's renderer, or null when nothing was added (so callers can recolour it later).
        public MeshRenderer Build(Transform parent, string name, Material material)
        {
            if (_parts.Count == 0)
            {
                return null;
            }
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(_parts.ToArray(), true, true);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            if (material != null)
            {
                renderer.sharedMaterial = material;
            }
            // A mesh created at runtime is not destroyed with the GameObject that shows it.
            go.AddComponent<OwnedMesh>().Mesh = mesh;
            return renderer;
        }

        // The primitive's mesh is a built-in asset that outlives the temporary GameObject, which is destroyed at once so
        // its collider never exists for a physics step.
        private static Mesh PrimitiveMesh(PrimitiveType type)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            Mesh mesh = go.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(go);
            return mesh;
        }
    }

    // Destroys a runtime-built mesh together with the GameObject that shows it (the lot views go with their layout view).
    internal sealed class OwnedMesh : MonoBehaviour
    {
        public Mesh Mesh;

        private void OnDestroy()
        {
            if (Mesh != null)
            {
                Destroy(Mesh);
            }
        }
    }
}
