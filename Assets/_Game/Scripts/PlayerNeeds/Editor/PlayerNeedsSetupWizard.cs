#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class PlayerNeedsSetupWizard
{
    private const string MenuRoot = "Tools/Project/Player Needs/";

    private static readonly PlayerNeedType[] NeedOrder =
    {
        PlayerNeedType.Health,
        PlayerNeedType.Thirst,
        PlayerNeedType.Fatigue,
        PlayerNeedType.Stress,
        PlayerNeedType.Hunger,
        PlayerNeedType.Cleanliness,
        PlayerNeedType.NaturalNeed
    };

    [MenuItem(MenuRoot + "Setup Current Scene")]
    public static void SetupCurrentScene()
    {
        PlayerNeedsSystem needsSystem = UnityEngine.Object.FindAnyObjectByType<PlayerNeedsSystem>();
        if (needsSystem == null)
        {
            GameObject systemObject = new GameObject("PlayerNeedsSystem");
            Undo.RegisterCreatedObjectUndo(systemObject, "Create Player Needs System");
            needsSystem = systemObject.AddComponent<PlayerNeedsSystem>();
        }

        Canvas canvas = FindBestCanvas();
        if (canvas == null)
        {
            GameObject canvasObject = new GameObject(
                "HUD Canvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));

            Undo.RegisterCreatedObjectUndo(canvasObject, "Create HUD Canvas");
            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
        }

        Transform existing = canvas.transform.Find("LifeIndicatorsHUD");
        GameObject hudObject;

        if (existing != null)
        {
            hudObject = existing.gameObject;
        }
        else
        {
            hudObject = new GameObject(
                "LifeIndicatorsHUD",
                typeof(RectTransform),
                typeof(HorizontalLayoutGroup),
                typeof(PlayerNeedsHUD));

            Undo.RegisterCreatedObjectUndo(hudObject, "Create Life Indicators HUD");
            hudObject.transform.SetParent(canvas.transform, false);

            RectTransform rect = hudObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 0f);
            rect.pivot = new Vector2(0f, 0f);
            rect.anchoredPosition = new Vector2(32f, 32f);
            rect.sizeDelta = new Vector2(540f, 64f);

            HorizontalLayoutGroup layout = hudObject.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 12f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
        }

        List<string> missingSprites = new List<string>();

        for (int i = 0; i < NeedOrder.Length; i++)
        {
            PlayerNeedType type = NeedOrder[i];
            string objectName = GetObjectName(type);
            Transform existingIndicator = hudObject.transform.Find(objectName);

            GameObject indicatorObject;
            Image image;
            PlayerNeedIndicator indicator;

            if (existingIndicator != null)
            {
                indicatorObject = existingIndicator.gameObject;
                image = indicatorObject.GetComponent<Image>();
                if (image == null)
                {
                    image = Undo.AddComponent<Image>(indicatorObject);
                }

                indicator = indicatorObject.GetComponent<PlayerNeedIndicator>();
                if (indicator == null)
                {
                    indicator = Undo.AddComponent<PlayerNeedIndicator>(indicatorObject);
                }
            }
            else
            {
                indicatorObject = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(PlayerNeedIndicator));
                Undo.RegisterCreatedObjectUndo(indicatorObject, "Create Need Indicator");
                indicatorObject.transform.SetParent(hudObject.transform, false);

                RectTransform rect = indicatorObject.GetComponent<RectTransform>();
                rect.sizeDelta = new Vector2(56f, 56f);

                image = indicatorObject.GetComponent<Image>();
                indicator = indicatorObject.GetComponent<PlayerNeedIndicator>();
            }

            image.raycastTarget = false;

            if (image.sprite == null)
            {
                image.sprite = FindSprite(type);
            }

            if (image.sprite == null)
            {
                missingSprites.Add(objectName);
            }

            indicator.Configure(type, image);
            EditorUtility.SetDirty(indicatorObject);
        }

        PlayerNeedsHUD hud = hudObject.GetComponent<PlayerNeedsHUD>();
        if (hud == null)
        {
            hud = Undo.AddComponent<PlayerNeedsHUD>(hudObject);
        }

        TestCharecterController player = UnityEngine.Object.FindAnyObjectByType<TestCharecterController>();
        if (player != null)
        {
            PlayerNeedsActivityController activity = player.GetComponent<PlayerNeedsActivityController>();
            if (activity == null)
            {
                activity = Undo.AddComponent<PlayerNeedsActivityController>(player.gameObject);
            }

            CameraRayManager rayManager = player.GetComponentInChildren<CameraRayManager>(true);
            activity.Configure(needsSystem, player, rayManager);
            EditorUtility.SetDirty(activity);
        }

        EditorUtility.SetDirty(needsSystem);
        EditorUtility.SetDirty(hudObject);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        string message = "Система жизненных показателей создана.\n\n" +
                         "Индикаторы: здоровье, жажда, усталость, стресс, голод, чистота, естественная нужда." +
                         "\n\nЕсли в сцене найден TestCharecterController, к игроку также подключён PlayerNeedsActivityController.";

        if (missingSprites.Count > 0)
        {
            message += "\n\nНе найдены спрайты для:\n- " + string.Join("\n- ", missingSprites) +
                       "\n\nИмпортируйте иконки как Sprite (2D and UI) и назначьте их компонентам Image.";
        }

        EditorUtility.DisplayDialog("Player Needs", message, "OK");
        Selection.activeGameObject = hudObject;
    }

    private static Canvas FindBestCanvas()
    {
        Canvas[] canvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (canvases == null || canvases.Length == 0)
        {
            return null;
        }

        for (int i = 0; i < canvases.Length; i++)
        {
            if (canvases[i] != null && canvases[i].renderMode == RenderMode.ScreenSpaceOverlay)
            {
                return canvases[i];
            }
        }

        return canvases[0];
    }

    private static Sprite FindSprite(PlayerNeedType type)
    {
        string[] candidateNames = GetSpriteCandidateNames(type);

        for (int i = 0; i < candidateNames.Length; i++)
        {
            string[] guids = AssetDatabase.FindAssets(candidateNames[i] + " t:Sprite");
            for (int j = 0; j < guids.Length; j++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[j]);
                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sprite != null && string.Equals(sprite.name, candidateNames[i], StringComparison.OrdinalIgnoreCase))
                {
                    return sprite;
                }
            }
        }

        return null;
    }

    private static string GetObjectName(PlayerNeedType type)
    {
        switch (type)
        {
            case PlayerNeedType.Health: return "HealthIndicator";
            case PlayerNeedType.Thirst: return "ThirstIndicator";
            case PlayerNeedType.Fatigue: return "FatigueIndicator";
            case PlayerNeedType.Stress: return "StressIndicator";
            case PlayerNeedType.Hunger: return "HungerIndicator";
            case PlayerNeedType.Cleanliness: return "CleanlinessIndicator";
            case PlayerNeedType.NaturalNeed: return "NaturalNeedIndicator";
            default: return type + "Indicator";
        }
    }

    private static string[] GetSpriteCandidateNames(PlayerNeedType type)
    {
        switch (type)
        {
            case PlayerNeedType.Health:
                return new[] { "HealthIndicator", "Health", "HealthIcon" };
            case PlayerNeedType.Thirst:
                return new[] { "ThirstIndicator", "Thirst", "WaterIndicator", "WaterIcon" };
            case PlayerNeedType.Fatigue:
                return new[] { "FatigueIndicator", "EnergyIndicator", "Fatigue", "Energy" };
            case PlayerNeedType.Stress:
                return new[] { "StressIndicator", "Stress", "StressIcon" };
            case PlayerNeedType.Hunger:
                return new[] { "HungerIndicator", "Hunger", "FoodIndicator", "FoodIcon" };
            case PlayerNeedType.Cleanliness:
                return new[] { "CleanlinessIndicator", "HygieneIndicator", "Cleanliness", "Hygiene" };
            case PlayerNeedType.NaturalNeed:
                return new[] { "NaturalNeedIndicator", "ToiletIndicator", "Toilet", "NaturalNeed" };
            default:
                return Array.Empty<string>();
        }
    }
}
#endif
