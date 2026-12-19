using UnityEditor;
using UnityEngine;
namespace CityBuilder.EditorTools
{
    public static class UnitInspectionTools
    {
        [MenuItem("Tools/City Builder/Units/Report visible units (Play Mode)")]
        static void Report()
        {
            var grid=Object.FindFirstObjectByType<WorldGrid>();
            if(!EditorApplication.isPlaying||!grid||!grid.Ready){Debug.LogWarning("Запустите игру в Play Mode");return;}
            UnitInspection.Report(grid);
        }
    }
}
