using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using System.Collections.Generic;
namespace CityBuilder.EditorTools
{
    public static class MobileInterfaceTools
    {
        [MenuItem("Tools/City Builder/Diagnostics/Test 7C mobile layout math")]
        public static void TestMath()
        {
            int failures=0;
            for(int w=320;w<=2200;w++)
            {
                bool compact=MobileUI.HudHeight(w)>MobileUI.RowHeight;
                float c=MobileUI.CalendarWidth(w,210),i=MobileUI.InventoryWidth(w);
                float first=compact?w-i-4:w-i-c-8;
                float second=w-c-4;
                if(first<=0||second<=0||c<=0||i<=0){failures++;continue;}
                float sum=0;int end=compact?5:9,weights=0;
                for(int r=0;r<end;r++)weights+=MobileUI.ResourceWeight(r);
                for(int r=0;r<end;r++)sum+=MobileUI.SlotWidth(first,MobileUI.ResourceWeight(r),weights);
                if(Mathf.Abs(sum-first)>.01f)failures++;
                if(compact){sum=0;weights=0;for(int r=5;r<9;r++)weights+=MobileUI.ResourceWeight(r);for(int r=5;r<9;r++)sum+=MobileUI.SlotWidth(second,MobileUI.ResourceWeight(r),weights);if(Mathf.Abs(sum-second)>.01f)failures++;}
                int columns=MobileUI.WarriorColumns(w);if(columns<2||columns>7)failures++;
            }
            if(failures>0)Debug.LogError($"7C layout math: {failures} failures.");else Debug.Log("7C layout math: 1881 widths passed.");
        }
        [MenuItem("Tools/City Builder/Diagnostics/Test 7C HUD (Play Mode)")]
        public static void TestHud()
        {
            var panel=Object.FindFirstObjectByType<BuildPanel>();
            if(!EditorApplication.isPlaying||!panel){Debug.LogWarning("Start the city in Play Mode first.");return;}
            Canvas.ForceUpdateCanvases();
            var hud=panel.transform.parent.Find("TopBarHUD/CompactContent") as RectTransform;
            if(!hud){Debug.LogError("7C HUD missing.");return;}
            var items=new List<RectTransform>();int failures=0;
            for(int i=0;i<9;i++){var r=hud.Find("Resource_"+i) as RectTransform;if(r)items.Add(r);else failures++;}
            foreach(string name in new[]{"StockButton","TickBar"}){var r=hud.Find(name) as RectTransform;if(r)items.Add(r);else failures++;}
            for(int i=0;i<items.Count;i++)
            {
                var a=items[i];float lo=a.anchoredPosition.x,hi=lo+a.rect.width;
                if(lo<-.1f||hi>hud.rect.width+.1f||a.rect.width<=0)failures++;
                for(int j=0;j<i;j++){var b=items[j];if(Mathf.Abs(a.anchoredPosition.y-b.anchoredPosition.y)<1&&Mathf.Min(hi,b.anchoredPosition.x+b.rect.width)-Mathf.Max(lo,b.anchoredPosition.x)>.1f)failures++;}
            }
            var toggle=panel.transform.parent.Find("ToggleBuildPanel");var menu=panel.transform.parent.Find("GameMenuRoot/QuickWorldMap");
            if(!toggle||!menu||!toggle.GetComponent<Button>()||!menu.GetComponent<Button>())failures++;
            if(failures>0)Debug.LogError($"7C HUD: {failures} layout failures.");else Debug.Log($"7C HUD: {items.Count} non-overlapping elements at {hud.rect.width:0} canvas units. Repeat at each Device Simulator resolution.");
        }
    }
}
