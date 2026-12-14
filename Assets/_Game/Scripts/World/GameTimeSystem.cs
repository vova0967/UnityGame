using System;
using UnityEngine;

[DefaultExecutionOrder(-300)]
public sealed class GameTimeSystem : MonoBehaviour
{
    public static GameTimeSystem Instance { get; private set; }

    [Header("Start Time")]
    [SerializeField, Min(1)] private int startDay = 1;
    [SerializeField, Range(0, 23)] private int startHour = 8;
    [SerializeField, Range(0, 59)] private int startMinute = 0;

    [Header("Speed")]
    [Tooltip("How many real seconds equal one in-game minute. 2 = one full game day lasts 48 real minutes.")]
    [SerializeField, Min(0.01f)] private float realSecondsPerGameMinute = 2f;
    [SerializeField] private bool timeRunning = true;

    [Header("Persistence")]
    [SerializeField] private bool keepAcrossScenes = true;

    private int currentDay;
    private double minuteOfDay;

    private int lastReportedDay = -1;
    private int lastReportedHour = -1;
    private int lastReportedMinute = -1;

    public event Action<float> GameMinutesAdvanced;
    public event Action<int, int, int> TimeChanged;
    public event Action<int> HourChanged;
    public event Action<int> DayChanged;

    public int CurrentDay => currentDay;
    public int CurrentHour => (int)minuteOfDay / 60;
    public int CurrentMinute => (int)minuteOfDay % 60;
    public float MinuteOfDay => Mathf.Min((float)minuteOfDay, 1439.9999f);
    public float CurrentHourExact => MinuteOfDay / 60f;
    public float NormalizedDayTime => MinuteOfDay / 1440f;
    public double TotalGameMinutes => ((double)(currentDay - 1) * 1440d) + minuteOfDay;
    public bool IsRunning => timeRunning;
    public float RealSecondsPerGameMinute => realSecondsPerGameMinute;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        if (keepAcrossScenes)
            DontDestroyOnLoad(gameObject);

        currentDay = Mathf.Max(1, startDay);
        minuteOfDay = Mathf.Clamp(startHour, 0, 23) * 60f + Mathf.Clamp(startMinute, 0, 59);

        NotifyTimeChanged(true);
    }

    private void Update()
    {
        if (!timeRunning || realSecondsPerGameMinute <= 0f)
            return;

        float gameMinutes = Time.deltaTime / realSecondsPerGameMinute;
        AdvanceGameMinutes(gameMinutes);
    }

    public void SetRunning(bool running)
    {
        timeRunning = running;
    }

    public void SetSpeed(float secondsPerGameMinute)
    {
        realSecondsPerGameMinute = Mathf.Max(0.01f, secondsPerGameMinute);
    }

    public void SetTime(int day, int hour, int minute)
    {
        currentDay = Mathf.Max(1, day);
        minuteOfDay = Mathf.Clamp(hour, 0, 23) * 60f + Mathf.Clamp(minute, 0, 59);
        NotifyTimeChanged(true);
    }

    public void SetTimeOfDay(int hour, int minute)
    {
        minuteOfDay = Mathf.Clamp(hour, 0, 23) * 60f + Mathf.Clamp(minute, 0, 59);
        NotifyTimeChanged(true);
    }

    public void AdvanceHours(float hours)
    {
        AdvanceGameMinutes(hours * 60f);
    }

    public void AdvanceGameMinutes(float minutes)
    {
        if (minutes == 0f || float.IsNaN(minutes) || float.IsInfinity(minutes))
            return;

        // Keep sub-minute precision at high FPS. Bound long skips without a loop per day.
        double next = minuteOfDay + minutes;
        double days = Math.Floor(next / 1440d);
        if (days < 1d - currentDay || days > int.MaxValue - currentDay)
        {
            double before = TotalGameMinutes;
            currentDay = days < 0d ? 1 : int.MaxValue;
            minuteOfDay = days < 0d ? 0d : 1439.9999d;
            minutes = (float)(TotalGameMinutes - before);
            if (minutes == 0f)
                return;
        }
        else
        {
            currentDay += (int)days;
            minuteOfDay = next - days * 1440d;
        }

        GameMinutesAdvanced?.Invoke(minutes);
        NotifyTimeChanged(false);
    }

    public string GetFormattedTime()
    {
        return $"{CurrentHour:00}:{CurrentMinute:00}";
    }

    public string GetFormattedDateTime()
    {
        return $"Day {CurrentDay}  {GetFormattedTime()}";
    }

    private void NotifyTimeChanged(bool force)
    {
        int hour = CurrentHour;
        int minute = CurrentMinute;

        bool dayChanged = force || currentDay != lastReportedDay;
        bool hourChanged = dayChanged || hour != lastReportedHour;
        bool minuteChanged = hourChanged || minute != lastReportedMinute;

        lastReportedDay = currentDay;
        lastReportedHour = hour;
        lastReportedMinute = minute;

        if (dayChanged) DayChanged?.Invoke(currentDay);
        if (hourChanged) HourChanged?.Invoke(hour);
        if (minuteChanged) TimeChanged?.Invoke(currentDay, hour, minute);
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        startDay = Mathf.Max(1, startDay);
        startHour = Mathf.Clamp(startHour, 0, 23);
        startMinute = Mathf.Clamp(startMinute, 0, 59);
        realSecondsPerGameMinute = Mathf.Max(0.01f, realSecondsPerGameMinute);
    }
#endif
}
