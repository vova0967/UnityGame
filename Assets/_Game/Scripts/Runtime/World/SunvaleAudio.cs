using System.Collections.Generic;
using UnityEngine;

namespace CityBuilder
{
    [DisallowMultipleComponent]
    public sealed class SunvaleAudio : MonoBehaviour
    {
        static SunvaleAudio live;
        WorldGrid grid;
        AudioSource town,raid,weather,fx;
        bool battle,lost;
        readonly string[] scores={"village","garden","evening"};
        int song;float played;
        float rain;
        readonly Dictionary<string,AudioClip> clips=new Dictionary<string,AudioClip>();
        readonly Dictionary<string,float> cooldown=new Dictionary<string,float>();
        const string MusicKey="WT.Music",SoundKey="WT.Effects";
        static float music,effects;
        public static string Setting(bool score)=>(score?"Музыка  ":"Звуки  ")+Mathf.RoundToInt((score?music:effects)*100)+"%";
        public static void Cycle(bool score)
        {
            float v=score?music:effects;
            v=v<=.01f?1f:Mathf.Max(0,v-.25f);
            if(score)music=v;else effects=v;
            PlayerPrefs.SetFloat(score?MusicKey:SoundKey,v);PlayerPrefs.Save();
            if(live)live.fx.volume=effects*.57f;
        }
        void Awake()
        {
            live=this;grid=GetComponent<WorldGrid>();
            music=Mathf.Clamp01(PlayerPrefs.GetFloat(MusicKey,.5f));
            effects=Mathf.Clamp01(PlayerPrefs.GetFloat(SoundKey,.75f));
            foreach(var clip in Resources.LoadAll<AudioClip>("TownSound"))clips[clip.name]=clip;
            town=Source("village");raid=Source("raid");weather=Source("rain");fx=Source(null);
            fx.volume=effects*.57f;
        }
        AudioSource Source(string id)
        {
            var a=gameObject.AddComponent<AudioSource>();a.spatialBlend=0;a.playOnAwake=false;
            a.volume=0;a.loop=id!=null;a.priority=id==null?140:60;
            if(id!=null&&clips.TryGetValue(id,out var clip))a.clip=clip;
            return a;
        }
        static void Fade(AudioSource a,float target)
        {
            if(!a.clip)return;
            if(target>0&&!a.isPlaying)a.Play();
            a.volume=Mathf.MoveTowards(a.volume,target,Time.unscaledDeltaTime*.34f);
            if(target<=0&&a.volume==0&&a.isPlaying)a.Stop();
        }
        public static void Rain(float amount){if(live)live.rain=Mathf.Clamp01(amount);}
        public static void Play(string id,float interval=.075f)
        {
            if(!live||effects<=0||!live.isActiveAndEnabled||!live.clips.TryGetValue(id,out var clip))return;
            float now=Time.unscaledTime;
            if(live.cooldown.TryGetValue(id,out float next)&&now<next)return;
            live.cooldown[id]=now+interval;
            float volume=id=="step"?.09f:id=="tap"?.38f:id=="craft"||id=="tick"?.34f:id=="clash"||id=="flight"?.49f:1;
            live.fx.PlayOneShot(clip,volume);
        }
        void Update()
        {
            if(!grid||!grid.Ready||grid.Economy==null)return;
            bool combat=grid.RaidActive||grid.Valley?.Fighting==true;
            if(combat!=battle){battle=combat;Play(battle?"alarm":"rise");}
            if(!lost&&grid.Economy.GameOver){lost=true;Play("lost");}
            float level=lost?0:music*(grid.IsPaused?.31f:.54f);
            if(town.clip&&town.isPlaying&&played>1&&town.time<.88f){
                song=(song+1)%scores.Length;
                if(clips.TryGetValue(scores[song],out var track)){town.Stop();town.clip=track;town.volume=0;}
            }
            played=town.isPlaying?town.time:0;
            Fade(town,battle?0:level);Fade(raid,battle?level:0);
            Fade(weather,lost||grid.IsPaused?0:effects*rain*.55f);
        }
        void OnDisable(){if(town){town.Stop();raid.Stop();weather.Stop();fx.Stop();}}
        void OnDestroy(){if(live==this)live=null;}
    }
}
