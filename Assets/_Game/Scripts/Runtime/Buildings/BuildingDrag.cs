using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CityBuilder
{
    // Only the dedicated catalogue icon owns this drag, not the scrolling card.
    public sealed class BuildingDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
    {
        public WorldGrid grid;
        public Camera worldCamera;
        public BuildingDefinition definition;
        public Material validMaterial, invalidMaterial;
        public Action<string> Report;
        public Action OnTapPlacement;
        public static BuildingDrag Active { get; private set; }
        public Vector2 PointerPosition { get; private set; }
        GameObject preview;
        
        Renderer footprintRenderer;
        Renderer[] renderers;
        Vector2Int cell, size;
        int pointerId, turns;
        Material lastMaterial;
        PlacementResult result;
        bool overField;
        int previewMask=-1;

        bool CanBegin(PointerEventData e)
        {
            if (Active || PlacementConfirmation.IsPending || PointerUI.WorldBlocked(grid) || !BuildingCatalog.IsValid(definition) || !worldCamera || e.button != PointerEventData.InputButton.Left) return false;
            if(!grid.StarterAvailable(definition)){Report?.Invoke("Сначала завершите стартовую цепочку");return false;}
            if(grid.TownHallLevel<definition.requiredTownHallLevel){Report?.Invoke("Требуется ратуша ур. "+definition.requiredTownHallLevel);return false;}
            if(!grid.CanAddBuilding(definition)){Report?.Invoke($"Лимит сооружений: {grid.CountBuildings(definition)}/{grid.BuildingLimit(definition)}");return false;}
            if (!definition.CanStartConstruction(grid.Stock)) { Report?.Invoke(definition.constructionSeconds>0?"Недостаточно золота для размещения":"Недостаточно ресурсов: "+definition.CostLabel()); return false; }
            return true;
        }
        public void OnPointerClick(PointerEventData e)
        {
            if(e.dragging||!CanBegin(e))return;
            if(!grid.TryGroundPoint(worldCamera,worldCamera.pixelRect.center,out var point))point=grid.VillageCenter;
            var anchor=grid.AnchorForCenter(point,definition.RotatedFootprint(0));
            if(PlacementConfirmation.BeginTap(grid,worldCamera,definition,anchor,Report))
            {OnTapPlacement?.Invoke();Report?.Invoke("Коснитесь клетки, затем подтвердите");}
        }
        public void OnBeginDrag(PointerEventData e)
        {
            if(!CanBegin(e))return;
            grid.GetComponent<WallExtensionControls>()?.EndSession();
            turns=0; size=definition.RotatedFootprint(turns);
            preview=BuildingModelFactory.Create(definition,grid.VillageCenter,grid.cellSize,null,grid.fallbackBuildingMaterial,true);
            if(!preview) { Report?.Invoke("Не удалось создать модель"); return; }
            renderers=preview.GetComponentsInChildren<Renderer>(true);
            var footprint=RuntimePrimitive.Create(PrimitiveType.Cube); footprint.name="Placement_Footprint";
            footprint.transform.SetParent(preview.transform,false);
            footprint.transform.localPosition=new Vector3(0,.026f*grid.cellSize,0);
            footprint.transform.localScale=new Vector3(definition.footprint.x*grid.cellSize,.012f*grid.cellSize,definition.footprint.y*grid.cellSize);
            footprintRenderer=footprint.GetComponent<Renderer>(); footprintRenderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off; footprintRenderer.receiveShadows=false;
            preview.transform.rotation=Quaternion.Euler(0,turns*90f,0);
            
            Active=this; pointerId=e.pointerId; grid.ShowGrid(true); OnDrag(e);
        }
        public void OnDrag(PointerEventData e)
        {
            if(Active!=this || e.pointerId!=pointerId) return;
            if(PointerUI.WorldBlocked(grid)){Cancel();return;}
            PointerPosition=e.position; RefreshPreview();
        }
        public void RefreshPreview()
        {
            if(!preview) return;
            overField=grid.TryGroundPoint(worldCamera,PointerPosition,out var point) && !PointerUI.IsOver(PointerPosition);
            if(!overField) { preview.SetActive(false); Report?.Invoke("Перенесите здание на карту"); return; }
            preview.SetActive(true); cell=grid.AnchorForCenter(point,size); preview.transform.position=grid.Center(cell,size);
            if(definition.defenseKind==DefenseKind.Wall||definition.defenseKind==DefenseKind.Tower)
            {int mask=DefenseTopology.WorldToLocalMask(DefenseTopology.Mask(grid,cell),turns);if(mask!=previewMask){DefenseTopology.Apply(preview,mask,definition.defenseKind==DefenseKind.Wall);previewMask=mask;}}
            
            result=grid.CheckPlacement(definition,cell,turns); var mat=result==PlacementResult.Success?validMaterial:invalidMaterial;
            Report?.Invoke(Message(result));
            if(mat && mat!=lastMaterial)
            {
                lastMaterial=mat; footprintRenderer.sharedMaterial=mat;
                foreach(var r in renderers) { var slots=r.sharedMaterials; for(int i=0;i<slots.Length;i++) slots[i]=mat; r.sharedMaterials=slots; }
            }
        }
        public void OnEndDrag(PointerEventData e)
        {
            if(Active!=this || e.pointerId!=pointerId) return;
            if(PointerUI.WorldBlocked(grid)){Cancel();return;}
            PointerPosition=e.position; RefreshPreview();
            string message="Строительство отменено";
            if(overField)
            {
                var pos=cell;var rotation=turns;Cancel();
                if(WallExtensionControls.Supports(definition))
                {
                    WallExtensionControls.Ensure(grid,worldCamera);
                    var controls=grid.GetComponent<WallExtensionControls>();
                    var placed=controls?controls.BeginFromCatalogue(definition,pos,rotation):PlacementResult.NotReady;
                    Report?.Invoke(placed==PlacementResult.Success?(definition.isRoad?"Дорога: продолжите стрелками":"Частокол: продолжите стрелками"):Message(placed));return;
                }
                if(PlacementConfirmation.Begin(grid,worldCamera,definition,pos,rotation,Report))return;
            }
            Cancel(); Report?.Invoke(message);
        }
        public static string Message(PlacementResult r)
        {
            switch(r) {
                case PlacementResult.Success:return "Можно строить";
                case PlacementResult.Locked:return "Территория закрыта";
                case PlacementResult.Occupied:return "Клетки заняты";
                case PlacementResult.EntranceBlocked:return "Вход должен быть свободен (только дорога)";
                case PlacementResult.OutsideWorld:return "За пределами карты";
                case PlacementResult.InsufficientGold:return "Недостаточно золота";
                case PlacementResult.InsufficientResources:return "Недостаточно ресурсов";
                case PlacementResult.HallLocked:return "Требуется ратуша более высокого уровня";
                case PlacementResult.NeedsIronDeposit:return "Нужно месторождение железной руды";
                case PlacementResult.StartupLocked:return "Сначала завершите стартовую цепочку";
                case PlacementResult.BuildingLimit:return "Достигнут лимит сооружений";
                default:return "Размещение невозможно";
            }
        }
        public void Cancel()
        {
            if(Active==this) { Active=null; if(grid) grid.ShowGrid(false); }
            if(preview) { preview.SetActive(false); Destroy(preview); }
            
            preview=null; renderers=null; lastMaterial=null; overField=false; previewMask=-1;
        }
        void OnDisable()=>Cancel();
        void OnApplicationFocus(bool focus) { if(!focus) Cancel(); }
        void OnApplicationPause(bool pause) { if(pause) Cancel(); }
    }
}
