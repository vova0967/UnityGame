using System;

namespace CityBuilder
{
    public enum SeasonalEventKind { None, Flood, Pests, BountifulHarvest, HarvestFestival, Epidemic }

    public readonly struct SeasonalEventState
    {
        public SeasonalEventKind Scheduled { get; }
        public SeasonalEventKind Active { get; }
        public int StartMinute { get; }
        public float SecondsUntilStart { get; }
        public float SecondsRemaining { get; }
        internal SeasonalEventState(SeasonalEventKind scheduled, SeasonalEventKind active, int start, float until, float remaining)
        { Scheduled=scheduled; Active=active; StartMinute=start; SecondsUntilStart=until; SecondsRemaining=remaining; }
        public int YieldPercent => SeasonalEvents.YieldPercent(Active);
        public int HappinessBonus => SeasonalEvents.HappinessBonus(Active);
        public float IllnessMultiplier => SeasonalEvents.IllnessMultiplier(Active);
        public string Description
        {
            get
            {
                if(Scheduled==SeasonalEventKind.None)return "События: в этом сезоне не ожидаются.";
                string name=SeasonalEvents.Name(Scheduled);
                if(Active!=SeasonalEventKind.None)return $"Событие: {name} · осталось {Format(SecondsRemaining)}\n{SeasonalEvents.Effect(Scheduled)}";
                if(SecondsUntilStart>0)return $"Событие: {name} через {Format(SecondsUntilStart)}\n{SeasonalEvents.Effect(Scheduled)}";
                return $"Событие завершено: {name}.";
            }
        }
        static string Format(float seconds){int s=(int)Math.Ceiling(Math.Max(0f,seconds));return $"{s/60:00}:{s%60:00}";}
    }

    // No random state, one-shot rewards, or additional save fields. Every effect is a
    // pure function of the peace clock and is active over [start,end), including on reload.
    public static class SeasonalEvents
    {
        public const int DurationMinutes=4;
        public static int StartMinute(SettlementSeason season)=>season==SettlementSeason.Winter?16:8;
        public static SeasonalEventKind Pick(int year,SettlementSeason season,int roll)
        {
            roll=Math.Max(0,Math.Min(99,roll));
            switch(season)
            {
                case SettlementSeason.Spring:return year>1&&roll<35?SeasonalEventKind.Flood:SeasonalEventKind.None;
                case SettlementSeason.Summer:return roll<35?SeasonalEventKind.Pests:roll<60?SeasonalEventKind.BountifulHarvest:SeasonalEventKind.None;
                case SettlementSeason.Autumn:return SeasonalEventKind.HarvestFestival;
                case SettlementSeason.Winter:return roll<35?SeasonalEventKind.Epidemic:SeasonalEventKind.None;
                default:return SeasonalEventKind.None;
            }
        }
        static uint Hash(uint x)
        {
            unchecked { x+=0x6a09e667u;x=(x^(x>>16))*0x85ebca6bu;x=(x^(x>>13))*0xc2b2ae35u;return x^(x>>16); }
        }
        public static SeasonalEventState FromDate(SettlementDate date)
        {
            if(!date.Started)return default;
            int start=StartMinute(date.Season);
            uint key=unchecked((uint)(((long)date.Year-1)*4+(int)date.Season));
            var scheduled=Pick(date.Year,date.Season,(int)(Hash(key)%100u));
            float until=(start-date.MinuteOfSeason)*SettlementEconomy.CycleSeconds-date.SecondsIntoMinute;
            float remaining=until+DurationMinutes*SettlementEconomy.CycleSeconds;
            var active=until<=0f&&remaining>0f?scheduled:SeasonalEventKind.None;
            return new SeasonalEventState(scheduled,active,start,Math.Max(0f,until),active!=SeasonalEventKind.None?Math.Max(0f,remaining):0f);
        }
        public static int YieldPercent(SeasonalEventKind kind)=>kind==SeasonalEventKind.Flood?75:kind==SeasonalEventKind.Pests?70:kind==SeasonalEventKind.BountifulHarvest?120:100;
        public static int HappinessBonus(SeasonalEventKind kind)=>kind==SeasonalEventKind.HarvestFestival?8:0;
        public static float IllnessMultiplier(SeasonalEventKind kind)=>kind==SeasonalEventKind.Epidemic?2f:1f;
        // Combine all percentages before rounding; keep the winter zero and avoid double rounding.
        public static int ClimateScale(SettlementDate date,WeatherKind weather,SeasonalEventKind kind)=>
            SeasonalAgriculture.YieldPercent(date)*(date.Started?SettlementWeather.YieldPercent(weather)*YieldPercent(kind):10000);
        public static int ApplyYield(int baseYield,int climateScale)=>
            (int)Math.Min(int.MaxValue,((long)Math.Max(0,baseYield)*Math.Max(0,climateScale)+500000L)/1000000L);
        public static string Name(SeasonalEventKind kind)
        {
            switch(kind)
            {
                case SeasonalEventKind.Flood:return "Весенний паводок";
                case SeasonalEventKind.Pests:return "Нашествие вредителей";
                case SeasonalEventKind.BountifulHarvest:return "Богатый урожай";
                case SeasonalEventKind.HarvestFestival:return "Праздник урожая";
                case SeasonalEventKind.Epidemic:return "Эпидемия";
                default:return "Нет события";
            }
        }
        public static string Effect(SeasonalEventKind kind)
        {
            switch(kind)
            {
                case SeasonalEventKind.Flood:return "Урожай ×0,75; здания не повреждаются.";
                case SeasonalEventKind.Pests:return "Урожай ×0,7.";
                case SeasonalEventKind.BountifulHarvest:return "Урожай ×1,2.";
                case SeasonalEventKind.HarvestFestival:return "Довольствие +8 (до 100).";
                case SeasonalEventKind.Epidemic:return "Риск болезни ×2 (лекари защищены).";
                default:return "Без дополнительных эффектов.";
            }
        }
    }
}
