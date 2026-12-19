using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityBuilder
{
    public enum TowerBranch { None=0, Archers=1, Ballista=2, Catapult=3 }
    public static class TowerCombat
    {
        public static bool IsChoice(TowerBranch branch)=>branch==TowerBranch.Archers||branch==TowerBranch.Ballista||branch==TowerBranch.Catapult;
        public static TowerBranch Normalize(TowerBranch branch)=>IsChoice(branch)?branch:TowerBranch.Archers;
        public static string Name(TowerBranch branch)=>branch==TowerBranch.Ballista?"Баллиста":branch==TowerBranch.Catapult?"Катапульта":"Лучники";
        public static int Count(TowerBranch branch)=>branch==TowerBranch.Archers?4:1;
        public static float Damage(TowerBranch branch)=>branch==TowerBranch.Ballista?120f:branch==TowerBranch.Catapult?45f:15f;
        public static float Interval(TowerBranch branch)=>branch==TowerBranch.Ballista?6f:branch==TowerBranch.Catapult?5f:1.5f;
        public static float Range(TowerBranch branch)=>branch==TowerBranch.Ballista?10f:8f;
        public static float Splash(TowerBranch branch)=>branch==TowerBranch.Catapult?2f:0f;
        public static string Description(TowerBranch branch)=>$"{Name(branch)}: {Count(branch)} × {Damage(branch):0} урона / {Interval(branch):0.#} сек. · {Range(branch):0} кл."+(Splash(branch)>0?$" · область {Splash(branch):0} кл.":"")+(branch==TowerBranch.Ballista?" · приоритет осадных машин, +25% урона по ним":"");
    }
    // One entry per target level; bonuses are total bonuses over the base definition.
    [Serializable]
    public sealed class BuildingUpgrade
    {
        [Min(0)] public int gold, wood, stone, residents, extraStorage, extraHousing, requiredTownHallLevel, extraCarryCapacity, extraFoodPerWorker;
        [Min(0)] public float extraHealth;
        [Min(1)] public float seconds=60f;
        [Min(0)] public int extraArrows;
        [Min(0)] public float extraRoadSpeed;
        [Tooltip("Total work-rate bonus over level 1; 0.5 = 50% faster work, not travel.")]
        [Min(0)] public float extraWorkSpeed;
        [Min(0)] public int extraProductionPerWorker, extraOutputCapacity;
        [Min(0)] public int planks, stoneBlocks, tools;
        public GameObject model, ballistaModel, catapultModel;
        public bool HasTowerBranches=>ballistaModel&&catapultModel;
        public GameObject ModelFor(TowerBranch branch)=>branch==TowerBranch.Ballista&&ballistaModel?ballistaModel:branch==TowerBranch.Catapult&&catapultModel?catapultModel:model;
        public bool Valid => tools>=0 && planks>=0 && stoneBlocks>=0 && gold>=0 && wood>=0 && stone>=0 && residents>=0 && extraStorage>=0 && extraHousing>=0 && requiredTownHallLevel>=0 && extraCarryCapacity>=0 && extraFoodPerWorker>=0 && extraHealth>=0 && !float.IsInfinity(extraHealth) && seconds>0 && !float.IsInfinity(seconds) && extraArrows>=0 && extraRoadSpeed>=0 && !float.IsInfinity(extraRoadSpeed) && extraWorkSpeed>=0 && !float.IsInfinity(extraWorkSpeed) && extraProductionPerWorker>=0 && extraOutputCapacity>=0;
        public Dictionary<string,int> Costs()
        {
            var costs=new Dictionary<string,int>{{ResourceStock.Gold,gold},{ResourceStock.Wood,wood},{ResourceStock.Stone,stone}};
            if(planks>0)costs.Add(ResourceStock.Planks,planks);
            if(stoneBlocks>0)costs.Add(ResourceStock.StoneBlocks,stoneBlocks);
            if(tools>0)costs.Add(ResourceStock.Tools,tools);
            return costs;
        }
        public bool RequirementsMet(ResourceStock stock,int population,int townHallLevel=1) => Valid && stock!=null && population>=residents && townHallLevel>=requiredTownHallLevel && stock.CanAfford(Costs());
    }
}
