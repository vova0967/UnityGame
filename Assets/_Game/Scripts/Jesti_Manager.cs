using UnityEngine;

public class Jesti_Manager : MonoBehaviour
{
    public string nameGuck = "f_u";
    public Animator animator;

    private int guckHash;

    private void Awake()
    {
        if (animator == null)
        {
            animator = GetComponent<Animator>();
        }

        guckHash = Animator.StringToHash(nameGuck);

        if (animator == null)
        {
            enabled = false;
        }
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.O))
        {
            animator.SetTrigger(guckHash);
        }
    }
}
