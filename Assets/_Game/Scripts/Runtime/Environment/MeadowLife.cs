using System.Collections.Generic;
using UnityEngine;
namespace CityBuilder
{
    [DefaultExecutionOrder(180)]
    public sealed class MeadowLife:MonoBehaviour
    {
        WorldGrid grid;
        Camera eye;
        readonly List<Vector3> pos=new List<Vector3>(1024),norm=new List<Vector3>(1024);
        readonly List<int> indices=new List<int>(1536);
        readonly List<Color32> colors=new List<Color32>(1024);
        readonly List<Vector3> vents=new List<Vector3>(16);
        readonly List<Transform> mills=new List<Transform>();
        Mesh fx;
        float refresh;
        Vector3 focus;
        void Start()
        {
            grid=GetComponent<WorldGrid>();eye=Camera.main;
            var go=new GameObject("Valley atmosphere");go.transform.SetParent(transform,true);
            fx=new Mesh{name="Meadow"};fx.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh=fx;var r=go.AddComponent<MeshRenderer>();
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;
            var model=grid.townHall.prefab.GetComponentInChildren<MeshRenderer>(true);
            if(model)r.sharedMaterial=model.sharedMaterial;
        }
        void Scan(Transform model)
        {
            if(!model)return;
            var point=eye.WorldToViewportPoint(model.position);if(point.z<0||point.x<-.2f||point.x>1.2f||point.y<-.3f||point.y>1.2f)return;
            var sail=model.Find("Sails");if(sail)mills.Add(sail);
            if(vents.Count==16)return;
            var top=Hearth.Top(model.name.Replace("(Clone)",""));if(top!=Vector3.zero)vents.Add(model.TransformPoint(top));
        }
        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color32 col)
        {
            int n=pos.Count;pos.Add(a);pos.Add(b);pos.Add(c);pos.Add(d);
            for(int i=0;i<4;i++){colors.Add(col);norm.Add(Vector3.up);}
            indices.Add(n);indices.Add(n+1);indices.Add(n+2);indices.Add(n);indices.Add(n+2);indices.Add(n+3);
        }
        void LateUpdate()
        {
            if(!eye||!fx||grid.IsPaused||Time.deltaTime<=0)return;
            float t=Time.time,k=grid.cellSize;
            if(!grid.TryGroundPoint(eye,eye.pixelRect.center,out var center))return;
            if(refresh<t||(center-focus).sqrMagnitude>36*k*k){
                refresh=t+.72f;focus=center;vents.Clear();mills.Clear();
                foreach(var b in grid.PlacedBuildings)if(b&&b.IsComplete&&b.transform.childCount>0)Scan(b.transform.GetChild(0));
                foreach(var land in grid.Valley.state.land)if(land.view&&land.view.transform.childCount>0)Scan(land.view.transform.GetChild(0));
            }
            foreach(var rotor in mills)if(rotor)rotor.localRotation=Quaternion.AngleAxis(t*31,Vector3.forward);
            pos.Clear();norm.Clear();indices.Clear();colors.Clear();
            var right=eye.transform.right;var up=eye.transform.up;
            for(int j=0;j<vents.Count;j++)for(int i=0;i<5;i++){
                float age=Mathf.Repeat(t*.35f+i*.2f+j*.347f,1);
                var p=vents[j]+k*new Vector3(age*age*.75f,age*1.35f,.07f*Mathf.Sin(age*9+t));
                float sz=k*(.045f+.14f*age)*Mathf.Clamp01((1-age)*4);
                var a=right*sz;var b=up*sz;
                Quad(p-a-b,p-a+b,p+a+b,p+a-b,new Color32(205,211,219,255));
            }
            var flock=new Color32(50,56,83,255);
            for(int i=0;i<5;i++){
                float u=Mathf.Repeat(t*.028f,1);var p=grid.VillageCenter+k*new Vector3(170*u-82-Mathf.Abs(i-2)*.82f,5+Mathf.Sin(t*.9f+i)*.26f,13*Mathf.Sin(t*.17f)+i-2);
                for(int s=-1;s<2;s+=2){
                    var wing=k*new Vector3(-.12f,Mathf.Sin(7*t+i*.44f)*.24f,.40f*s);
                    var a=p+Vector3.right*.13f*k;var b=p-Vector3.right*.11f*k;
                    Quad(a,b,b+wing,a+wing*.81f,flock);Quad(b,a,a+wing*.81f,b+wing,flock);
                }
            }
            for(int i=0;i<18;i++){
                float u=Mathf.Repeat(t*.067f+i*.618f,1);
                var p=grid.VillageCenter+new Vector3(80*u-40,.48f+.31f*(i%3),i*3.1f-25)*k;
                if((p-center).sqrMagnitude>eye.orthographicSize*eye.orthographicSize*4)continue;
                for(int j=0;j<8;j++){
                    var a=p+k*new Vector3(.38f*j,.106f*Mathf.Sin(t*2+j*.6f),0);
                    var b=p+k*new Vector3(.38f*(j+1),.106f*Mathf.Sin(t*2+(j+1)*.6f),0);
                    var w=up*(k*.023f*Mathf.Sin(Mathf.PI*(j+.5f)/8)*Mathf.Abs(Mathf.Sin(i+t*.57f)));
                    var color=new Color32(213,241,217,255);Quad(a-w,a+w,b+w,b-w,color);Quad(b-w,b+w,a+w,a-w,color);
                }
            }
            fx.Clear();fx.SetVertices(pos);fx.SetNormals(norm);fx.SetColors(colors);fx.SetTriangles(indices,0,true);
        }
        void OnDestroy(){if(fx)Destroy(fx);}
    }
}
