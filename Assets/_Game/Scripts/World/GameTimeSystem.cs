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
    private float minuteOfDay;

    private int lastReportedDay = -1;
    private int lastReportedHour = -1;
    private int lastReportedMinute = -1;

    public event Action<float> GameMinutesAdvanced;
    public event Action<int, int, int> TimeChanged;
    public event Action<int> HourChanged;
    public event Action<int> DayChanged;

    public int CurrentDay => currentDay;
    public int CurrentHour => Mathf.FloorToInt(minuteOfDay / 60f);
    public int CurrentMinute => Mathf.FloorToInt(minuteOfDay) % 60;
    public float MinuteOfDay => minuteOfDay;
    public float CurrentHourExact => minuteOfDay / 60f;
    public float NormalizedDayTime => minuteOfDay / 1440f;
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
        if (Mathf.Approximately(minutes, 0f))
            return;

        minuteOfDay += minutes;

        while (minuteOfDay >= 1440f)
        {
            minuteOfDay -= 1440f;
            currentDay++;
        }

        while (minuteOfDay < 0f)
        {
            if (currentDay > 1)
            {
                currentDay--;
                minuteOfDay += 1440f;
            }
            else
            {
                minuteOfDay = 0f;
                break;
            }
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

        if (force || currentDay != lastReportedDay)
        {
            lastReportedDay = currentDay;
            DayChanged?.Invoke(currentDay);
        }

        if (force || hour != lastReportedHour)
        {
            lastReportedHour = hour;
            HourChanged?.Invoke(hour);
        }

        if (force || minute != lastReportedMinute)
        {
            lastReportedMinute = minute;
            TimeChanged?.Invoke(currentDay, hour, minute);
        }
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
