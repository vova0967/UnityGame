using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class NPCScheduleEntry
{
    [SerializeField]
    private string entryName = "Activity";

    [SerializeField]
    private NPCWeekdayMask weekdays =
        NPCWeekdayMask.EveryDay;

    [Header("Время начала")]
    [SerializeField, Range(0, 23)]
    private int startHour;

    [SerializeField, Range(0, 59)]
    private int startMinute;

    [Header("Время окончания")]
    [SerializeField, Range(0, 23)]
    private int endHour = 23;

    [SerializeField, Range(0, 59)]
    private int endMinute = 59;

    [Header("Действие")]
    [SerializeField]
    private NPCActivityKind activity =
        NPCActivityKind.Idle;

    [Tooltip(
        "ID точки из NPCActivityPoint. " +
        "Например: shop_cashier_01, house_bed_ivan, cafe_table_02."
    )]
    [SerializeField]
    private string targetPointId;

    [Tooltip(
        "При нескольких пересекающихся записях выбирается запись " +
        "с большим Priority."
    )]
    [SerializeField]
    private int priority;

    [Tooltip("В дождь или грозу вместо уличного занятия идти в это укрытие. Пусто — оставить занятие.")]
    [SerializeField] private string rainPointId;
    internal static NPCScheduleEntry Daily(string point, NPCActivityKind kind, int from, int to, string cover)
        => new NPCScheduleEntry { entryName = point, activity = kind, startHour = from,
            endHour = to, endMinute = 0, targetPointId = point, rainPointId = cover };

    public string RainPointId => rainPointId;

    [Tooltip("Необязательное состояние Animator для занятия. Если пусто, используется состояние точки.")]
    [SerializeField] private string animatorState;
    public string AnimatorState => animatorState;

    public string EntryName => entryName;
    public NPCWeekdayMask Weekdays => weekdays;
    public int StartHour => startHour;
    public int StartMinute => startMinute;
    public int EndHour => endHour;
    public int EndMinute => endMinute;
    public NPCActivityKind Activity => activity;
    public string TargetPointId => targetPointId;
    public int Priority => priority;

    public bool IsActiveAt(
        int day,
        int hour,
        int minute)
    {
        day = Mathf.Max(1, day);

        int now =
            Mathf.Clamp(hour, 0, 23) * 60 +
            Mathf.Clamp(minute, 0, 59);

        int start =
            startHour * 60 +
            startMinute;

        int end =
            endHour * 60 +
            endMinute;

        NPCWeekdayMask effectiveWeekdays =
            weekdays == NPCWeekdayMask.None
                ? NPCWeekdayMask.EveryDay
                : weekdays;

        NPCWeekdayMask today =
            GetWeekdayMask(day);

        if (start == end)
        {
            return
                ContainsDay(
                    effectiveWeekdays,
                    today);
        }

        if (start < end)
        {
            return
                ContainsDay(
                    effectiveWeekdays,
                    today) &&
                now >= start &&
                now < end;
        }

        // Интервал проходит через полночь.
        if (now >= start)
        {
            return
                ContainsDay(
                    effectiveWeekdays,
                    today);
        }

        if (now < end)
        {
            NPCWeekdayMask previous =
                GetPreviousWeekdayMask(
                    day);

            return
                ContainsDay(
                    effectiveWeekdays,
                    previous);
        }

        return false;
    }

    /// <summary>
    /// Возвращает абсолютную игровую минуту, когда эта запись
    /// фактически началась для указанного момента времени.
    /// Вызывается только для записи, которая уже IsActiveAt().
    /// </summary>
    public long GetActiveStartAbsoluteMinute(
        int day,
        int hour,
        int minute)
    {
        day =
            Mathf.Max(
                1,
                day);

        int now =
            Mathf.Clamp(
                hour,
                0,
                23) *
            60 +
            Mathf.Clamp(
                minute,
                0,
                59);

        int start =
            startHour * 60 +
            startMinute;

        int end =
            endHour * 60 +
            endMinute;

        int startDay = day;

        if (start > end &&
            now < end)
        {
            // Day 1 can still include the previous Sunday's overnight shift.
            startDay = day - 1;
        }

        return
            (long)(startDay - 1) *
            1440L +
            start;
    }

    public static NPCWeekdayMask GetWeekdayMask(
        int day)
    {
        day = Mathf.Max(1, day);

        int index =
            (day - 1) % 7;

        return
            (NPCWeekdayMask)(1 << index);
    }

    private static NPCWeekdayMask GetPreviousWeekdayMask(
        int day)
    {
        day =
            Mathf.Max(
                1,
                day);

        int previousIndex =
            ((day - 2) % 7 + 7) % 7;

        return
            (NPCWeekdayMask)(
                1 << previousIndex);
    }

    private static bool ContainsDay(
        NPCWeekdayMask mask,
        NPCWeekdayMask day)
    {
        return
            (mask & day) != 0;
    }
}

[CreateAssetMenu(
    fileName = "NPCSchedule_",
    menuName = "Game/NPC/Schedule Definition")]
public sealed class NPCScheduleDefinition :
    ScriptableObject
{
    [SerializeField]
    private List<NPCScheduleEntry> entries =
        new List<NPCScheduleEntry>();

    public IReadOnlyList<NPCScheduleEntry>
        Entries => entries;

    internal void Add(NPCScheduleEntry entry) => entries.Add(entry);

    public int EntryCount =>
        entries != null
            ? entries.Count
            : 0;

    public bool TryGetCurrentEntry(
        int day,
        int hour,
        int minute,
        out NPCScheduleEntry result)
    {
        return TryGetCurrentEntry(
            entries,
            day,
            hour,
            minute,
            out result);
    }

    /// <summary>
    /// Выбирает активное задание из записей этого расписания.
    /// При пересечении сначала учитывается Priority,
    /// затем более позднее фактическое время начала.
    /// </summary>
    public static bool TryGetCurrentEntry(
        IReadOnlyList<NPCScheduleEntry> sourceEntries,
        int day,
        int hour,
        int minute,
        out NPCScheduleEntry result)
    {
        result = null;

        if (sourceEntries == null ||
            sourceEntries.Count == 0)
        {
            return false;
        }

        int bestPriority =
            int.MinValue;

        long bestStartMinute =
            long.MinValue;

        for (int i = 0;
             i < sourceEntries.Count;
             i++)
        {
            NPCScheduleEntry candidate =
                sourceEntries[i];

            if (candidate == null ||
                !candidate.IsActiveAt(
                    day,
                    hour,
                    minute))
            {
                continue;
            }

            long candidateStartMinute =
                candidate
                    .GetActiveStartAbsoluteMinute(
                        day,
                        hour,
                        minute);

            bool isBetter =
                result == null ||
                candidate.Priority >
                    bestPriority ||
                (
                    candidate.Priority ==
                        bestPriority &&
                    candidateStartMinute >
                        bestStartMinute
                );

            if (!isBetter)
            {
                continue;
            }

            result =
                candidate;

            bestPriority =
                candidate.Priority;

            bestStartMinute =
                candidateStartMinute;
        }

        return result != null;
    }

    private void OnValidate()
    {
        if (entries == null)
        {
            entries =
                new List<NPCScheduleEntry>();
        }
    }
}
