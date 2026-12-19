using System;
using UnityEngine;

namespace CityBuilder
{
    public enum WeatherKind { Clear, Rain, Thunderstorm, Fog, Drought, Snowfall, Blizzard }

    public readonly struct WeatherState
    {
        public WeatherKind Kind { get; }
        public WeatherKind Next { get; }
        public bool Started { get; }
        public float SecondsUntilChange { get; }
        internal WeatherState(WeatherKind kind, WeatherKind next, bool started, float seconds)
        { Kind=kind; Next=next; Started=started; SecondsUntilChange=seconds; }
        public int YieldPercent => SettlementWeather.YieldPercent(Kind);
        public string Description
        {
            get
            {
                if(!Started)return "Погода: ясно (до конца обучения).";
                int seconds=Mathf.CeilToInt(SecondsUntilChange);
                return $"Погода: {SettlementWeather.Name(Kind)} · урожай ×{YieldPercent/100f:0.##}\nПрогноз: {SettlementWeather.Name(Next)} через {seconds/60:00}:{seconds%60:00}";
            }
        }
    }

    // Fixed weather windows are derived from the saved peace clock. No random calls per frame,
    // mutable RNG state, new save data or real-world clock. Weather previews are visuals only.
    public static class SettlementWeather
    {
        public const int WindowMinutes=4;
        const int WindowsPerSeason=SettlementCalendar.MinutesPerSeason/WindowMinutes;
        // Clear, rain, thunderstorm, fog, drought, snowfall, blizzard. Each row totals 100.
        static readonly int[,] Weights={
            {73,13,4,10,0,0,0}, {70,7,3,0,20,0,0},
            {59,12,4,25,0,0,0}, {35,0,0,15,0,35,15}
        };
        public static int Weight(SettlementSeason season,WeatherKind kind)=>Weights[(int)season,(int)kind];
        public static WeatherKind Pick(SettlementSeason season,int roll)
        {
            roll=Mathf.Clamp(roll,0,99);
            for(int i=0;i<Weights.GetLength(1);i++)
            { int weight=Weights[(int)season,i]; if(roll<weight)return (WeatherKind)i; roll-=weight; }
            return WeatherKind.Clear;
        }
        static uint Hash(uint x)
        {
            unchecked { x+=0x9e3779b9u; x=(x^(x>>16))*0x85ebca6bu; x=(x^(x>>13))*0xc2b2ae35u; return x^(x>>16); }
        }
        static WeatherKind AtWindow(long window)
        {
            // Make the first four minutes of a new game calm.
            if(window==0)return WeatherKind.Clear;
            var season=(SettlementSeason)((window/WindowsPerSeason)%4);
            return Pick(season,(int)(Hash(unchecked((uint)window))%100u));
        }
        public static WeatherState FromDate(SettlementDate date)
        {
            if(!date.Started)return new WeatherState(WeatherKind.Clear,WeatherKind.Clear,false,0);
            long window=((long)date.Year-1)*WindowsPerSeason*4+(int)date.Season*WindowsPerSeason+date.MinuteOfSeason/WindowMinutes;
            float seconds=(WindowMinutes-date.MinuteOfSeason%WindowMinutes)*SettlementEconomy.CycleSeconds-date.SecondsIntoMinute;
            var kind=AtWindow(window);
            if(kind==WeatherKind.Rain||kind==WeatherKind.Thunderstorm)
            {
                float dry=WindowMinutes*SettlementEconomy.CycleSeconds-45;
                if(seconds>dry)return new WeatherState(kind,WeatherKind.Clear,true,seconds-dry);
                kind=WeatherKind.Clear;
            }
            return new WeatherState(kind,AtWindow(window+1),true,seconds);
        }
        public static int YieldPercent(WeatherKind kind)
        {
            switch(kind)
            {
                case WeatherKind.Rain:return 110;
                case WeatherKind.Thunderstorm:return 85;
                case WeatherKind.Drought:return 60;
                default:return 100;
            }
        }
        public static int FarmYield(int baseYield,SettlementDate date,WeatherKind kind)
        {
            // Combine both multipliers before rounding; 100*100 is the unmodified denominator.
            long scaled=(long)Math.Max(0,baseYield)*SeasonalAgriculture.YieldPercent(date)*(date.Started?YieldPercent(kind):100);
            return (int)Math.Min(int.MaxValue,(scaled+5000L)/10000L);
        }
        public static string Name(WeatherKind kind)
        {
            switch(kind)
            {
                case WeatherKind.Rain:return "Дождь";
                case WeatherKind.Thunderstorm:return "Гроза";
                case WeatherKind.Fog:return "Туман";
                case WeatherKind.Drought:return "Засуха";
                case WeatherKind.Snowfall:return "Снегопад";
                case WeatherKind.Blizzard:return "Метель";
                default:return "Ясно";
            }
        }
    }
}
