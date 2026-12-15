#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class MarussiaGarage
{
    // Test parts use the same scene objects as normal gameplay. Never write the test
    // state to the player's save, even if a later service operation requests a save.
    private bool testSession;

#if UNITY_EDITOR
    private const string TestMenu = "Tools/Garage Tales/Собрать Marussia для теста";

    [UnityEditor.MenuItem(TestMenu, true)]
    private static bool CanRunTest() => Application.isPlaying && FindAnyObjectByType<MarussiaGarage>();

    [UnityEditor.MenuItem(TestMenu)]
    private static void RunTest()
    {
        var car = FindAnyObjectByType<MarussiaGarage>();
        if (Application.isPlaying && car) car.AssembleForTest();
    }
#endif

    private void TestError(string reason)
    {
        Tell(reason);
        Debug.LogWarning("Marussia • "+reason, this);
    }

    private void AssembleForTest()
    {
        if (!isActiveAndEnabled || !engineSound || !player || !player.controller || Time.timeScale==0 ||
            LetterPickup.CurrentReading || openCrate!=null)
        {
            TestError("Дождись запуска сцены и закрой окно взаимодействия.");
            return;
        }
        if (running || driving || speed>.3f || player.HasBusyHands || (!menu && !player.controller.enabled))
        {
            TestError("Останови автомобиль, заглуши мотор, выйди и освободи руки.");
            return;
        }

        // Reserve all sockets first. Repeated IDs (wheels, plugs, caps) each need
        // their own free slot. Keep any existing assignments from the current save.
        var reserved = new HashSet<PartSlot>();
        var plan = new List<KeyValuePair<CarPart,PartSlot>>();
        foreach (var part in parts)
        {
            if (!part || part.isBeingHeld || (part.bolts!=null && part.bolts.Any(b=>!b)))
            {
                TestError("Проверь деталь и её крепёж • "+(part ? ids[part] : "объект отсутствует"));
                return;
            }
            if (part.IsAttached)
            {
                if (!part.Slot || part.Slot.Occupant!=part || part.Slot.targetPartID!=part.partID)
                {
                    TestError("Нарушена связь с местом установки • "+ids[part]);
                    return;
                }
                continue;
            }
            var slot=slots.Find(s=>s && s.targetPartID==part.partID && !s.isOccupied && !s.Occupant && !reserved.Contains(s));
            if (!slot)
            {
                TestError("Нет свободного места для "+ids[part]);
                return;
            }
            reserved.Add(slot);
            plan.Add(new KeyValuePair<CarPart,PartSlot>(part,slot));
        }

        if (menu) CloseMenu();
        testSession=true;
        foreach (var part in parts)
        {
            part.gameObject.SetActive(true);
            part.condition=1;
        }
        // Use the save loader's attachment path to allow preassembled engines and
        // gearboxes without relaxing the requirements for manual assembly.
        foreach (var pair in plan)
        {
            if (!pair.Key.Mount(pair.Value,loading:true))
            {
                TestError("Не удалось установить "+ids[pair.Key]+". Сохранение отключено.");
                return;
            }
        }
        foreach (var part in parts)
            if (part.bolts!=null)
                foreach (var bolt in part.bolts) bolt.SetProgress(100);
        foreach (var part in parts) part.RefreshState();

        state=new State { litres=(float[])capacities.Clone(), km=state.km };
        state.bled=LinesReady() && wheels.All(w=>w.caliper.isBolted);
        foreach (var wheel in wheels)
        {
            wheel.pressure=2.1f;
            wheel.imbalance=wheel.toe=wheel.height=wheel.omega=0;
            wheel.camber=-.6f;
            wheel.damping=1;
        }
        parking=true;
        gear=0;
        starter=shifting=false;
        rpm=steer=throttle=brakes=clutch=0;
        AnimateMotor(0);
        maintenanceClock=0;

        var loose=parts.Where(p=>!p.isBolted || !p.transform.IsChildOf(chassis.transform)).ToList();
        if (loose.Count>0)
        {
            TestError("Проверь крепления • "+string.Join(", ",loose.Select(p=>ids[p])));
            return;
        }
        string fault=Fault();
        if (fault!=null || !state.bled || !wheels.All(w=>w.Ready))
        {
            TestError(fault ?? "Проверь подвеску и тормоза.");
            return;
        }
        string result=$"Тест • собрано {parts.Count}/{parts.Count}. "+(stands?"J — снять с опор. ":"")+"F — сесть, I — запуск.";
        Tell(result);
        Debug.Log(result+" Сохранение автомобиля отключено до перезапуска сцены.",this);
    }
}
#endif
