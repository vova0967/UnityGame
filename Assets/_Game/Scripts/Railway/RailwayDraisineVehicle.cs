using UnityEngine;

/// <summary>
/// Engine, fuel, analog speed regulator and lights for the spline-driven draisine.
/// Does not move the vehicle itself: RailwayDraisineController handles rails and turnouts.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RailwayDraisineController))]
public sealed class RailwayDraisineVehicle : MonoBehaviour
{
    public enum TravelDirection { Forward = 1, Reverse = -1 }

    [Header("References")]
    [SerializeField] private RailwayDraisineController railController;
    [Tooltip("Where the player's body/root is placed while aboard.")]
    [SerializeField] private Transform driverSeat;
    [Tooltip("Where the first-person camera is placed while aboard.")]
    [SerializeField] private Transform cameraSeat;
    [Tooltip("Where the player appears after exiting (outside the vehicle's colliders).")]
    [SerializeField] private Transform exitPoint;

    [Header("Speed regulator")]
    [SerializeField] private TravelDirection travelDirection = TravelDirection.Forward;
    [SerializeField, Range(0f, 1f)] private float regulator;
    [Tooltip("Regulator fraction per second while W/S is held.")]
    [SerializeField, Min(0.01f)] private float regulatorChangePerSecond = 0.4f;
    [Tooltip("Maximum speed for changing direction or exiting, km/h.")]
    [SerializeField, Min(0f)] private float stopThresholdKmh = 0.3f;

    [Header("Keyboard controls (while seated)")]
    [SerializeField] private KeyCode increaseSpeedKey = KeyCode.W;
    [SerializeField] private KeyCode decreaseSpeedKey = KeyCode.S;
    [SerializeField] private KeyCode brakeKey = KeyCode.Space;
    [SerializeField] private KeyCode reverseKey = KeyCode.X;
    [SerializeField] private KeyCode engineKey = KeyCode.R;
    [SerializeField] private KeyCode lightsKey = KeyCode.L;

    [Header("Engine")]
    [SerializeField] private bool engineRunning;
    [SerializeField] private AudioSource engineLoopAudio;
    [SerializeField] private AudioSource effectsAudio;
    [SerializeField] private AudioClip startClip;
    [SerializeField] private AudioClip stopClip;
    [SerializeField, Min(0.1f)] private float idleAudioPitch = 0.8f;
    [SerializeField, Min(0.1f)] private float loadAudioPitch = 1.5f;

    [Header("Fuel")]
    [SerializeField, Min(0.1f)] private float fuelTankCapacityLitres = 15f;
    [SerializeField, Min(0f)] private double fuelLitres = 8d;
    [SerializeField, Min(0f)] private float idleConsumptionLitresPerHour = 0.65f;
    [SerializeField, Min(0f)] private float loadConsumptionLitresPerHour = 2.2f;

    [Header("Lights")]
    [SerializeField] private bool lightsOn;
    [Tooltip("If enabled, the lights require a running engine.")]
    [SerializeField] private bool requireEngineForLights = true;
    [SerializeField] private Light[] frontLights;
    [SerializeField] private Light[] rearLights;

    private RailwayDraisineBoardingInteractor driver;
    private bool serviceBrake;
    private bool previousEngineState;
    private bool previousLightsState;

    public Transform DriverSeat => driverSeat;
    public Transform CameraSeat => cameraSeat;
    public Transform ExitPoint => exitPoint;
    public RailwayDraisineController RailController => railController;
    public RailwayDraisineBoardingInteractor Driver => driver;
    public bool HasDriver => driver != null;
    public bool EngineRunning => engineRunning;
    public float Regulator01 => regulator;
    public TravelDirection Direction => travelDirection;
    public bool LightsRequested => lightsOn;
    public bool LightsActuallyOn => lightsOn && (!requireEngineForLights || engineRunning);
    public float FuelLitres => (float)fuelLitres;
    public float FuelCapacityLitres => fuelTankCapacityLitres;
    public float SpeedKmh => railController != null ? railController.SpeedKilometresPerHour : 0f;
    public bool IsStopped => SpeedKmh <= stopThresholdKmh;

    private void Reset()
    {
        railController = GetComponent<RailwayDraisineController>();
    }

    private void OnValidate()
    {
        regulator = Mathf.Clamp01(regulator);
        regulatorChangePerSecond = Mathf.Max(0.01f, regulatorChangePerSecond);
        stopThresholdKmh = Mathf.Max(0f, stopThresholdKmh);
        fuelTankCapacityLitres = Mathf.Max(0.1f, fuelTankCapacityLitres);
        fuelLitres = System.Math.Max(0d, System.Math.Min(fuelLitres, fuelTankCapacityLitres));
        idleConsumptionLitresPerHour = Mathf.Max(0f, idleConsumptionLitresPerHour);
        loadConsumptionLitresPerHour = Mathf.Max(0f, loadConsumptionLitresPerHour);
    }

    private void Awake()
    {
        if (railController == null)
            railController = GetComponent<RailwayDraisineController>();

        // The vehicle replaces the former unconditional W/S test driving.
        if (railController != null)
            railController.SetKeyboardControlEnabled(false);

        fuelLitres = System.Math.Max(0d, System.Math.Min(fuelLitres, fuelTankCapacityLitres));
        if (fuelLitres <= 0f)
            engineRunning = false;

        previousEngineState = false;
        previousLightsState = !LightsActuallyOn;
        ApplyLights(true);
        ApplyEngineAudio(true);
    }

    private void Start()
    {
        if (driverSeat == null || cameraSeat == null || exitPoint == null)
            Debug.LogWarning("RailwayDraisineVehicle: assign Driver Seat, Camera Seat and Exit Point. You can create them from the component menu.", this);
    }

    private void Update()
    {
        if (driver != null)
        {
            // Read braking first: the speed setting must drop to zero immediately.
            // While the brake is held, W/S cannot increase the target speed again.
            SetServiceBrake(Input.GetKey(brakeKey));
            if (!serviceBrake)
            {
                if (Input.GetKey(increaseSpeedKey))
                    SetRegulator(regulator + regulatorChangePerSecond * Time.deltaTime);
                if (Input.GetKey(decreaseSpeedKey))
                    SetRegulator(regulator - regulatorChangePerSecond * Time.deltaTime);
            }
            if (Input.GetKeyDown(reverseKey))
                TryReverseDirection();
            if (Input.GetKeyDown(engineKey))
                ToggleEngine();
            if (Input.GetKeyDown(lightsKey))
                ToggleLights();
        }
        else
        {
            serviceBrake = false;
        }

        ConsumeFuel(Time.deltaTime);
        ApplyDriveCommands();
        ApplyLights(false);
        ApplyEngineAudio(false);
    }

    private void ConsumeFuel(float deltaTime)
    {
        if (!engineRunning)
            return;

        float litresPerHour = idleConsumptionLitresPerHour + loadConsumptionLitresPerHour * regulator;
        fuelLitres = System.Math.Max(0d, fuelLitres - litresPerHour * (double)Mathf.Max(0f, deltaTime) / 3600d);
        if (fuelLitres <= 0f)
            StopEngine();
    }

    private void ApplyDriveCommands()
    {
        if (railController == null)
            return;

        // An unattended vehicle cannot accelerate even if left with its regulator open.
        railController.SetDriveInput(engineRunning && HasDriver && !serviceBrake
            ? regulator * (int)travelDirection
            : 0f);
        railController.SetBrakeInput(serviceBrake);
    }

    public void SetRegulator(float value)
    {
        regulator = serviceBrake ? 0f : Mathf.Clamp01(value);
    }

    public void SetServiceBrake(bool value)
    {
        serviceBrake = value;
        if (serviceBrake)
            regulator = 0f;
    }

    public bool TrySetDirection(TravelDirection direction)
    {
        if (!IsStopped)
            return false;
        travelDirection = direction;
        regulator = 0f;
        return true;
    }

    public bool TryReverseDirection()
    {
        return TrySetDirection(travelDirection == TravelDirection.Forward
            ? TravelDirection.Reverse : TravelDirection.Forward);
    }

    public bool TryStartEngine()
    {
        if (engineRunning)
            return true;
        if (fuelLitres <= 0f)
            return false;
        engineRunning = true;
        if (effectsAudio != null && startClip != null)
            effectsAudio.PlayOneShot(startClip);
        return true;
    }

    public void StopEngine()
    {
        if (!engineRunning)
            return;
        engineRunning = false;
        regulator = 0f;
        if (effectsAudio != null && stopClip != null)
            effectsAudio.PlayOneShot(stopClip);
        ApplyDriveCommands();
        ApplyLights(false);
    }

    public void ToggleEngine()
    {
        if (engineRunning)
            StopEngine();
        else
            TryStartEngine();
    }

    public void ToggleLights()
    {
        lightsOn = !lightsOn;
        ApplyLights(false);
    }

    public void SetLightsOn(bool value)
    {
        lightsOn = value;
        ApplyLights(false);
    }

    public float AddFuel(float litres)
    {
        if (litres <= 0f)
            return 0f;
        double added = System.Math.Min(litres, fuelTankCapacityLitres - fuelLitres);
        fuelLitres += added;
        return (float)added;
    }

    public bool TryRegisterDriver(RailwayDraisineBoardingInteractor person)
    {
        if (person == null || driver != null || !IsStopped || driverSeat == null || cameraSeat == null || exitPoint == null)
            return false;
        driver = person;
        serviceBrake = true;
        ApplyDriveCommands();
        return true;
    }

    public void ReleaseDriver(RailwayDraisineBoardingInteractor person)
    {
        if (driver != person)
            return;
        driver = null;
        regulator = 0f;
        serviceBrake = false;
        ApplyDriveCommands();
    }

    public void ConfigureAnchors(Transform seat, Transform view, Transform exit)
    {
        driverSeat = seat;
        cameraSeat = view;
        exitPoint = exit;
    }

    public void ConfigureLights(Light[] front, Light[] rear)
    {
        frontLights = front;
        rearLights = rear;
        ApplyLights(true);
    }

    private void ApplyLights(bool force)
    {
        bool on = LightsActuallyOn;
        if (!force && previousLightsState == on)
            return;
        previousLightsState = on;
        SetLights(frontLights, on);
        SetLights(rearLights, on);
    }

    private static void SetLights(Light[] lights, bool on)
    {
        if (lights == null)
            return;
        foreach (Light light in lights)
            if (light != null)
                light.enabled = on;
    }

    private void ApplyEngineAudio(bool force)
    {
        if (engineLoopAudio == null)
            return;
        if (force || previousEngineState != engineRunning)
        {
            previousEngineState = engineRunning;
            engineLoopAudio.loop = true;
            if (engineRunning && engineLoopAudio.clip != null && !engineLoopAudio.isPlaying)
                engineLoopAudio.Play();
            else if (!engineRunning && engineLoopAudio.isPlaying)
                engineLoopAudio.Stop();
        }
        if (engineRunning)
        {
            // Audio revs follow both the requested load and actual speed.
            float load = Mathf.Clamp01(regulator * 0.65f + SpeedKmh / 60f * 0.35f);
            engineLoopAudio.pitch = Mathf.Lerp(idleAudioPitch, loadAudioPitch, load);
        }
    }

    private void OnDisable()
    {
        if (driver != null)
            driver.ForceExit();
        regulator = 0f;
        serviceBrake = true;
        if (railController != null)
        {
            railController.SetDriveInput(0f);
            railController.SetBrakeInput(true);
        }
        if (engineLoopAudio != null)
            engineLoopAudio.Stop();
    }
}
