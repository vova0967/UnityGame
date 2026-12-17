using UnityEngine;

namespace Game.Player.Survival
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(500)]
    public sealed class PlayerHangoverCameraEffect :
        MonoBehaviour
    {
        [Header("Ссылки")]
        [SerializeField]
        private PlayerHangoverSystem hangover;

        [Tooltip(
            "Transform камеры или отдельного CameraEffectsPivot. " +
            "Эффект добавляется поверх текущей позиции/поворота и " +
            "снимает только собственное смещение."
        )]
        [SerializeField]
        private Transform effectTransform;

        [Header("Дрожь при Severity = 100")]
        [SerializeField, Min(0f)]
        private float positionAmplitude = 0.006f;

        [SerializeField, Min(0f)]
        private float rotationAmplitudeDegrees = 0.45f;

        [SerializeField, Min(0.01f)]
        private float frequency = 7f;

        private Vector3 appliedPositionOffset;
        private Quaternion appliedRotationOffset =
            Quaternion.identity;

        private cameralLoock cameraLook;
        private Transform boundTransform;

        private float seedX;
        private float seedY;
        private float seedZ;

        private void Awake()
        {
            ResolveReferences();

            seedX = Random.Range(0f, 1000f);
            seedY = Random.Range(0f, 1000f);
            seedZ = Random.Range(0f, 1000f);
        }

        public void Configure(
            PlayerHangoverSystem hangoverSystem,
            Transform cameraEffectTransform)
        {
            UnbindCamera();

            hangover = hangoverSystem;
            effectTransform =
                cameraEffectTransform;
        }

        private void LateUpdate()
        {
            ResolveReferences();

            if (effectTransform == null)
                return;

            // Сначала снимаем только смещение,
            // наложенное этим компонентом в прошлом кадре.
            RemoveAppliedOffset();

            if (Time.deltaTime <= 0f || hangover == null || !hangover.IsActive ||
                (cameraLook != null && (!cameraLook.isActiveAndEnabled ||
                 cameraLook.isLocked || cameraLook.followHeadRotation)))
            {
                return;
            }

            float strength =
                hangover.Severity01;

            float t =
                Time.unscaledTime *
                frequency;

            Vector3 noise =
                new Vector3(
                    SignedNoise(seedX, t),
                    SignedNoise(seedY, t * 1.13f),
                    SignedNoise(seedZ, t * 0.87f));

            appliedPositionOffset =
                noise *
                positionAmplitude *
                strength;

            Vector3 euler =
                new Vector3(
                    noise.y,
                    noise.x,
                    noise.z) *
                rotationAmplitudeDegrees *
                strength;

            appliedRotationOffset =
                Quaternion.Euler(euler);

            effectTransform.localPosition +=
                appliedPositionOffset;

            effectTransform.localRotation =
                effectTransform.localRotation *
                appliedRotationOffset;
        }

        private void OnDisable()
        {
            UnbindCamera();
        }

        private void UnbindCamera()
        {
            if (cameraLook != null)
                cameraLook.BeforeCameraUpdate -= RemoveAppliedOffset;
            cameraLook = null;
            boundTransform = null;
            RemoveAppliedOffset();
        }

        private void OnDestroy()
        {
            UnbindCamera();
        }

        private void RemoveAppliedOffset()
        {
            if (effectTransform == null)
            {
                appliedPositionOffset =
                    Vector3.zero;

                appliedRotationOffset =
                    Quaternion.identity;

                return;
            }

            if (appliedPositionOffset !=
                Vector3.zero)
            {
                effectTransform.localPosition -=
                    appliedPositionOffset;
            }

            if (appliedRotationOffset !=
                Quaternion.identity)
            {
                effectTransform.localRotation =
                    effectTransform.localRotation *
                    Quaternion.Inverse(
                        appliedRotationOffset);
            }

            appliedPositionOffset =
                Vector3.zero;

            appliedRotationOffset =
                Quaternion.identity;
        }

        private static float SignedNoise(
            float seed,
            float time)
        {
            return
                Mathf.PerlinNoise(
                    seed,
                    time) *
                2f - 1f;
        }

        private void ResolveReferences()
        {
            if (hangover == null)
            {
                hangover =
                    GetComponent<
                        PlayerHangoverSystem>();
            }

            if (effectTransform == null)
            {
                Camera camera =
                    GetComponentInChildren<
                        Camera>(true);

                if (camera != null)
                    effectTransform =
                        camera.transform;
            }

            // The camera overwrites its transform in Update / LateUpdate. Removing
            // last frame's shake after that overwrite would distort the new pose.
            if (isActiveAndEnabled && effectTransform != null && boundTransform != effectTransform)
            {
                if (cameraLook != null)
                    cameraLook.BeforeCameraUpdate -= RemoveAppliedOffset;
                boundTransform = effectTransform;
                if (effectTransform.TryGetComponent(out cameraLook))
                    cameraLook.BeforeCameraUpdate += RemoveAppliedOffset;
            }
        }
    }
}
