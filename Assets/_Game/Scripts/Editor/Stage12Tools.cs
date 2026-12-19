using UnityEditor;
using UnityEngine;

namespace CityBuilder.EditorTools
{
    public static class Stage12Tools
    {
        [MenuItem("Tools/City Builder/Buildings/Validate model bounds")]
        public static void ValidateDefinitions()
        {
            int errors=0, count=0;
            foreach(string guid in AssetDatabase.FindAssets("t:BuildingDefinition",new[]{"Assets/_Game/Data/Buildings"}))
            {
                var d=AssetDatabase.LoadAssetAtPath<BuildingDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if(!d) continue;
                count++;
                if(!d.prefab || d.footprint.x<1 || d.footprint.y<1)
                { Debug.LogError("Invalid building definition: "+d.name,d); errors++; continue; }
                var renderers=d.prefab.GetComponentsInChildren<Renderer>(true);
                if(!BuildingModelFactory.TryBounds(d.prefab.transform,renderers,out var bounds))
                { Debug.LogError("No visible mesh in "+d.name,d); errors++; continue; }
                Debug.Log($"{d.name}: model XZ {bounds.size.x:F3} × {bounds.size.z:F3}; base Y {bounds.min.y:F3}; footprint {d.footprint.x} × {d.footprint.y}; auto fit {d.fitModel}.",d);
            }
            Debug.Log($"City Builder model bounds: {count} definitions checked, {errors} errors.");
        }
    }
}
