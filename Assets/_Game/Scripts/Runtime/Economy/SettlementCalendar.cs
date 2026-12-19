using UnityEngine;
namespace CityBuilder
{
    public enum SettlementSeason { Spring, Summer, Autumn, Winter }

    // Derived from the main-game economic clock. No independent timer, save field or wall-clock time.
    public readonly struct SettlementDate
    {
        public bool Started { get; }
        public int Year { get; }
        public SettlementSeason Season { get; }
        public int Day { get; }
        public int DayOfYear => (int)Season * SettlementCalendar.DaysPerSeason + Day;
        public int MinuteOfSeason { get; }
        public float SecondsIntoMinute { get; }
        public float SeasonProgress => (MinuteOfSeason + SecondsIntoMinute / SettlementEconomy.CycleSeconds) / SettlementCalendar.MinutesPerSeason;
        public float SecondsUntilSeason => (SettlementCalendar.MinutesPerSeason - MinuteOfSeason) * SettlementEconomy.CycleSeconds - SecondsIntoMinute;
        public SettlementSeason NextSeason => (SettlementSeason)(((int)Season + 1) % 4);
        public int NextSeasonYear => Year + (Season == SettlementSeason.Winter ? 1 : 0);
        internal SettlementDate(bool started, int year, SettlementSeason season, int day, int minute, float seconds)
        {
            Started = started; Year = year; Season = season; Day = day;
            MinuteOfSeason = minute; SecondsIntoMinute = seconds;
        }
        public string ShortLabel => Started ? $"Год {Year} · {SettlementCalendar.Name(Season)} · {Day}/{SettlementCalendar.DaysPerSeason}" : "Календарь: обучение";
        public string Description(bool raid, bool paused, bool gameOver)
        {
            string duration = $"День: {SettlementCalendar.MinutesPerDay} мин. · сезон: {SettlementCalendar.MinutesPerSeason} мин.\nГод: {SettlementCalendar.MinutesPerYear} мирных минут.\nВесна → Лето → Осень → Зима.";
            if (!Started) return "Календарь начнётся после завершения стартового строительства.\n\n" + duration;
            int seconds = Mathf.CeilToInt(SecondsUntilSeason);
            string state = gameOver ? "Игра окончена." : paused ? "Время остановлено: пауза." : raid ? "Время остановлено: рейд." : "Календарь идёт.";
            return $"{ShortLabel}\nДень года: {DayOfYear}/{SettlementCalendar.DaysPerYear}\nСледующий сезон: {SettlementCalendar.Name(NextSeason)}, год {NextSeasonYear}\nДо смены: {seconds / 60:00}:{seconds % 60:00} мирного времени\n{state}\n\n" + duration;
        }
    }

    public static class SettlementCalendar
    {
        public const int MinutesPerDay = SettlementEconomy.MinutesPerVisibleTick;
        public const int MinutesPerSeason = SettlementEconomy.RaidPeriod;
        public const int MinutesPerYear = MinutesPerSeason * 4;
        public const int DaysPerSeason = MinutesPerSeason / MinutesPerDay;
        public const int DaysPerYear = DaysPerSeason * 4;

        public static SettlementDate FromClock(bool started, int completedMinutes, float elapsedSeconds)
        {
            if (!started) return new SettlementDate(false, 1, SettlementSeason.Spring, 1, 0, 0f);
            int minutes = Mathf.Max(0, completedMinutes);
            int yearMinute = minutes % MinutesPerYear;
            int seasonMinute = yearMinute % MinutesPerSeason;
            float seconds = float.IsNaN(elapsedSeconds) || float.IsInfinity(elapsedSeconds) ? 0f : Mathf.Clamp(elapsedSeconds, 0f, SettlementEconomy.CycleSeconds - .001f);
            return new SettlementDate(true, 1 + minutes / MinutesPerYear, (SettlementSeason)(yearMinute / MinutesPerSeason), 1 + seasonMinute / MinutesPerDay, seasonMinute, seconds);
        }
        public static string Name(SettlementSeason season)
        {
            switch (season)
            {
                case SettlementSeason.Spring: return "Весна";
                case SettlementSeason.Summer: return "Лето";
                case SettlementSeason.Autumn: return "Осень";
                case SettlementSeason.Winter: return "Зима";
                default: return "Неизвестно";
            }
        }
    }
}
