using UnityEngine;
namespace CityBuilder
{
    // Read-only identification of visible actors; route reset never changes task or inventory.
    public static class UnitInspection
    {
        static bool Visible(GameObject go)=>go&&go.activeInHierarchy;
        static void Consider(GameObject go,Ray ray,ref float best,ref GameObject result)
        {
            if(!Visible(go))return;
            foreach(var renderer in go.GetComponentsInChildren<Renderer>())if(renderer.enabled&&renderer.bounds.IntersectRay(ray,out float d)&&d<best){best=d;result=go;}
        }
        public static GameObject Pick(WorldGrid grid,Ray ray,float best)
        {
            GameObject result=null;
            if(grid.Workers!=null)foreach(var w in grid.Workers.AllWorkers)Consider(w.Visual,ray,ref best,ref result);
            if(grid.Guards!=null)
            {
                foreach(var s in grid.Guards.Soldiers)Consider(s.Body,ray,ref best,ref result);
                foreach(var e in grid.Guards.Enemies)if(e&&e.IsAlive)Consider(e.gameObject,ray,ref best,ref result);
            }
            return result;
        }
        public static string RoleName(WorkerRole role)
        {
            switch(role)
            {
                case WorkerRole.Builder:return "Строитель";
                case WorkerRole.Lumberjack:return "Лесоруб";
                case WorkerRole.Stonecutter:return "Каменотёс";
                case WorkerRole.Forester:return "Лесничий";
                case WorkerRole.Farmer:return "Фермер";
                case WorkerRole.Shepherd:return "Овцевод";
                case WorkerRole.Sawyer:return "Пильщик";
                case WorkerRole.BlockMason:return "Камнеобработчик";
                case WorkerRole.Miller:return "Мельник";
                case WorkerRole.Baker:return "Пекарь";
                case WorkerRole.Blacksmith:return "Кузнец";
                case WorkerRole.Weaponsmith:return "Оружейник";
                case WorkerRole.Scholar:return "Учёный";
                case WorkerRole.TavernKeeper:return "Трактирщик";
                case WorkerRole.WaterCarrier:return "Водонос";
                case WorkerRole.Armorsmith:return "Бронник";
                case WorkerRole.Spinner:return "Прядильщик";
                case WorkerRole.Weaver:return "Ткач";
                case WorkerRole.Scout:return "Разведчик";
                case WorkerRole.Storekeeper:return "Кладовщик";
                case WorkerRole.Healer:return "Лекарь";
                case WorkerRole.IronMiner:return "Рабочий железной шахты";
                case WorkerRole.IronSmelter:return "Плавильщик";
                case WorkerRole.GriffinMiner:return "Грифовый шахтёр";
                case WorkerRole.GriffinPresser:return "Рабочий грифового пресса";
                default:return "Житель";
            }
        }
        static bool CanReset(WorkerService.Worker w)=>w.Assigned&&w.Resident!=null&&!w.Resident.Dead&&!(w.Resident.Escort!=null&&w.Resident.Escort.BuildPickedUp)&&(!w.Resident.InTreatment||w.ReturningToClinic);
        static bool CanReset(GuardService.Soldier s)=>!s.Mounted&&s.Doctor==null&&!s.InTreatment&&!s.Escorted;
        static string RouteText(int count,int step,bool blocked)=>blocked?"Последняя попытка: путь недоступен":step<count?$"Маршрут: осталось {count-step} кл.":"Нет активного пути (работа / ожидание)";
        public static bool Describe(WorldGrid grid,GameObject unit,out string title,out string details,out bool canRepath)
        {
            title=details="";canRepath=false;if(!Visible(unit))return false;
            if(grid.Workers!=null)foreach(var w in grid.Workers.AllWorkers)if(w.Visual==unit)
            {
                title=w.Role==WorkerRole.IronMiner?(w.Slot==0?"Шахтёр":"Возчик руды"):RoleName(w.Role);var r=w.Resident;
                string state=grid.Workers.Status(w);
                if(!grid.RaidActive&&r!=null)
                {
                    if(w.ReturningToClinic)state="Возвращается на лечение";
                    else if(w.ReturningToDwelling)state="Возвращается в жильё";
                    else if(r.Sick)state=r.InTreatment?"На лечении":r.Escort!=null?"Ожидает / сопровождается лекарем":"Болен, ожидает лекаря";
                    else if(w.Cargo>0&&!w.RawMaterial&&w.Role!=WorkerRole.GriffinPresser&&!(w.Role==WorkerRole.IronSmelter&&w.CargoResource==ResourceStock.IronOre)&&grid.Stock.Free<=0)state="Ожидает места на складе";
                }
                float mood=grid.Economy.Happiness;
                if(r!=null)mood=Mathf.Clamp(mood+r.ClothingComfort-(r.Sick?10:0)-(r.WaterRecorded&&!r.WaterReceived?8:0)-(r.MealRecorded&&!r.FullMeal?10:0),0,100);
                details=state+"\nДовольствие · "+Mathf.RoundToInt(mood)+"%";
                canRepath=CanReset(w);return true;
            }
            if(grid.Guards!=null)foreach(var s in grid.Guards.Soldiers)if(s.Body==unit)
            {
                title=BarracksRoster.Name(s.Kind)+" · ур. "+s.Unit.Level;
                string state=s.Mounted?"На стене · дальность: "+WarriorCombat.EffectiveRange(s.Kind,true)+" кл.":s.Doctor!=null?"Ожидает / сопровождается лекарем":s.Wounded&&!grid.RaidActive?"Тяжело ранен: ожидает лекаря / возвращается":s.Returning?"Возвращается в гарнизон":"Охрана / бой";
                details=$"HP: {Mathf.CeilToInt(s.Unit.Health)}/{s.Unit.MaxHealth:0.#}\nОпыт: {s.Unit.Experience}/{BarracksRoster.Warrior.MaxExperience} · Урон: {s.Unit.Damage*grid.Economy.Research.DamageMultiplier(s.Unit.HasWeapon):0.#}\n{state}\n"+(s.FieldOrder!=0?$"Приказ: {(s.FieldOrder==1?"Атака":s.FieldOrder==2?"Защита":s.FieldOrder==4?"Перемещение":"Возвращение")} · {s.OrderCenter.x}, {s.OrderCenter.y}\n":s.Post?$"Назначение: {s.Post.Definition.displayName}\n":"")+$"Клетка: {s.Cell.x}, {s.Cell.y}\n"+RouteText(s.Path?.Count??0,s.Step,s.RouteBlocked);
                if(s.TacticalRetreat||s.Wounded&&(s.FieldOrder==3||s.ExpeditionReturning))details+="\nТактика: отход для лечения";
                else if(s.Intercepting&&s.Focus&&s.Focus.IsAlive)details+="\nТактика: перехват угрозы стрелкам";
                else if(s.Regrouping)details+="\nТактика: возвращение в строй";
                else if(s.KiteTime>0&&s.MoveReservation.HasValue&&WarriorCombat.Ranged(s.Kind))details+="\nТактика: смена позиции";
                if(s.Focus&&s.Focus.IsAlive)details+=$"\nЦель: {s.Focus.DisplayName}";
                if(GuardService.IsFieldActive(s))details+=$"\nСтрой: {FormationLayout.Name(s.Formation)} · позиция: {s.OrderStation.x}, {s.OrderStation.y}";
                details+=$"\n{CombatRules.DefenseText(CombatRules.ClassOf(s.Kind),s.Unit.HasArmor,grid.Economy.Research.ExtraArmor(s.Unit.HasArmor))}\n{CombatRules.Advantage(CombatRules.ClassOf(s.Kind))}";
                details+=$"\nИнтервал атаки: {grid.Economy.Research.AttackInterval(s.Kind):0.##} с";
                details+=$"\nЭкипировка: {(s.Unit.HasWeapon?"улучшенное оружие":"обычное оружие")} · {(s.Unit.HasArmor?"доспех":"без улучшенного доспеха")}";
                canRepath=CanReset(s);return true;
            }
            if(grid.Guards!=null)foreach(var e in grid.Guards.Enemies)if(e&&e.gameObject==unit&&e.IsAlive)
            {title="Враг: "+e.DisplayName;details=$"HP: {Mathf.CeilToInt(e.Health)}/{e.MaxHealth:0}\nУрон: {e.AttackDamage:0.#} · дальность: {EnemyCombat.Get(e.Kind).Range:0.##} кл.\nИнтервал атаки: {EnemyCombat.Get(e.Kind).Interval:0.#} с\n{CombatRules.DefenseText(CombatRules.ClassOf(e.Kind))}\n{CombatRules.Advantage(CombatRules.ClassOf(e.Kind))}\nКлетка: {grid.Cell(e.transform.position)}";if(SiegeRules.IsSiege(e.Kind))details+=$"\nТолько здания · урон по стене: {SiegeRules.BuildingDamage(e.AttackDamage,e.Kind,DefenseKind.Wall):0.#}";return true;}
            return false;
        }
        public static bool Repath(WorldGrid grid,GameObject unit)
        {
            if(!Visible(unit))return false;
            if(grid.Workers!=null)foreach(var w in grid.Workers.AllWorkers)if(w.Visual==unit&&CanReset(w))
            {w.Path=null;w.Step=0;w.Retry=0;w.HomeRetry=0;w.FailedRevision=-1;w.RouteBlocked=false;return true;}
            if(grid.Guards!=null)foreach(var s in grid.Guards.Soldiers)if(s.Body==unit&&CanReset(s))
            {s.Path=null;s.Step=0;s.Retry=0;s.RouteBlocked=false;return true;}
            return false;
        }
        public static void Report(WorldGrid grid)
        {
            int count=0;
            if(grid.Workers!=null)foreach(var w in grid.Workers.AllWorkers)if(Log(grid,w.Visual))count++;
            if(grid.Guards!=null){foreach(var s in grid.Guards.Soldiers)if(Log(grid,s.Body))count++;foreach(var e in grid.Guards.Enemies)if(e&&Log(grid,e.gameObject))count++;}
            Debug.Log("Видимых юнитов: "+count);
        }
        static bool Log(WorldGrid grid,GameObject unit)
        {if(!Describe(grid,unit,out var name,out var text,out _))return false;Debug.Log(name+"\n"+text,unit);return true;}
    }
}
