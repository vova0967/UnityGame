using UnityEngine;

namespace CityBuilder
{
    // All runtime primitives in this grid-based game are visual-only.
    // Concrete collider references also make their native types visible to IL2CPP stripping.
    public static class RuntimePrimitive
    {
        public static GameObject Create(PrimitiveType type)
        {
            var go = GameObject.CreatePrimitive(type);
            Collider collider;
            switch (type)
            {
                case PrimitiveType.Capsule:
                case PrimitiveType.Cylinder:
                    collider = go.GetComponent<CapsuleCollider>();
                    break;
                case PrimitiveType.Sphere:
                    collider = go.GetComponent<SphereCollider>();
                    break;
                case PrimitiveType.Cube:
                    collider = go.GetComponent<BoxCollider>();
                    break;
                default:
                    collider = go.GetComponent<Collider>();
                    break;
            }
            // Some Unity players can return a visual without a collider. Never dereference null.
            if (collider)
            {
                collider.enabled = false;
                Object.Destroy(collider);
            }
            return go;
        }
    }
}
