using UnityEngine;

public class CarJack : MonoBehaviour
{
    [Header("Настройки лифта")]
    [Tooltip("Базовый коэффициент изменения высоты. При старом значении 0.5 один шаг колеса даст примерно 5 см.")]
    public float liftSpeed = 0.5f;
    public float maxHeight = 1.5f;
    public float minHeight = 0.3f;

    [Header("Слои")]
    public LayerMask carLayer;

    [Header("Состояние")]
    public bool isPlayerInteracting;
    public bool isCarLifted;

    private readonly Collider[] overlapBuffer = new Collider[16];

    private float currentHeight;
    private Rigidbody carRigidbody;
    private Rigidbody jackRigidbody;
    private Vector3 initialCarPosition;
    private bool carWasKinematic;

    private void Awake()
    {
        jackRigidbody = GetComponent<Rigidbody>();

        if (jackRigidbody == null)
        {
            jackRigidbody = GetComponentInParent<Rigidbody>();
        }

        currentHeight = minHeight;
    }

    private void Update()
    {
        if (!isPlayerInteracting)
        {
            return;
        }

        float scroll = Input.mouseScrollDelta.y;

        if (!Mathf.Approximately(scroll, 0f))
        {
            if (carRigidbody == null && !isCarLifted)
            {
                TryCaptureCar();
            }

            if (carRigidbody != null)
            {
                Lift(scroll);
            }
        }

        // CameraRayManager обрабатывает E. ЛКМ оставлен как быстрый выход.
        if (Input.GetMouseButtonDown(0))
        {
            ExitJackMode();
        }
    }

    private void TryCaptureCar()
    {
        int count = Physics.OverlapSphereNonAlloc(
            transform.position,
            2f,
            overlapBuffer,
            carLayer,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Rigidbody candidate = overlapBuffer[i].GetComponentInParent<Rigidbody>();

            if (candidate != null)
            {
                carRigidbody = candidate;
                break;
            }
        }

        if (carRigidbody == null)
        {
            return;
        }

        isCarLifted = true;
        initialCarPosition = carRigidbody.transform.position;
        carWasKinematic = carRigidbody.isKinematic;

        if (!carWasKinematic)
        {
            carRigidbody.linearVelocity = Vector3.zero;
            carRigidbody.angularVelocity = Vector3.zero;
        }
        carRigidbody.isKinematic = true;
    }

    private void Lift(float scrollInput)
    {
        float previousHeight = currentHeight;

        // У скролла уже дискретная величина, поэтому Time.deltaTime здесь не используется.
        currentHeight += scrollInput * liftSpeed * 0.1f;
        currentHeight = Mathf.Clamp(currentHeight, minHeight, maxHeight);

        if (Mathf.Approximately(currentHeight, previousHeight))
        {
            return;
        }

        Vector3 jackPosition = transform.localPosition;
        jackPosition.y = currentHeight;
        transform.localPosition = jackPosition;

        Vector3 carPosition = carRigidbody.transform.position;
        carPosition.y = initialCarPosition.y + currentHeight - minHeight;
        carRigidbody.transform.position = carPosition;

        if (currentHeight <= minHeight + 0.01f)
        {
            ReleaseCar();
        }
    }

    private void ReleaseCar()
    {
        isCarLifted = false;

        if (carRigidbody != null)
        {
            carRigidbody.isKinematic = carWasKinematic;
            carRigidbody = null;
        }

        currentHeight = minHeight;
    }

    public void EnterJackMode()
    {
        if (isPlayerInteracting)
        {
            return;
        }

        isPlayerInteracting = true;

        if (jackRigidbody != null)
        {
            jackRigidbody.isKinematic = true;
        }

        if (isCarLifted && carRigidbody == null)
        {
            ReacquireLiftedCar();
        }
    }

    public void ExitJackMode()
    {
        isPlayerInteracting = false;

        if (jackRigidbody != null)
        {
            jackRigidbody.isKinematic = false;
        }
    }

    private void ReacquireLiftedCar()
    {
        int count = Physics.OverlapSphereNonAlloc(
            transform.position,
            2f,
            overlapBuffer,
            carLayer,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Rigidbody candidate = overlapBuffer[i].GetComponentInParent<Rigidbody>();

            if (candidate != null)
            {
                carRigidbody = candidate;
                return;
            }
        }
    }
}
