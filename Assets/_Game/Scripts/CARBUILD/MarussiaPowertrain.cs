using System;
using UnityEngine;

public sealed partial class MarussiaGarage
{
    [Serializable]
    private sealed class State
    {
        public float[] litres = new float[7];
        public float timing, ignition = 10, idle = 850, mixture = 14.7f, warmth = 18, battery = 1;
        public float km, damage, crankAngle;
        public bool seized, bled, firstStart;
    }

    private State state = new State();
    private readonly float[] pistonHeightCorrection = new float[4];
    private readonly Transform[] pistonSlots = new Transform[4];

    // Slider-crank displacement for an inline four. Cylinders 1/4 and 2/3 are paired.
    private void AnimateMotor(float dt)
    {
        state.crankAngle=Mathf.Repeat(state.crankAngle+rpm*6*dt,720);
        var crank=Part("crankshaft");
        var cam=Part("camshaft");
        if (crank.IsAttached) crank.transform.localRotation=Quaternion.Euler(state.crankAngle,0,0);
        if (cam.IsAttached) cam.transform.localRotation=Quaternion.Euler(state.crankAngle*.5f+state.timing*9,0,0);
        const float radius=.043f, rod=.143f;
        float phase=state.crankAngle*Mathf.Deg2Rad;
        float lateral=radius*Mathf.Sin(phase);
        float offset=Mathf.Sqrt(rod*rod-lateral*lateral)-rod;
        float travel=radius*Mathf.Cos(phase);
        float scale=Part("engine block").transform.lossyScale.z;
        for (int i=0;i<4;i++)
        {
            Vector3 p=pistonSlots[i].localPosition;
            p.z=(.019f+offset+((i==0 || i==3)?-travel:travel))*Size/scale;
            p.z += pistonHeightCorrection[i];
            pistonSlots[i].localPosition=p;
        }
    }
    private readonly string[] liquids = {"Бензин","Масло ДВС","Антифриз","Тормозная","Масло КПП","Омыватель","ГУР"};
    private readonly string[] vessels = {"Топливный бак","Oil_pan","Радиатор","Главный тормозной цилиндр","Картер КПП","Бачок омывателя","Насос ГУР"};
    private readonly float[] capacities = {45,4.2f,6,.72f,2.1f,3,1};
    private readonly float[] ratios = {-3.38f,0,3.54f,2.13f,1.38f,1,.81f};
    private float rpm, steer, throttle, brakes, clutch, maintenanceClock, vibration, speed;
    private bool running, starter, parking=true, driving;
    private int gear;
    private float gearRatio => ratios[gear+1]*4.1f;
    private string message = "Marussia 2.0 • F6 — мастерская";
    private float messageTime;
    private AudioSource engineSound;
    private AudioClip motorClip, rattleClip;
    private AudioSource rattle;
    private readonly string[] fuses={"","Предохранитель 1","Предохранитель 2","Предохранитель 3","Предохранитель 4"};
    private bool Circuit(int fuse, string loom) => Fixed("АКБ") && Fixed("Жгут • Масса") &&
        Fixed(fuses[fuse]) && Fixed(loom) && state.battery>.005f;
    private void Tell(string text)
    {
        message = text;
        messageTime = Time.time + 5;
    }
    private static readonly string[] essentials = {
        "engine block","crankshaft","camshaft","valvetrain","valvetrainCOVER","timing_belt","Маховик",
        "Стартер","Топливный бак","Бензонасос","Топливопровод","fuel _ramp","Throttle_body",
        "intake","distributor","Замок зажигания","Ключ зажигания"
    };

    private string Fault()
    {
        if (state.seized) return "Коленвал заклинил. Нужна переборка.";
        if (!Circuit(1,"Жгут • Стартер") || !Circuit(2,"Жгут • Зажигание") || !Circuit(3,"Жгут • Бензонасос"))
            return "Проверь АКБ, массу, жгуты и предохранители 1–3.";
        foreach (var id in essentials) if (!Fixed(id)) return "Проверь узел «"+id+"».";
        foreach (var part in parts)
            if ((part.partID=="spark_plug" || part.partID=="ignition_coil" || part.partID=="fuel _njectors" ||
                part.partID.StartsWith("piston ",StringComparison.Ordinal)) && (!part.isBolted || part.condition<=.01f))
                return "Проверь «"+part.partID+"».";
        if (state.litres[0]<=0) return "Нет бензина.";
        if (Mathf.Abs(state.timing)>1 || state.ignition < -4 || state.ignition>26 ||
            state.mixture<10 || state.mixture>19) return "Нет устойчивого воспламенения. Проверь метки и смесь.";
        return null;
    }

    private void FixedUpdate()
    {
        if (!frame || !engineSound || wheels[3]==null) return;
        float dt=Time.fixedDeltaTime;
        clutch=Mathf.MoveTowards(clutch,shifting?1:0,dt*(shifting?18:2.6f));
        speed=chassis.linearVelocity.magnitude;
        state.km += speed*dt*.001f;
        maintenanceClock-=dt;
        if (maintenanceClock<=0)
        {
            maintenanceClock=.25f;
            ServiceTick();
        }
        float torque=Motor(dt);
        if (rpm>0) AnimateMotor(dt);
        float wet = WorldWetnessController.Instance ? Mathf.Clamp01(WorldWetnessController.Instance.CurrentWetness) : 0;
        float radius = 2.44f / Mathf.Max(.001f,Mathf.Tan(Mathf.Abs(steer)*Mathf.Deg2Rad));
        for (int i=0;i<4;i++)
        {
            var w=wheels[i];
            float angle = Mathf.Sign(steer)*Mathf.Atan2(2.44f,radius-w.side*Mathf.Sign(steer)*.85f)*Mathf.Rad2Deg;
            w.Sample(Mathf.Abs(steer)<.01f?0:angle,dt);
        }
        if (stands) return;
        float hydraulic = state.bled && state.litres[3]>.3f ? brakes:0;
        for (int i=0;i<4;i++)
        {
            var w=wheels[i];
            float antiRoll=(w.compression-wheels[i^1].compression)*(w.rear?3600:5400);
            if (!wheels[i^1].Rolling) antiRoll=0;
            float brake = hydraulic*(w.rear?820:1370)+(w.rear && parking?1600:0);
            w.Forces(w.rear ? torque*.5f : 0, brake*Size, antiRoll, wet, dt);
        }
        chassis.AddForce(-chassis.linearVelocity*(.46f*speed+10f));
    }

    private float Motor(float dt)
    {
        if (!running && !starter && rpm<1 && gear==0) return 0;
        float delivered=0;
        if (running)
        {
            float demand=Mathf.Max(throttle,Mathf.Clamp01((state.idle-rpm)*.003f+.106f));
            float efficiency=Mathf.Clamp01(1-.055f*Mathf.Abs(14.1f-state.mixture)-.013f*Mathf.Abs(12-state.ignition));
            float boost = Fixed("Турбина") ? Mathf.SmoothStep(1,1.46f,Mathf.InverseLerp(1800,4100,rpm)):1;
            // Torque curve for the fictional 2.0 litre four-cylinder.
            if (rpm<6800) delivered=(184-0.000006f*(rpm-4150)*(rpm-4150))*demand*boost*
                efficiency*(1-state.damage);
            state.litres[0]=Mathf.Max(0,state.litres[0]-dt*(.00019f+demand*rpm*.00000134f));
            if (state.litres[0]<=0) running=false;
        }
        if (starter && !running && !state.seized)
        {
            delivered+=44;
            state.battery=Mathf.Max(0,state.battery-.025f*dt);
        }
        float coupling=0;
        if (gear!=0 && !stands && Fixed("Кардан") && Fixed("Редуктор") && wheels[2].Connected && wheels[3].Connected && Fixed("Картер КПП") && Fixed("Сцепление"))
        {
            float input=(wheels[2].omega+wheels[3].omega)*.5f*gearRatio;
            float limit=290*(1-clutch)*Mathf.Min(Part("Сцепление").condition,Part("Картер КПП").condition);
            // Implicit slip damping includes the two wheel inertias reflected through the current gear.
            // Explicit damping can reverse the slip every physics tick in first or reverse.
            float relativeInertia=1f/.27f + .91f*gearRatio*gearRatio/(2*MarussiaCorner.WheelInertia);
            float gain=6f/(1f+dt*6f*relativeInertia);
            coupling=Mathf.Clamp((rpm*.10472f-input)*gain,-limit,limit);
        }
        float resistance=rpm>1?8+rpm*.004f:0;
        rpm=state.seized?0:Mathf.Clamp(rpm+(delivered-resistance-coupling)*dt*9.5493f/.27f,0,8200);
        if (!running && starter && rpm>390)
        {
            running=true;
            starter=false;
            Tell(state.firstStart?"Двигатель запущен.":"Первый запуск! Дедушкина Marussia ожила.");
            state.firstStart=true;
        }
        if (running && rpm<320) { running=false; Tell("Двигатель заглох."); }
        return coupling*gearRatio*.91f;
    }

    // Rigidbody.centerOfMass is in metres relative to the body, independent of FBX scale.
    private Vector3 LocalMassPoint(Vector3 world) => Quaternion.Inverse(chassis.rotation)*(world-chassis.position);

    private void ServiceTick()
    {
        float mass=810;
        Vector3 weighted=LocalMassPoint(frame.TransformPoint(0,0,-2.05f))*mass;
        vibration=0;
        foreach (var part in parts)
        {
            if (!part.IsAttached || !part.transform.IsChildOf(chassis.transform)) continue;
            var rb=part.GetComponent<Rigidbody>();
            if (rb)
            {
                mass+=rb.mass;
                weighted+=LocalMassPoint(part.transform.position)*rb.mass;
            }
            if (!running && speed<.8f) continue;
            part.condition=Mathf.Max(0,part.condition-(speed+rpm*.001f)*.0000006f);
            if (part.isBolted || part.bolts==null || part.bolts.Length==0) continue;
            vibration+=.15f;
            bool loose=true;
            foreach (var bolt in part.bolts)
            {
                if (!bolt) continue;
                if (!bolt.IsTightened()) bolt.SetProgress(bolt.progress-(.24f+.042f*speed+.00012f*rpm));
                if (bolt.progress>0) loose=false;
            }
            if (loose && speed>1)
            {
                Vector3 v=chassis.GetPointVelocity(part.transform.position);
                part.DetachFromSlot();
                part.GetComponent<Rigidbody>().linearVelocity=v;
                Tell("Сорван крепёж • "+part.partID);
            }
        }
        if (Mathf.Abs(chassis.mass-mass)>.01f)
        {
            chassis.mass=mass;
            chassis.centerOfMass=weighted/mass;
            chassis.inertiaTensorRotation=Quaternion.identity;
            chassis.inertiaTensor=new Vector3(mass*.55f,mass*1.52f,mass*1.28f)*(Size*Size);
        }
        for (int i=0;i<liquids.Length;i++)
        {
            float extra=Mathf.Max(0,state.litres[i]-capacities[i]);
            float leak=!Fixed(vessels[i]) ? .065f : 0;
            if (i==2 && (!Fixed("Патрубок 1") || !Fixed("Патрубок 2"))) leak+=.035f;
            if (i==3)
            {
                bool closed=LinesReady();
                foreach (var wheel in wheels) closed &= wheel.caliper.isBolted;
                if (!closed || state.litres[3]<.3f) state.bled=false;
                if (!closed) leak+=.02f;
            }
            if (i==0 && !Fixed("Топливопровод")) leak+=.03f;
            if (i==1 && (!Fixed("Масляный фильтр") || !Fixed("Прокладка поддона"))) leak+=.012f;
            if (i==4 && !Fixed("Крышка КПП")) leak+=.04f;
            state.litres[i]=Mathf.Max(0,state.litres[i]-leak-Mathf.Min(extra,.005f));
        }
        if (!running)
        {
            if (lights || fan || tape) state.battery=Mathf.Max(0,state.battery-.00028f);
            state.warmth=Mathf.MoveTowards(state.warmth,18,.12f);
            return;
        }
        string fault=Fault();
        if (fault!=null) { running=false; Tell(fault); return; }
        bool belt=Fixed("serpentine belt");
        bool cooled=belt && Fixed("water_punp") && Fixed("Термостат") && state.litres[2]>3;
        state.warmth=Mathf.MoveTowards(state.warmth,cooled?90:165,.24f+throttle*.3f);
        state.battery=Mathf.Clamp01(state.battery+(belt && Fixed("alternator") && Fixed("Жгут • Генератор")?.0007f:-.00045f));
        if (state.litres[1]<1.4f || !Fixed("Масляный насос") || !Fixed("Масляный фильтр"))
            state.damage+=.019f;
        if (state.litres[1]>4.55f || state.warmth>115 || rpm>7200) state.damage+=.006f;
        if (!Fixed("Воздушный фильтр") || Mathf.Abs(state.timing)>.1f) state.damage+=.0002f;
        if (state.litres[4]<1 && gear!=0) Part("Картер КПП").condition=Mathf.Max(0,Part("Картер КПП").condition-.002f);
        if (state.damage>=.95f)
        {
            state.seized=true;
            running=false;
            Part("crankshaft").condition=0;
            Tell("Стук. Двигатель заклинил.");
        }
    }

    private static readonly string[] lines={"Тормозная трубка 1","Тормозная трубка 2","Тормозная трубка 3","Тормозная трубка 4"};
    private bool LinesReady()
    {
        foreach (var line in lines) if (!Fixed(line)) return false;
        return Fixed("Главный тормозной цилиндр");
    }

    private void BuildSound()
    {
        const int length=1600;
        var samples=new float[length];
        for(int i=0;i<length;i++)
        {
            float t=2*Mathf.PI*i/length;
            samples[i]=.33f*Mathf.Sin(2*t)+.18f*Mathf.Sin(4*t)+.1f*Mathf.Sin(7*t)+.08f*Mathf.Sin(13*t);
        }
        motorClip=AudioClip.Create("Marussia inline four",length,1,48000,false);
        motorClip.SetData(samples,0);
        engineSound=frame.gameObject.AddComponent<AudioSource>();
        engineSound.clip=motorClip;
        engineSound.loop=true;
        engineSound.spatialBlend=1;
        engineSound.minDistance=2;
        var noise=new float[7200];
        var random=new System.Random(1986);
        for (int i=0;i<noise.Length;i++)
        {
            float t=i/48000f;
            noise[i]=(float)Math.Exp(-68*t)*(.44f*Mathf.Sin(2*Mathf.PI*973*t)+.31f*(float)(random.NextDouble()*2-1));
        }
        rattleClip=AudioClip.Create("Marussia • люфт",noise.Length,1,48000,false);
        rattleClip.SetData(noise,0);
        rattle=frame.gameObject.AddComponent<AudioSource>();
        rattle.clip=rattleClip;
        rattle.loop=true;
        rattle.spatialBlend=1;
        rattle.minDistance=2;
    }
}
