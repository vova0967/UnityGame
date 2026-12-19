using UnityEngine;
namespace CityBuilder
{
    // Temporary visuals are separate from the completed prefab; no production behaviours run early.
    internal sealed class ConstructionVisual
    {
        readonly PlacedBuilding building;
        readonly GameObject finalModel, scaffold;
        readonly float cellSize;
        readonly Material material;
        GameObject stageModel;
        int stageIndex=-2;
        readonly bool keepModel;
        public ConstructionVisual(PlacedBuilding building,float cellSize,Material material,bool keepModel=false)
        {
            this.keepModel=keepModel;
            this.building=building;this.cellSize=cellSize;this.material=material;
            finalModel=building.transform.GetChild(0).gameObject;if(!keepModel)finalModel.SetActive(false);
            scaffold=new GameObject("Construction_Scaffolding");scaffold.transform.SetParent(building.transform,false);
            var size=building.Definition.footprint;
            float x=size.x*cellSize*.44f,z=size.y*cellSize*.44f,h=cellSize*Mathf.Clamp(Mathf.Max(size.x,size.y)*.48f,.65f,2f),beam=.055f*cellSize;
            for(int i=-1;i<=1;i+=2)for(int j=-1;j<=1;j+=2)
                Beam(new Vector3(i*x,0,j*z),new Vector3(i*x,h,j*z),beam);
            foreach(float level in new[]{.25f,.72f,1f})
            {
                float y=h*level;
                Beam(new Vector3(-x,y,-z),new Vector3(x,y,-z),beam);Beam(new Vector3(-x,y,z),new Vector3(x,y,z),beam);
                Beam(new Vector3(-x,y,-z),new Vector3(-x,y,z),beam);Beam(new Vector3(x,y,-z),new Vector3(x,y,z),beam);
            }
            for(int i=-1;i<=1;i+=2)
            {
                Beam(new Vector3(-x,0,i*z),new Vector3(x,h,i*z),beam*.7f);
                Beam(new Vector3(i*x,0,-z),new Vector3(i*x,h,z),beam*.7f);
            }
            // Planks on the upper platform, leave the middle open to show the construction area.
            for(int i=0;i<3;i++)
            {
                var a=-z+(i+.5f)*z*.22f;
                Beam(new Vector3(-x,h,a),new Vector3(x,h,a),beam*1.7f);
            }
            Update(0);
        }
        void Beam(Vector3 a,Vector3 b,float width)
        {
            var go=RuntimePrimitive.Create(PrimitiveType.Cube);go.name="Scaffold_Beam";go.transform.SetParent(scaffold.transform,false);
            go.transform.localPosition=(a+b)*.5f;go.transform.localRotation=Quaternion.FromToRotation(Vector3.up,b-a);
            go.transform.localScale=new Vector3(width,(b-a).magnitude,width);
            var renderer=go.GetComponent<Renderer>();if(material)renderer.sharedMaterial=material;
            var block=new MaterialPropertyBlock();var tint=new Color(.49f,.32f,.16f);block.SetColor("_BaseColor",tint);block.SetColor("_Color",tint);renderer.SetPropertyBlock(block);
        }
        public void Update(float progress)
        {
            if(keepModel)return;
            var stages=building.Definition.constructionStages;
            int index=stages==null||stages.Length==0?-1:Mathf.Clamp(Mathf.FloorToInt(progress*stages.Length),0,stages.Length-1);
            if(index==stageIndex)return;stageIndex=index;
            if(stageModel){stageModel.SetActive(false);Object.Destroy(stageModel);stageModel=null;}
            scaffold.SetActive(true);
            if(index<0||!stages[index])return;
            // Instantiate under an inactive wrapper so visual scripts cannot start before disabling them.
            stageModel=new GameObject("Construction_Stage_"+index);stageModel.SetActive(false);stageModel.transform.SetParent(building.transform,false);
            var model=Object.Instantiate(stages[index],stageModel.transform,false);
            foreach(var script in model.GetComponentsInChildren<MonoBehaviour>(true))script.enabled=false;
            foreach(var c in model.GetComponentsInChildren<Collider>(true))c.enabled=false;
            foreach(var rb in model.GetComponentsInChildren<Rigidbody>(true)){rb.isKinematic=true;rb.detectCollisions=false;}
            if(BuildingModelFactory.TryBounds(stageModel.transform,model.GetComponentsInChildren<Renderer>(true),out var bounds))
            {
                var size=building.Definition.footprint;
                float scale=Mathf.Min(size.x*cellSize/Mathf.Max(.001f,bounds.size.x),size.y*cellSize/Mathf.Max(.001f,bounds.size.z));
                stageModel.transform.localScale=Vector3.one*scale;
                stageModel.transform.localPosition=-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z)*scale;
                scaffold.SetActive(false);stageModel.SetActive(true);
            }
            else{Object.Destroy(stageModel);stageModel=null;}
        }
        public void Finish()
        {
            if(stageModel){stageModel.SetActive(false);Object.Destroy(stageModel);}
            scaffold.SetActive(false);Object.Destroy(scaffold);finalModel.SetActive(true);
        }
    }
}
