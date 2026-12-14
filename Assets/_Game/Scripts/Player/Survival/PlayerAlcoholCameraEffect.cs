using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Game.Player.Survival
{
    /// <summary>
    /// Визуальный эффект опьянения для HDRP.
    ///
    /// Ключевые правила:
    /// - НЕ создаёт отдельный AlcoholHDRPVolume;
    /// - использует runtime-профиль основного WorldEnvironmentController;
    /// - не меняет позицию камеры;
    /// - не меняет FOV;
    /// - не использует Motion Blur;
    /// - не трогает ColorAdjustments, потому что ими каждый кадр управляют
    ///   NightEnvironmentController и погода;
    /// - автоматически перепривязывается, если WorldEnvironmentController
    ///   заменил runtime VolumeProfile после загрузки сцены.
    /// </summary>
    [DefaultExecutionOrder(300)]
    [DisallowMultipleComponent]
    public sealed class PlayerAlcoholCameraEffect : MonoBehaviour
    {
        private const string LegacyVolumeName =
            "AlcoholHDRPVolume";

        [Header("Ссылки")]
        [SerializeField]
        private PlayerAlcoholSystem alcohol;

        [SerializeField]
        private Camera targetCamera;

        /*
         * Поле оставлено только для совместимости со старыми сценами.
         * Новый код этот Volume НЕ использует.
         */
        [SerializeField, HideInInspector]
        private Volume alcoholVolume;

        [Header("Плавность")]
        [Tooltip(
            "Скорость, с которой визуальная сила догоняет AlcoholLevel."
        )]
        [SerializeField, Min(0.01f)]
        private float responseSpeed = 2.5f;

        [Header("Камера")]
        [SerializeField]
        private Vector3 rotationSwayDegreesAtMax =
            new Vector3(
                0.70f,
                1.00f,
                1.40f);

        [SerializeField, Min(0.01f)]
        private float primarySwayFrequency = 0.20f;

        [SerializeField, Min(0.01f)]
        private float secondarySwayFrequency = 0.11f;

        [Header("Основной HDRP Volume — максимум")]
        [SerializeField, Range(0f, 1f)]
        private float chromaticAberrationAtMax = 0.18f;

        [SerializeField, Range(-1f, 1f)]
        private float lensDistortionAtMax = -0.10f;

        [SerializeField, Range(0f, 1f)]
        private float vignetteAtMax = 0.20f;

        [SerializeField, Range(0f, 1f)]
        private float vignetteSmoothnessAtMax = 0.45f;

        [Header("Runtime")]
        [SerializeField, Range(0f, 1f)]
        private float currentStrength;

        private cameralLoock cameraLook;
        private Camera lastResolvedCamera;

        private WorldEnvironmentController environmentController;
        private VolumeProfile boundProfile;

        private ChromaticAberration chromaticAberration;
        private LensDistortion lensDistortion;
        private Vignette vignette;

        private bool chromaticCreatedByThis;
        private bool lensCreatedByThis;
        private bool vignetteCreatedByThis;

        private bool chromaticBaseActive;
        private bool chromaticBaseOverride;
        private float chromaticBaseIntensity;

        private bool lensBaseActive;
        private bool lensBaseOverride;
        private float lensBaseIntensity;

        private bool vignetteBaseActive;
        private bool vignetteBaseIntensityOverride;
        private bool vignetteBaseSmoothnessOverride;
        private float vignetteBaseIntensity;
        private float vignetteBaseSmoothness;

        private Quaternion fallbackAppliedRotation =
            Quaternion.identity;

        private Quaternion fallbackResultRotation =
            Quaternion.identity;

        private bool fallbackRotationApplied;

        public float CurrentStrength =>
            currentStrength;

        // Совместимость со старым Editor/API.
        public float CurrentIntensity =>
            currentStrength;

        /// <summary>
        /// Для обратной совместимости возвращает теперь ОСНОВНОЙ Volume.
        /// </summary>
        public Volume AlcoholVolume
        {
            get
            {
                ResolveEnvironmentController();

                return environmentController != null
                    ? environmentController.MainEnvironmentVolume
                    : null;
            }
        }

        private void Awake()
        {
            ResolveReferences();
            DisableLegacyAlcoholVolume();
        }

        private void OnEnable()
        {
            ResolveReferences();
            DisableLegacyAlcoholVolume();
            EnsureEnvironmentBinding();
        }

        private void Update()
        {
            ResolveReferences();
            EnsureEnvironmentBinding();

            float targetStrength =
                alcohol != null
                    ? CalculateVisualStrength(
                        alcohol.AlcoholLevel)
                    : 0f;

            currentStrength =
                Mathf.MoveTowards(
                    currentStrength,
                    targetStrength,
                    Mathf.Max(
                        0.01f,
                        responseSpeed) *
                    Time.unscaledDeltaTime);

            Quaternion sway =
                CalculateRotationSway();

            if (cameraLook != null)
            {
                cameraLook.SetAlcoholVisualRotationOffset(
                    sway);

                RemoveFallbackRotationIfStillApplied();
            }

            ApplyPostProcess(
                currentStrength);
        }

        private void LateUpdate()
        {
            if (cameraLook != null ||
                targetCamera == null)
            {
                return;
            }

            ApplyFallbackLateRotation(
                CalculateRotationSway());
        }

        private void OnDisable()
        {
            ClearCameraSway();
            RestorePostProcessBaseline();
        }

        private void OnDestroy()
        {
            ClearCameraSway();
            RestorePostProcessBaseline();
        }

        public void Configure(
            PlayerAlcoholSystem alcoholSystem,
            Camera camera)
        {
            alcohol =
                alcoholSystem;

            targetCamera =
                camera;

            ResolveReferences();
            DisableLegacyAlcoholVolume();

            if (Application.isPlaying)
            {
                EnsureEnvironmentBinding();
            }
        }

        /// <summary>
        /// Старый overload сохранён, чтобы не ломать SetupWizard/сцены.
        /// dedicatedAlcoholVolume намеренно больше не используется.
        /// </summary>
        public void Configure(
            PlayerAlcoholSystem alcoholSystem,
            Camera camera,
            Volume dedicatedAlcoholVolume)
        {
            alcoholVolume =
                dedicatedAlcoholVolume;

            Configure(
                alcoholSystem,
                camera);
        }

        private void ResolveReferences()
        {
            if (alcohol == null)
            {
                alcohol =
                    GetComponent<
                        PlayerAlcoholSystem>();
            }

            if (targetCamera == null)
            {
                targetCamera =
                    GetComponentInChildren<
                        Camera>(true);
            }

            if (lastResolvedCamera != targetCamera)
            {
                lastResolvedCamera =
                    targetCamera;

                cameraLook =
                    targetCamera != null
                        ? targetCamera.GetComponent<
                            cameralLoock>()
                        : null;
            }

            ResolveEnvironmentController();
        }

        private void ResolveEnvironmentController()
        {
            if (environmentController != null)
            {
                return;
            }

            environmentController =
                WorldEnvironmentController.Instance;

            if (environmentController == null)
            {
                environmentController =
                    Object.FindAnyObjectByType<
                        WorldEnvironmentController>();
            }
        }

        private void EnsureEnvironmentBinding()
        {
            ResolveEnvironmentController();

            if (environmentController == null ||
                !environmentController.EnsureBound())
            {
                if (boundProfile != null)
                {
                    RestorePostProcessBaseline();
                    ClearProfileBinding();
                }

                return;
            }

            VolumeProfile currentProfile =
                environmentController.RuntimeProfile;

            if (currentProfile == null)
            {
                return;
            }

            if (boundProfile == currentProfile &&
                chromaticAberration != null &&
                lensDistortion != null &&
                vignette != null)
            {
                return;
            }

            RestorePostProcessBaseline();
            ClearProfileBinding();

            boundProfile =
                currentProfile;

            BindChromaticAberration();
            BindLensDistortion();
            BindVignette();
        }

        private void BindChromaticAberration()
        {
            if (boundProfile == null)
            {
                return;
            }

            chromaticCreatedByThis =
                !boundProfile.TryGet(
                    out chromaticAberration);

            if (chromaticCreatedByThis)
            {
                chromaticAberration =
                    boundProfile.Add<
                        ChromaticAberration>(
                            false);
            }

            if (chromaticAberration == null)
            {
                return;
            }

            chromaticBaseActive =
                chromaticAberration.active;

            chromaticBaseOverride =
                chromaticAberration
                    .intensity
                    .overrideState;

            chromaticBaseIntensity =
                chromaticAberration
                    .intensity
                    .value;

            if (chromaticCreatedByThis)
            {
                chromaticAberration.active = false;
                chromaticAberration
                    .intensity
                    .overrideState = false;
            }
        }

        private void BindLensDistortion()
        {
            if (boundProfile == null)
            {
                return;
            }

            lensCreatedByThis =
                !boundProfile.TryGet(
                    out lensDistortion);

            if (lensCreatedByThis)
            {
                lensDistortion =
                    boundProfile.Add<
                        LensDistortion>(
                            false);
            }

            if (lensDistortion == null)
            {
                return;
            }

            lensBaseActive =
                lensDistortion.active;

            lensBaseOverride =
                lensDistortion
                    .intensity
                    .overrideState;

            lensBaseIntensity =
                lensDistortion
                    .intensity
                    .value;

            if (lensCreatedByThis)
            {
                lensDistortion.active = false;
                lensDistortion
                    .intensity
                    .overrideState = false;
            }
        }

        private void BindVignette()
        {
            if (boundProfile == null)
            {
                return;
            }

            vignetteCreatedByThis =
                !boundProfile.TryGet(
                    out vignette);

            if (vignetteCreatedByThis)
            {
                vignette =
                    boundProfile.Add<
                        Vignette>(
                            false);
            }

            if (vignette == null)
            {
                return;
            }

            vignetteBaseActive =
                vignette.active;

            vignetteBaseIntensityOverride =
                vignette
                    .intensity
                    .overrideState;

            vignetteBaseSmoothnessOverride =
                vignette
                    .smoothness
                    .overrideState;

            vignetteBaseIntensity =
                vignette
                    .intensity
                    .value;

            vignetteBaseSmoothness =
                vignette
                    .smoothness
                    .value;

            if (vignetteCreatedByThis)
            {
                vignette.active = false;
                vignette
                    .intensity
                    .overrideState = false;

                vignette
                    .smoothness
                    .overrideState = false;
            }
        }

        private void ApplyPostProcess(
            float strength)
        {
            if (boundProfile == null)
            {
                return;
            }

            strength =
                Mathf.Clamp01(
                    strength);

            if (strength <= 0.0001f)
            {
                RestorePostProcessBaseline();
                return;
            }

            if (chromaticAberration != null)
            {
                chromaticAberration.active = true;
                chromaticAberration
                    .intensity
                    .overrideState = true;

                chromaticAberration
                    .intensity
                    .value =
                    Mathf.Lerp(
                        chromaticBaseIntensity,
                        chromaticAberrationAtMax,
                        strength);
            }

            if (lensDistortion != null)
            {
                lensDistortion.active = true;
                lensDistortion
                    .intensity
                    .overrideState = true;

                lensDistortion
                    .intensity
                    .value =
                    Mathf.Lerp(
                        lensBaseIntensity,
                        lensDistortionAtMax,
                        strength);
            }

            if (vignette != null)
            {
                vignette.active = true;

                vignette
                    .intensity
                    .overrideState = true;

                vignette
                    .intensity
                    .value =
                    Mathf.Lerp(
                        vignetteBaseIntensity,
                        vignetteAtMax,
                        strength);

                vignette
                    .smoothness
                    .overrideState = true;

                vignette
                    .smoothness
                    .value =
                    Mathf.Lerp(
                        vignetteBaseSmoothness,
                        vignetteSmoothnessAtMax,
                        strength);
            }
        }

        private void RestorePostProcessBaseline()
        {
            if (chromaticAberration != null)
            {
                chromaticAberration.active =
                    chromaticCreatedByThis
                        ? false
                        : chromaticBaseActive;

                chromaticAberration
                    .intensity
                    .overrideState =
                    chromaticCreatedByThis
                        ? false
                        : chromaticBaseOverride;

                if (!chromaticCreatedByThis)
                {
                    chromaticAberration
                        .intensity
                        .value =
                        chromaticBaseIntensity;
                }
            }

            if (lensDistortion != null)
            {
                lensDistortion.active =
                    lensCreatedByThis
                        ? false
                        : lensBaseActive;

                lensDistortion
                    .intensity
                    .overrideState =
                    lensCreatedByThis
                        ? false
                        : lensBaseOverride;

                if (!lensCreatedByThis)
                {
                    lensDistortion
                        .intensity
                        .value =
                        lensBaseIntensity;
                }
            }

            if (vignette != null)
            {
                vignette.active =
                    vignetteCreatedByThis
                        ? false
                        : vignetteBaseActive;

                vignette
                    .intensity
                    .overrideState =
                    vignetteCreatedByThis
                        ? false
                        : vignetteBaseIntensityOverride;

                vignette
                    .smoothness
                    .overrideState =
                    vignetteCreatedByThis
                        ? false
                        : vignetteBaseSmoothnessOverride;

                if (!vignetteCreatedByThis)
                {
                    vignette
                        .intensity
                        .value =
                        vignetteBaseIntensity;

                    vignette
                        .smoothness
                        .value =
                        vignetteBaseSmoothness;
                }
            }
        }

        private void ClearProfileBinding()
        {
            boundProfile = null;

            chromaticAberration = null;
            lensDistortion = null;
            vignette = null;

            chromaticCreatedByThis = false;
            lensCreatedByThis = false;
            vignetteCreatedByThis = false;
        }

        private void DisableLegacyAlcoholVolume()
        {
            if (targetCamera == null)
            {
                return;
            }

            Transform legacy =
                targetCamera.transform.Find(
                    LegacyVolumeName);

            if (legacy == null)
            {
                return;
            }

            Volume legacyVolume =
                legacy.GetComponent<
                    Volume>();

            if (legacyVolume != null)
            {
                legacyVolume.weight = 0f;
                legacyVolume.enabled = false;
            }

            if (alcoholVolume == legacyVolume)
            {
                alcoholVolume = null;
            }
        }

        private Quaternion CalculateRotationSway()
        {
            if (currentStrength <= 0.0001f)
            {
                return Quaternion.identity;
            }

            float time =
                Time.unscaledTime;

            float primary =
                time *
                Mathf.Max(
                    0.01f,
                    primarySwayFrequency) *
                Mathf.PI *
                2f;

            float secondary =
                time *
                Mathf.Max(
                    0.01f,
                    secondarySwayFrequency) *
                Mathf.PI *
                2f;

            float x =
                Mathf.Sin(primary);

            float y =
                Mathf.Sin(
                    primary * 0.73f + 1.4f);

            float z =
                Mathf.Sin(
                    secondary * 1.17f + 0.35f);

            float slow =
                Mathf.Sin(
                    secondary * 0.61f + 2.1f);

            Vector3 euler =
                new Vector3(
                    (y * 0.70f + slow * 0.30f) *
                        rotationSwayDegreesAtMax.x,
                    (x * 0.75f + z * 0.25f) *
                        rotationSwayDegreesAtMax.y,
                    (z * 0.65f + slow * 0.35f) *
                        rotationSwayDegreesAtMax.z) *
                currentStrength;

            return Quaternion.Euler(
                euler);
        }

        private void ClearCameraSway()
        {
            if (cameraLook != null)
            {
                cameraLook.ClearAlcoholVisualRotationOffset();
            }

            RemoveFallbackRotationIfStillApplied();
        }

        private void ApplyFallbackLateRotation(
            Quaternion offset)
        {
            Transform cameraTransform =
                targetCamera.transform;

            if (fallbackRotationApplied &&
                Quaternion.Angle(
                    cameraTransform.localRotation,
                    fallbackResultRotation) <
                0.01f)
            {
                cameraTransform.localRotation =
                    cameraTransform.localRotation *
                    Quaternion.Inverse(
                        fallbackAppliedRotation);
            }

            fallbackAppliedRotation =
                offset;

            cameraTransform.localRotation =
                cameraTransform.localRotation *
                fallbackAppliedRotation;

            fallbackResultRotation =
                cameraTransform.localRotation;

            fallbackRotationApplied =
                Quaternion.Angle(
                    offset,
                    Quaternion.identity) >
                0.0001f;
        }

        private void RemoveFallbackRotationIfStillApplied()
        {
            if (!fallbackRotationApplied ||
                targetCamera == null)
            {
                fallbackRotationApplied = false;
                fallbackAppliedRotation =
                    Quaternion.identity;

                return;
            }

            Transform cameraTransform =
                targetCamera.transform;

            if (Quaternion.Angle(
                    cameraTransform.localRotation,
                    fallbackResultRotation) <
                0.01f)
            {
                cameraTransform.localRotation =
                    cameraTransform.localRotation *
                    Quaternion.Inverse(
                        fallbackAppliedRotation);
            }

            fallbackRotationApplied = false;
            fallbackAppliedRotation =
                Quaternion.identity;

            fallbackResultRotation =
                cameraTransform.localRotation;
        }

        private static float CalculateVisualStrength(
            float alcoholLevel)
        {
            alcoholLevel =
                Mathf.Clamp(
                    alcoholLevel,
                    0f,
                    100f);

            if (alcoholLevel <= 0f)
            {
                return 0f;
            }

            /*
             * Старый диапазон 0..10 давал максимум всего 0.08.
             * Для небольших доз эффект фактически был незаметен и
             * воспринимался как "не сработал".
             *
             * Теперь слабое опьянение всё ещё мягкое, но визуально
             * различимое.
             */
            if (alcoholLevel <= 10f)
            {
                return Mathf.Lerp(
                    0f,
                    0.14f,
                    alcoholLevel / 10f);
            }

            if (alcoholLevel <= 30f)
            {
                return Mathf.Lerp(
                    0.14f,
                    0.34f,
                    Mathf.InverseLerp(
                        10f,
                        30f,
                        alcoholLevel));
            }

            if (alcoholLevel <= 60f)
            {
                return Mathf.Lerp(
                    0.34f,
                    0.60f,
                    Mathf.InverseLerp(
                        30f,
                        60f,
                        alcoholLevel));
            }

            if (alcoholLevel <= 85f)
            {
                return Mathf.Lerp(
                    0.60f,
                    0.86f,
                    Mathf.InverseLerp(
                        60f,
                        85f,
                        alcoholLevel));
            }

            return Mathf.Lerp(
                0.86f,
                1f,
                Mathf.InverseLerp(
                    85f,
                    100f,
                    alcoholLevel));
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            responseSpeed =
                Mathf.Max(
                    0.01f,
                    responseSpeed);

            primarySwayFrequency =
                Mathf.Max(
                    0.01f,
                    primarySwayFrequency);

            secondarySwayFrequency =
                Mathf.Max(
                    0.01f,
                    secondarySwayFrequency);

            vignetteSmoothnessAtMax =
                Mathf.Clamp01(
                    vignetteSmoothnessAtMax);
        }
#endif
    }
}
