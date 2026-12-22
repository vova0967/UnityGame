using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// The scene owns the original car and its parts. Extra parts are constructed
// once per session so authored FBX and prefab overrides stay editable.
[DefaultExecutionOrder(180)]
public sealed partial class MarussiaGarage : MonoBehaviour
{
    public Rigidbody chassis;
    public CarSuspensionSystem left, right;
    public WrenchTool spanner;
    public Transform checkout;
    private Transform frame;
    private CameraRayManager player;
    private readonly List<CarPart> parts = new List<CarPart>();
    private readonly List<PartSlot> slots = new List<PartSlot>();
    private readonly Dictionary<CarPart,string> ids = new Dictionary<CarPart,string>();
    private readonly Dictionary<CarPart,string> sources = new Dictionary<CarPart,string>();
    private readonly Dictionary<CarPart,int> prices = new Dictionary<CarPart,int>();
    private readonly MarussiaCorner[] wheels = new MarussiaCorner[4];
    private readonly Dictionary<Color, Material> palette = new Dictionary<Color, Material>();
    private Vector3 garage;
    private bool stands = true;
    // Physics uses real distances. Source sockets are in design units in the datum frame.
    internal const float Size = 1.25f;
    private const float Scale = .82f * Size / 1.127361f;
    private static Vector3 DatumShift => new Vector3(-2.05f, 0, .564f) * (Size - 1f);
    private static readonly Color Steel = new Color(.32f,.34f,.36f);
    private static readonly Color Black = new Color(.083f,.074f,.076f);
    private static readonly Color Wine = new Color(.38f,.072f,.104f);
    private static readonly Color Brass = new Color(.77f,.47f,.17f);
    private readonly Dictionary<string,CarPart> indexed = new Dictionary<string,CarPart>();
    private CarPart Part(string id)
    {
        if (indexed.TryGetValue(id, out var cached)) return cached;
        foreach (var part in parts)
            if (part.partID == id) return indexed[id] = part;
        return null;
    }
    private PartSlot Slot(string id) => slots.Find(p => p.targetPartID == id);
    private bool Fixed(string id)
    {
        var p=Part(id);
        return p && p.IsAttached && p.isBolted && p.condition>.01f;
    }

    private void Start()
    {
        if (!chassis || !left || !right || !spanner)
        {
            Debug.LogError("Marussia — проверьте ссылки на кузов, подвеску и ключ.", this);
            enabled = false;
            return;
        }
        player = FindAnyObjectByType<CameraRayManager>();
        if (!PrepareAssembly()) return;
        BuildTools();
        if (player) gameObject.AddComponent<MarussiaWrenchGuide>().Bind(player);
        foreach (CarPart part in parts)
        {
            part.condition = UnityEngine.Random.Range(.48f, .98f);
            if (part.partID=="wheel") part.imbalance=UnityEngine.Random.Range(.003f,.022f);
            if (part.requiredParentParts==null) part.requiredParentParts=Array.Empty<CarPart>();
            part.Rebind();
        }
        InitService();
        AnimateMotor(0);
        Debug.Log($"Marussia • {parts.Count} деталей, {slots.Count} мест. F6 — гараж, J — опоры, F — за руль.");
    }

    private bool PrepareAssembly()
    {
        parts.AddRange(GetComponentsInChildren<CarPart>(true));
        slots.AddRange(GetComponentsInChildren<PartSlot>(true));
        if (!ExistingPartsReady())
        {
            Debug.LogError("Marussia — не найдены штатные детали или точки подвески. Проверьте иерархию CAR.",this);
            enabled=false;
            return false;
        }
        left.enabled = right.enabled = false;
        chassis.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        chassis.isKinematic = true;
        chassis.transform.localScale *= Scale;
        foreach (var p in parts)
        {
            p.transform.localScale *= Scale;
            p.isSuspensionPart = false;
            if (!p.TryGetComponent<Rigidbody>(out _)) p.gameObject.AddComponent<Rigidbody>();
        }
        frame = new GameObject("Marussia • datum").transform;
        frame.SetParent(chassis.transform, false);
        frame.localRotation = Quaternion.LookRotation(Vector3.left, Vector3.forward);
        frame.localScale = Vector3.one * Size / chassis.transform.lossyScale.x;
        // Scale around the centre of the tyre contact patches, not the nose.
        chassis.transform.position += chassis.transform.rotation * DatumShift;
        garage = frame.TransformPoint(0,0,-2.05f);
        chassis.interpolation = RigidbodyInterpolation.Interpolate;
        chassis.centerOfMass = LocalMassPoint(garage);
        // Keep the original floor proxy above the contact patch even at full bump.
        foreach (var box in chassis.GetComponents<BoxCollider>())
        {
            float bottom = box.center.z - box.size.z*.5f;
            float limit = -.397f*Size/chassis.transform.lossyScale.z;
            if (bottom < limit) box.center += Vector3.forward*(limit-bottom);
        }
        BuildChassis();
        BuildMotor();
        BuildCabin();
        LinkParts();
        return true;
    }

    private bool ExistingPartsReady()
    {
        foreach (var id in new[]{"subframe","engine block","crankshaft","camshaft","fuel _ramp","Oil_pan",
            "valvetrain","valvetrainCOVER","Downpipe","water_punp","bumperFront","serpentine belt"})
            if (!Part(id)) return false;
        if (slots.Count(s=>s.targetPartID=="Main_bearing_cap")!=5 ||
            slots.Count(s=>s.targetPartID=="spark_plug")!=4) return false;
        for (int i=1;i<=4;i++) if (!Slot("piston "+i) || !Part("piston "+i)) return false;
        foreach (var axle in new[]{left,right})
        {
            string suffix=axle==left?"L":"R";
            var shock=Part("shock absorber"+suffix);
            if (!axle.topArm || !axle.bottomArm || !axle.wheelHub || !shock ||
                !shock.GetComponent<CarShockAbsorber>() || !Slot(shock.partID) ||
                !Part("BrakeDiskForward"+suffix) || !axle.topArm.transform.Find("Joint_To_Hub") ||
                !axle.bottomArm.transform.Find("Joint_To_Hub") || !axle.bottomArm.transform.Find("Shock_Lower_Mount_Point") ||
                !axle.wheelHub.transform.Find("Top_Mount_Point") || !axle.wheelHub.transform.Find("Bottom_Mount_Point") ||
                !axle.wheelHub.transform.Find("Steering_Axis") ||
                !axle.wheelHub.GetComponentsInChildren<PartSlot>(true).Any(s=>s.targetPartID=="wheel")) return false;
        }
        return true;
    }

    private Transform Shape(Transform parent, string label, Vector3 pos, Vector3 size, Color tint,
        PrimitiveType shape = PrimitiveType.Cube, bool solid = false)
    {
        var obj = GameObject.CreatePrimitive(shape);
        obj.name = label;
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = pos;
        obj.transform.localScale = size;
        var col = obj.GetComponent<Collider>();
        if (!solid) { col.enabled = false; if (Application.isPlaying) Destroy(col); }
        if (!palette.TryGetValue(tint, out Material mat))
        {
            var template = spanner.GetComponentInChildren<MeshRenderer>(true);
            Shader shader = Shader.Find("HDRP/Lit");
            mat = shader ? new Material(shader) : new Material(template.sharedMaterial);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
            else mat.color = tint;
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", tint == Steel ? .65f : .03f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", tint == Wine ? .1f : .34f);
            palette.Add(tint,mat);
        }
        obj.GetComponent<Renderer>().sharedMaterial = mat;
        return obj.transform;
    }

    private PartSlot Socket(string id, Transform parent, Vector3 position, float radius = .11f)
    {
        var node = new GameObject("Slot • " + id);
        node.layer = 10;
        node.transform.SetParent(parent, false);
        node.transform.position = parent.position + parent.rotation * (position * Size);
        node.transform.localScale = Vector3.one * Size / parent.lossyScale.x;
        var trigger = node.AddComponent<SphereCollider>();
        trigger.isTrigger = true;
        trigger.radius = radius;
        var slot = node.AddComponent<PartSlot>();
        slot.targetPartID = id;
        slots.Add(slot);
        return slot;
    }

    private CarPart Make(string id, Vector3 pos, Vector3 size, float mass, int bolts = 2,
        int mm = 13, Transform parent = null, string source = "Гараж", Color? color = null,
        PrimitiveType shape = PrimitiveType.Cube)
    {
        var root = new GameObject(id);
        root.SetActive(false);
        root.layer = 3;
        root.transform.SetParent(transform, true);
        root.transform.position = garage;
        root.transform.localScale *= Size;
        var rb = root.AddComponent<Rigidbody>();
        rb.mass = mass;
        var shell = root.AddComponent<BoxCollider>();
        shell.size = Vector3.Max(new Vector3(.045f,.045f,.045f),size);
        root.AddComponent<ItemInfo>().itemName = id;
        Shape(root.transform, id, Vector3.zero, shape == PrimitiveType.Cylinder ?
            new Vector3(size.x,size.y*.5f,size.z) : size, color ?? Steel, shape);
        var part = root.AddComponent<CarPart>();
        part.partID = id;
        part.requiredParentParts = Array.Empty<CarPart>();
        parts.Add(part);
        sources.Add(part, source);
        if (source == "Магазин") prices.Add(part, Mathf.CeilToInt(10 + mass*2));
        AddFasteners(part, bolts, mm, size);
        Socket(id, parent ? parent : frame, pos);
        return part;
    }

    private void AddFasteners(CarPart part, int count, int mm, Vector3 size)
    {
        part.bolts = new CarBolt[count];
        for (int i=0; i<count; i++)
        {
            var head = new GameObject(mm == 1 ? "Винт" : "Болт " + mm);
            head.SetActive(false);
            head.layer = 6;
            head.transform.SetParent(part.transform,false);
            float scale = part.transform.lossyScale.x;
            head.transform.localScale = Vector3.one / scale;
            head.transform.localPosition = new Vector3(count == 1 ? 0 : (i%2 == 0 ? -.36f : .36f)*size.x,
                size.y*.5f+.0006f, count > 2 ? (i<2 ? -.33f : .33f)*size.z : 0)*(Size/scale);
            head.AddComponent<SphereCollider>().radius = .022f;
            Shape(head.transform,"Головка",Vector3.zero,new Vector3(.027f,.009f,.027f),Brass,PrimitiveType.Cylinder);
            Shape(head.transform,"Метка",Vector3.up*.009f,new Vector3(.021f,.002f,.003f),Black);
            var bolt = head.AddComponent<CarBolt>();
            bolt.SetSize(mm);
            bolt.pushDirection = CarBolt.LocalDirection.Y;
            bolt.pushDistance = .014f / scale;
            bolt.tightenSpeed = 20;
            bolt.UseAxis(CarBolt.LocalDirection.Y);
            part.bolts[i] = bolt;
        }
    }

    private CarPart Copy(CarPart original, string id, string source)
    {
        var clone = Instantiate(original,transform);
        clone.name = clone.partID = id;
        var info = clone.GetComponent<ItemInfo>();
        if (info) { info.itemLocalizationKey = ""; info.itemName = id; }
        clone.requiredParentParts = Array.Empty<CarPart>();
        clone.isSuspensionPart = false;
        parts.Add(clone);
        sources.Add(clone,source);
        clone.gameObject.SetActive(false);
        return clone;
    }

    private void BuildChassis()
    {
        var rearFrame = Make("Задний подрамник",new Vector3(0,-.28f,-3.27f),new Vector3(.91f,.06f,.23f),24,4,19);
        var differential = Make("Редуктор",new Vector3(0,-.21f,-3.27f),new Vector3(.28f,.22f,.28f),21,4,17);
        differential.requiredParentParts = new[]{rearFrame};
        var steeringRack = Make("Рулевая рейка",new Vector3(0,-.21f,-1.07f),new Vector3(1,.052f,.055f),6,2,17);
        steeringRack.requiredParentParts = new[]{Part("subframe")};
        // Clone before adding caliper and pad sockets to the original front hubs.
        for (int n=0;n<4;n++)
        {
            int i=(n+2)%4;
            int side = i%2 == 0 ? -1 : 1;
            var old = side < 0 ? left : right;
            bool rear = i >= 2;
            string suffix = (rear ? " З" : " П") + (side < 0 ? "Л" : "П");
            float z = rear ? -3.27f : -.83f;
            CarPart upper = old.topArm, lower = old.bottomArm, hub = old.wheelHub;
            CarPart shock = Part("shock absorber" + (side < 0 ? "L" : "R"));
            CarPart disc = Part("BrakeDiskForward" + (side < 0 ? "L" : "R"));
            if (rear)
            {
                upper = Copy(upper,"Верхний рычаг"+suffix,"Гараж");
                lower = Copy(lower,"Нижний рычаг"+suffix,"Гараж");
                hub = Copy(hub,"Кулак"+suffix,"Сарай");
                shock = Copy(shock,"Амортизатор"+suffix,"Гараж");
                disc = Copy(disc,"Тормозной диск"+suffix,"Гараж");
                Socket(upper.partID,frame,new Vector3(.43f*side,-.04f,z));
                Socket(lower.partID,frame,new Vector3(.42f*side,-.29f,z));
                Socket(hub.partID,frame,new Vector3(.68f*side,-.05f,z));
                Socket(shock.partID,frame,new Vector3(.57f*side,-.28f,z));
                foreach (var slot in hub.GetComponentsInChildren<PartSlot>(true))
                {
                    if (slot.targetPartID != "wheel") slot.targetPartID = disc.partID;
                    slots.Add(slot);
                }
            }
            var mount = Slot(shock.partID);
            mount.customLowerMount = lower.transform.Find("Shock_Lower_Mount_Point");
            if (rear)
            {
                mount.customUpperMount = new GameObject("Верхняя опора"+suffix).transform;
                mount.customUpperMount.SetParent(frame,false);
                mount.customUpperMount.localPosition = new Vector3(.54f*side,.19f,z);
            }
            var support = rear ? rearFrame : Part("subframe");
            upper.requiredParentParts = lower.requiredParentParts = new[]{support};
            hub.requiredParentParts = new[]{upper,lower};
            shock.requiredParentParts = new[]{lower};
            if (shock.bolts == null || shock.bolts.Length == 0) AddFasteners(shock,2,17,new Vector3(.095f,.04f,.05f));
            var shockVisual = shock.GetComponent<CarShockAbsorber>();
            shockVisual.shockRestLength = .51f*Size;
            shockVisual.compressionIntensity = 1;
            shockVisual.bodyPitchOffset = shockVisual.bodyRollOffset = 0;
            disc.requiredParentParts = new[]{hub};
            var adjuster = Make("Регулируемый патрон"+suffix,new Vector3(0,0,.16f),
                new Vector3(.076f,.056f,.076f),1.2f,2,17,shock.transform,"Магазин",Wine,PrimitiveType.Cylinder);
            prices[adjuster]=45;
            adjuster.installationCheck=()=>!shock.IsAttached;
            var caliper = Make("Суппорт"+suffix,new Vector3(.14f,-.096f*side,-.194f),
                new Vector3(.06f,.09f,.12f),3,2,14,hub.transform);
            var pads = Make("Колодки"+suffix,new Vector3(.132f,-.096f*side,-.194f),
                new Vector3(.035f,.055f,.08f),.5f,0,13,hub.transform,"Магазин",Black);
            pads.requiredParentParts = new[]{disc};
            caliper.requiredParentParts = new[]{disc,pads};
            var link = Make((rear ? "Полуось" : "Рулевая тяга")+suffix,
                new Vector3(.46f*side,-.22f,z-(rear ? 0 :.24f)),new Vector3(.44f,.034f,.034f),3,2,17);
            link.requiredParentParts = new[]{hub,rear ? differential : steeringRack};
            PartSlot wheelSlot = hub.GetComponentsInChildren<PartSlot>(true).First(q=>q.targetPartID=="wheel");
            wheelSlot.requirement = rim => caliper.isBolted && link.isBolted && shock.isBolted &&
                rim.GetComponentInChildren<PartSlot>() is PartSlot tire && tire.Occupant;
            wheels[i] = new MarussiaCorner(frame,chassis,side,rear,upper,lower,hub,shock,disc,caliper,link,adjuster,wheelSlot);
        }
    }

    private void BuildMotor()
    {
        Transform block = Part("engine block").transform;
        var bearings = new List<CarPart>();
        for (int i=0;i<5;i++)
            bearings.Add(Make("Вкладыш "+(i+1),new Vector3((i-2)*.13f,0,-.116f),
                new Vector3(.026f,.069f,.065f),.08f,0,13,block,"Гараж",Brass,PrimitiveType.Cylinder));
        // The bearing seats are centred on the authored main caps, perpendicular to the crank.
        var capSlots=slots.Where(s=>s.targetPartID=="Main_bearing_cap")
            .OrderBy(s=>s.transform.localPosition.x).ToArray();
        for (int i=0;i<bearings.Count;i++)
        {
            var bearing=Slot(bearings[i].partID).transform;
            bearing.localPosition=capSlots[i].transform.localPosition+Vector3.forward*.00017f;
            bearing.localRotation=Quaternion.Euler(0,0,90);
            bearings[i].transform.GetChild(0).localScale=new Vector3(.069f,.013f,.069f);
            bearings[i].GetComponent<BoxCollider>().size=new Vector3(.069f,.026f,.069f);
        }
        var crank = Part("crankshaft");
        var pistons = parts.Where(p=>p.partID.StartsWith("piston ")).ToArray();
        crank.requiredParentParts = pistons.Concat(bearings).ToArray();
        crank.requireParentsToBeBolted = false;
        crank.retainers = parts.Where(p=>p.partID=="Main_bearing_cap").ToArray();
        foreach (var cap in crank.retainers)
        {
            cap.requiredParentParts = new[]{crank};
            cap.requireParentsToBeBolted = false;
        }
        for (int i=0;i<4;i++)
        {
            pistonSlots[i]=Slot("piston "+(i+1)).transform;
            Part("piston "+(i+1)).installationCheck = () => !crank.IsAttached;
        }
        var cam = Part("camshaft");
        cam.retainers = parts.Where(p=>p.partID=="cam_caps").ToArray();
        Part("fuel _ramp").requiredParentParts = parts.Where(p=>p.partID=="fuel _njectors").ToArray();
        Part("Oil_pan").requiredParentParts = new[]{crank}.Concat(pistons).Concat(new[]{
            Make("Прокладка поддона",new Vector3(0,0,-.141f),new Vector3(.63f,.31f,.005f),.11f,0,13,block,"Гараж",Black),
            Make("Масляный насос",new Vector3(-.26f,0,-.145f),new Vector3(.11f,.12f,.09f),2,2,12,block)
        }).ToArray();
        Part("valvetrain").requiredParentParts = new[]{
            Make("Прокладка ГБЦ",new Vector3(0,0,.079f),new Vector3(.68f,.32f,.004f),.2f,0,13,block,"Гараж",Black)};
        Part("valvetrainCOVER").requiredParentParts = new[]{cam,Part("valvetrain")};
        Make("Масляный фильтр",new Vector3(0,.19f,-.076f),new Vector3(.088f,.1f,.088f),.5f,1,17,block,"Магазин",Wine,PrimitiveType.Cylinder);
        Make("Маховик",new Vector3(.382f,0,-.12f),new Vector3(.052f,.31f,.31f),9,4,19,block)
            .requiredParentParts=new[]{crank};
        Make("Сцепление",new Vector3(.417f,0,-.12f),new Vector3(.023f,.27f,.27f),4,4,14,block)
            .requiredParentParts = new[]{Part("Маховик")};
        foreach (string id in new[]{"Маховик","Сцепление"})
        {
            var mesh=Part(id).transform.GetChild(0);
            mesh.GetComponent<Renderer>().enabled=false;
            float radius=id=="Маховик"?.155f:.135f;
            Shape(Part(id).transform,"Диск",Vector3.zero,new Vector3(radius*2,id=="Маховик"?.026f:.0115f,radius*2),
                id=="Маховик"?Steel:Black,PrimitiveType.Cylinder).localRotation=Quaternion.Euler(0,0,90);
            int i=0;
            foreach (var bolt in Part(id).bolts)
            {
                bolt.transform.localPosition=Vector3.right*(id=="Маховик"?.034f:.02f)+
                    Quaternion.Euler(i++*90,0,0)*(Vector3.up*radius*.68f);
                bolt.transform.localRotation=Quaternion.Euler(0,0,-90);
                bolt.pushDirection=CarBolt.LocalDirection.X;
            }
        }
        Make("Стартер",new Vector3(.31f,.205f,-.08f),new Vector3(.17f,.11f,.11f),4,2,14,block,"Сарай");
        Make("Турбина",new Vector3(.06f,.295f,.085f),new Vector3(.22f,.16f,.19f),8,4,17,block,"Свалка",Steel,PrimitiveType.Cylinder)
            .requiredParentParts = new[]{Part("Downpipe")};
        Socket("serpentine belt",block,new Vector3(-.42f,0,0));
        Make("Термостат",new Vector3(-.265f,-.19f,.04f),new Vector3(.08f,.072f,.074f),.4f,2,10,block);
        Make("Радиатор",new Vector3(0,-.014f,-.315f),new Vector3(.73f,.39f,.045f),5,4,12);
        for (int i=0;i<2;i++)
            Make("Патрубок "+(i+1),new Vector3(.21f*(i*2-1),.093f-i*.24f,-.42f),new Vector3(.046f,.044f,.19f),.4f,2,1,null,"Гараж",Black)
                .requiredParentParts = new[]{Part("Радиатор"),Part("water_punp")};
        Make("Воздушный фильтр",new Vector3(-.48f,.075f,-.91f),new Vector3(.24f,.18f,.24f),1,2,1,null,"Магазин",Black);
        Make("Топливный бак",new Vector3(0,-.22f,-3.65f),new Vector3(.79f,.18f,.41f),12,4,14);
        Make("Бензонасос",new Vector3(.23f,-.11f,-3.68f),new Vector3(.11f,.08f,.11f),1,2,10,null,"Сосед")
            .requiredParentParts = new[]{Part("Топливный бак")};
        Make("Топливопровод",new Vector3(-.35f,-.29f,-2.16f),new Vector3(.012f,.012f,2.52f),1,2,10);
        Make("Выхлопная труба",new Vector3(-.26f,-.36f,-2.29f),new Vector3(.055f,.055f,2.64f),6,2,14);
        Make("Глушитель",new Vector3(-.26f,-.33f,-3.68f),new Vector3(.19f,.115f,.37f),5,2,14);
        Make("Главный тормозной цилиндр",new Vector3(.41f,.09f,-1.23f),new Vector3(.17f,.118f,.14f),2);
        Make("Насос ГУР",new Vector3(-.285f,.23f,-.075f),new Vector3(.132f,.128f,.105f),3,2,12,block);
        for(int i=0;i<4;i++)
            Make("Тормозная трубка "+(i+1),new Vector3(wheels[i].side*.48f,-.265f,wheels[i].axle),
                new Vector3(.36f,.015f,.015f),.2f,2,10);
        var gearbox = Make("Картер КПП",new Vector3(0,-.187f,-1.57f),new Vector3(.273f,.245f,.55f),17,4,17);
        // Open casting so the player can see the gear set until the lid is bolted on.
        gearbox.transform.GetChild(0).GetComponent<Renderer>().enabled=false;
        Shape(gearbox.transform,"Дно",new Vector3(0,-.116f,0),new Vector3(.273f,.014f,.55f),Steel);
        foreach (int side in new[]{-1,1})
        {
            Shape(gearbox.transform,"Стенка",new Vector3(side*.13f,0,0),new Vector3(.013f,.234f,.55f),Steel);
            Shape(gearbox.transform,"Торец",new Vector3(0,0,side*.267f),new Vector3(.26f,.234f,.014f),Steel);
        }
        var shaft = Make("Первичный вал",new Vector3(-.054f,0,.038f),new Vector3(.038f,.04f,.41f),3,0,13,gearbox.transform);
        var shaft2 = Make("Вторичный вал",new Vector3(.051f,0,0),new Vector3(.043f,.042f,.49f),4,0,13,gearbox.transform);
        var gears = new List<CarPart>();
        for(int i=0;i<6;i++)
        {
            var gearPart = Make("Шестерня "+(i==5?"R":(i+1).ToString()),new Vector3(.05f,.015f,.176f-i*.065f),
                new Vector3(.125f,.125f,.031f),.8f,0,13,gearbox.transform);
            gearPart.requiredParentParts = new[]{shaft,shaft2};
            var mesh=gearPart.transform.GetChild(0);
            mesh.GetComponent<Renderer>().enabled=false;
            float radius=.063f-.004f*i;
            Shape(gearPart.transform,"Венец",Vector3.zero,new Vector3(radius*2,.015f,radius*2),
                Steel,PrimitiveType.Cylinder).localRotation=Quaternion.Euler(90,0,0);
            Shape(gearPart.transform,"Ступица",Vector3.zero,new Vector3(.053f,.021f,.053f),
                Brass,PrimitiveType.Cylinder).localRotation=Quaternion.Euler(90,0,0);
            gears.Add(gearPart);
        }
        var lid = Make("Крышка КПП",new Vector3(0,.132f,0),new Vector3(.28f,.02f,.55f),2,4,12,gearbox.transform);
        lid.requiredParentParts = gears.ToArray();
        gearbox.installationCheck = () => lid.isBolted;
        gearbox.requiredParentParts = new[]{Part("engine block"),Part("Сцепление")};
        Make("Кардан",new Vector3(0,-.22f,-2.49f),new Vector3(.074f,.074f,1.3f),9,4,17)
            .requiredParentParts = new[]{gearbox,Part("Редуктор")};
        Make("АКБ",new Vector3(.473f,.01f,-.64f),new Vector3(.225f,.21f,.31f),15,2,10,null,"Магазин",Black);
        Make("Блок предохранителей",new Vector3(.51f,.124f,-1.015f),new Vector3(.19f,.07f,.13f),.6f,2,1,null,"Дом",Black);
        for(int i=0;i<4;i++)
            Make("Предохранитель "+(i+1),new Vector3(.45f+.04f*i,.17f,-1.015f),new Vector3(.025f,.03f,.025f),.02f,0,13,null,"Гараж",Wine)
                .requiredParentParts = new[]{Part("Блок предохранителей")};
        string[] circuits = {"Масса","Стартер","Зажигание","Генератор","Бензонасос","Салон"};
        for (int i=0;i<circuits.Length;i++)
            Make("Жгут • "+circuits[i],new Vector3(.3f+i*.03f,.122f,-.865f),new Vector3(.013f,.013f,.36f),.18f,2,10,null,"Гараж",i==0?Black:Wine)
                .requiredParentParts = new[]{Part("АКБ"),Part("Блок предохранителей")};
    }

    private void LinkParts()
    {
        foreach (var group in parts.GroupBy(p=>p.partID))
        {
            int ordinal = 0;
            foreach (var p in group) ids[p] = p.partID+"#"+(++ordinal);
        }
        foreach (var p in parts)
        {
            if (p.partID=="ignition_coil") p.bolts=p.GetComponentsInChildren<CarBolt>(true);
            if (p.partID=="Hood") AddFasteners(p,2,12,new Vector3(.33f,.02f,.88f));
            if (p.partID=="fogLightsR" || p.partID=="fogLightsL") p.requiredParentParts=new[]{Part("bumperFront")};
            if (p.partID=="spark_plug") p.bolts[0].gameObject.layer=6;
            if (p.bolts==null) continue;
            foreach (var bolt in p.bolts)
            {
                if (!bolt) continue;
                bolt.gameObject.layer=6;
                if (p.partID=="wheel") bolt.SetSize(19);
                if (p.partID=="spark_plug") bolt.SetSize(16);
                if (p.partID=="ignition_coil") bolt.SetSize(8);
                if (p.partID=="Oil_pan") bolt.SetSize(10);
                if (p.partID=="crankshaft_pulley") bolt.SetSize(22);
                if (p.partID=="Main_bearing_cap" || p.partID=="Rod cap") bolt.SetSize(17);
            }
        }
        foreach (var slot in slots)
        {
            var owner=slot.GetComponentInParent<CarPart>(true);
            if (!owner) continue;
            if (slot.targetPartID=="ignition_coil")
            {
                var spark=slots.Where(s=>s.targetPartID=="spark_plug")
                    .OrderBy(s=>Mathf.Abs(s.transform.localPosition.x-slot.transform.localPosition.x)).First();
                slot.requirement=part=>spark.Occupant && spark.Occupant.isBolted;
                spark.canRemove=()=>!slot.Occupant;
            }
            if (slot.targetPartID=="Main_bearing_cap" || slot.targetPartID=="Rod cap")
                slot.canRemove=()=>!Part("Oil_pan").IsAttached;
            if (slot.targetPartID=="cam_caps") slot.canRemove=()=>!Part("valvetrainCOVER").IsAttached;
            if (slot.targetPartID=="Rod cap")
            {
                owner.retainerSlot=slot;
                slot.requirement = part => owner.IsAttached;
            }
            if (slot.targetPartID=="tires") slot.requirement = part => !owner.IsAttached;
            if (owner.partID=="Картер КПП") slot.requirement = part => !owner.IsAttached;
        }
    }

    private readonly List<WrenchTool> tools = new List<WrenchTool>();
    private void BuildTools()
    {
        tools.Add(spanner);
        int index=0;
        foreach (int mm in new[]{8,10,12,14,16,17,19,22,1})
        {
            var tool=Instantiate(spanner,spanner.transform.position+Vector3.up*.12f+
                Vector3.right*((index%3-1)*.39f)+Vector3.forward*((index/3+1)*.18f),spanner.transform.rotation);
            index++;
            tool.name=mm==1?"Отвёртка":"Ключ "+mm+" мм";
            tool.SetSizeMm(mm);
            var info=tool.GetComponent<ItemInfo>() ?? tool.gameObject.AddComponent<ItemInfo>();
            info.itemLocalizationKey="";
            info.itemName=tool.name;
            if (mm==1)
            {
                foreach (var mesh in tool.GetComponentsInChildren<Renderer>()) mesh.enabled=false;
                Transform rod=Shape(tool.transform,"Сталь",Vector3.zero,Vector3.one,Steel,PrimitiveType.Cylinder);
                rod.position=(tool.WorkPoint.position+tool.transform.position)*.5f;
                Vector3 v=tool.WorkPoint.position-tool.transform.position;
                if (v.sqrMagnitude>.00001f) rod.up=v;
                rod.localScale=new Vector3(.009f,Mathf.Max(.065f,v.magnitude*.5f),.009f)/tool.transform.lossyScale.x;
                Shape(tool.transform,"Рукоять",Vector3.zero,new Vector3(.034f,.053f,.034f)/tool.transform.lossyScale.x,Wine,PrimitiveType.Cylinder).rotation=rod.rotation;
            }
            tools.Add(tool);
        }
    }
}
