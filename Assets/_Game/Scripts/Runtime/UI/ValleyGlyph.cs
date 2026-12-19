using UnityEngine;
using UnityEngine.UI;
namespace CityBuilder
{
    public sealed class ValleyGlyph:MaskableGraphic
    {
        int kind;
        public int Kind {get=>kind;set{if(kind!=value){kind=value;SetVerticesDirty();}}}
        protected override void OnPopulateMesh(VertexHelper v)
        {
            v.Clear();float k=Mathf.Min(rectTransform.rect.width,rectTransform.rect.height)/16;
            Color gold=MobileUI.Accent,sea=new Color(.27f,.85f,1),green=new Color(.46f,.90f,.54f),red=new Color(1,.4f,.31f);
            void Stroke(float x,float y,float a,float b,float w,Color tint){
                Vector2 p=new Vector2(x,y),q=new Vector2(a,b),n=Vector2.Perpendicular((q-p).normalized)*w*.5f;
                int i=v.currentVertCount;v.AddVert((p+n)*k,tint,Vector2.zero);v.AddVert((q+n)*k,tint,Vector2.zero);
                v.AddVert((q-n)*k,tint,Vector2.zero);v.AddVert((p-n)*k,tint,Vector2.zero);v.AddTriangle(i,i+1,i+2);v.AddTriangle(i,i+2,i+3);
            }
            switch(kind){
                case 1:for(int j=-5;j<=4;j+=4)for(int i=-7;i<7;i+=4){Stroke(i,j,i+2,j+2,1.6f,sea);Stroke(i+2,j+2,i+4,j,1.6f,sea);}break;
                case 2:Stroke(0,-5,0,4,5,red);for(int j=-3;j<=3;j+=3)Stroke(-6,j,6,j,1,gold);Stroke(-3,7,3,2,1,red);Stroke(3,7,-3,2,1,red);break;
                case 3:Stroke(0,-7,0,7,1,gold);for(int j=-4;j<=2;j+=3){Stroke(-4,j+3,0,j,2,gold);Stroke(4,j+3,0,j,2,gold);}break;
                case 5:Stroke(0,-6,0,6,4,red);Stroke(-6,0,6,0,4,red);break;
                case 4:case 6:for(int i=0;i<8;i++){float x=Mathf.Cos(i*Mathf.PI/4),y=Mathf.Sin(i*Mathf.PI/4);Stroke(x*5,y*5,x*7,y*7,1.5f,gold);Stroke(0,0,x*3,y*3,2,kind==4?green:gold);}break;
                default:var gem=kind==7?sea:kind==8?gold:green;
                    Stroke(0,-6,0,5,4,gem);for(int i=-1;i<=1;i+=2){Stroke(0,-6,i*5,2,3,gem);Stroke(i*5,2,0,6,3,gem);}Stroke(-3,2,0,5,1.5f,Color.white);break;
            }
        }
    }
}
