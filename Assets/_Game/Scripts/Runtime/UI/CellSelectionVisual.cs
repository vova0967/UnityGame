using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CityBuilder
{
    // A single reusable ground mesh. Border remains visible behind roofs and tree crowns.
    // No colliders or UI graphics: selection must not intercept map input.
    internal sealed class CellSelectionVisual : System.IDisposable
    {
        public static readonly Color Valid=new Color(.28f,1f,.23f);
        public static readonly Color Invalid=new Color(1f,.18f,.12f);
        public static readonly Color Source=new Color(1f,.76f,.16f);
        public static readonly Color Planting=new Color(.25f,.95f,.65f);
        public static readonly Color Territory=new Color(.95f,.84f,.38f);
        readonly WorldGrid grid;
        readonly GameObject root;
        readonly Mesh mesh;
        readonly Material fill, lines, border;
        readonly List<Vector3> vertices=new List<Vector3>();
        readonly List<int> fillIndices=new List<int>(), lineIndices=new List<int>(), borderIndices=new List<int>();
        Vector2Int lastSize;
        float lastUnit;bool lastWasRadius;
        public CellSelectionVisual(WorldGrid world)
        {
            grid=world;
            var shader=Resources.Load<Shader>("CellSelectionOverlay");
            if(!shader) shader=Shader.Find("CityBuilder/CellSelectionOverlay");
            if(!shader) { Debug.LogError("CityBuilder: missing CellSelectionOverlay shader."); return; }
            fill=MakeMaterial(shader,"Selection Fill",CompareFunction.LessEqual,3000);
            lines=MakeMaterial(shader,"Selection Grid",CompareFunction.LessEqual,3002);
            border=MakeMaterial(shader,"Selection Border",CompareFunction.Always,3100);
            root=new GameObject("Cell_Selection_Overlay");root.transform.SetParent(grid.transform,false);
            mesh=new Mesh{name="Selection footprint"};mesh.MarkDynamic();
            root.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=root.AddComponent<MeshRenderer>();renderer.sharedMaterials=new[]{fill,lines,border};
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            root.SetActive(false);
        }
        static Material MakeMaterial(Shader shader,string name,CompareFunction depth,int queue)
        {
            var m=new Material(shader){name=name,renderQueue=queue};m.SetFloat("_ZTest",(float)depth);return m;
        }
        public void Show(RectInt rect,Color color)
        {
            if(!root||rect.width<1||rect.height<1)return;
            float s=grid.cellSize;
            if(lastWasRadius||lastSize!=rect.size||!Mathf.Approximately(lastUnit,s))Rebuild(rect.size,s);lastWasRadius=false;
            root.transform.position=grid.Center(rect.position,rect.size);
            SetColor(fill,color,.27f);SetColor(lines,color,.85f);SetColor(border,color,1f);
            root.SetActive(true);
        }
        public void ShowRadius(Vector2Int center,int radius,Color color)
        {
            if(!root||radius<1)return;
            lastWasRadius=true;float s=grid.cellSize;vertices.Clear();fillIndices.Clear();lineIndices.Clear();borderIndices.Clear();
            bool Included(int x,int y)=>x*x+y*y<=radius*radius&&grid.Inside(center+new Vector2Int(x,y));
            for(int x=-radius;x<=radius;x++)for(int y=-radius;y<=radius;y++)if(Included(x,y))
            {
                float a=(x-.5f)*s,b=(y-.5f)*s,c=a+s,d=b+s,w=.065f*s;
                Quad(fillIndices,a,b,c,d,.042f*s);
                if(!Included(x-1,y))Quad(borderIndices,a,b,a+w,d,.055f*s);
                if(!Included(x+1,y))Quad(borderIndices,c-w,b,c,d,.055f*s);
                if(!Included(x,y-1))Quad(borderIndices,a,b,c,b+w,.055f*s);
                if(!Included(x,y+1))Quad(borderIndices,a,d-w,c,d,.055f*s);
            }
            mesh.Clear();mesh.SetVertices(vertices);mesh.subMeshCount=3;mesh.SetTriangles(fillIndices,0);mesh.SetTriangles(lineIndices,1);mesh.SetTriangles(borderIndices,2);mesh.RecalculateBounds();
            root.transform.position=grid.Center(center,Vector2Int.one);SetColor(fill,color,.19f);SetColor(border,color,1f);root.SetActive(true);
        }
        public void ShowCells(Vector2Int center,IReadOnlyList<Vector2Int> cells,Color color)
        {
            if(!root||cells==null||cells.Count==0){Hide();return;}
            lastWasRadius=true;float s=grid.cellSize;vertices.Clear();fillIndices.Clear();lineIndices.Clear();borderIndices.Clear();
            foreach(var cell in cells)
            {
                var p=cell-center;float a=(p.x-.46f)*s,b=(p.y-.46f)*s,c=a+.92f*s,d=b+.92f*s,w=.06f*s;
                Quad(fillIndices,a,b,c,d,.042f*s);Quad(borderIndices,a,b,a+w,d,.055f*s);Quad(borderIndices,c-w,b,c,d,.055f*s);Quad(borderIndices,a,b,c,b+w,.055f*s);Quad(borderIndices,a,d-w,c,d,.055f*s);
            }
            mesh.Clear();mesh.SetVertices(vertices);mesh.subMeshCount=3;mesh.SetTriangles(fillIndices,0);mesh.SetTriangles(lineIndices,1);mesh.SetTriangles(borderIndices,2);mesh.RecalculateBounds();
            root.transform.position=grid.Center(center,Vector2Int.one);SetColor(fill,color,.34f);SetColor(border,color,1f);root.SetActive(true);
        }
        static void SetColor(Material m,Color color,float alpha){color.a=alpha;m.SetColor("_Color",color);}
        void Rebuild(Vector2Int size,float s)
        {
            lastSize=size;lastUnit=s;vertices.Clear();fillIndices.Clear();lineIndices.Clear();borderIndices.Clear();
            float x0=-size.x*s*.5f,x1=-x0,z0=-size.y*s*.5f,z1=-z0;
            float w=.045f*s,b=.065f*s;
            Quad(fillIndices,x0,z0,x1,z1,.042f*s);
            for(int x=1;x<size.x;x++) {float px=x0+x*s;Quad(lineIndices,px-w*.5f,z0,px+w*.5f,z1,.048f*s);}
            for(int z=1;z<size.y;z++) {float pz=z0+z*s;Quad(lineIndices,x0,pz-w*.5f,x1,pz+w*.5f,.048f*s);}
            Quad(borderIndices,x0,z0,x1,z0+b,.055f*s);Quad(borderIndices,x0,z1-b,x1,z1,.055f*s);
            Quad(borderIndices,x0,z0+b,x0+b,z1-b,.055f*s);Quad(borderIndices,x1-b,z0+b,x1,z1-b,.055f*s);
            mesh.Clear();mesh.SetVertices(vertices);mesh.subMeshCount=3;
            mesh.SetTriangles(fillIndices,0);mesh.SetTriangles(lineIndices,1);mesh.SetTriangles(borderIndices,2);mesh.RecalculateBounds();
        }
        void Quad(List<int> indices,float x0,float z0,float x1,float z1,float y)
        {
            int i=vertices.Count;vertices.Add(new Vector3(x0,y,z0));vertices.Add(new Vector3(x0,y,z1));vertices.Add(new Vector3(x1,y,z1));vertices.Add(new Vector3(x1,y,z0));
            indices.Add(i);indices.Add(i+1);indices.Add(i+2);indices.Add(i);indices.Add(i+2);indices.Add(i+3);
        }
        public void Hide(){if(root)root.SetActive(false);}
        public void Dispose()
        {
            Hide();if(root)Object.Destroy(root);if(mesh)Object.Destroy(mesh);
            if(fill)Object.Destroy(fill);if(lines)Object.Destroy(lines);if(border)Object.Destroy(border);
        }
    }
}
