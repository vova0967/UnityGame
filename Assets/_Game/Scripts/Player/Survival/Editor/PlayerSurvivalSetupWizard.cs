#if UNITY_EDITOR
using Game.Player.Survival;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class PlayerSurvivalSetupWizard
{
    [MenuItem(
        "Tools/Project/Player/Setup Alcohol And Addiction Systems")]
    public static void Setup()
    {
        TestCharecterController player =
            Object.FindAnyObjectByType<
                TestCharecterController>();

        if (player == null)
        {
            Debug.LogError(
                "[Player Survival] TestCharecterController не найден в текущей сцене.");
            return;
        }

        PlayerNeedsSystem needs =
            PlayerNeedsSystem.Instance;

        if (needs == null)
        {
            needs =
                Object.FindAnyObjectByType<
                    PlayerNeedsSystem>();
        }

        if (needs == null)
        {
            Debug.LogError(
                "[Player Survival] PlayerNeedsSystem не найден. " +
                "Сначала настройте существующую систему потребностей.");
            return;
        }

        GameObject playerObject =
            player.gameObject;

        PlayerAddictionSystem addiction =
            AddOrGet<PlayerAddictionSystem>(
                playerObject);

        PlayerHangoverSystem hangover =
            AddOrGet<PlayerHangoverSystem>(
                playerObject);

        PlayerAlcoholSystem alcohol =
            AddOrGet<PlayerAlcoholSystem>(
                playerObject);

        PlayerHangoverCameraEffect hangoverCamera =
            AddOrGet<PlayerHangoverCameraEffect>(
                playerObject);

        PlayerAlcoholCameraEffect alcoholCamera =
            AddOrGet<PlayerAlcoholCameraEffect>(
                playerObject);

        PlayerAlcoholMovementEffect alcoholMovement =
            AddOrGet<PlayerAlcoholMovementEffect>(
                playerObject);

        addiction.Configure(needs);

        hangover.Configure(needs);

        alcohol.Configure(
            addiction,
            hangover);

        Camera camera =
            playerObject.GetComponentInChildren<
                Camera>(true);

        hangoverCamera.Configure(
            hangover,
            camera != null
                ? camera.transform
                : null);

        /*
         * Старый отдельный AlcoholHDRPVolume конфликтовал
         * с основным Volume и зависел от Volume Layer Mask камеры.
         * Новый PlayerAlcoholCameraEffect использует
         * WorldEnvironmentController.RuntimeProfile.
         */
        RemoveLegacyAlcoholVolume(
            camera);

        alcoholCamera.Configure(
            alcohol,
            camera);

        CharacterController characterController =
            player.controller;

        if (characterController == null)
        {
            characterController =
                playerObject.GetComponent<
                    CharacterController>();
        }

        alcoholMovement.Configure(
            alcohol,
            characterController);

        WorldEnvironmentController environment =
            WorldEnvironmentController.Instance;

        if (environment == null)
        {
            environment =
                Object.FindAnyObjectByType<
                    WorldEnvironmentController>();
        }

        if (environment != null)
        {
            environment.EnsureBound();
            EditorUtility.SetDirty(
                environment);
        }
        else
        {
            Debug.LogWarning(
                "[Player Survival] WorldEnvironmentController не найден. " +
                "Камерное покачивание алкоголя будет работать, " +
                "но HDRP post-process появится только после создания/инициализации WorldEnvironmentController.");
        }

        EditorUtility.SetDirty(addiction);
        EditorUtility.SetDirty(hangover);
        EditorUtility.SetDirty(alcohol);
        EditorUtility.SetDirty(hangoverCamera);
        EditorUtility.SetDirty(alcoholCamera);
        EditorUtility.SetDirty(alcoholMovement);

        Selection.activeGameObject =
            playerObject;

        Debug.Log(
            "[Player Survival] Готово. " +
            "Алкоголь подключён к основному WorldEnvironmentController; " +
            "старый AlcoholHDRPVolume удалён.",
            playerObject);
    }

    private static void RemoveLegacyAlcoholVolume(
        Camera camera)
    {
        if (camera == null)
        {
            return;
        }

        Transform legacy =
            camera.transform.Find(
                "AlcoholHDRPVolume");

        if (legacy == null)
        {
            return;
        }

        Undo.DestroyObjectImmediate(
            legacy.gameObject);
    }

    private static T AddOrGet<T>(
        GameObject target)
        where T : Component
    {
        T component =
            target.GetComponent<T>();

        if (component != null)
        {
            return component;
        }

        return Undo.AddComponent<T>(
            target);
    }
}
#endif
