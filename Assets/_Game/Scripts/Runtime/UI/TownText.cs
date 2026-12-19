using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder
{
    public sealed class TownText : Text
    {
        const string Language="WildTown.Language";
        static bool? english;
        internal static bool English=>english??(english=PlayerPrefs.GetInt(Language,0)==1).Value;
        static readonly HashSet<TownText> labels=new HashSet<TownText>();
        static readonly Regex words=new Regex(@"[А-Яа-яЁё]+(?: [А-Яа-яЁё]+)*");
        static Dictionary<string,string> translations;
        string original;
        public override string text
        {
            get=>base.text;
            set{
                if(original==value&&base.text.Length>0)return;
                original=value??"";base.text=English?Translate(original):original;
            }
        }
        protected override void OnEnable(){base.OnEnable();labels.Add(this);RefreshLanguage();}
        protected override void OnDisable(){labels.Remove(this);base.OnDisable();}
        void RefreshLanguage(){original=original??base.text??"";base.text=English?Translate(original):original;}
        internal static void Switch()
        {
            english=!English;PlayerPrefs.SetInt(Language,English?1:0);PlayerPrefs.Save();
            foreach(var label in labels)if(label)label.RefreshLanguage();
        }
        static string Lookup(string phrase)
        {
            if(translations.TryGetValue(phrase,out var value))return value;
            if(!phrase.Contains(" "))return phrase;
            var parts=phrase.Split(' ');
            for(int i=0;i<parts.Length;i++)if(translations.TryGetValue(parts[i],out value))parts[i]=value;
            return string.Join(" ",parts);
        }
        internal static string Translate(string value)
        {
            if(string.IsNullOrEmpty(value)||!words.IsMatch(value))return value;
            if(translations==null){
                translations=new Dictionary<string,string>(System.StringComparer.OrdinalIgnoreCase);
                var asset=Resources.Load<TextAsset>("TownEnglish");
                if(asset)foreach(var row in asset.text.Split('\n')){
                    int i=row.IndexOf('\t');if(i>0)translations[row.Substring(0,i)]=row.Substring(i+1).Trim();
                }
            }
            return words.Replace(value,m=>Lookup(m.Value));
        }
    }
}
