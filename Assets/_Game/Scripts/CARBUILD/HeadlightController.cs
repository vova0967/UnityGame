using UnityEngine;

public class HeadlightController : MonoBehaviour
{
    private static readonly int OpenHash = Animator.StringToHash("Open");

    private Animator animator;

    private void Awake()
    {
        animator = GetComponent<Animator>();

        if (animator == null)
        {
            enabled = false;
        }
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.L))
        {
            ToggleHeadlight();
        }
    }

    private void ToggleHeadlight()
    {
        animator.SetBool(OpenHash, !animator.GetBool(OpenHash));
    }
}
