#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEditor;
using Entry = MarussiaAssemblyLayout.Entry;
using Fastener = MarussiaAssemblyLayout.Fastener;

// A saved, mesh-only editing scene. Its transforms are in metres with unit scale.
// Gameplay scripts, colliders and rigidbodies stay on the disposable construction copy.
public sealed class MarussiaAssemblyBench : MonoBehaviour
{
    [Serializable]
    public sealed class Item
    {
        public string label;
        public Transform handle, owner;
        public Vector3 origin;
        public Quaternion basis;
        public Transform[] heads;
        public Vector3[] seats;
        public Quaternion[] orientations;
        public bool selfScrew;
        public Entry data;
    }

    [HideInInspector] public MarussiaAssemblyLayout profile;
    [HideInInspector] public Item[] items;
    [HideInInspector] public Transform body;
    [HideInInspector] public string revision;

    public Entry[] Capture()
    {
        var result = new Entry[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            var item = items[i];
            var t = item.handle;
            var e = JsonUtility.FromJson<Entry>(JsonUtility.ToJson(item.data));
            if (!t || !item.owner || t.parent != item.owner || t.localScale != Vector3.one ||
                (item.selfScrew && e.screwSpeed <= 0))
                throw new InvalidOperationException("Проверьте родителя, масштаб и параметры " + e.id);
            var inverse = Quaternion.Inverse(item.basis);
            e.offset = inverse * (t.localPosition - item.origin);
            e.rotation = t.localRotation.Equals(item.basis) ? Quaternion.identity : inverse * t.localRotation;
            for (int j = 0; j < item.heads.Length; j++)
            {
                var head = item.heads[j];
                if (!head || head.parent != t || head.localScale != Vector3.one)
                    throw new InvalidOperationException("Проверьте крепёж " + e.id);
                e.bolts[j].position = head.localPosition;
                e.bolts[j].rotation = head.localRotation;
            }
            result[i] = e;
        }
        MarussiaAssemblyLayout.Validate(result);
        return result;
    }

    public string ProfileRevision() => Hash128.Compute(JsonUtility.ToJson(profile)).ToString();
}

public sealed partial class MarussiaGarage
{
    public MarussiaAssemblyBench BuildEditorBench()
    {
        if (Application.isPlaying || !spanner || !assemblyLayout || !chassis || !left || !right ||
            !chassis.transform.IsChildOf(transform) || !left.transform.IsChildOf(transform) ||
            !right.transform.IsChildOf(transform) || !PrepareAssembly())
            throw new InvalidOperationException("Проверьте CAR, подвеску, кузов и Assembly Layout в title 3.");
        BuildAccessories();
        IndexSockets();
        CheckLayout();
        var saved = assemblyLayout.entries.ToDictionary(e => e.id);
        foreach (var part in parts)
            if (saved.TryGetValue(ids[part], out var e))
                for (int i = 0; i < e.bolts.Length; i++) part.bolts[i].SetSize(e.bolts[i].mm);
        FitCoachwork();
        if (!coachwork) throw new InvalidOperationException("Не импортирован Marussia81.m81.");
        AnimateMotor(0);

        // Same first-free assignment as F8. Resolve ownership before nesting parts.
        var free = new List<PartSlot>(slots);
        var mounts = new Dictionary<CarPart, PartSlot>();
        var owners = new Dictionary<CarPart, CarPart>();
        foreach (var p in parts)
        {
            var slot = free.Find(s => s.targetPartID == p.partID);
            if (!slot) throw new InvalidOperationException("Нет гнезда " + ids[p]);
            free.Remove(slot);
            mounts.Add(p, slot);
            owners.Add(p, slot.GetComponentInParent<CarPart>(true));
            if (saved.TryGetValue(ids[p], out var previous) && previous.socket != socketKeys[slot])
                throw new InvalidOperationException("Изменился порядок гнёзд " + ids[p]);
        }
        if (free.Count != 0) throw new InvalidOperationException("Остались свободные гнёзда.");
        foreach (var p in parts)
        {
            p.PreviewAt(mounts[p]);
            p.gameObject.SetActive(true);
            foreach (var b in p.bolts ?? Array.Empty<CarBolt>())
            {
                if (!b) throw new InvalidOperationException("Отсутствует болт " + ids[p]);
                b.SetProgress(100);
                if (!p.isSelfScrewingPart) b.gameObject.SetActive(true);
            }
        }
        foreach (var wheel in wheels)
        {
            wheel.Pose();
            wheel.shock.GetComponent<CarShockAbsorber>().PreviewAt(mounts[wheel.shock]);
        }

        var bench = new GameObject("Marussia • Стенд").AddComponent<MarussiaAssemblyBench>();
        bench.tag = "EditorOnly";
        bench.profile = assemblyLayout;
        bench.revision = bench.ProfileRevision();
        bench.body = Handle("Кузов", bench.transform);
        var nodes = parts.ToDictionary(p => p, p => Handle(PartLabel(p), bench.transform));
        foreach (var pair in nodes)
        {
            pair.Value.position = Quaternion.Inverse(frame.rotation) * (pair.Key.transform.position - frame.position);
            pair.Value.rotation = Quaternion.Inverse(frame.rotation) * pair.Key.transform.rotation;
        }
        foreach (var pair in nodes)
            if (owners[pair.Key]) pair.Value.SetParent(nodes[owners[pair.Key]], true);

        var anchors = new Dictionary<Transform, Transform> { [chassis.transform] = bench.body };
        var items = new List<MarussiaAssemblyBench.Item>();
        foreach (var p in parts)
        {
            var t = nodes[p];
            anchors.Add(p.transform, t);
            var bolts = p.bolts ?? Array.Empty<CarBolt>();
            var item = new MarussiaAssemblyBench.Item
            {
                handle = t, owner = t.parent, label = t.name, origin = t.localPosition,
                basis = t.localRotation, heads = new Transform[bolts.Length], selfScrew = p.isSelfScrewingPart,
                seats = new Vector3[bolts.Length], orientations = new Quaternion[bolts.Length],
                data = new Entry
                {
                    id = ids[p], socket = socketKeys[mounts[p]], mass = p.GetComponent<Rigidbody>().mass,
                    source = sources.TryGetValue(p, out var origin) ? origin : "",
                    price = prices.TryGetValue(p, out int price) ? price : 1,
                    tight = p.requireParentsToBeBolted, screwSpeed = p.screwSpeed,
                    screwTravel = p.maxScrewOffset, screwDegrees = p.totalScrewDegrees,
                    requires = (p.requiredParentParts ?? Array.Empty<CarPart>()).Select(r => ids[r]).ToArray(),
                    bolts = new Fastener[bolts.Length]
                }
            };
            for (int i = 0; i < bolts.Length; i++)
            {
                var bolt = bolts[i];
                var head = Handle("Крепёж " + (i + 1), t);
                var target = bolt.WrenchTarget;
                head.localPosition = Quaternion.Inverse(p.transform.rotation) * (target.position - p.transform.position);
                head.localRotation = Quaternion.Inverse(p.transform.rotation) * target.rotation;
                if (!item.selfScrew && bolt.transform != p.transform) anchors.Add(bolt.transform, head);
                item.heads[i] = head;
                item.seats[i] = head.localPosition;
                item.orientations[i] = head.localRotation;
                item.data.bolts[i] = new Fastener { mm = bolt.RequiredWrenchSizeMm,
                    step = bolt.tightenSpeed, travelMm = bolt.TravelMm };
            }
            items.Add(item);
        }
        bench.items = items.ToArray();
        CopyMeshes(anchors);
        foreach (var item in bench.items)
        {
            if (!saved.TryGetValue(item.data.id, out var e)) continue;
            item.data = JsonUtility.FromJson<Entry>(JsonUtility.ToJson(e));
            item.handle.localPosition = item.origin + item.basis * e.offset;
            item.handle.localRotation = item.basis * e.rotation;
            for (int i = 0; i < item.heads.Length; i++)
            {
                item.heads[i].localPosition = e.bolts[i].position;
                item.heads[i].localRotation = e.bolts[i].rotation;
            }
        }
        bench.Capture();
        return bench;
    }

    private static Transform Handle(string label, Transform parent)
    {
        var t = new GameObject(label).transform;
        t.SetParent(parent, false);
        return t;
    }

    private void CopyMeshes(Dictionary<Transform, Transform> anchors)
    {
        // Generated placeholder materials are transient. Reuse the imported car's
        // persistent materials on the bench so the scene survives a domain reload.
        var materials = coachwork.GetComponentsInChildren<MeshRenderer>(true)
            .SelectMany(r => r.sharedMaterials).Where(m => m && m.HasProperty("_BaseColor")).Distinct().ToArray();
        foreach (var r in chassis.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy || !r.TryGetComponent(out MeshFilter mesh) || !mesh.sharedMesh) continue;
            var root = r.transform;
            while (root && !anchors.ContainsKey(root)) root = root.parent;
            if (!root) continue;
            var target = Handle(r.name, anchors[root]);
            target.position = Quaternion.Inverse(frame.rotation) * (r.transform.position - frame.position);
            target.rotation = Quaternion.Inverse(frame.rotation) * r.transform.rotation;
            target.localScale = r.transform.lossyScale;
            target.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                var mat = mats[i];
                if (!mat || EditorUtility.IsPersistent(mat) || materials.Length == 0) continue;
                var tint = (Vector4)mat.GetColor("_BaseColor");
                mats[i] = materials.OrderBy(m => ((Vector4)m.GetColor("_BaseColor") - tint).sqrMagnitude).First();
            }
            target.gameObject.AddComponent<MeshRenderer>().sharedMaterials = mats;
        }
    }
}
#endif
