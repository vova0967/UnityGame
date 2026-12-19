using UnityEngine;
namespace CityBuilder
{
    public static class WorkerAppearance
    {
        static void Tint(Renderer renderer,Material material,Color color)
        {if(!renderer)return;renderer.sharedMaterial=material;var block=new MaterialPropertyBlock();block.SetColor("_BaseColor",color);block.SetColor("_Color",color);renderer.SetPropertyBlock(block);}
        static void Part(Transform parent,string name,Vector3 position,Vector3 scale,Color color,Material material,bool detailShadows,PrimitiveType shape=PrimitiveType.Cube)
        {var o=RuntimePrimitive.Create(shape);o.name=name;o.transform.SetParent(parent,false);o.transform.localPosition=position;o.transform.localScale=scale;var renderer=o.GetComponent<Renderer>();Tint(renderer,material,color);if(renderer&&!detailShadows)renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;}
        public static void Apply(GameObject body,WorkerRole role,int slot,Material material,bool detailShadows=true)
        {
            Color cloth,hat;var wood=new Color(.49f,.31f,.16f);var metal=new Color(.66f,.71f,.73f);var skin=new Color(.87f,.67f,.46f);
            switch(role)
            {
                case WorkerRole.Builder:cloth=new Color(.76f,.49f,.20f);hat=new Color(.96f,.72f,.24f);break;
                case WorkerRole.Lumberjack:cloth=new Color(.30f,.50f,.28f);hat=wood;break;
                case WorkerRole.Stonecutter:cloth=new Color(.45f,.48f,.54f);hat=metal;break;
                case WorkerRole.Forester:cloth=new Color(.20f,.44f,.24f);hat=new Color(.52f,.67f,.32f);break;
                case WorkerRole.Scout:cloth=new Color(.27f,.40f,.25f);hat=new Color(.48f,.33f,.19f);break;
                case WorkerRole.Shepherd:cloth=new Color(.65f,.56f,.40f);hat=new Color(.83f,.77f,.60f);break;
                case WorkerRole.Sawyer:cloth=new Color(.64f,.40f,.20f);hat=new Color(.79f,.62f,.35f);break;
                case WorkerRole.BlockMason:cloth=new Color(.50f,.56f,.62f);hat=new Color(.30f,.39f,.46f);break;
                case WorkerRole.Miller:cloth=new Color(.65f,.61f,.48f);hat=new Color(.92f,.85f,.68f);break;
                case WorkerRole.Blacksmith:cloth=new Color(.40f,.25f,.19f);hat=new Color(.26f,.25f,.24f);break;
                case WorkerRole.Weaponsmith:cloth=new Color(.58f,.30f,.23f);hat=metal;break;
                case WorkerRole.Scholar:cloth=new Color(.20f,.30f,.50f);hat=new Color(.83f,.77f,.60f);break;
                case WorkerRole.TavernKeeper:cloth=new Color(.58f,.26f,.34f);hat=new Color(.88f,.77f,.58f);break;
                case WorkerRole.WaterCarrier:cloth=new Color(.20f,.52f,.70f);hat=wood;break;
                case WorkerRole.Armorsmith:cloth=new Color(.27f,.40f,.49f);hat=metal;break;
                case WorkerRole.Baker:cloth=new Color(.84f,.72f,.55f);hat=new Color(.97f,.94f,.84f);break;
                case WorkerRole.Spinner:cloth=new Color(.55f,.39f,.66f);hat=new Color(.85f,.74f,.60f);break;
                case WorkerRole.Weaver:cloth=new Color(.26f,.57f,.51f);hat=new Color(.71f,.55f,.42f);break;
                case WorkerRole.Farmer:cloth=new Color(.64f,.47f,.25f);hat=new Color(.88f,.76f,.38f);break;
                case WorkerRole.Healer:cloth=new Color(.91f,.89f,.82f);hat=new Color(.72f,.16f,.16f);break;
                case WorkerRole.GriffinMiner:case WorkerRole.GriffinPresser:cloth=new Color(.48f,.32f,.65f);hat=new Color(.89f,.65f,.24f);break;
                case WorkerRole.IronMiner:cloth=slot==0?new Color(.38f,.33f,.28f):new Color(.55f,.39f,.27f);hat=metal;break;
                case WorkerRole.IronSmelter:cloth=new Color(.61f,.26f,.13f);hat=new Color(.30f,.26f,.23f);break;
                case WorkerRole.Storekeeper:cloth=new Color(.31f,.57f,.62f);hat=wood;break;
                default:cloth=new Color(.45f,.63f,.78f);hat=cloth;break;
            }
            Tint(body.GetComponent<Renderer>(),material,cloth);var t=body.transform;
            Part(t,"Head",new Vector3(0,.84f,0),new Vector3(.70f,.43f,.70f),skin,material,detailShadows,PrimitiveType.Sphere);
            Part(t,"Cap",new Vector3(0,1.05f,0),new Vector3(role==WorkerRole.Farmer?1.18f:.86f,.16f,.88f),hat,material,detailShadows,PrimitiveType.Cylinder);
            if(role==WorkerRole.Healer)Part(t,"MedicalBag",new Vector3(.57f,-.05f,0),new Vector3(.37f,.37f,.42f),hat,material,detailShadows);
            else if(role==WorkerRole.Builder||role==WorkerRole.Lumberjack||role==WorkerRole.Stonecutter||role==WorkerRole.IronMiner||role==WorkerRole.GriffinMiner)
            {
                Part(t,"ToolHandle",new Vector3(.61f,.02f,0),new Vector3(.10f,.74f,.10f),wood,material,detailShadows);
                if(role==WorkerRole.Lumberjack)Part(t,"AxeBlade",new Vector3(.78f,.36f,0),new Vector3(.37f,.32f,.11f),metal,material,detailShadows);
                else if(role==WorkerRole.Builder)Part(t,"HammerHead",new Vector3(.61f,.39f,0),new Vector3(.40f,.24f,.27f),metal,material,detailShadows);
                else {Part(t,"PickHead",new Vector3(.61f,.40f,0),new Vector3(.52f,.10f,.12f),metal,material,detailShadows);Part(t,"PickTip",new Vector3(.84f,.31f,0),new Vector3(.10f,.23f,.10f),metal,material,detailShadows);}
            }
            else if(role==WorkerRole.IronSmelter)Part(t,"LeatherApron",new Vector3(0,-.10f,.43f),new Vector3(.64f,.75f,.15f),wood,material,detailShadows);
            else if(role==WorkerRole.Scout){Part(t,"ScoutPack",new Vector3(0,.1f,-.57f),new Vector3(.65f,.7f,.36f),wood,material,detailShadows);Part(t,"Spyglass",new Vector3(.60f,.28f,.12f),new Vector3(.18f,.18f,.60f),new Color(.75f,.61f,.27f),material,detailShadows);}
            else if(role==WorkerRole.Forester)Part(t,"SeedSatchel",new Vector3(.52f,-.08f,0),new Vector3(.35f,.48f,.44f),wood,material,detailShadows);
        }
    }
}
