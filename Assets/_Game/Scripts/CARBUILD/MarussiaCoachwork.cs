using System.Collections.Generic;
using UnityEngine;

public sealed partial class MarussiaGarage
{
    private readonly float[] glassRestHeight = { .46f, .46f };
    private Transform coachwork;
    private readonly float[] glassRestWidth = new float[2];
    private readonly PopUpLamp[] popUps = new PopUpLamp[2];

    // The cover and optical unit have different pivots, both in the installed
    // part's local space. Drive them from one reversible 15-frame cycle.
    private sealed class PopUpLamp
    {
        private readonly Transform lid, optics;
        private readonly Quaternion basis;
        private readonly Vector3 rest, travel;
        private float frameTime;

        public PopUpLamp(Transform cover, Transform reflector)
        {
            lid = cover;
            optics = reflector;
            basis = optics.localRotation;
            rest = optics.localPosition;
            travel = basis * Vector3.forward * (.094f * optics.localScale.x);
        }

        public bool Tick(bool requested)
        {
            float target = requested ? 15f : 0f;
            if (frameTime == target) return requested;
            frameTime = Mathf.MoveTowards(frameTime, target, 30f * Time.deltaTime);
            float cover = Mathf.SmoothStep(0f, 1f, frameTime / 11f);
            float slide = Mathf.SmoothStep(0f, 1f, (frameTime - 7f) / 8f);
            lid.localRotation = basis * Quaternion.AngleAxis(-1.125f * Mathf.Rad2Deg * cover, Vector3.right);
            optics.localRotation = basis * Quaternion.AngleAxis(-.157f * Mathf.Rad2Deg * slide, Vector3.right);
            optics.localPosition = rest + travel * slide;
            return requested && frameTime >= 15f;
        }
    }

    // Run before LoadCar. Sockets are still in their neutral poses and no saved
    // parts have been parented to one another. Keep the gameplay components,
    // layer masks, trigger volumes and the stable part/socket identifiers.
    private void FitCoachwork()
    {
        var model = Resources.Load<GameObject>("Marussia81");
        if (!model || !model.transform.Find("Body"))
        {
            Debug.LogWarning("Marussia81 не импортирована. Проверьте Assets/_Game/Resources/Marussia81.m81.");
            return;
        }
        coachwork = model.transform;
        foreach (var renderer in chassis.GetComponentsInChildren<MeshRenderer>(true))
            if (!renderer.transform.IsChildOf(frame)) renderer.enabled = false;
        Place(coachwork.Find("Body"), frame, Vector3.zero, Quaternion.identity);

        foreach (var p in parts)
        {
            string id = p.partID;
            Transform batch = coachwork.Find(id);
            if (!batch) continue;
            var slot = Slot(id);
            if (!slot) continue;
            var mount = slot.transform;
            Vector3 pivot;
            Quaternion toLocal;
            if (!TryInstalledPose(mount, 0, out pivot, out toLocal))
            {
                // Brake pads and caliper sockets live in the moving upright's
                // FBX basis. Their centres are set relative to its spindle.
                if (!id.StartsWith("Колодки") && !id.StartsWith("Суппорт")) continue;
                pivot = batch.localPosition;
                toLocal = frame.localRotation;
            }
            HidePrototype(p.transform);
            var visual = Place(batch, p.transform, pivot, toLocal);
            if (id == "light_R" || id == "light_L")
            {
                int side = id == "light_R" ? 0 : 1;
                var cover = coachwork.Find(side == 0 ? "LidR" : "LidL");
                if (cover) popUps[side] = new PopUpLamp(Place(cover, p.transform, pivot, toLocal), visual);
            }
            // Keep the grab zone on the actual mesh for offset pivots such as
            // the visor hinge and the wiper spindle. Retain the FBX colliders.
            if (mount.parent == frame && p.TryGetComponent(out BoxCollider box) &&
                p != seat && id != "Левое кресло" && !id.StartsWith("Жгут") &&
                id != "Топливопровод" && id != "Выхлопная труба" && !id.StartsWith("Ремень"))
            {
                Bounds bounds = visual.GetComponent<MeshFilter>().sharedMesh.bounds;
                box.center = visual.localPosition + bounds.center;
                box.size = Vector3.Max(bounds.size, Vector3.one * .035f);
            }
        }

        // All four rims accept any tyre. The existing wheel slot mirrors the
        // assembly for the other side and supplies steering, camber and spin.
        foreach (var p in parts)
        {
            if (p.partID != "wheel" && p.partID != "tires") continue;
            HidePrototype(p.transform);
            var batch = coachwork.Find(p.partID == "wheel" ? "RimFR" : "TyreFR");
            Place(batch, p.transform, batch.localPosition, frame.localRotation);
        }
        foreach (var w in wheels)
        {
            HidePrototype(w.disc.transform);
            var rotor = coachwork.Find(w.side > 0 ? "RotorFR" : "RotorFL");
            Place(rotor, w.disc.transform, rotor.localPosition, frame.localRotation);
        }

        for (int i = 0; i < glass.Length; ++i)
        {
            glass[i].gameObject.SetActive(false);
            glass[i] = Place(coachwork.Find(i == 0 ? "GlassR" : "GlassL"), frame, Vector3.zero, Quaternion.identity);
            glassRestHeight[i] = glass[i].localPosition.y;
            glassRestWidth[i] = Mathf.Abs(glass[i].localPosition.x);
        }
        var cluster = Part("Комбинация приборов");
        for (int i = 0; i < needles.Length; ++i)
        {
            var needle = coachwork.Find("Needle" + i);
            needles[i] = Place(needle, cluster.transform, Slot(cluster.partID).transform.localPosition, Quaternion.identity);
            warnings[i].GetComponent<Renderer>().enabled = true;
        }

        var fitted = new HashSet<CarBolt>();
        foreach (var p in parts)
        {
            if (p.bolts == null || p.isSelfScrewingPart) continue;
            for (int i = 0; i < p.bolts.Length; ++i)
            {
                var bolt = p.bolts[i];
                if (!bolt || !fitted.Add(bolt)) continue;
                FitHead(p, bolt, i);
            }
        }
    }

    // Evaluate the final pose without temporarily snapping a player's parts
    // together. The deepest fixed chain is block -> head -> intake -> throttle.
    private bool TryInstalledPose(Transform mount, int depth, out Vector3 pivot, out Quaternion toLocal)
    {
        if (mount.IsChildOf(chassis.transform))
        {
            pivot = frame.InverseTransformPoint(mount.position);
            toLocal = Quaternion.Inverse(mount.rotation) * frame.rotation;
            return true;
        }
        pivot = Vector3.zero;
        toLocal = Quaternion.identity;
        if (depth >= 5 || !mount.parent || !mount.parent.TryGetComponent(out CarPart owner)) return false;
        string id = owner.partID;
        if (id != "Картер КПП" && id != "bumperFront" && id != "engine block" &&
            id != "valvetrain" && id != "intake") return false;
        var host = Slot(id);
        if (!host || !TryInstalledPose(host.transform, depth + 1, out pivot, out toLocal)) return false;
        pivot += Quaternion.Inverse(toLocal) * (mount.localPosition * (owner.transform.lossyScale.x / Size));
        toLocal = Quaternion.Inverse(mount.localRotation) * toLocal;
        return true;
    }

    private static void HidePrototype(Transform root)
    {
        foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            renderer.enabled = false;
    }

    private Transform Place(Transform batch, Transform parent, Vector3 pivot, Quaternion toLocal)
    {
        var mesh = Instantiate(batch, parent, false);
        mesh.name = "M81 • " + batch.name;
        mesh.gameObject.layer = parent.gameObject.layer;
        float unit = Size / parent.lossyScale.x;
        mesh.localScale = Vector3.one * unit;
        mesh.localRotation = toLocal;
        mesh.localPosition = (toLocal * (batch.localPosition - pivot)) * unit;
        if (windowGlass && (batch.name == "Body" || batch.name.StartsWith("Glass")))
        {
            var renderer = mesh.GetComponent<MeshRenderer>();
            Material[] mats = renderer.sharedMaterials;
            for (int i = 0; i < mats.Length; ++i)
                if (mats[i].name == "Glass") mats[i] = windowGlass;
            renderer.sharedMaterials = mats;
        }
        return mesh;
    }

    private void FitHead(CarPart part, CarBolt bolt, int index)
    {
        Transform head = bolt.transform;
        if (!head.parent || head == part.transform) return;
        HidePrototype(head);
        int mm = bolt.RequiredWrenchSizeMm;
        var source = coachwork.Find(mm == 1 ? "Cross" : "Hex");
        var mesh = Instantiate(source, head, false);
        mesh.gameObject.layer = head.gameObject.layer;
        mesh.localPosition = Vector3.zero;
        var axis = bolt.pushDirection;
        float sign = 1;
        if (part.partID == "wheel")
        {
            // The right wheel's outward face points towards negative FBX Y.
            float a = index * Mathf.PI * .5f;
            Vector3 local = new Vector3(.061f*Mathf.Cos(a), -.058f, .061f*Mathf.Sin(a));
            bolt.SetSeat(local*(Size/head.parent.lossyScale.x), CarBolt.LocalDirection.Y, -.014f);
            axis = CarBolt.LocalDirection.Y;
            sign = -1;
        }
        else if (part.partID == "Hood")
        {
            Vector3 p = new Vector3(index == 0 ? -.581f : .581f, .397f, -1.083f);
            var socket = Slot("Hood").transform;
            var local = socket.InverseTransformPoint(frame.TransformPoint(p));
            bolt.SetSeat(local * (socket.lossyScale.x/head.parent.lossyScale.x), CarBolt.LocalDirection.Z, -.01f);
            axis = CarBolt.LocalDirection.Z;
            sign = -1;
        }
        else if (head.parent == part.transform && FrameSeat(part.partID, index, out var point, out var direction, out sign))
        {
            var socket = Slot(part.partID).transform;
            Vector3 local = socket.InverseTransformPoint(frame.TransformPoint(point));
            axis = direction;
            bolt.SetSeat(local * (socket.lossyScale.x/head.parent.lossyScale.x), axis,
                (mm == 1 ? .006f : .012f) * sign);
        }
        Vector3 normal = axis == CarBolt.LocalDirection.X ? Vector3.right :
            axis == CarBolt.LocalDirection.Y ? Vector3.up : Vector3.forward;
        mesh.localRotation = Quaternion.Inverse(head.localRotation) * Quaternion.FromToRotation(Vector3.up, normal * sign);
        // Keep the clickable volume generous, but give each wrench its true
        // across-flats size. The Phillips template is already at 9 mm.
        float factor = Size * (mm == 1 ? 1f : mm/13f);
        Vector3 scale = mesh.lossyScale;
        mesh.localScale = new Vector3(factor/scale.x, factor/scale.y, factor/scale.z);
        bolt.BindHead(mesh);
    }

    // Positions are in the neutral datum. FBX panels use Z-up, generated
    // cabin sockets use Y-up. Negative travel faces the driver or the road.
    private static bool FrameSeat(string id, int i, out Vector3 p,
        out CarBolt.LocalDirection axis, out float sign)
    {
        float s = i%2 == 0 ? -1 : 1;
        axis = CarBolt.LocalDirection.Y;
        sign = 1;
        switch (id)
        {
            case "Lfront wings":
            case "Rfront wings":
                float x = .41f + .082f*i;
                p = new Vector3(id[0]=='R' ? .768f : -.768f, .366f+(x-.797f)*.122f, -x);
                axis = CarBolt.LocalDirection.Z;
                return true;
            case "frontoverlay":
                p = new Vector3((i-4.5f)*.155f, .244f, -.115f);
                axis = CarBolt.LocalDirection.Z;
                return true;
            case "Правое кресло":
            case "Левое кресло":
                p = new Vector3((id[0]=='П' ? .391f : -.391f)+s*.176f, -.128f, i<2 ? -1.921f : -2.359f);
                return true;
            case "Руль":
                p = new Vector3(.39f, .301f, -1.784f);
                axis = CarBolt.LocalDirection.Z;
                return true;
            case "Дворник Л":
            case "Дворник П":
                p = new Vector3(id.EndsWith("П") ? .625f : -.078f, .397f, -1.212f);
                return true;
            case "Козырёк Л":
            case "Козырёк П":
                p = new Vector3((id.EndsWith("П") ? .395f : -.395f)+s*.195f, .818f, -2.009f);
                break;
            case "Панель приборов":
                p = new Vector3(s*(i<2 ? .692f : .207f), .031f, -1.589f);
                break;
            case "Бардачок":
                p = new Vector3(-.411f+s*.211f, .079f, -1.661f);
                break;
            case "Комбинация приборов":
                p = new Vector3(.39f+s*.217f, .225f, -1.676f);
                break;
            case "Кассетная магнитола":
                p = new Vector3(s*.098f, .105f, -1.718f);
                break;
            case "АКБ":
                p = new Vector3(.454f+s*.105f, .158f, -.568f);
                return true;
            case "Радиатор":
                p = new Vector3(s*.343f, i<2 ? .169f : -.196f, -.349f);
                break;
            default:
                p = Vector3.zero;
                return false;
        }
        sign = -1;
        axis = CarBolt.LocalDirection.Z;
        return true;
    }
}
