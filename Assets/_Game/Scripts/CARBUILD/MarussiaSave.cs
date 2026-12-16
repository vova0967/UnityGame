using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class MarussiaGarage
{
    [Serializable]
    private sealed class PartRecord
    {
        public string id, socket;
        public bool available;
        public Pose pose;
        public float condition, pressure, imbalance;
        public float[] bolts;
    }

    [Serializable]
    private sealed class Setup
    {
        public float toe, camber, height, damping;
    }

    [Serializable]
    private sealed class Snapshot
    {
        public int version;
        public float modelScale;
        public Pose car;
        public bool stands;
        public State motor;
        public float[] stock;
        public float seatOffset;
        public Pose[] tools;
        public PartRecord[] parts;
        public Setup[] wheels;
    }

    private readonly Dictionary<PartSlot,string> socketKeys = new Dictionary<PartSlot,string>();
    private readonly Dictionary<string,PartSlot> socketLookup = new Dictionary<string,PartSlot>();
    private string SavePath => Path.Combine(Application.persistentDataPath,"GarageTales-Marussia-v1.json");

    private void IndexSockets()
    {
        // Use the owning part and ordinal within that part, never transient Unity instance IDs.
        foreach (var slot in slots)
        {
            var owner = slot.GetComponentInParent<CarPart>(true);
            string prefix = (owner ? ids[owner] : "body") + "/" + slot.targetPartID + "#";
            int index=1;
            while (socketLookup.ContainsKey(prefix+index)) index++;
            socketLookup.Add(prefix+index,slot);
            socketKeys.Add(slot,prefix+index);
        }
    }

    private static Pose Capture(Transform t) => new Pose(t.position,t.rotation);

    private bool SaveCar()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (testSession)
        {
            Tell("Тестовая сборка. Для возврата к своей машине перезапусти сцену.");
            return false;
        }
#endif
        if (driving || running || speed>.3f || player.HasBusyHands)
        {
            Tell("Для сохранения остановись, заглуши мотор, выйди и освободи руки.");
            return false;
        }
        try
        {
            var data = new Snapshot {
                version=1, modelScale=Size, car=Capture(chassis.transform), stands=stands, motor=state, stock=stock,
                seatOffset=seatOffset, tools=new Pose[tools.Count], parts=new PartRecord[parts.Count],
                wheels=new Setup[4]
            };
            for (int i=0;i<tools.Count;i++) data.tools[i]=Capture(tools[i].transform);
            for (int i=0;i<parts.Count;i++)
            {
                var p=parts[i];
                var record=new PartRecord {
                    id=ids[p], socket=p.Slot ? socketKeys[p.Slot] : "",
                    pressure=p.pressure, imbalance=p.imbalance,
                    available=p.gameObject.activeSelf, pose=Capture(p.transform), condition=p.condition,
                    bolts=new float[p.bolts?.Length ?? 0]
                };
                for (int b=0;b<record.bolts.Length;b++) record.bolts[b]=p.bolts[b].progress;
                data.parts[i]=record;
            }
            for (int i=0;i<4;i++)
            {
                var w=wheels[i];
                data.wheels[i]=new Setup {
                    toe=w.toe, camber=w.camber,
                    height=w.height, damping=w.damping
                };
            }
            string path=SavePath;
            File.WriteAllText(path+".tmp",JsonUtility.ToJson(data,true));
            if (File.Exists(path)) File.Replace(path+".tmp",path,path+".bak");
            else File.Move(path+".tmp",path);
            Tell("Автомобиль и детали сохранены.");
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogException(ex,this);
            Tell("Не удалось сохранить автомобиль. Подробности в Console.");
            return false;
        }
    }

    private bool Valid(Snapshot data)
    {
        if (data==null || data.version!=1 || data.motor?.litres?.Length!=7 ||
            data.stock?.Length!=7 || data.parts?.Length!=parts.Count || data.tools?.Length!=tools.Count ||
            data.wheels?.Length!=4 || Array.Exists(data.wheels,w=>w==null)) return false;
        var used=new HashSet<string>();
        var available=new HashSet<CarPart>();
        for (int i=0;i<parts.Count;i++)
        {
            var r=data.parts[i];
            var p=parts[i];
            if (r==null || r.id!=ids[p] || r.bolts?.Length!=(p.bolts?.Length ?? 0)) return false;
            if (r.available) available.Add(p);
            if (!string.IsNullOrEmpty(r.socket) && (!r.available || !used.Add(r.socket) ||
                !socketLookup.TryGetValue(r.socket,out var slot) || slot.targetPartID!=p.partID)) return false;
        }
        foreach (var key in used)
        {
            var parent=socketLookup[key].GetComponentInParent<CarPart>(true);
            if (parent && !available.Contains(parent)) return false;
        }
        return true;
    }

    private void LoadCar()
    {
        IndexSockets();
        Snapshot data=null;
        foreach (string path in new[]{SavePath,SavePath+".bak"})
        {
            if (!File.Exists(path)) continue;
            try
            {
                var candidate=JsonUtility.FromJson<Snapshot>(File.ReadAllText(path));
                if (Valid(candidate)) { data=candidate; break; }
                Debug.LogWarning("Несовместимое сохранение Marussia • "+path,this);
            }
            catch (Exception ex) { Debug.LogWarning(ex.Message,this); }
        }
        if (data==null) return;
        state=data.motor;
        stock=data.stock;
        seatOffset=data.seatOffset;
        // Legacy saves use the pre-M81 nose datum. Do not shift again after saving.
        chassis.position=data.car.position + (data.modelScale==0 ? data.car.rotation*DatumShift : Vector3.zero);
        chassis.rotation=data.car.rotation;
        for (int i=0;i<tools.Count;i++)
            tools[i].transform.SetPositionAndRotation(data.tools[i].position,data.tools[i].rotation);
        for (int i=0;i<4;i++)
        {
            var s=data.wheels[i];
            var w=wheels[i];
            w.toe=s.toe;
            w.camber=s.camber;
            w.height=s.height;
            w.damping=s.damping;
        }
        // Activate all owners before mounting children. Restore bolt state only after the graph exists.
        for (int i=0;i<parts.Count;i++)
        {
            var r=data.parts[i];
            parts[i].condition=r.condition;
            parts[i].pressure=r.pressure;
            parts[i].imbalance=r.imbalance;
            parts[i].transform.SetPositionAndRotation(r.pose.position,r.pose.rotation);
            parts[i].gameObject.SetActive(r.available);
        }
        for (int i=0;i<parts.Count;i++)
        {
            string key=data.parts[i].socket;
            if (!string.IsNullOrEmpty(key)) parts[i].Mount(socketLookup[key],true);
        }
        for (int i=0;i<parts.Count;i++)
        {
            var p=parts[i];
            if (!p.IsAttached) continue;
            float[] bolts=data.parts[i].bolts;
            for (int b=0;b<bolts.Length;b++) p.bolts[b].SetProgress(bolts[b]);
            p.RefreshState();
        }
        stands=data.stands;
        chassis.isKinematic=stands;
        Tell("Автомобиль восстановлен. Двигатель выключен, ручник затянут.");
    }
}
