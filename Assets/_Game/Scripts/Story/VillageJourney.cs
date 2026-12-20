using UnityEngine;
using UnityEngine.SceneManagement;
using Topic = VillageChapter.Topic;

[DefaultExecutionOrder(300)]
[DisallowMultipleComponent]
public sealed partial class VillageJourney : MonoBehaviour
{
    const string SaveKey = "garage.gnetyshi.events.v1";
    const float StopZone = 12f;
    RailwayDraisineVehicle vehicle;
    RailwayDraisineController rail;
    RailwayDraisineBoardingInteractor rider;
    RailwayTurnout junction, siding;
    RailwaySpline main, branch;
    TestCharecterController player;
    CameraRayManager ray;
    MarussiaGarage garage;
    VillageEvent state;
    static bool leavingIntro;
    BorisBehaviour boris;
    internal bool Agreed => state.Has(VillageEvent.Boris);
    internal bool HasVan => state.Has(VillageEvent.Keys);
    internal bool HasBottle => state.Has(VillageEvent.Bottle);
    internal bool JournalOpen => open;

    internal bool BorisDeal(bool handover)
    {
        if (HasVan || Agreed != handover || (handover && !HasBottle)) return false;
        if (handover)
        {
            Complete(VillageEvent.Keys, VillageEvent.Bottle);
            if (boris) boris.Exchange();
        }
        else Complete(VillageEvent.Boris);
        return true;
    }
    bool started, passedBranch, open, autoStart, readIntro;
    Topic topic;
    int item;
    Vector3 halt, market, substation;
    float branchEnd;
    string message;
    float until;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        leavingIntro = false;
        SceneManager.sceneLoaded -= Loaded;
        SceneManager.sceneLoaded += Loaded;
    }

    static void Loaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single && scene.name != "title 3")
        {
            leavingIntro = scene.name == "title 2";
            return;
        }
        if (scene.name != "title 3") return;
        foreach (var cart in FindObjectsByType<RailwayDraisineVehicle>(FindObjectsSortMode.None))
            if (cart.gameObject.scene == scene && cart.name == "Railway_TestDraisine" &&
                !cart.GetComponent<VillageJourney>())
                cart.gameObject.AddComponent<VillageJourney>().autoStart = leavingIntro;
        leavingIntro = false;
    }

    void Start()
    {
        vehicle = GetComponent<RailwayDraisineVehicle>();
        rail = vehicle.RailController;
        player = FindAnyObjectByType<TestCharecterController>();
        rider = player ? player.GetComponentInChildren<RailwayDraisineBoardingInteractor>() : null;
        ray = player ? player.GetComponentInChildren<CameraRayManager>() : null;
        garage = FindAnyObjectByType<MarussiaGarage>();
        state = (VillageEvent)PlayerPrefs.GetInt(SaveKey, 0);
        started = Arrived;
        var model = GameObject.Find("alkash (1)") ?? GameObject.Find("alkash");
        if (model) boris = BorisBehaviour.Install(model, this);
        var van = GameObject.Find("buhanka");
        if (van && rider && ray) BuhankaController.Install(van, this, rider, ray);
        if (!player || !rider || !ray || !rail || !rail.IsReady || !FindLine())
        {
            Debug.LogWarning("Гнетыши — проверьте игрока, дрезину и две стрелки в title 3.", this);
            enabled = false;
            return;
        }

        var station = GameObject.Find("SM_Electrical_Substation");
        substation = station ? station.transform.position : new Vector3(460, 60, 435);
        if (started) SetRoute();
        autoStart &= !started;
        if (state.Has(VillageEvent.Power)) SupplyPower();
        Publish();
    }

    bool FindLine()
    {
        main = rail.CurrentSpline;
        var switches = FindObjectsByType<RailwayTurnout>(FindObjectsSortMode.None);
        foreach (var first in switches)
        foreach (var second in switches)
        {
            if (first == second || first.MainLine != main || !first.BranchLine ||
                first.BranchLine != second.MainLine) continue;
            junction = first;
            siding = second;
            branch = junction.BranchLine;
            branchEnd = branch.TotalLength;
            return branchEnd > StopZone * 2 && main.TryGetPoseAtDistance(0, out halt, out _) &&
                   branch.TryGetPoseAtDistance(branchEnd, out market, out _);
        }
        return false;
    }

    bool Arrived => state.Has(VillageEvent.Arrived);
    bool Aboard => rider.SeatedVehicle == vehicle;
    bool AtHalt => rail.CurrentSpline == main && rail.DistanceOnSpline <= StopZone;
    bool AtMarket => rail.CurrentSpline == branch && rail.DistanceOnSpline >= branchEnd - StopZone;
    bool InTown => Distance(market) < Distance(halt);
    bool CanUse => player && rider && ray && Time.timeScale > 0 && !LetterPickup.CurrentReading &&
        (!PlayerNeedsSystem.Instance || !PlayerNeedsSystem.Instance.IsDead) &&
        (Aboard || (player.isActiveAndEnabled && ray.isActiveAndEnabled && !ray.HasBusyHands && !rider.IsSeated));

    void SetRoute()
    {
        junction.SelectBranchRoute();
        siding.SelectStraightRoute();
    }

    void Begin()
    {
        var controller = player.controller;
        if (vehicle.HasDriver || !vehicle.IsStopped || !controller || !controller.enabled)
        {
            Tell("Сначала останови дрезину и выйди из неё.");
            return;
        }
        if (!rail.PlaceOnTrack(branch, branchEnd - 3))
        {
            Tell("Не удалось поставить дрезину на ветку.");
            return;
        }

        // Step off the bus onto the station forecourt. E boards the cart normally.
        Vector3 curb = market + new Vector3(-6f, .12f, 4.6f);
        controller.enabled = false;
        player.transform.SetPositionAndRotation(
            curb + Vector3.up * (controller.height * .5f - controller.center.y),
            Quaternion.LookRotation(Vector3.ProjectOnPlane(market - Vector3.forward * 3f - curb, Vector3.up)));
        controller.enabled = true;
        vehicle.StopEngine();
        rail.SetFacingStart(true);
        vehicle.TrySetDirection(RailwayDraisineVehicle.TravelDirection.Forward);
        SetRoute();
        started = true;
        open = false;
        Tell("Раздолькино   •   Впереди платформа. Подойди к дрезине и нажми E.");
    }

    void Update()
    {
        if (!CanUse) { readIntro = open = false; return; }
        if (autoStart)
        {
            autoStart = false;
            Begin();
            readIntro = open = started;
            until = 0;
            return;
        }
        if (readIntro)
        {
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) readIntro = false;
            if (Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.Escape)) readIntro = open = false;
            return;
        }
        if (started && Aboard)
        {
            if (!Arrived && rail.CurrentSpline == branch && rail.DistanceOnSpline < branchEnd * .5f)
                passedBranch = true;
            if (passedBranch && !Arrived && AtHalt && vehicle.IsStopped)
            {
                Complete(VillageEvent.Arrived);
                topic = Topic.Letter;
                item = 0;
                Tell("Гнетыши   •   E — выйти. Адрес дома в журнале.");
            }
            if (Input.GetKeyDown(KeyCode.T) && (AtHalt || AtMarket) && vehicle.IsStopped)
            {
                vehicle.SetRegulator(0);
                if (!rail.SetFacingStart(AtMarket)) { Tell("Удерживай тормоз до полной остановки."); return; }
                SetRoute();
                vehicle.TrySetDirection(RailwayDraisineVehicle.TravelDirection.Forward);
                Tell(AtMarket ? "Маршрут на Гнетыши" : "Маршрут на Раздолькино");
            }
        }
        if (Input.GetKeyDown(KeyCode.Tab)) { open = !open; until = 0; }
        if (!open) return;
        if (Input.GetKeyDown(KeyCode.Escape)) { open = false; return; }
        if (Input.GetKeyDown(KeyCode.UpArrow)) Select(-1);
        if (Input.GetKeyDown(KeyCode.DownArrow)) Select(1);
        int items = VillageChapter.Items(topic);
        if (Input.GetKeyDown(KeyCode.LeftArrow)) item = (item + items - 1) % items;
        if (Input.GetKeyDown(KeyCode.RightArrow)) item = (item + 1) % items;
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            Execute(Page);
    }

    VillagePage Page => VillageChapter.Page(topic, state, started && !readIntro, InTown, item);

    bool Visible(Topic entry) => entry == Topic.Letter || (started && !readIntro && (Arrived ||
        entry == Topic.Food || entry == Topic.Parts || entry == Topic.Building || entry == Topic.Freight));

    void Select(int step)
    {
        item = 0;
        int count = (int)Topic.Count;
        do { topic = (Topic)(((int)topic + step + count) % count); } while (!Visible(topic));
        until = 0;
    }

    void Tell(string text)
    {
        message = text;
        until = Time.unscaledTime + 5;
    }

    void Complete(VillageEvent grant, VillageEvent consume = 0)
    {
        state = (state & ~consume) | grant;
        PlayerPrefs.SetInt(SaveKey, (int)state);
        PlayerPrefs.Save();
        Publish();
        if (boris) boris.RefreshDialogue();
        if (grant == VillageEvent.Power) SupplyPower();
    }

    void Publish()
    {
        NPCQuestLog.SetStage("gnetyshi_arrival", state.Has(VillageEvent.Home) ? 2 : Arrived ? 1 : 0);
        NPCQuestLog.SetStage("gnetyshi_uaz", state.Has(VillageEvent.Keys) ? 2 : state.Has(VillageEvent.Boris) ? 1 : 0);
        NPCQuestLog.SetStage("gnetyshi_power", state.Has(VillageEvent.Power) ? 2 : state.Has(VillageEvent.Tamara) ? 1 : 0);
        NPCQuestLog.SetStage("gnetyshi_road", state.Has(VillageEvent.Road) ? 3 :
            state.Has(VillageEvent.Crossing) ? 2 : state.Has(VillageEvent.Trees) ? 1 : 0);
        NPCQuestLog.SetStage("gnetyshi_family", state.Has(VillageEvent.Family) ? 1 : 0);
    }

    void Execute(VillagePage p)
    {
        if (p.Action == VillageAction.Start) { Begin(); return; }
        if (p.Action == VillageAction.Read) { open = false; return; }
        if (Aboard && !vehicle.IsStopped) { Tell("Сначала останови дрезину."); return; }
        if (p.Action == VillageAction.Winch) { ToggleWinch(); return; }
        if (p.Place == VillagePlace.Market && !state.Has(VillageEvent.Road) && !AtMarket)
        { Tell("Для перевозки груза нужна дрезина в Раздолькино."); return; }
        if (!Near(p.Place)) { Tell("Подойди ближе к месту задания."); return; }
        if (Aboard && p.Place != VillagePlace.Market && p.Place != VillagePlace.Halt)
        { Tell("Выйди из дрезины."); return; }
        if (p.Place == VillagePlace.Boris && boris)
        {
            Tell("Подойди к Борису и нажми Y, чтобы поговорить.");
            return;
        }
        var money = PlayerMoneySystem.Instance;
        var needs = PlayerNeedsSystem.Instance;
        var clock = GameTimeSystem.Instance;
        if (p.Action == VillageAction.Ride) { TravelByRoad(); return; }
        if (p.Action == VillageAction.Shift)
        {
            if (!money || !clock) { Tell("Смена недоступна."); return; }
            clock.AdvanceHours(1);
            money.AddMoney(40);
            Tell("Смена закончена. Получено 40 руб.");
            return;
        }
        if (p.Action == VillageAction.Lunch && !needs) { Tell("Питание недоступно."); return; }
        if (p.Action == VillageAction.Refuel && (!AtMarket || vehicle.EngineRunning ||
            vehicle.FuelCapacityLitres - vehicle.FuelLitres < 2))
        { Tell("Нужна дрезина на станции, заглушённый мотор и место для 2 л."); return; }
        if (p.Price > 0 && (!money || !money.TrySpend(p.Price)))
        { Tell("Не хватает денег. На станции есть подработка."); return; }
        switch (p.Action)
        {
            case VillageAction.Lunch:
                needs.Eat(35); needs.Drink(30);
                Tell("Голод и жажда уменьшились.");
                break;
            case VillageAction.Refuel:
                vehicle.AddFuel(2);
                Tell("В баке " + vehicle.FuelLitres.ToString("F1") + " л.");
                break;
            case VillageAction.Work:
                Complete(p.Grant, p.Consume);
                Tell("Готово   /   " + p.Button);
                break;
        }
    }
}
