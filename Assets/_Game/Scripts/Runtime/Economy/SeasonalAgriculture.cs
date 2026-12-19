using System;

namespace CityBuilder
{
    // Only open-field agriculture is seasonal. The calendar remains the sole time source.
    public static class SeasonalAgriculture
    {
        public static int YieldPercent(SettlementDate date)
        {
            if (!date.Started) return 100;
            switch (date.Season)
            {
                case SettlementSeason.Summer: return 125;
                case SettlementSeason.Autumn: return 75;
                case SettlementSeason.Winter: return 0;
                default: return 100;
            }
        }
        public static bool FieldsOpen(SettlementDate date) => YieldPercent(date) > 0;

        // Round half up per full productive minute, after the research and level bonuses.
        public static int ApplyYield(int baseYield, SettlementDate date)
        {
            long scaled = (long)Math.Max(0, baseYield) * YieldPercent(date);
            return (int)Math.Min(int.MaxValue, (scaled + 50L) / 100L);
        }

        // Count remaining ration ticks, including the current partial economic minute.
        // Outside winter report a full winter reserve, not a forecast of future population.
        public static int WinterRationMinutes(SettlementDate date) =>
            date.Started && date.Season == SettlementSeason.Winter
                ? SettlementCalendar.MinutesPerSeason - date.MinuteOfSeason
                : SettlementCalendar.MinutesPerSeason;

        public static decimal WinterDemand(SettlementDate date, decimal minuteDemand) =>
            Math.Max(0m, minuteDemand) * WinterRationMinutes(date);

        public static string FieldSummary(SettlementDate date) => FieldsOpen(date)
            ? $"Сезонная урожайность: {YieldPercent(date)}%"
            : "Зима: полевые работы приостановлены";

        public static string ReserveSummary(SettlementDate date, ResourceStock stock, decimal minuteDemand)
        {
            if (!date.Started) return "Сезонное земледелие: после обучения.";
            decimal demand = WinterDemand(date, minuteDemand), stored = stock.AvailableFood;
            int grain = stock.Get(ResourceStock.Grain), flour = stock.Get(ResourceStock.Flour);
            string period = date.Season == SettlementSeason.Winter ? "До весны" : "На зиму (24 мин.)";
            return $"{FieldSummary(date)}\n{period}: запас еды {stored:0.##}/{demand:0.##}\nЗерно: {grain} · Мука: {flour}\nОценка без будущего производства и торговли.";
        }
    }
}
