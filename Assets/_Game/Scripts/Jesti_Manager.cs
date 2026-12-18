using UnityEngine;

public class Jesti_Manager : MonoBehaviour
{
    public string nameGuck = "f_u";
    public Animator animator;

    private int guckHash;
    private TestCharecterController motor;
    private FirstPersonHandController hand;

    private void Awake()
    {
        if (animator == null)
        {
            animator = GetComponent<Animator>();
        }

        guckHash = Animator.StringToHash(nameGuck);
        motor = GetComponentInParent<TestCharecterController>();
        if (motor) hand = motor.GetComponentInChildren<FirstPersonHandController>(true);

        if (animator == null)
        {
            enabled = false;
        }
    }

    private void Update()
    {
        if (!Input.GetKeyDown(KeyCode.O) || Time.deltaTime <= 0f ||
            (motor && !motor.isActiveAndEnabled) || (hand && !hand.IsHidden)) return;

        // A release mutes the same masked layer used for gestures.
        int layer = animator.GetLayerIndex("Hand Interaction");
        if (layer >= 0)
        {
            if (animator.IsInTransition(layer) ||
                !animator.GetCurrentAnimatorStateInfo(layer).IsName("Hand Interaction.Empty")) return;
            animator.SetLayerWeight(layer, 1f);
        }
        animator.SetTrigger(guckHash);
        if (motor)
        {
            var social = motor.GetComponentInChildren<NPCPlayerInteraction>();
            if (social) social.Gesture();
        }
    }
}
