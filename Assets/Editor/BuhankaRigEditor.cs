using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Manual repair for a re-export that changed Unity's imported mesh IDs.
// Ordinary vertex edits propagate via the scene's serialized MeshFilter references.
internal static class BuhankaRigEditor
{
    private const string Menu = "CONTEXT/BuhankaController/Обновить меши из BuhankaRig.fbx";
    private const string RigGuid = "f6b0e44f0bd54dffb74dce39f6166caa";
    private static readonly string[] Parts =
    {
        "Body", "Trim", "DoorL", "DoorR", "DoorSide", "TailL", "TailR",
        "FrontL", "FrontR", "RearL", "RearR", "Gear", "Transfer", "Steering", "Keys", "Needle"
    };

    [MenuItem(Menu, true)]
    private static bool CanRefresh(MenuCommand command) =>
        !EditorApplication.isPlayingOrWillChangePlaymode &&
        command.context is BuhankaController van && !EditorUtility.IsPersistent(van);

    [MenuItem(Menu)]
    private static void Refresh(MenuCommand command)
    {
        if (!CanRefresh(command)) return;
        var van = (BuhankaController)command.context;
        var rig = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(RigGuid));
        if (!rig)
        {
            Debug.LogError("Не удалось загрузить BuhankaRig.fbx. Проверьте файл и его .meta.", van);
            return;
        }

        // Validate every link before recording any changes. Keep scene materials and physics.
        var changes = new Dictionary<MeshFilter, Mesh>();
        foreach (string part in Parts)
        {
            var source = rig.transform.Find(part);
            var target = van.transform.Find(part);
            if (!source || !source.TryGetComponent<MeshFilter>(out var from) || !from.sharedMesh ||
                !target || !target.TryGetComponent<MeshFilter>(out var to) ||
                !target.TryGetComponent<MeshRenderer>(out var renderer) ||
                renderer.sharedMaterials.Length != from.sharedMesh.subMeshCount)
            {
                Debug.LogError($"Буханка, деталь {part}. Проверьте имя, Mesh Filter и число материалов. Изменения отменены.", van);
                return;
            }
            if (to.sharedMesh != from.sharedMesh) changes.Add(to, from.sharedMesh);
        }

        foreach (var change in changes)
        {
            Undo.RecordObject(change.Key, "Обновить меши Буханки");
            change.Key.sharedMesh = change.Value;
            if (PrefabUtility.IsPartOfPrefabInstance(change.Key))
                PrefabUtility.RecordPrefabInstancePropertyModifications(change.Key);
        }
        Debug.Log($"BuhankaRig.fbx — проверено деталей {Parts.Length}, обновлено {changes.Count}.", van);
    }
}
