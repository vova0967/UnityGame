using UnityEngine;

public class AnimationEventProxy : MonoBehaviour
{
    public TestCharecterController mainController;

    private void Awake()
    {
        if (mainController == null)
        {
            mainController = GetComponentInParent<TestCharecterController>();
        }
    }

    public void ExecuteStep()
    {
        if (mainController != null)
        {
            mainController.ExecuteStep();
        }
    }
}
