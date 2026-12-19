using System;
using UnityEngine;
namespace CityBuilder
{
    // Climate is derived solely from the saved calendar and deterministic weather.
    public static class WinterSurvival
    {
        public static int Temperature(SettlementDate date, WeatherKind weather)
        {
            if(!date.Started)return 12;
            int temperature;
            switch(date.Season)
            {
                case SettlementSeason.Summer:temperature=24;break;
                case SettlementSeason.Autumn:temperature=8;break;
                case SettlementSeason.Winter:temperature=-8;break;
                default:temperature=12;break;
            }
            switch(weather)
            {
                case WeatherKind.Rain:return temperature-3;
                case WeatherKind.Thunderstorm:return temperature-5;
                case WeatherKind.Fog:return temperature-2;
                case WeatherKind.Drought:return temperature+9;
                case WeatherKind.Snowfall:return temperature-4;
                case WeatherKind.Blizzard:return temperature-12;
                default:return temperature;
            }
        }
        public static int FuelPercent(int temperature)=>temperature<=-15?250:temperature<=-5?200:temperature<=0?150:temperature>=18?0:100;
        public static float IllnessMultiplier(int temperature,bool heated,bool clothed,bool heatRequired)
        {
            if(temperature>0)return 1f;
            float severity=temperature<=-15?1.5f:temperature<=-5?1f:.5f;
            return 1f+severity*((heatRequired&&!heated?1f:0f)+(!clothed?.5f:0f));
        }
        public static string TemperatureLabel(int temperature)=>$"{temperature:+0;-0;0} °C";
        // Current winter: remaining full or partial economic minutes. Otherwise: upcoming winter.
        public static int WinterStartMinute(SettlementDate date)=>date.Started&&date.Season==SettlementSeason.Winter?date.MinuteOfSeason:0;
        public static int WinterFuelPercent(SettlementDate date,int minute)
        {
            var winter=new SettlementDate(true,date.Year,SettlementSeason.Winter,1+minute/SettlementCalendar.MinutesPerDay,minute,0f);
            return FuelPercent(Temperature(winter,SettlementWeather.FromDate(winter).Kind));
        }
    }
}
