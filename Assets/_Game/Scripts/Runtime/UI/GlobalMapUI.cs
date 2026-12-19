using System;
using UnityEngine;
namespace CityBuilder
{
    // Older editor audits still validate the world generator used by v2 saves.
    public static class GlobalMapUI
    {
        public static bool IsOpen=>false;
#if UNITY_EDITOR
        static readonly Color32[] BiomeColors={new Color32(39,125,162,255),new Color32(248,210,137,255),new Color32(151,196,99,255),new Color32(47,126,91,255),new Color32(192,143,98,255),new Color32(142,145,176,255),new Color32(81,143,134,255)};
        static readonly Color32[] SiteColors={new Color32(245,218,122,255),new Color32(239,234,203,255),new Color32(116,188,234,255),new Color32(218,115,91,255),new Color32(181,153,205,255)};
        public static Texture2D MakeTexture(GlobalWorld world,GlobalSettlements settlements=null,bool political=false)
        {
            const int s=12;int width=GlobalWorld.Width*s,height=GlobalWorld.Height*s;
            var pixels=new Color32[width*height];
            var cellColors=new Color32[GlobalWorld.Width,GlobalWorld.Height];
            for(int cy=0;cy<GlobalWorld.Height;cy++)for(int cx=0;cx<GlobalWorld.Width;cx++)
            {
                var p=new Vector2Int(cx,cy);var b=world.Biome(p);var c=BiomeColors[(int)b];
                if(political&&settlements!=null&&b!=WorldBiome.Water)
                {var owner=settlements.RegionOwner(GlobalWorld.RegionId(p));if(owner!=WorldFaction.Unclaimed){var f=GlobalSettlements.ColorOf(owner);c=new Color32((byte)((c.r*45+f.r*55)/100),(byte)((c.g*45+f.g*55)/100),(byte)((c.b*45+f.b*55)/100),255);}}
                cellColors[cx,cy]=c;
            }
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)
            {
                int cx=x/s,cy=y/s,px=x%s,py=y%s;var p=new Vector2Int(cx,cy);var b=world.Biome(p);var color=cellColors[cx,cy];
                int h=world.Elevation(p),west=world.Elevation(new Vector2Int(Math.Max(0,cx-1),cy)),south=world.Elevation(new Vector2Int(cx,Math.Max(0,cy-1)));
                int shade=Mathf.Clamp((h-west+h-south)/8,-25,25)+((x*13+y*17)%7-3);
                if(b==WorldBiome.Water)shade=(px==2&&py==4||px==3&&py==4)?9:0;
                else if(b==WorldBiome.Forest&&((px==4&&py>=3&&py<=8)||(py==4&&px>=2&&px<=6)||(py==6&&px>=3&&px<=5)))shade-=25;
                else if(b==WorldBiome.Mountains&&py>=3&&py<=9&&Math.Abs(px-6)<=9-py)shade+=py>6?48:-18;
                else if(b==WorldBiome.Marsh&&py==3&&px>=2&&px<=7)shade-=25;
                if(x%(s*GlobalWorld.RegionSize)==0||y%(s*GlobalWorld.RegionSize)==0)shade-=20;
                pixels[y*width+x]=new Color32((byte)Mathf.Clamp(color.r+shade,0,255),(byte)Mathf.Clamp(color.g+shade,0,255),(byte)Mathf.Clamp(color.b+shade,0,255),255);
            }
            foreach(var site in world.Sites)
            {
                int cx=site.Cell.x*s+s/2,cy=site.Cell.y*s+s/2;var kind=settlements!=null?settlements.Kind(site.Id):site.Kind;var col=political&&settlements!=null&&kind!=WorldSiteKind.Ruins?GlobalSettlements.ColorOf(settlements.Owner(site.Id)):SiteColors[(int)kind];
                for(int dy=-7;dy<=7;dy++)for(int dx=-7;dx<=7;dx++)
                {
                    bool shape=kind==WorldSiteKind.Village?dx*dx+dy*dy<=36:kind==WorldSiteKind.Town?Math.Abs(dx)<=5&&Math.Abs(dy)<=5:kind==WorldSiteKind.Fortress?dy>=-5&&dy<=6&&Math.Abs(dx)*2<=7-dy:Math.Abs(dx)+Math.Abs(dy)<=7;
                    if(!shape)continue;int x=cx+dx,y=cy+dy;if(x<0||y<0||x>=width||y>=height)continue;
                    bool edge=kind==WorldSiteKind.Village?dx*dx+dy*dy>=23:kind==WorldSiteKind.Town?Math.Abs(dx)==5||Math.Abs(dy)==5:kind==WorldSiteKind.Fortress?dy==-5||Math.Abs(dx)*2>=5-dy:Math.Abs(dx)+Math.Abs(dy)>=6;
                    pixels[y*width+x]=edge?new Color32(36,43,38,255):col;
                }
            }
            var tex=new Texture2D(width,height,TextureFormat.RGBA32,false);tex.name="GlobalWorldCartography";tex.wrapMode=TextureWrapMode.Clamp;tex.filterMode=FilterMode.Bilinear;tex.SetPixels32(pixels);tex.Apply(false,true);return tex;
        }
#endif
    }
}
