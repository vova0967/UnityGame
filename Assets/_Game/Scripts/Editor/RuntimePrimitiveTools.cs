using UnityEditor;
using UnityEngine;

namespace CityBuilder.EditorTools
{
    public static class RuntimePrimitiveTools
    {
        [MenuItem("Tools/City Builder/Diagnostics/Test runtime primitives (Play Mode)")]
        static void Test()
        {
            if (!EditorApplication.isPlaying) { Debug.LogWarning("Запустите Play Mode"); return; }
            foreach (var type in new[] { PrimitiveType.Cube, PrimitiveType.Capsule, PrimitiveType.Cylinder, PrimitiveType.Sphere })
            {
                var go = RuntimePrimitive.Create(type);
                try
                {
                    var mesh = go.GetComponent<MeshFilter>();
                    if (!mesh || !mesh.sharedMesh || !go.GetComponent<MeshRenderer>())
                        throw new System.InvalidOperationException("Missing visual: " + type);
                    foreach (var collider in go.GetComponents<Collider>())
                        if (collider.enabled) throw new System.InvalidOperationException("Active collider: " + type);
                }
                finally { Object.Destroy(go); }
            }
            Debug.Log("Runtime primitive test passed (Editor only).");
        }
    }
}
