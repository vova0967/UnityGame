using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace CityBuilder
{
    // The full particle volume travels with the smoothed camera after its LateUpdate.
    internal sealed class WeatherVisuals : IDisposable
    {
        readonly WorldGrid grid;
        readonly int budget;
        readonly Material material;
        ParticleSystem rain,snow;
        Camera camera;
        Light sun;
        Color sunColor;
        float sunIntensity, rainStrength,snowStrength,fogStrength,shadeStrength,stormStrength,flashClock;
        bool fogOwned, sunOwned, disposed, hasFocus;
        bool oldFog;
        FogMode oldFogMode;
        Color oldFogColor;
        float oldFogStart,oldFogEnd,oldFogDensity;
        
#if UNITY_EDITOR
        WeatherKind? preview;
        internal void Preview(WeatherKind? value) { preview=value; }
#endif
        internal WeatherVisuals(WorldGrid grid,int maxParticles)
        {
            this.grid=grid;budget=Mathf.Clamp(maxParticles,128,1400);
            var shader=Resources.Load<Shader>("WeatherParticles");
            if(shader&&shader.isSupported)
            {
                material=new Material(shader){name="Weather particles (runtime)",hideFlags=HideFlags.DontSave};
                rain=Create(false); snow=Create(true);
            }
            else Debug.LogWarning("CityBuilder: weather particle shader unavailable; fog and light only.",grid);
        }
        ParticleSystem Create(bool flakes)
        {
            float c=grid.cellSize;
            var go=new GameObject(flakes?"Weather_Snow":"Weather_Rain");
            go.transform.SetParent(grid.transform,false);
            var ps=go.AddComponent<ParticleSystem>();
            ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;
            main.playOnAwake=false;main.loop=true;main.simulationSpace=ParticleSystemSimulationSpace.Local;
            main.scalingMode=ParticleSystemScalingMode.Shape;main.startSpeed=0;
            main.startLifetime=flakes?5.4f:2.2f;
            main.startSize=new ParticleSystem.MinMaxCurve(c*(flakes? .085f:.03f),c*(flakes? .19f:.055f));
            main.startColor=flakes?new Color(.95f,.97f,1f,.85f):new Color(.72f,.83f,.96f,.65f);
            main.maxParticles=flakes?budget*2/5:Mathf.Max(1,budget*2/5);
            main.gravityModifier=0;main.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;
            var shape=ps.shape;shape.enabled=true;shape.shapeType=ParticleSystemShapeType.Box;shape.scale=new Vector3(20*c,4*c,20*c);
            var velocity=ps.velocityOverLifetime;velocity.enabled=true;velocity.space=ParticleSystemSimulationSpace.World;
            velocity.x=new ParticleSystem.MinMaxCurve(c*(flakes? .4f:1.6f),c*(flakes?1.2f:2.6f));
            velocity.y=new ParticleSystem.MinMaxCurve(c*(flakes?-3.8f:-12f),c*(flakes?-2.8f:-10f));
            velocity.z=new ParticleSystem.MinMaxCurve(-.6f*c,.6f*c);
            var emission=ps.emission;emission.rateOverTime=0;
            var renderer=go.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=material;
            renderer.renderMode=flakes?ParticleSystemRenderMode.Billboard:ParticleSystemRenderMode.Stretch;
            renderer.lengthScale=flakes?1f:3.6f;renderer.velocityScale=flakes?0f:.067f;
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            renderer.maxParticleSize=.035f;
            return ps;
        }
        internal void Tick(WeatherKind actual,float dt)
        {
            if(disposed)return;
            var kind=actual;
#if UNITY_EDITOR
            if(preview.HasValue)kind=preview.Value;
#endif
            if(!camera||!camera.isActiveAndEnabled)camera=Camera.main;
            if(!camera){Suspend();return;}
            if(grid.Economy.GameOver){if(hasFocus)Suspend();return;}
            if(grid.IsPaused)return;
            // Once the clear-weather transition has finished there is nothing to
            // reposition or update. The previous frame already stopped emission.
            if(kind==WeatherKind.Clear&&rainStrength==0f&&snowStrength==0f&&fogStrength==0f&&shadeStrength==0f&&stormStrength==0f)return;
            // Blend over a few seconds. Weather kind remains frozen during battle,
            // precipitation can continue moving during combat, but pauses with the game.
            float step=Mathf.Max(0,dt)*.45f;
            float targetRain=kind==WeatherKind.Thunderstorm?1f:kind==WeatherKind.Rain? .60f:0f;
            float targetSnow=kind==WeatherKind.Blizzard?1f:kind==WeatherKind.Snowfall? .55f:0f;
            float targetFog=kind==WeatherKind.Fog?1f:kind==WeatherKind.Blizzard? .78f:kind==WeatherKind.Thunderstorm? .35f:kind==WeatherKind.Rain? .18f:kind==WeatherKind.Snowfall? .13f:0f;
            float targetShade=kind==WeatherKind.Drought?-.10f:kind==WeatherKind.Thunderstorm? .38f:kind==WeatherKind.Fog? .22f:kind==WeatherKind.Rain? .18f:kind==WeatherKind.Blizzard? .23f:kind==WeatherKind.Snowfall? .10f:0f;
            rainStrength=Mathf.MoveTowards(rainStrength,targetRain,step);snowStrength=Mathf.MoveTowards(snowStrength,targetSnow,step);
            fogStrength=Mathf.MoveTowards(fogStrength,targetFog,step);shadeStrength=Mathf.MoveTowards(shadeStrength,targetShade,step);
            stormStrength=Mathf.MoveTowards(stormStrength,kind==WeatherKind.Thunderstorm?1:0,step);
            float c=grid.cellSize;
            if(!grid.TryGroundPoint(camera,camera.pixelRect.center,out var focus))focus=grid.VillageCenter;
            hasFocus=true;
            float view=Mathf.Clamp(camera.orthographicSize/c,3,40);
            Vector3 f=camera.transform.forward;
            float slope=Mathf.Max(.22f,-f.y);
            // Bound the viewport projected onto the horizontal plane, including yaw,
            // then cover the displacement of the top and bottom of the rain volume.
            Vector3 side=camera.transform.right*(view*c*camera.aspect);
            Vector3 up=camera.transform.up;
            Vector3 along=(up+f*(up.y/slope))*(view*c);
            Vector3 drift=new Vector3(f.x,0,f.z)*(9*c/slope);
            float width=2.3f*(Mathf.Abs(side.x)+Mathf.Abs(along.x)+Mathf.Abs(drift.x)+5*c);
            float depth=2.3f*(Mathf.Abs(side.z)+Mathf.Abs(along.z)+Mathf.Abs(drift.z)+4*c);
            UpdateEmitter(rain,focus-drift-Vector3.right*(2*c),width,depth,rainStrength,false,false);
            UpdateEmitter(snow,focus-drift,width,depth,snowStrength,true,kind==WeatherKind.Blizzard);
            SunvaleAudio.Rain(rainStrength);
            ApplyFog(focus,view);
            ApplyLight(kind,dt);
        }
        void UpdateEmitter(ParticleSystem ps,Vector3 focus,float width,float depth,float strength,bool flakes,bool windy)
        {
            if(!ps)return;
            float c=grid.cellSize;
            ps.transform.position=focus+Vector3.up*(flakes?16*c:19*c);
            var shape=ps.shape;shape.scale=new Vector3(width,3*c,depth);

            if(flakes)
            {
                var velocity=ps.velocityOverLifetime;
                velocity.x=new ParticleSystem.MinMaxCurve(c*(windy?3.5f:.4f),c*(windy?5.5f:1.2f));
            }
            var emission=ps.emission;
            var main=ps.main;
            emission.rateOverTime=strength<.005f?0f:strength*main.maxParticles/(flakes?5.4f:2.2f);
            if(strength>.005f&&!ps.isPlaying)
            {
                if(ps.particleCount==0)ps.Simulate(flakes?4.8f:1.9f,false,true,false);
                ps.Play(false);
            }
            if(strength<=.005f&&ps.isPlaying)ps.Stop(false,ParticleSystemStopBehavior.StopEmitting);
        }
        void ApplyFog(Vector3 focus,float view)
        {
            if(fogStrength<.005f){RestoreFog();return;}
            if(!fogOwned)
            {
                oldFog=RenderSettings.fog;oldFogMode=RenderSettings.fogMode;oldFogColor=RenderSettings.fogColor;
                oldFogStart=RenderSettings.fogStartDistance;oldFogEnd=RenderSettings.fogEndDistance;oldFogDensity=RenderSettings.fogDensity;fogOwned=true;
            }
            // Orthographic camera is high above the grid. Base the fog range on the
            // camera-to-ground depth, not a tiny fixed distance that would hide the whole map.
            float c=grid.cellSize;
            float depth=Mathf.Max(c,Vector3.Dot(focus-camera.transform.position,camera.transform.forward));
            RenderSettings.fog=true;RenderSettings.fogMode=FogMode.Linear;
            RenderSettings.fogColor=Color.Lerp(oldFogColor,new Color(.71f,.76f,.79f),fogStrength);
            RenderSettings.fogStartDistance=Mathf.Max(0,depth+view*c*Mathf.Lerp(2f,-1.05f,fogStrength));
            RenderSettings.fogEndDistance=Mathf.Max(RenderSettings.fogStartDistance+c,depth+view*c*Mathf.Lerp(5f,1.9f,fogStrength));
        }
        void RestoreFog()
        {
            if(!fogOwned)return;
            RenderSettings.fog=oldFog;RenderSettings.fogMode=oldFogMode;RenderSettings.fogColor=oldFogColor;
            RenderSettings.fogStartDistance=oldFogStart;RenderSettings.fogEndDistance=oldFogEnd;RenderSettings.fogDensity=oldFogDensity;fogOwned=false;
        }
        void ApplyLight(WeatherKind kind,float dt)
        {
            if(Mathf.Abs(shadeStrength)<.005f&&stormStrength<.005f){RestoreSun();flashClock=0;return;}
            if(!sun)
            {
                sun=RenderSettings.sun;
                if(!sun)foreach(var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))if(light.isActiveAndEnabled&&light.type==LightType.Directional){sun=light;break;}
                sunOwned=false;
            }
            if(!sun)return;
            if(!sunOwned){sunIntensity=sun.intensity;sunColor=sun.color;sunOwned=true;}
            // Low-amplitude single flash, at most once per 13 seconds. No extra light object.
            if(kind==WeatherKind.Thunderstorm)flashClock=Mathf.Repeat(flashClock+dt,13f);else flashClock=0;
            if(kind==WeatherKind.Thunderstorm&&flashClock>=12.75f&&flashClock-dt<12.75f)SunvaleAudio.Play("thunder",8);
            float flash=kind==WeatherKind.Thunderstorm&&flashClock>12.75f?Mathf.Sin((flashClock-12.75f)/.25f*Mathf.PI)*.35f*stormStrength:0;
            sun.intensity=sunIntensity*(1f-shadeStrength+flash);
            sun.color=Color.Lerp(sunColor,new Color(1f,.85f,.62f),Mathf.Clamp01(-shadeStrength*10f)*.38f);
        }
        void RestoreSun(){if(sunOwned&&sun){sun.intensity=sunIntensity;sun.color=sunColor;}sunOwned=false;}
        internal void Suspend()
        {
            if(rain)rain.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            if(snow)snow.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            SunvaleAudio.Rain(0);RestoreFog();RestoreSun();hasFocus=false;
            rainStrength=snowStrength=fogStrength=shadeStrength=stormStrength=flashClock=0;
        }
        public void Dispose()
        {
            if(disposed)return;disposed=true;Suspend();
            if(rain)Object.Destroy(rain.gameObject);if(snow)Object.Destroy(snow.gameObject);if(material)Object.Destroy(material);
        }
    }
}
