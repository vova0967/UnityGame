using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class MarussiaGarage
{
    private readonly Dictionary<string,Vector3> locations = new Dictionary<string,Vector3>();
    private readonly string[] pages={"Сборка","Запасы","Жидкости","Ходовая","Двигатель","Записки"};
    private readonly Dictionary<GameObject,string> crates = new Dictionary<GameObject,string>();
    private string openCrate;
    private bool menu;
    private int page, cornerIndex;
    private Vector2 scroll;
    private string filter="";
    private LetterPickup letter;
    private readonly string[] captions={"Переднее левое","Переднее правое","Заднее левое","Заднее правое"};
    private float[] stock={8,5,7,1,3,2,1.3f};
    private float Distance(Vector3 point) => Vector3.Distance(player.transform.position,point);
    private bool NearCar => Distance(frame.TransformPoint(0,0,-2))<5f;
    private bool NearShop => checkout && Distance(checkout.position)<5f;

    private void InitService()
    {
        locations["Гараж"]=garage;
        locations["Дом"]=new Vector3(535,61,469);
        locations["Сарай"]=new Vector3(450,61,473);
        locations["Свалка"]=new Vector3(460,61,435);
        locations["Сосед"]=new Vector3(416,61,460);
        if (checkout) locations["Магазин"]=checkout.position;
        foreach (string source in locations.Keys.ToArray())
        {
            if (source=="Магазин" || source=="Гараж") continue;
            Vector3 spot=locations[source];
            if (Physics.Raycast(spot+Vector3.up*2,Vector3.down,out var hit,12,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                spot=hit.point+Vector3.up*.21f;
            var crate=Shape(transform,source+" • запчасти",Vector3.zero,new Vector3(.74f,.43f,.51f),
                new Color(.31f,.18f,.09f),PrimitiveType.Cube,true);
            crate.position=locations[source]=spot;
            crate.gameObject.layer=3; // Interactable, picked up by CameraRayManager through ItemInfo.
            crate.gameObject.AddComponent<ItemInfo>().itemName="Ящик с запчастями • "+source+"   [E] Открыть";
            crates.Add(crate.gameObject,source);
            Shape(crate,"Планка",Vector3.up*.38f,new Vector3(1.05f,.12f,1.05f),Brass);
        }
        var paper=Shape(transform,"Тетрадь дедушки",Vector3.zero,new Vector3(.25f,.022f,.33f),
            new Color(.82f,.72f,.45f),PrimitiveType.Cube,true);
        paper.position=spanner.transform.position+Vector3.left*.53f;
        paper.gameObject.layer=3;
        letter=paper.gameObject.AddComponent<LetterPickup>();
        letter.OneRead=false;
        paper.gameObject.AddComponent<ItemInfo>().itemName="Тетрадь дедушки";
        BuildAccessories();
        BuildSound();
        FitCoachwork();
        LoadCar();
    }

    private void Update()
    {
        if (!player || !player.controller || !engineSound || Time.timeScale==0 || LetterPickup.CurrentReading) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (Input.GetKeyDown(KeyCode.F8)) { AssembleForTest(); return; }
#endif
        if (driving) { DriveInput(); return; }
        bool workshopKey=Input.GetKeyDown(KeyCode.F6);
        bool interact=Input.GetKeyDown(KeyCode.E);
        if (menu)
        {
            if (workshopKey || Input.GetKeyDown(KeyCode.Escape) || (openCrate!=null && interact))
                CloseMenu();
            return;
        }
        if (!player.isActiveAndEnabled || !player.controller.enabled) return;
        string source=null;
        if (workshopKey || (interact && player.objectHit && crates.TryGetValue(player.objectHit,out source)))
        {
            if (player.HasBusyHands) { Tell("Освободи руки."); return; }
            if (source!=null && Distance(locations[source])>6f) { Tell("Подойди ближе к ящику."); return; }
            openCrate=source;
            scroll=Vector2.zero;
            menu=true;
            player.enabled=false;
            player.controller.FreezeController(true);
            if (player.itemHoverText) player.itemHoverText.text=string.Empty;
            if (!NearCar) page=1;
            return;
        }
        if (player.HasBusyHands) return;
        if (Input.GetKeyDown(KeyCode.F5)) SaveCar();
        if (!NearCar) return;
        if (Input.GetKeyDown(KeyCode.F) && Distance(seat.transform.position)<2.7f) EnterCar();
        if (Input.GetKeyDown(KeyCode.J)) ToggleStands();
    }

    private void CloseMenu()
    {
        menu=false;
        openCrate=null;
        if (!player || !player.controller) return;
        player.enabled=true;
        player.controller.FreezeController(false);
    }

    private void ToggleStands()
    {
        if (speed>.3f || running) { Tell("Останови автомобиль и заглуши мотор."); return; }
        if (stands && (!wheels.All(w=>w.Ready) || !state.bled || !Fixed("Ручник")))
        {
            Tell("Закрепи все колёса, подвеску, ручник и прокачай тормоза.");
            return;
        }
        stands=!stands;
        chassis.isKinematic=stands;
        parking=true;
        if (stands) chassis.position+=Vector3.up*.23f;
        Tell(stands?"Машина на опорах.":"Машина снята с опор.");
    }

    private void OnGUI()
    {
        if (!player || !engineSound) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (testSession && !menu)
            GUI.Box(new Rect(12,12,315,27),"ТЕСТ • сохранение машины отключено");
#endif
        if (letter && letter.isReading)
        {
            GUI.color=new Color(.91f,.835f,.65f);
            Rect area=new Rect(Screen.width*.12f,Screen.height*.055f,Screen.width*.76f,Screen.height*.89f);
            GUI.DrawTexture(area,Texture2D.whiteTexture);
            GUI.color=Color.white;
            GUILayout.BeginArea(new Rect(area.x+18,area.y+14,area.width-36,area.height-28));
            Color previous=GUI.contentColor;
            GUI.contentColor=new Color(.12f,.135f,.23f);
            noteScroll=GUILayout.BeginScrollView(noteScroll);
            Notes();
            GUILayout.Label("E — закрыть");
            GUILayout.EndScrollView();
            GUI.contentColor=previous;
            GUILayout.EndArea();
            return;
        }
        if (driving)
        {
            if (mirrorIndex>=0 && mirrors[mirrorIndex].isBolted && mirrorView)
                GUI.DrawTextureWithTexCoords(new Rect(mirrorIndex==0?Screen.width-278:22,24,256,128),mirrorView,new Rect(1,0,-1,1));
            string arrow=Time.time%1<.5f ? (indicator<0?"◀":indicator>0?"▶":""):"";
            GUILayout.BeginArea(new Rect(15,Screen.height-135,640,126),GUI.skin.box);
            GUILayout.Label($"MARUSSIA   {speed*3.6f:0} км/ч     {rpm:0} об/мин     {state.km:F1} км   {cabinTemperature:0} °C   {(gear==0?"N":gear<0?"R":gear.ToString())}   {arrow}  "+
                (parking?"РУЧНИК  ":"")+(state.litres[1]<2?"МАСЛО  ":"")+(state.warmth>111?"ТЕМП.  ":"")+(beltOn?"РЕМЕНЬ":""));
            GUILayout.Label("I — зажигание   W / S — газ / тормоз   A / D — руль   Shift + мышь — КПП   Пробел — ручник");
            GUILayout.Label(shifting ? $"1   3   5     ↑     Выбор {shift.x:F1} / {shift.y:F1}   ↓     2   4   R" :
                $"B — ремень   F — выйти   L — свет   V — дворники   G — бардачок    {(fan && Fixed("Печка")?"Печка":"")}  {(tape && radio.isBolted?"Кассета":"")}");
            if (Time.time<messageTime) GUILayout.Label(message);
            GUILayout.EndArea();
            return;
        }
        if (!menu)
        {
            if (Time.time<messageTime || NearCar || NearShop || locations.Values.Any(p=>Distance(p)<6))
                GUI.Box(new Rect(12,Screen.height-41,560,31),Time.time<messageTime?message:
                    "Marussia   •   F6 — мастерская и запасы     J — опоры     F — сесть     F5 — сохранить");
            return;
        }
        if (openCrate!=null)
        {
            DrawCrate();
            return;
        }
        GUILayout.BeginArea(new Rect(20,20,Mathf.Min(900,Screen.width-40),Screen.height-40),GUI.skin.window);
        GUILayout.Label("МАРУССЯ     /     2.0 EFI     •     Гараж дедушки                              F6 — закрыть");
        int next=GUILayout.Toolbar(page,pages);
        if (next!=page) { page=next;scroll=Vector2.zero;filter=""; }
        GUILayout.Label(Time.time<messageTime?message:"Установка — отпусти деталь у места крепления. Ключ в руке — колесо мыши.");
        scroll=GUILayout.BeginScrollView(scroll);
        if (page==5) Notes();
        else if (page==1) Supplies();
        else if (page==0) Assembly();
        else if (!NearCar) GUILayout.Label("Подойди к машине.");
        else if (page==2) Fluids();
        else if (page==3) Alignment();
        else EnginePanel();
        GUILayout.EndScrollView();
        bool showSave=true;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        showSave=!testSession;
        bool assemble=GUILayout.Button("F8 — собрать весь автомобиль для теста (без сохранения)");
        if (testSession) GUILayout.Label("Тестовая сборка. Сохранение отключено до перезапуска сцены.");
#endif
        if (showSave && GUILayout.Button("Сохранить автомобиль и детали")) SaveCar();
        GUILayout.EndArea();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (assemble) AssembleForTest();
#endif
    }

    private void DrawCrate()
    {
        float width=Mathf.Min(480,Screen.width-32), height=Mathf.Min(360,Screen.height-32);
        GUILayout.BeginArea(new Rect((Screen.width-width)/2,(Screen.height-height)/2,width,height),GUI.skin.window);
        GUILayout.Label("Ящик с запчастями   /   "+openCrate);
        scroll=GUILayout.BeginScrollView(scroll);
        CarPart choice=null;
        bool empty=true;
        foreach (var entry in sources)
        {
            if (entry.Value!=openCrate || entry.Key.gameObject.activeSelf || prices.ContainsKey(entry.Key)) continue;
            empty=false;
            if (GUILayout.Button("Взять • "+entry.Key.partID,GUILayout.Height(34))) choice=entry.Key;
        }
        if (empty) GUILayout.Label("Ящик пуст. Все детали уже забраны.");
        GUILayout.EndScrollView();
        bool close=GUILayout.Button("Закрыть   [E / Esc]");
        GUILayout.EndArea();

        if (close) CloseMenu();
        else if (choice) TakeFromCrate(choice);
    }

    private void TakeFromCrate(CarPart part)
    {
        if (part.gameObject.activeSelf || player.HasBusyHands || Distance(locations[openCrate])>6f) return;
        // Share the actual part instance with F6 and saved games. No inventory copies.
        CloseMenu();
        part.transform.position=player.transform.position+player.transform.forward*1.1f;
        part.gameObject.SetActive(true);
        part.RefreshState();
        player.objectHit=part.gameObject;
        player.DragObject();
        if (player.HeldObject!=part.gameObject)
        {
            player.objectHit=null;
            part.gameObject.SetActive(false);
            Tell("Не удалось взять деталь. Она осталась в ящике.");
            return;
        }
        Tell("В руках • "+part.partID+"   ЛКМ — положить");
    }

    private void Supplies()
    {
        foreach (var pair in locations)
        {
            float distance=Distance(pair.Value);
            GUILayout.Label(pair.Key+"   •   "+distance.ToString("F0")+" м");
            foreach (var entry in sources)
            {
                var part=entry.Key;
                if (entry.Value!=pair.Key || part.gameObject.activeSelf) continue;
                string item=part.partID+(prices.ContainsKey(part)?"    "+prices[part]+" руб.":"");
                if (distance>6) { GUILayout.Label("    "+item); continue; }
                if (GUILayout.Button("Взять • "+item))
                {
                    if (prices.TryGetValue(part,out int price) && !Pay(price)) continue;
                    part.transform.position=player.transform.position+player.transform.forward*1.1f;
                    part.gameObject.SetActive(true);
                    part.RefreshState();
                    if (price>0 && !SaveCar())
                    {
                        part.gameObject.SetActive(false);
                        PlayerMoneySystem.Instance.AddMoney(price);
                        continue;
                    }
                    Tell("Выдано • "+part.partID);
                }
            }
        }
        if (NearShop)
        {
            for (int i=0;i<stock.Length;i++)
                if (GUILayout.Button(liquids[i]+"   + 1 л • 6 руб.") && Pay(6))
                {
                    stock[i]++;
                    if (!SaveCar()) { stock[i]--; PlayerMoneySystem.Instance.AddMoney(6); }
                }

        }
    }

    private bool Pay(int price)
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (testSession) { Tell("Покупки в мастерской отключены на время теста."); return false; }
#endif
        if (running || speed>.3f) { Tell("Для покупки останови автомобиль и заглуши мотор."); return false; }
        if (PlayerMoneySystem.Instance && PlayerMoneySystem.Instance.TrySpend(price)) return true;
        Tell("Недостаточно денег.");
        return false;
    }

    private string PartLabel(CarPart part)
    {
        string label;
        switch (part.partID)
        {
            case "lower control armL": label="Рычаг верхний ПЛ"; break;
            case "lower control armR": label="Рычаг верхний ПП"; break;
            case "control armL": label="Рычаг нижний ПЛ"; break;
            case "control armR": label="Рычаг нижний ПП"; break;
            case "hubL": label="Кулак ПЛ"; break;
            case "hubR": label="Кулак ПП"; break;
            case "shock absorberL": label="Амортизатор ПЛ"; break;
            case "shock absorberR": label="Амортизатор ПП"; break;
            case "BrakeDiskForwardL": label="Тормозной диск ПЛ"; break;
            case "BrakeDiskForwardR": label="Тормозной диск ПП"; break;
            case "subframe": label="Передний подрамник"; break;
            case "wheel": label="Колёсный диск"; break;
            case "tires": label="Шина"; break;
            case "engine block": label="Блок цилиндров"; break;
            case "camshaft": label="Распредвал"; break;
            case "crankshaft": label="Коленвал"; break;
            case "Main_bearing_cap": label="Коренная крышка"; break;
            case "Rod cap": label="Шатунная крышка"; break;
            case "cam_caps": label="Крышка распредвала"; break;
            case "valvetrain": label="ГБЦ"; break;
            case "valvetrainCOVER": label="Клапанная крышка"; break;
            case "fuel _ramp": label="Топливная рампа"; break;
            case "fuel _njectors": label="Форсунка"; break;
            case "water_punp": label="Помпа"; break;
            case "ignition_coil": label="Катушка зажигания"; break;
            case "spark_plug": label="Свеча зажигания"; break;
            case "Oil_pan": label="Поддон"; break;
            case "timing_belt": label="Ремень ГРМ"; break;
            case "serpentine belt": label="Приводной ремень"; break;
            default: return ids[part];
        }
        return label+ids[part].Substring(part.partID.Length);
    }

    private void Assembly()
    {
        GUILayout.Label("Поиск по названию детали    •    Ключ в руке — R. Для тесных мест удерживай левый Alt, T меняет болт.");
        filter=GUILayout.TextField(filter);
        foreach (CarPart part in parts)
        {
            if (filter.Length>0 && part.partID.IndexOf(filter,System.StringComparison.OrdinalIgnoreCase)<0 &&
                PartLabel(part).IndexOf(filter,System.StringComparison.OrdinalIgnoreCase)<0) continue;
            GUILayout.BeginHorizontal();
            GUILayout.Label(PartLabel(part),GUILayout.Width(205));
            if (!part.gameObject.activeSelf) GUILayout.Label(sources.TryGetValue(part,out var origin)?origin:"Скрыто");
            else if (part.IsAttached)
            {
                GUILayout.Label(part.isBolted?"Закреплено":"Не закреплено");
                if (!running && speed<.3f && Distance(part.transform.position)<2.6f &&
                    part.CanBeRemovedManually() && GUILayout.Button("Снять"))
                {
                    part.DetachFromSlot();
                    part.transform.position=player.transform.position+player.transform.forward;
                }
                if (part.bolts!=null)
                {
                    var bolt=System.Array.Find(part.bolts,b=>b && !b.IsTightened());
                    if (bolt) GUILayout.Label(bolt.RequiredWrenchSizeMm==1?"Нужна отвёртка":$"Ключ {bolt.RequiredWrenchSizeMm} мм");
                }
            }
            else if (part.HeavyAssembly) GUILayout.Label("Собранный мотор нельзя поднять вручную.");
            else if (!part.Ready)
            {
                string reason=string.Join(", ",part.requiredParentParts.Where(a=>a &&
                    (!a.IsAttached || part.requireParentsToBeBolted && !a.isBolted)).Select(a=>a.partID));
                if (part.partID=="Картер КПП" && !Fixed("Крышка КПП")) reason="Собери КПП и затяни крышку";
                if (part.partID.StartsWith("Регулируемый патрон")) reason="Сними амортизатор";
                GUILayout.Label("Требуется • "+reason);
            }
            else
            {
                GUILayout.Label($"До детали {Distance(part.transform.position):F1} м");
                foreach (PartSlot slot in slots)
                {
                    if (slot.targetPartID!=part.partID || slot.isOccupied || !slot.gameObject.activeInHierarchy ||
                        !slot.Allows(part) || Distance(slot.transform.position)>2.6f ||
                        Vector3.Distance(slot.transform.position,part.transform.position)>2.8f) continue;
                    if (GUILayout.Button("Совместить • "+slot.transform.parent.name) && part.Mount(slot))
                    {
                        Tell("Установлено • "+PartLabel(part));
                        break;
                    }
                }
            }
            GUILayout.EndHorizontal();
        }
    }

    private void Fluids()
    {
        for(int i=0;i<stock.Length;i++)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{liquids[i]}   {state.litres[i]:F2} / {capacities[i]:F2} л     запас {stock[i]:F2} л",GUILayout.Width(352));
            if (Fixed(vessels[i]))
            {
                float dose=i==3?.1f:i==0?1:.5f;
                if (GUILayout.Button("+ "+dose+" л"))
                {
                    float pour=Mathf.Min(dose,stock[i]);
                    state.litres[i]+=pour;
                    stock[i]-=pour;
                    if(state.litres[i]>capacities[i]) Tell("Перелив! Излишек вытекает.");
                }
                if (GUILayout.Button("Слить")) state.litres[i]=Mathf.Max(0,state.litres[i]-dose);
            }
            else GUILayout.Label("Проверь • "+vessels[i]);
            GUILayout.EndHorizontal();
        }
        if (GUILayout.Button("Прокачать тормоза"))
        {
            state.bled=state.litres[3]>.48f && LinesReady() && wheels.All(w=>w.caliper.isBolted);
            if (state.bled) state.litres[3]-=.06f;
            Tell(state.bled?"Воздух удалён.":"Проверь магистрали, суппорты и уровень.");
        }
    }

    private static float Dial(string title,float value,float min,float max)
    {
        GUILayout.Label(title+"   "+value.ToString("F2"));
        return GUILayout.HorizontalSlider(value,min,max);
    }

    private void Alignment()
    {
        cornerIndex=GUILayout.Toolbar(cornerIndex,captions);
        var w=wheels[cornerIndex];
        GUILayout.Label($"Ход {w.compression*100:F1} см    Нагрузка {w.load:F0} Н    {w.road}");
        if (!stands) { GUILayout.Label("Подними кузов на опоры (J).");return; }
        if (w.Linked)
        {
            w.camber=Dial("Развал, °",w.camber,-5,3);
            w.toe=Dial("Схождение, °",w.toe,-1.5f,1.5f);
        }
        if (w.Tire)
        {
            w.pressure=Dial("Манометр, бар",w.pressure,.5f,3.8f);
            if (GUILayout.Button($"Балансировка • {w.imbalance*1000:0} г")) w.imbalance=0;
        }
        if (w.tuned && w.shock.isBolted)
        {
            w.height=Dial("Высота, мм",w.height*1000,-38,30)*.001f;
            w.damping=Dial("Демпфирование",w.damping,.45f,1.9f);
        }
        else GUILayout.Label("Установи регулируемый патрон из магазина на снятый амортизатор. Затяни крепёж.");
    }

    private void EnginePanel()
    {
        GUILayout.Label(Fault()??"Цепь запуска готова.");
        GUILayout.Label($"Вольтметр {11+state.battery*1.7f:F1} В   Температура {state.warmth:0} °C   Компрессия {12*(1-state.damage):F1} бар");
        if (!running)
        {
            state.timing=Mathf.Round(Dial("Смещение меток ГРМ, зубья",state.timing,-3,3));
            AnimateMotor(0);
            if (GUILayout.Button("Подзарядить АКБ") && Fixed("АКБ")) state.battery=1;
            if (state.seized && !Part("crankshaft").IsAttached && GUILayout.Button("Перебрать снятый коленвал • 90 руб.") && Pay(90))
            {
                float before=state.damage;
                state.damage=0;
                state.seized=false;
                Part("crankshaft").condition=1;
                if (!SaveCar())
                {
                    state.damage=before;
                    state.seized=true;
                    Part("crankshaft").condition=0;
                    PlayerMoneySystem.Instance.AddMoney(90);
                }
            }
        }
        state.ignition=Dial("Опережение, °",state.ignition,-8,32);
        state.idle=Dial("Холостой ход",state.idle,500,1650);
        state.mixture=Dial("Воздух / топливо",state.mixture,9,21);
        foreach(var part in parts)
            if (part.gameObject.activeSelf && part.condition<.55f)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(ids[part]+(part.condition<.3f?" • требуется замена":" • следы износа"));
                if (!part.IsAttached && Distance(part.transform.position)<2.6f && part.partID!="crankshaft" &&
                    GUILayout.Button("Восстановить • 30 руб.") && Pay(30))
                {
                    float before=part.condition;
                    part.condition=1;
                    if (!SaveCar()) { part.condition=before; PlayerMoneySystem.Instance.AddMoney(30); }
                }
                GUILayout.EndHorizontal();
            }
    }

    private Vector2 noteScroll;
    private static void Stroke(Vector2 a,Vector2 b)
    {
        Matrix4x4 previous=GUI.matrix;
        Vector2 d=b-a;
        GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg,a);
        GUI.DrawTexture(new Rect(a.x,a.y,d.magnitude,2),Texture2D.whiteTexture);
        GUI.matrix=previous;
    }

    private static void Sketch()
    {
        Rect r=GUILayoutUtility.GetRect(400,136);
        if (Event.current.type!=EventType.Repaint) return;
        Color previous=GUI.color;
        GUI.color=GUI.contentColor;
        Vector2 origin=r.position+new Vector2(26,12);
        // Unequal wishbones, upright, coil spring, wheel and H pattern.
        Stroke(origin,origin+new Vector2(4,110));
        Stroke(origin+new Vector2(1,22),origin+new Vector2(101,30));
        Stroke(origin+new Vector2(4,90),origin+new Vector2(108,105));
        Stroke(origin+new Vector2(101,30),origin+new Vector2(108,105));
        Stroke(origin+new Vector2(105,66),origin+new Vector2(146,65));
        Vector2 p=origin+new Vector2(31,2);
        for(int i=1;i<=13;i++)
        {
            Vector2 q=origin+new Vector2(31+i*3+(i%2==0?9:-9),2+i*7.4f);
            Stroke(p,q);
            p=q;
        }
        Stroke(origin+new Vector2(138,16),origin+new Vector2(147,114));
        Stroke(origin+new Vector2(168,14),origin+new Vector2(177,111));
        Stroke(origin+new Vector2(138,16),origin+new Vector2(168,14));
        Stroke(origin+new Vector2(147,114),origin+new Vector2(177,111));
        for (int i=0;i<3;i++)
        {
            Vector2 a=origin+new Vector2(260+i*48,20);
            Stroke(a,a+new Vector2(2,74));
            GUI.Label(new Rect(a.x-4,a.y-23,24,23),(i*2+1).ToString());
            GUI.Label(new Rect(a.x-4,a.y+74,24,23),i==2?"R":(i*2+2).ToString());
        }
        Stroke(origin+new Vector2(261,58),origin+new Vector2(357,56));
        GUI.color=previous;
    }

    private void Notes()
    {
        GUILayout.Label("Из тетради деда      /      MARUSSIA    2.0");
        Sketch();
        GUILayout.Label("Начни с подрамника. На каждой стороне по два рычага. Потом кулак, стойка, диск, колодки, суппорт и тяга.");
        GUILayout.Label("Покрышку надень на снятый диск. Не забудь про балансировку. Ставь колесо и затягивай крест-накрест.");
        GUILayout.Label("Мотор тяжёлый. Пока нет крана, поставь пустой блок на четыре опоры, а уже потом собирай.");
        GUILayout.Label("Регулируемый патрон ставится в снятый амортизатор. Свечи вкрути до катушек.");
        GUILayout.Label("Вкладыши и поршни → коленвал → коренные и шатунные крышки → насос и поддон.");
        GUILayout.Label("Прокладка → головка → распредвал и пять крышек → шкивы, ролик, натяжитель и ремень.");
        GUILayout.Label("КПП собирай на полу. Два вала, пять передач, задняя, крышка. Потом стыкуй со сцеплением.");
        GUILayout.Label("Перед запуском проверь масло, охлаждение и метки. Базовые настройки 10°, 850 об/мин, 14,7.");
        GUILayout.Label("I — держи до пуска. Shift — сцепление. Веди мышь к передаче и отпусти Shift. Центр — нейтраль.");
        GUILayout.Label("Стрелки ↑/↓ — стекло, Z — козырёк. Для левой стороны держи правый Shift. N — зеркала.");
        GUILayout.Label("Q/E — повороты, V/C — дворники и омыватель, H — печка, M — кассета, PageUp/Down — кресло.");
    }
}
