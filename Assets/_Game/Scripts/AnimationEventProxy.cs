using UnityEngine;

public class AnimationEventProxy : MonoBehaviour
{
    public TestCharecterController mainController;

    [Tooltip("Подстройка высоты и угла стоп под поверхность. 0 — исходная анимация.")]
    [Range(0f, 1f)] public float footPlacement = 0.9f;

    private struct Support
    {
        public float height;
        public Vector3 tilt;
    }

    private Animator rig;
    private Support left, right;

    private void Awake()
    {
        rig = GetComponent<Animator>();
        if (mainController == null)
        {
            mainController = GetComponentInParent<TestCharecterController>();
        }
    }

    // The base layer already has IK Pass enabled on the player's humanoid.
    // Only adjust a planted foot. In flight, retain the original swing and toe-off.
    private void OnAnimatorIK(int layerIndex)
    {
        if (layerIndex != 0 || !rig || !rig.isHuman || !mainController ||
            !mainController.isActiveAndEnabled || !mainController.IsGrounded ||
            !mainController.controller || !mainController.controller.enabled ||
            !mainController.InLocomotion || footPlacement <= 0f)
        {
            left = right = default;
            return;
        }

        CharacterController capsule = mainController.controller;
        float floor = capsule.bounds.min.y + capsule.skinWidth;
        float response = 1f - Mathf.Exp(-24f * Time.deltaTime);
        FitFoot(AvatarIKGoal.LeftFoot, rig.leftFeetBottomHeight, floor, response, ref left);
        FitFoot(AvatarIKGoal.RightFoot, rig.rightFeetBottomHeight, floor, response, ref right);
    }

    private void FitFoot(AvatarIKGoal foot, float sole, float floor, float response, ref Support support)
    {
        Vector3 ankle = rig.GetIKPosition(foot);
        float lift = ankle.y - sole - floor;
        // An unevaluated humanoid goal may be at the world origin during a rig rebuild.
        if (lift < -0.3f || lift > 0.4f || (ankle - transform.position).sqrMagnitude > 4f)
        {
            support = default;
            return;
        }
        float contact = Mathf.InverseLerp(0.165f, 0.035f, lift);
        Vector3 origin = new Vector3(ankle.x, floor + 0.34f, ankle.z);
        float correction = 0f;
        Vector3 tilt = Vector3.zero;
        if (contact > 0f &&
            Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 0.61f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
            hit.normal.y > 0.64f && !hit.transform.IsChildOf(mainController.transform))
        {
            correction = Mathf.Clamp(hit.point.y + sole - ankle.y, -0.10f, 0.16f);
            tilt = Vector3.RotateTowards(Vector3.up, hit.normal, 24f * Mathf.Deg2Rad, 0f) - Vector3.up;
        }

        support.height = Mathf.Lerp(support.height, correction, response);
        support.tilt = Vector3.Lerp(support.tilt, tilt, response);
        float weight = contact * footPlacement;
        if (weight <= 0f) return;
        Quaternion slope = Quaternion.FromToRotation(Vector3.up, Vector3.up + support.tilt);
        Quaternion rotation = rig.GetIKRotation(foot);
        // Preserve any stronger authored IK weight without squaring our correction.
        float positionWeight = Mathf.Max(weight, rig.GetIKPositionWeight(foot));
        float rotationWeight = Mathf.Max(weight, rig.GetIKRotationWeight(foot));
        rig.SetIKPositionWeight(foot, positionWeight);
        rig.SetIKRotationWeight(foot, rotationWeight);
        rig.SetIKPosition(foot, ankle + Vector3.up * (support.height * weight / positionWeight));
        rig.SetIKRotation(foot, Quaternion.Slerp(rotation, slope * rotation, weight / rotationWeight));
    }

    public void ExecuteStep()
    {
        if (mainController != null)
        {
            mainController.ExecuteStep();
        }
    }
}
