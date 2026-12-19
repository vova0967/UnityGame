using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CityBuilder.EditorTools
{
    public static class CameraStage12aTools
    {
        [MenuItem("Tools/City Builder/Camera/Apply 1.2b zoom defaults to selected camera")]
        public static void ApplySettings()
        {
            var selected=Selection.activeGameObject;
            var c=selected?selected.GetComponent<IsometricCameraController>():null;
            if(!c || EditorUtility.IsPersistent(c)) { Debug.LogWarning("Select the Main Camera in the scene."); return; }
            Undo.RecordObject(c,"Apply City Builder camera 1.2b settings");
            c.minZoom=2.5f; c.maxZoom=38f; c.distance=100f;
            c.pinchSensitivity=1.8f; c.wheelSensitivity=.24f; c.rotationDuration=.65f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(c);
            EditorUtility.SetDirty(c); EditorSceneManager.MarkSceneDirty(c.gameObject.scene);
            Debug.Log("Camera 1.2b zoom defaults applied. Save the scene.",c);
        }
    }
}
