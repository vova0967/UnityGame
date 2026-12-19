using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CityBuilder
{
    public static class PointerUI
    {
        // All modal world-input locks share the same predicate. Menus still accept UI clicks.
        static int modalClosedFrame=-1;
        public static void ConsumeModalRelease()=>modalClosedFrame=Time.frameCount;
        public static bool ModalReleaseConsumed=>modalClosedFrame==Time.frameCount;
        public static bool WorldBlocked(WorldGrid grid) => ModalReleaseConsumed || !grid || !grid.Ready || grid.Economy==null || grid.Economy.GameOver || grid.IsPaused || GlobalMapUI.IsOpen || LostBuildingsHUD.BlocksWorldInput || RecruitmentUI.IsOpen || WarriorCardsUI.IsOpen || BanditCampUI.IsOpen || MerchantUI.IsOpen || ResearchUI.IsOpen || QuestHUD.BlocksWorldInput || BuildPanel.BlocksWorldInput;
        public static float DragThreshold(float shortSide) => Mathf.Max(12f,shortSide*.018f);
        public static float DragThresholdPixels => DragThreshold(Mathf.Min(Screen.width,Screen.height));
        static PointerEventData pointer;
        static EventSystem pointerSystem;
        static readonly List<RaycastResult> Hits = new List<RaycastResult>();
        public static bool IsOver(Vector2 position)
        {
            if (!EventSystem.current) return false;
            if(pointer==null || pointerSystem!=EventSystem.current){pointerSystem=EventSystem.current;pointer=new PointerEventData(pointerSystem);}
            pointer.Reset();pointer.position=position;
            Hits.Clear(); EventSystem.current.RaycastAll(pointer, Hits);
            foreach (var hit in Hits) if (hit.module is GraphicRaycaster) return true;
            return false;
        }
    }
}
