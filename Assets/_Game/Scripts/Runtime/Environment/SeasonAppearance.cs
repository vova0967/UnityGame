using UnityEngine;

namespace CityBuilder
{
    // Pure visual state derived from the saved calendar, not a second clock.
    public readonly struct SeasonAppearance
    {
        public const float TransitionMinutes = 2f;
        public const int BlendSteps = 48;
        public Vector4 Weights { get; }
        public float Snow => Weights.w;
        public float LeafRetention => 1f - .98f * Snow;
        public SeasonAppearance(Vector4 weights) { Weights = weights; }
        public static SeasonAppearance ForSeason(SettlementSeason season)
        {
            var v = Vector4.zero; v[(int)season] = 1f; return new SeasonAppearance(v);
        }
        public static SeasonAppearance FromDate(SettlementDate date)
        {
            if (!date.Started || (date.Year == 1 && date.Season == SettlementSeason.Spring)) return ForSeason(SettlementSeason.Spring);
            float elapsed = date.MinuteOfSeason + date.SecondsIntoMinute / SettlementEconomy.CycleSeconds;
            float t = Mathf.Clamp01(elapsed / TransitionMinutes);
            t = t * t * (3f - 2f * t);
            // Quantized visual changes avoid continuous texture baking; date itself remains exact.
            t = Mathf.Round(t * BlendSteps) / BlendSteps;
            var previous = ForSeason((SettlementSeason)(((int)date.Season + 3) % 4));
            return new SeasonAppearance(Vector4.Lerp(previous.Weights, ForSeason(date.Season).Weights, t));
        }
        public Color Foliage(Color original, bool evergreen, float variety)
        {
            variety = Mathf.Clamp01(variety);
            var summer = new Color(original.r * .85f, original.g * .91f, original.b * .79f, original.a);
            var autumn = evergreen ? new Color(original.r * 1.06f, original.g * .81f, original.b * .83f, original.a)
                : Color.Lerp(new Color(.65f,.27f,.065f,original.a), new Color(.93f,.64f,.12f,original.a), variety);
            var winter = evergreen ? Color.Lerp(original, new Color(.76f,.85f,.88f,original.a), .58f)
                : new Color(.40f,.29f,.19f,original.a);
            Color result = original * Weights.x + summer * Weights.y + autumn * Weights.z + winter * Weights.w;
            result.a = original.a; return result;
        }
    }
}
