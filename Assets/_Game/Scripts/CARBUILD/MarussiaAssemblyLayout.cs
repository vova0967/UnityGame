using System;
using System.Collections.Generic;
using UnityEngine;

// Part keys identify physical items. Socket keys identify installation sites, including
// interchangeable wheels, plugs and bearing caps. Never use hierarchy indices as IDs.
public sealed class MarussiaAssemblyLayout : ScriptableObject
{
    [Serializable]
    public sealed class Fastener
    {
        public int mm;
        public float step, travelMm;
        public Vector3 position;
        public Quaternion rotation = Quaternion.identity;
    }

    [Serializable]
    public sealed class Entry
    {
        public string id, socket;
        public Vector3 offset;
        public Quaternion rotation = Quaternion.identity;
        public float mass, screwSpeed, screwTravel, screwDegrees;
        public float minCondition = .48f, maxCondition = .98f;
        public string source;
        public int price;
        public bool tight;
        public string[] requires;
        public Fastener[] bolts;
    }

    [HideInInspector] public Entry[] entries = Array.Empty<Entry>();

    public static readonly string[] Sources = { "Гараж", "Дом", "Сарай", "Свалка", "Сосед", "Магазин" };
    public static readonly int[] Sizes = { 1, 8, 10, 12, 13, 14, 16, 17, 19, 22 };

    public static void Validate(Entry[] entries)
    {
        var nodes = new Dictionary<string, Entry>();
        var sockets = new HashSet<string>();
        foreach (var e in entries)
        {
            if (e == null || string.IsNullOrEmpty(e.id) || nodes.ContainsKey(e.id) ||
                string.IsNullOrEmpty(e.socket) || !sockets.Add(e.socket))
                throw new InvalidOperationException("Пропуск или повтор детали / гнезда " + e?.id);
            nodes.Add(e.id, e);
            if (e.bolts == null || e.requires == null || !Valid(e.offset, e.rotation) || !(e.mass > 0 && e.mass < 10000) ||
                !(e.screwSpeed >= 0 && e.screwTravel >= 0 && e.screwDegrees >= 0))
                throw new InvalidOperationException("Проверьте параметры детали " + e.id);
            if (!(e.minCondition >= 0 && e.maxCondition <= 1 && e.minCondition <= e.maxCondition) ||
                (!string.IsNullOrEmpty(e.source) && Array.IndexOf(Sources, e.source) < 0) ||
                (e.source == "Магазин" && e.price <= 0))
                throw new InvalidOperationException("Проверьте состояние и место выдачи " + e.id);
            foreach (var b in e.bolts)
                if (b == null || !Valid(b.position, b.rotation) || Array.IndexOf(Sizes, b.mm) < 0 ||
                    !(b.step > 0 && b.step <= 100 && b.travelMm >= 0 && b.travelMm <= 500))
                    throw new InvalidOperationException("Проверьте крепёж " + e.id);
        }
        var done = new HashSet<string>();
        var path = new HashSet<string>();
        foreach (var e in entries) Visit(e, nodes, done, path);
    }

    private static bool Valid(Vector3 p, Quaternion q) =>
        p.sqrMagnitude < 10000f && Mathf.Abs(Quaternion.Dot(q, q) - 1f) < .001f;

    private static void Visit(Entry e, Dictionary<string, Entry> all, HashSet<string> done, HashSet<string> path)
    {
        if (done.Contains(e.id)) return;
        if (!path.Add(e.id)) throw new InvalidOperationException("Цикл зависимостей у " + e.id);
        var unique = new HashSet<string>();
        foreach (string key in e.requires)
        {
            if (string.IsNullOrEmpty(key) || !all.TryGetValue(key, out var parent) || !unique.Add(key))
                throw new InvalidOperationException("Неизвестная или повторная зависимость " + e.id + " → " + key);
            Visit(parent, all, done, path);
        }
        path.Remove(e.id);
        done.Add(e.id);
    }
}

public sealed partial class MarussiaGarage
{
    [Tooltip("Схема из редактора сборки. Пустая схема сохраняет заводские настройки.")]
    public MarussiaAssemblyLayout assemblyLayout;

    private Dictionary<string, CarPart> CheckLayout()
    {
        var map = new Dictionary<string, CarPart>();
        foreach (var pair in ids) map.Add(pair.Value, pair.Key);
        if (!assemblyLayout || assemblyLayout.entries.Length == 0) return map;
        var entries = assemblyLayout.entries;
        MarussiaAssemblyLayout.Validate(entries);
        if (entries.Length != map.Count || entries.Length != socketLookup.Count)
            throw new InvalidOperationException("Изменилось число деталей или гнёзд. Пересоберите стенд.");
        foreach (var e in entries)
        {
            if (!map.TryGetValue(e.id, out var p) || !socketLookup.TryGetValue(e.socket, out var slot) ||
                slot.targetPartID != p.partID || (p.bolts?.Length ?? 0) != e.bolts.Length ||
                Array.Exists(p.bolts ?? Array.Empty<CarBolt>(), b => !b) ||
                sources.ContainsKey(p) == string.IsNullOrEmpty(e.source) ||
                (p.isSelfScrewingPart && e.screwSpeed <= 0))
                throw new InvalidOperationException("Проверьте совместимость схемы для " + e.id);
        }
        return map;
    }

    private void FitAssembly()
    {
        IndexSockets();
        Dictionary<string, CarPart> map = null;
        if (assemblyLayout && assemblyLayout.entries.Length > 0)
        {
            try { map = CheckLayout(); }
            catch (Exception error)
            {
                Debug.LogError("Marussia — применены штатные параметры. " + error.Message, this);
            }
        }
        if (map != null)
            foreach (var e in assemblyLayout.entries)
                for (int i = 0; i < e.bolts.Length; i++)
                    map[e.id].bolts[i].SetSize(e.bolts[i].mm);

        // Body meshes and head sizes use the stock datum. Apply the authored poses
        // afterwards so FitCoachwork cannot cancel a move by counter-moving the mesh.
        FitCoachwork();
        if (map == null) return;
        foreach (var e in assemblyLayout.entries)
        {
            var part = map[e.id];
            var slot = socketLookup[e.socket];
            if (!e.offset.Equals(Vector3.zero) || !e.rotation.Equals(Quaternion.identity)) slot.layout = e;
            float height = slot.transform.localPosition.z;
            slot.AdjustPose(slot.transform);
            int piston = Array.IndexOf(pistonSlots, slot.transform);
            if (piston >= 0) pistonHeightCorrection[piston] = slot.transform.localPosition.z - height;
            part.requiredParentParts = Array.ConvertAll(e.requires, key => map[key]);
            part.requireParentsToBeBolted = e.tight;
            part.SetAssemblyMass(e.mass);
            if (e.minCondition != .48f || e.maxCondition != .98f)
                part.condition = UnityEngine.Random.Range(e.minCondition, e.maxCondition);
            if (!string.IsNullOrEmpty(e.source))
            {
                sources[part] = e.source;
                if (e.source == "Магазин") prices[part] = e.price;
                else prices.Remove(part);
            }
            part.screwSpeed = e.screwSpeed;
            part.maxScrewOffset = e.screwTravel;
            part.totalScrewDegrees = e.screwDegrees;
            for (int i = 0; i < e.bolts.Length; i++)
            {
                var bolt = part.bolts[i];
                bolt.tightenSpeed = e.bolts[i].step;
                if (!part.isSelfScrewingPart) bolt.ApplySeat(part.transform, e.bolts[i]);
            }
        }
    }
}
