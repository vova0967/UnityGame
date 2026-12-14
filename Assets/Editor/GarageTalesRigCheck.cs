#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

internal static class GarageTalesRigCheck
{
    private const string Menu = "Tools/Garage Tales/Check hand Rig";

    [MenuItem(Menu, true)]
    private static bool Available() => EditorApplication.isPlaying;

    [MenuItem(Menu)]
    private static void Check()
    {
        var hand = Object.FindFirstObjectByType<PlayerHandIKController>();
        if (hand == null || !hand.isActiveAndEnabled || !hand.IsConfigured)
        {
            Debug.LogWarning("Откройте title 3. Проверьте ссылки PlayerHandIKController на камере игрока.", hand);
            return;
        }

        var arm = hand.RightArmIK;
        var data = arm.data;
        if (data.root == null || data.mid == null || data.tip == null || data.target == null ||
            data.target != hand.RightHandIKTarget || data.hint != hand.RightElbowHint ||
            !data.mid.IsChildOf(data.root) || !data.tip.IsChildOf(data.mid) ||
            !hand.HandItemSocket.IsChildOf(data.tip))
        {
            Debug.LogError("Проверьте цепочку Root → Mid → Tip → HandItemSocket, Target и Hint на RightArmIK.", arm);
            return;
        }

        if (hand.HandInteractionRig.weight < 0.999f || arm.weight < 0.999f ||
            data.targetPositionWeight < 0.999f || data.targetRotationWeight < 0.999f ||
            data.maintainTargetPositionOffset || data.maintainTargetRotationOffset)
        {
            Debug.LogWarning("Для прямого сравнения удерживайте предмет в руке. Нужны полные веса Rig и IK и выключенные Maintain Target Offset.", arm);
            return;
        }

        // Two rigid segments can reach only distances between |a-b| and a+b.
        float a = Vector3.Distance(data.root.position, data.mid.position);
        float b = Vector3.Distance(data.mid.position, data.tip.position);
        float distance = Vector3.Distance(data.root.position, data.target.position);
        float outside = Mathf.Abs(distance - Mathf.Clamp(distance, Mathf.Abs(a - b), a + b));
        float error = Vector3.Distance(data.tip.position, data.target.position);
        float angle = Quaternion.Angle(data.tip.rotation, data.target.rotation);
        string message = $"Garage Tales — кисть от цели {error * 1000f:F1} мм и {angle:F2}° | " +
                         $"плечо до цели {distance:F3} м | радиус досягаемости {Mathf.Abs(a-b):F3}–{a+b:F3} м";
        if (outside > 0.001f)
            Debug.LogWarning($"{message} | цель за пределами досягаемости на {outside * 1000f:F1} мм", arm);
        else
            Debug.Log(message, arm);
    }
}
#endif
