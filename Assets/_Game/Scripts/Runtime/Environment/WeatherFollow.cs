using UnityEngine;
namespace CityBuilder
{
    // Camera smoothing runs at 100. Follow the *displayed* camera before rendering.
    [DefaultExecutionOrder(250)]
    public sealed class WeatherFollow : MonoBehaviour
    {
        internal WorldGrid Grid;
        void LateUpdate(){if(Grid&&Grid.isActiveAndEnabled)Grid.RenderWeather();}
    }
}
