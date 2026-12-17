using UnityEngine;

public sealed partial class MarussiaGarage
{
    private CarPart seat, dash, steeringWheel, lever, glovebox, radio, handbrake;
    private readonly Transform[] needles=new Transform[4], pedals=new Transform[3], blades=new Transform[2];
    private readonly Light[] beams=new Light[2];
    private bool lights, wipers, beltOn, gloveOpen, fan, tape;
    private int indicator;
    private float seatOffset;
    private Vector2 shift;
    private bool shifting;
    private Transform cameraTransform, savedCameraParent;
    private Vector3 savedCameraPosition;
    private Quaternion savedCameraRotation;
    private cameralLoock look;
    private CharacterController walker;

    private void BuildCabin()
    {
        dash=Make("Панель приборов",new Vector3(0,.177f,-1.47f),new Vector3(1.48f,.205f,.282f),9,4,10,null,"Гараж",Black);
        Shape(dash.transform,"Полоса",new Vector3(0,-.061f,-.143f),new Vector3(1.43f,.017f,.012f),Wine);
        for(int i=0;i<2;i++)
        {
            int side=i==0?1:-1;
            var chair=Make(i==0?"Правое кресло":"Левое кресло",new Vector3(side*.39f,-.035f,-2.14f),
                new Vector3(.514f,.145f,.51f),13,4,14,null,"Гараж",Wine);
            if(i==0) seat=chair;
            Shape(chair.transform,"Спинка",new Vector3(0,.272f,-.218f),new Vector3(.5f,.61f,.132f),Wine).localRotation=Quaternion.Euler(-9,0,0);
            Shape(chair.transform,"Подголовник",new Vector3(0,.65f,-.28f),new Vector3(.28f,.15f,.14f),Wine);
            for (int j=-3;j<=3;j++)
                Shape(chair.transform,"Велюр",new Vector3(j*.053f,.31f,-.137f),new Vector3(.047f,.43f,.04f),new Color(.44f,.083f,.117f)).localRotation=Quaternion.Euler(-9,0,0);
            foreach (int flank in new[]{-1,1})
                Shape(chair.transform,"Боковина",new Vector3(flank*.218f,.27f,-.146f),new Vector3(.073f,.51f,.117f),Wine);
            string suffix=i==0?" П":" Л";
            Make("Ремень"+suffix,new Vector3(side*.707f,.18f,-2.31f),new Vector3(.05f,.64f,.033f),1,2,17,null,"Гараж",Black);
            Make("Козырёк"+suffix,new Vector3(side*.395f,.817f,-1.994f),new Vector3(.375f,.116f,.025f),.2f,2,1,null,"Дом",Wine);
            Make("Ручка стекла"+suffix,new Vector3(side*.799f,.032f,-1.822f),new Vector3(.045f,.11f,.027f),.14f,1,1);
            Make("Зеркало"+suffix,new Vector3(side*.969f,.463f,-1.615f),new Vector3(.18f,.118f,.065f),.7f,2,10,null,"Гараж",Steel);
            var blade=Make("Дворник"+suffix,new Vector3(i==0?.625f:-.078f,.384f,-1.212f),new Vector3(.48f,.021f,.02f),.35f,1,12,null,"Гараж",Black);
            blades[i]=blade.transform;
            var lamp=new GameObject("Фара").AddComponent<Light>();
            lamp.transform.SetParent(frame,false);
            lamp.transform.localPosition=new Vector3(side*.61f,.219f,.015f);
            lamp.type=LightType.Spot;
            lamp.range=40;
            lamp.spotAngle=57;
            lamp.intensity=10;
            lamp.enabled=false;
            beams[i]=lamp;
        }
        var instruments=Make("Комбинация приборов",new Vector3(.39f,.286f,-1.647f),
            new Vector3(.48f,.163f,.056f),1,2,1,null,"Дом",Black);
        instruments.requiredParentParts=new[]{dash};
        for(int i=0;i<4;i++)
        {
            float diameter=i<2?.132f:.076f;
            float x=new[]{-.074f,.074f,-.188f,.188f}[i];
            Vector3 center=new Vector3(x,0,-.033f);
            Shape(instruments.transform,"Шкала",center,new Vector3(diameter,.004f,diameter),Steel,PrimitiveType.Cylinder).localRotation=Quaternion.Euler(90,0,0);
            Transform pivot=new GameObject("Стрелка").transform;
            pivot.SetParent(instruments.transform,false);
            pivot.localPosition=center-Vector3.forward*.008f;
            needles[i]=pivot;
            Shape(pivot,"Указатель",Vector3.up*diameter*.21f,new Vector3(.003f,diameter*.44f,.002f),Color.red);
            for(int j=0;j<=10;j++)
            {
                var rot=Quaternion.Euler(0,0,130-j*26);
                Shape(instruments.transform,"Деление",center+rot*Vector3.up*(diameter*.44f)-Vector3.forward*.005f,
                    new Vector3(.002f,.008f,.002f),Brass).localRotation=rot;
            }
        }
        steeringWheel=Make("Руль",new Vector3(.39f,.301f,-1.844f),new Vector3(.092f,.085f,.081f),2,1,19,null,"Гараж",Black);
        steeringWheel.requiredParentParts=new[]{Part("Рулевая рейка")};
        for(int i=0;i<36;i++)
        {
            var rot=Quaternion.Euler(0,0,10*i);
            Shape(steeringWheel.transform,"Обод",rot*Vector3.up*.167f,new Vector3(.034f,.028f,.028f),Black).localRotation=rot;
            if (i%12==6) Shape(steeringWheel.transform,"Спица",rot*Vector3.up*.089f,new Vector3(.031f,.158f,.017f),Steel).localRotation=rot;
        }
        for(int i=0;i<3;i++)
        {
            var pedal=Make(new[]{"Педаль сцепления","Педаль тормоза","Педаль газа"}[i],
                new Vector3(.248f+.131f*i,-.173f,-1.534f),new Vector3(.079f,.135f,.027f),.55f,2,12,null,"Гараж",Black);
            pedals[i]=pedal.transform;
        }
        lever=Make("Рычаг КПП",new Vector3(0,.024f,-1.89f),new Vector3(.024f,.28f,.024f),.6f,2,12);
        Shape(lever.transform,"Рукоять",Vector3.up*.147f,Vector3.one*.071f,Black,PrimitiveType.Sphere);
        handbrake=Make("Ручник",new Vector3(.071f,-.014f,-2.251f),new Vector3(.041f,.047f,.29f),1,2,13,null,"Гараж",Black);
        Make("Замок зажигания",new Vector3(.535f,.105f,-1.663f),new Vector3(.072f,.072f,.075f),.3f,2,1).requiredParentParts=new[]{dash};
        Make("Ключ зажигания",new Vector3(.535f,.105f,-1.745f),new Vector3(.035f,.023f,.081f),.04f,0,13,null,"Дом",Brass).requiredParentParts=new[]{Part("Замок зажигания")};
        radio=Make("Кассетная магнитола",new Vector3(0,.155f,-1.634f),new Vector3(.192f,.075f,.12f),1,2,1,null,"Сосед",Black);
        radio.requiredParentParts=new[]{dash};
        Shape(radio.transform,"Кассета",new Vector3(0,.012f,-.062f),new Vector3(.118f,.017f,.008f),Steel);
        glovebox=Make("Бардачок",new Vector3(-.408f,.06f,-1.622f),new Vector3(.445f,.145f,.036f),1,2,1,null,"Гараж",Wine);
        glovebox.requiredParentParts=new[]{dash};
        Make("Печка",new Vector3(0,.026f,-1.469f),new Vector3(.24f,.137f,.25f),3,2,10,null,"Сарай",Black);
        Make("Бачок омывателя",new Vector3(-.55f,.015f,-.53f),new Vector3(.122f,.24f,.141f),.5f,2,10);
    }

    private void EnterCar()
    {
        if (!seat.isBolted || !player || !player.controller || player.HasBusyHands) { Tell("Проверь правое кресло и освободи руки.");return; }
        view=Vector2.zero;
        cameraTransform=player.transform;
        look=player.GetComponent<cameralLoock>();
        walker=player.controller.controller;
        savedCameraParent=cameraTransform.parent;
        savedCameraPosition=cameraTransform.localPosition;
        savedCameraRotation=cameraTransform.localRotation;
        player.controller.FreezeController(true);
        if (walker) walker.enabled=false;
        if (look) look.enabled=false;
        player.enabled=false;
        cameraTransform.SetParent(frame,true);
        Cursor.lockState=CursorLockMode.Locked;
        Cursor.visible=false;
        driving=true;
    }

    private void ExitCar()
    {
        if (!driving) return;
        mirrorIndex=-1;
        driving=starter=shifting=false;
        throttle=brakes=clutch=0;
        parking=true;
        gear=0;
        if (!player || !player.controller || !cameraTransform) return;
        player.controller.transform.position=frame.TransformPoint(1.55f,-.38f,-2.08f);
        cameraTransform.SetParent(savedCameraParent,true);
        cameraTransform.SetLocalPositionAndRotation(savedCameraPosition,savedCameraRotation);
        if (walker) walker.enabled=true;
        if (look) { look.enabled=true; look.ForceSyncRotationOnExit(); }
        player.enabled=true;
        player.controller.FreezeController(false);
    }

    private void DriveInput()
    {
        if (Input.GetKeyDown(KeyCode.F) && speed<.6f && !beltOn) { ExitCar(); return; }
        if (!Fixed("Ремень П")) beltOn=false;
        if (Input.GetKeyDown(KeyCode.B) && Fixed("Ремень П")) beltOn=!beltOn;
        if (Input.GetKeyDown(KeyCode.I))
        {
            if (running) running=false;
            else
            {
                string reason=Fault();
                if (reason==null) starter=true;
                else Tell(reason);
            }
        }
        if (!Input.GetKey(KeyCode.I)) starter=false;
        throttle=Fixed("Педаль газа") && Input.GetKey(KeyCode.W)?1:0;
        brakes=Fixed("Педаль тормоза") && Input.GetKey(KeyCode.S)?1:0;
        bool pressed=Fixed("Педаль сцепления") && Input.GetKey(KeyCode.LeftShift);
        if (handbrake.isBolted && Input.GetKeyDown(KeyCode.Space)) parking=!parking;
        float target=steeringWheel.isBolted?Input.GetAxisRaw("Horizontal")*37:0;
        steer=Mathf.MoveTowards(steer,target,Time.deltaTime*(state.litres[6]>.35f && Fixed("Насос ГУР")?130:70));
        if (pressed && lever.isBolted)
        {
            if (!shifting) { shifting=true;shift=Vector2.zero; }
            shift=Vector2.ClampMagnitude(shift+new Vector2(Input.GetAxis("Mouse X"),Input.GetAxis("Mouse Y"))*.13f,1);
        }
        else if (shifting)
        {
            int column=shift.x<-.33f?0:shift.x>.33f?2:1;
            int next=Mathf.Abs(shift.y)<.31f?0:column*2+(shift.y>0?1:2);
            if (next==6) next=-1;
            if (clutch<.92f) Tell("Выжми сцепление до конца.");
            else if (next!=-1 || speed<1) gear=next;
            shifting=false;
        }
        AccessoriesInput();
        if (Input.GetKeyDown(KeyCode.L)) lights=!lights;
        if (Input.GetKeyDown(KeyCode.V)) wipers=!wipers;
        if (Input.GetKeyDown(KeyCode.Q)) indicator=indicator==-1?0:-1;
        if (Input.GetKeyDown(KeyCode.E)) indicator=indicator==1?0:1;
        if (Input.GetKeyDown(KeyCode.H)) fan=!fan;
        if (Input.GetKeyDown(KeyCode.M)) tape=!tape;
        if (Input.GetKeyDown(KeyCode.G)) gloveOpen=!gloveOpen;
        if (Input.GetKey(KeyCode.PageUp)) seatOffset=Mathf.Min(.1f,seatOffset+Time.deltaTime*.12f);
        if (Input.GetKey(KeyCode.PageDown)) seatOffset=Mathf.Max(-.12f,seatOffset-Time.deltaTime*.12f);
        if (Input.GetKey(KeyCode.C) && state.litres[5]>0) { wipers=true; state.litres[5]=Mathf.Max(0,state.litres[5]-Time.deltaTime*.06f); }
    }

    private void LateUpdate()
    {
        if (!engineSound) return;
        float knock=Mathf.Clamp01(vibration+(running?state.damage:0));
        if (knock>.01f && !rattle.isPlaying) rattle.Play();
        if (knock<=.01f && rattle.isPlaying) rattle.Stop();
        rattle.volume=knock;
        rattle.pitch=Mathf.Clamp(.54f+speed*.04f+rpm*.00025f,.54f,3);
        if (rpm>1 && !engineSound.isPlaying) engineSound.Play();
        if (rpm<1 && engineSound.isPlaying) engineSound.Stop();
        engineSound.pitch=Mathf.Clamp(rpm/1800,.25f,3);
        engineSound.volume=.16f+throttle*.21f+Mathf.Min(.23f,vibration);
        if (seat.IsAttached) seat.transform.localPosition=Vector3.forward*seatOffset;
        if (steeringWheel.IsAttached) steeringWheel.transform.localRotation=Quaternion.Euler(18,0,-steer*9);
        if (glovebox.IsAttached) glovebox.transform.localRotation=Quaternion.Euler(gloveOpen?-72:0,0,0);
        if (handbrake.IsAttached) handbrake.transform.localRotation=Quaternion.Euler(parking?-19:0,0,0);
        if (lever.IsAttached)
        {
            int g=gear==-1?6:gear;
            float x=shifting?shift.x:g==0?0:(g-1)/2-1;
            float y=shifting?shift.y:g==0?0:g%2==1?1:-1;
            lever.transform.localRotation=Quaternion.Euler(16*y,0,-x*14);
        }
        bool power=Circuit(4,"Жгут • Салон");
        AccessoriesTick(power);
        for (int i=0;i<2;i++)
        {
            bool requested=lights && power && Fixed(i==0?"light_R":"light_L");
            beams[i].enabled=popUps[i] == null ? requested : popUps[i].Tick(requested);
            if (blades[i].GetComponent<CarPart>().IsAttached)
                blades[i].localRotation=Quaternion.AngleAxis(power && wipers ? 39*Mathf.Cos(Time.time*5)-39 : 0, new Vector3(0,.78f,.625f));
        }
        for(int i=0;i<3;i++)
            if (pedals[i].GetComponent<CarPart>().IsAttached)
                pedals[i].localRotation=Quaternion.Euler(18-26*(i==0?clutch:i==1?brakes:throttle),0,0);
        for(int i=0;i<4;i++)
        {
            float value=i==0?speed*3.6f/200:i==1?rpm/8000:i==2?state.litres[0]/45:state.warmth/130;
            needles[i].localRotation=Quaternion.Euler(0,0,130-260*Mathf.Clamp01(power?value:0));
        }
        if (driving)
        {
            float shake=Mathf.Min(.017f,vibration*.005f+state.damage*.01f)*Mathf.Sin(Time.time*60);
            cameraTransform.SetLocalPositionAndRotation(new Vector3(.39f,.585f+shake,-2.204f+seatOffset),Quaternion.Euler(8+view.y,view.x,0));
        }
    }
}
