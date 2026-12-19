using UnityEngine;

namespace CityBuilder
{
    // One construction path for real buildings and their previews.
    public static class BuildingModelFactory
    {
        public static GameObject Create(BuildingDefinition definition, Vector3 center, float cellSize,
            Transform parent, Material fallback, bool preview, bool activate = true, GameObject modelOverride = null)
        {
            if (!definition || !definition.prefab) return null;
            var root = new GameObject((preview ? "Preview_" : "Building_") + definition.id);
            root.SetActive(false);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(center, Quaternion.identity);
            var model = Object.Instantiate(modelOverride ? modelOverride : definition.prefab, root.transform, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            if (!TryBounds(root.transform, renderers, out Bounds bounds))
            {
                Object.Destroy(root);
                return null;
            }
            if (definition.defenseKind != DefenseKind.None || definition.isRoad || definition.isWolfPit)
            {
                // Defense prefabs use a unit-cell authoring convention; preserve exact seams.
                model.transform.localScale *= cellSize;
            }
            else if (definition.fitModel)
            {
                float fill = Mathf.Clamp(definition.footprintFill, 0.1f, 1f);
                float factor = Mathf.Min(definition.footprint.x * cellSize * fill / Mathf.Max(bounds.size.x, .0001f),
                    definition.footprint.y * cellSize * fill / Mathf.Max(bounds.size.z, .0001f));
                if(definition.id=="well")factor*=.60f;
                model.transform.localScale *= factor;
                model.transform.localPosition = -new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) * factor;
            }
            foreach (var r in renderers)
            {
                if (fallback)
                {
                    var materials = r.sharedMaterials;
                    bool changed = false;
                    for (int i = 0; i < materials.Length; i++)
                        if (!materials[i] || !materials[i].shader || materials[i].shader.name == "Hidden/InternalErrorShader")
                        { materials[i] = fallback; changed = true; }
                    if (changed) r.sharedMaterials = materials;
                }
                if (preview)
                {
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }
            }
            if (preview)
            {
                foreach (var c in model.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                foreach (var b in model.GetComponentsInChildren<MonoBehaviour>(true)) b.enabled = false;
                foreach (var rb in model.GetComponentsInChildren<Rigidbody>(true))
                { rb.isKinematic = true; rb.detectCollisions = false; }
                foreach (var a in model.GetComponentsInChildren<Animator>(true)) a.enabled = false;
            }
            if(!preview){
                var turret=model.transform.Find("Turret");
                if(turret&&model.name.Contains("Ballista"))turret.gameObject.AddComponent<TowerMotion>();
            }
            if (activate) root.SetActive(true);
            return root;
        }

        internal static void RefreshLevelModel(PlacedBuilding b,float cellSize,Material fallback)
        {
            if(!b||b.transform.childCount==0)return;
            var prefab=b.Definition.UpgradeFor(b.Level)?.ModelFor(b.Specialization);
            if(!prefab)return;
            var temp=Create(b.Definition,b.transform.position,cellSize,b.transform.parent,fallback,false,false,prefab);
            if(!temp)return;
            // Replace the entire visual, including any legacy level decorations.
            // Keep the placed building root, its gameplay state and rotation intact.
            var old=b.transform.GetChild(0).gameObject;old.SetActive(false);
            var next=temp.transform.GetChild(0);next.SetParent(b.transform,false);next.SetSiblingIndex(0);
            Object.Destroy(old);Object.Destroy(temp);
        }
        // Use local mesh bounds transformed into the placement root. Independent of world translation.
        public static bool TryBounds(Transform root, Renderer[] renderers, out Bounds result)
        {
            result = default;
            bool found = false;
            foreach (var r in renderers)
            {
                Bounds b;
                if (r is SkinnedMeshRenderer skin && skin.sharedMesh) b = skin.localBounds;
                else if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh)
                    b = filter.sharedMesh.bounds;
                else continue;
                if (!r.enabled || !IsLocallyActive(r.transform, root)) continue;
                Matrix4x4 m = root.worldToLocalMatrix * r.transform.localToWorldMatrix;
                for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                for (int z = -1; z <= 1; z += 2)
                {
                    Vector3 point = m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3(x, y, z)));
                    if (!found) { result = new Bounds(point, Vector3.zero); found = true; }
                    else result.Encapsulate(point);
                }
            }
            return found;
        }

        private static bool IsLocallyActive(Transform item, Transform root)
        {
            while (item && item != root)
            {
                if (!item.gameObject.activeSelf) return false;
                item = item.parent;
            }
            return true;
        }
    }
}
