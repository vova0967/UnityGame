using System.Collections.Generic;
using UnityEngine;
namespace CityBuilder
{
    public sealed class NatureWorld
    {
        readonly WorldGrid grid;
        readonly NatureCatalog catalog;
        readonly NatureNode[,] cells=new NatureNode[WorldGrid.Size,WorldGrid.Size];
        readonly List<NatureNode> nodes=new List<NatureNode>();
        readonly List<NatureNode> growing=new List<NatureNode>();
        readonly HashSet<NatureNode> visibilityDirty=new HashSet<NatureNode>();
        readonly Transform root;
        readonly System.Random random;
        public IReadOnlyList<NatureNode> Nodes=>nodes;
        public NatureWorld(WorldGrid grid,NatureCatalog catalog)
        { this.grid=grid; this.catalog=catalog; random=new System.Random(unchecked(catalog.seed ^ grid.WorldSeed)); root=new GameObject("Nature_Runtime").transform; root.SetParent(grid.transform,false); }
        public NatureNode At(Vector2Int p)=>grid.Inside(p)?cells[p.x,p.y]:null;
        public bool Contains(NatureNode n)=>n!=null && At(n.Anchor)==n;
        public bool CampDiscovered(NatureNode n)=>Contains(n)&&n.Definition.kind==NatureKind.BanditCamp&&grid.FootprintExplored(n.Anchor,n.Footprint);
        public bool EntirelyOpen(NatureNode n)=>Contains(n)&&grid.FootprintOpen(n.Anchor,n.Footprint);
        public bool Free(Vector2Int p,Vector2Int s,bool restoring=false)
        {
            if(!grid.FootprintInside(p,s))return false;
            for(int x=0;x<s.x;x++)for(int y=0;y<s.y;y++) {var c=p+new Vector2Int(x,y);if(grid.BuildingAt(c)||At(c)!=null||!restoring&&(grid.RoadAt(c)||grid.EntranceReserved(c)))return false;}
            return true;
        }
        internal void Capture(SettlementSnapshot s){foreach(var n in nodes)s.nature.Add(new SaveNature{id=n.Definition.id,anchor=n.Anchor,remaining=n.Remaining,initial=n.InitialStock,scale=n.SizeFactor,growth=n.GrowthRemaining,pile=n.IsPile,priority=n.Priority});}
        internal void Restore(SettlementSnapshot s)
        {
            foreach(var d in s.nature)
            {
                var def=System.Array.Find(catalog.definitions,x=>x&&x.id==d.id);if(!def)continue;
                var n=Add(def,d.anchor,d.growth,true);if(n==null)continue;
                int multiplier=s.stoneSchema==0&&def.kind==NatureKind.Stone&&!d.pile?2:1;
                n.Remaining=(int)System.Math.Min(int.MaxValue,(long)d.remaining*multiplier);n.InitialStock=(int)System.Math.Min(int.MaxValue,(long)d.initial*multiplier);n.SizeFactor=d.scale;n.Priority=d.priority;
                if(d.pile)BreakIntoPile(n);else if(n.Visual)n.Visual.transform.localScale=Vector3.one*n.SizeFactor*(n.GrowthRemaining>0?Mathf.Lerp(.22f,1,1-Mathf.Clamp01(n.GrowthRemaining/30f)):1);
            }
        }
        public void Generate()
        {
            // Guaranteed accessible samples; avoid the immediate town hall and preserve paths.
            int a=WorldGrid.Start;
            Sample(NatureKind.Tree,new Vector2Int(a+2,a+3),0);
            Sample(NatureKind.Tree,new Vector2Int(a+4,a+3),1);
            Sample(NatureKind.Stone,new Vector2Int(a+11,a+3),0);
            Sample(NatureKind.Chest,new Vector2Int(a+2,a+11),0);
            Sample(NatureKind.Ruin,new Vector2Int(a+11,a+10),0);
            Sample(NatureKind.Bush,new Vector2Int(a+4,a+11),0);
            for(int x=0;x<WorldGrid.Size;x++)for(int y=0;y<WorldGrid.Size;y++)
            {
                // Leave main cross through town clear, including building entrances.
                int m=a+WorldGrid.StartingSize/2;
                if(grid.IsUnlocked(new Vector2Int(x,y)) && (Mathf.Abs(x-m)<=1 || Mathf.Abs(y-m)<=1 || (x>=m+2&&x<=m+11&&y>=m+2&&y<=m+9)))continue;
                if(random.NextDouble()>=catalog.density)continue;
                var d=ChooseWeighted(); if(d) Add(d,new Vector2Int(x,y),0);
            }
            EnsureRuins(0);
            GenerateIronDeposits();GenerateBanditCamps();
        }
        internal void EnsureRuins(int found)
        {
            int need=catalog.relics.Length-found;
            foreach(var n in nodes)if(n.Definition.kind==NatureKind.Ruin)need--;
            if(need<=0)return;
            var ruin=System.Array.Find(catalog.definitions,d=>d&&d.kind==NatureKind.Ruin);
            for(int r=15;need>0&&r<74;r++)
            for(int i=-r;need>0&&i<=r;i++){
                var a=new Vector2Int(73+i,73+r);
                if(grid.Valley?.Owns(a)==true||grid.IsUnlocked(a))continue;
                if(Add(ruin,a,0)!=null)need--;
            }
        }
        public void GenerateIronDeposits()
        {
            var def=System.Array.Find(catalog.definitions,d=>d&&d.kind==NatureKind.IronDeposit);if(!def)return;
            var rng=random;
            // At least three accessible deposits when space permits; remaining ones are scattered in the world.
            var open=new List<Vector2Int>();var locked=new List<Vector2Int>();
            int m=WorldGrid.Start+WorldGrid.StartingSize/2;
            for(int x=0;x<WorldGrid.Size;x++)for(int y=0;y<WorldGrid.Size;y++)
            {var p=new Vector2Int(x,y);if(!Free(p,Vector2Int.one)||grid.RoadAt(p))continue;if(grid.IsUnlocked(p)){if(Mathf.Abs(x-m)>2&&Mathf.Abs(y-m)>2)open.Add(p);}else locked.Add(p);}
            void Scatter(List<Vector2Int> cells,int count){for(int i=0;i<count&&cells.Count>0;i++){int j=rng.Next(cells.Count);var p=cells[j];cells[j]=cells[cells.Count-1];cells.RemoveAt(cells.Count-1);var n=Add(def,p,0);if(n!=null){n.Remaining=n.InitialStock=rng.Next(def.minimumStock,def.stock+1);n.SizeFactor=Mathf.Lerp(.78f,1f,Mathf.InverseLerp(def.minimumStock,def.stock,n.InitialStock));if(n.Visual)n.Visual.transform.localScale=Vector3.one*n.SizeFactor;}}}
            Scatter(open,3);Scatter(locked,75);
        }
        public void GenerateBanditCamps(int count=32,int forcedStrength=0)
        {
            var def=System.Array.Find(catalog.definitions,d=>d&&d.kind==NatureKind.BanditCamp);if(!def)return;
            var rng=random;
            const int clearance=12;
            var forbidden=new bool[WorldGrid.Size,WorldGrid.Size];
            // Build a conservative rectangular exclusion band around all owned cells.
            for(int x=0;x<WorldGrid.Size;x++)for(int y=0;y<WorldGrid.Size;y++)if(grid.IsUnlocked(new Vector2Int(x,y)))
                for(int a=Mathf.Max(0,x-clearance);a<=Mathf.Min(WorldGrid.Size-1,x+clearance);a++)for(int b=Mathf.Max(0,y-clearance);b<=Mathf.Min(WorldGrid.Size-1,y+clearance);b++)forbidden[a,b]=true;
            var pool=new List<Vector2Int>();
            for(int x=3;x<=WorldGrid.Size-def.footprint.x-3;x++)for(int y=3;y<=WorldGrid.Size-def.footprint.y-3;y++)
            {var p=new Vector2Int(x,y);if(!Free(p,def.footprint))continue;bool safe=true;for(int a=0;a<def.footprint.x;a++)for(int b=0;b<def.footprint.y;b++)if(forbidden[x+a,y+b])safe=false;if(safe)pool.Add(p);}
            var anchors=new List<Vector2Int>();foreach(var n in nodes)if(n.Definition.kind==NatureKind.BanditCamp)anchors.Add(n.Anchor);int added=0;
            while(pool.Count>0&&added<count)
            {
                int j=rng.Next(pool.Count);var p=pool[j];pool[j]=pool[pool.Count-1];pool.RemoveAt(pool.Count-1);
                if(anchors.Exists(a=>(a-p).sqrMagnitude<100))continue;
                var n=Add(def,p,0);if(n==null)continue;n.Remaining=n.InitialStock=forcedStrength>0?forcedStrength:rng.Next(1,4);n.SizeFactor=1;if(n.Visual)n.Visual.transform.localScale=Vector3.one;anchors.Add(p);added++;
            }
        }
        internal void RelocateLegacyStartingCamps()
        {
            var legacy=new List<NatureNode>();var start=new RectInt(WorldGrid.Start,WorldGrid.Start,WorldGrid.StartingSize,WorldGrid.StartingSize);
            foreach(var n in nodes)if(n.Definition.kind==NatureKind.BanditCamp&&start.Overlaps(new RectInt(n.Anchor,n.Footprint)))legacy.Add(n);
            foreach(var n in legacy){int strength=n.InitialStock;if(Remove(n))GenerateBanditCamps(1,strength);}
        }
        public void ReturnIronDeposit(Vector2Int p,int remaining)
        {
            if(remaining<=0)return;var d=System.Array.Find(catalog.definitions,x=>x&&x.kind==NatureKind.IronDeposit);if(!d)return;
            var n=Add(d,p,0,true);if(n!=null)n.Remaining=n.InitialStock=remaining;
        }
        void Sample(NatureKind kind,Vector2Int p,int index)
        { foreach(var d in catalog.definitions)if(d && d.Valid && d.kind==kind) { if(index--==0){Add(d,p,0);return;} } }
        NatureDefinition ChooseWeighted()
        {
            int total=0;foreach(var d in catalog.definitions) if(d && d.Valid)total+=d.weight;
            if(total<=0)return null; int r=random.Next(total);
            foreach(var d in catalog.definitions)if(d && d.Valid){r-=d.weight;if(r<0)return d;}return null;
        }
        NatureNode Add(NatureDefinition d,Vector2Int p,float growth,bool restoring=false)
        {
            if(!d || !d.Valid || !Free(p,d.footprint,restoring))return null;
            var n=new NatureNode(d,p){GrowthRemaining=growth};
            if(d.minimumStock>0&&d.minimumStock<=d.stock){n.InitialStock=n.Remaining=random.Next(d.minimumStock,d.stock+1);n.SizeFactor=Mathf.Lerp(.78f,1f,Mathf.InverseLerp(d.minimumStock,d.stock,n.InitialStock));}
            nodes.Add(n);if(growth>0)growing.Add(n);
            for(int x=0;x<n.Footprint.x;x++)for(int y=0;y<n.Footprint.y;y++)cells[p.x+x,p.y+y]=n;
            if(d.kind==NatureKind.BanditCamp)grid.NavigationChanged();
            Refresh(n);return n;
        }
        public NatureDefinition PlantType()
        { foreach(var d in catalog.definitions)if(d && d.Valid && d.kind==NatureKind.Tree && d.footprint==Vector2Int.one)return d;return null; }
        public bool Plant(Vector2Int p,float growth=30)
        { var d=PlantType();return d && grid.IsUnlocked(p) && Add(d,p,Mathf.Max(1,growth))!=null; }
        public bool BreakIntoPile(NatureNode n)
        {
            if(!EntirelyOpen(n)||!n.TryBreak())return false;
            grid.Seasons?.ForgetNature(n);
            if(n.Visual){n.Visual.SetActive(false);Object.Destroy(n.Visual);n.Visual=null;}
            n.Visibility=-1;Refresh(n);return true;
        }
        public void UpdatePile(NatureNode n)
        {
            if(!Contains(n)||!n.IsPile)return;
            if(n.Remaining<=0){Remove(n);return;}
            // Keep the footprint, but shrink the height of the remaining stock.
            if(n.Visual)n.Visual.transform.localScale=new Vector3(1,Mathf.Lerp(.35f,1,Mathf.Clamp01((float)n.Remaining/Mathf.Max(1,n.InitialStock))),1);
        }
        GameObject CreatePile(NatureNode n,Transform parent)
        {
            if(n.Definition.pilePrefab)return Object.Instantiate(n.Definition.pilePrefab,parent,false);
            var model=new GameObject("Resource_Pile");model.transform.SetParent(parent,false);
            bool wood=n.Definition.kind==NatureKind.Tree;
            var mat=wood?catalog.woodPileMaterial:catalog.stonePileMaterial;
            if(!mat)mat=grid.fallbackBuildingMaterial;
            int count=wood?5:7;
            for(int i=0;i<count;i++)
            {
                var piece=RuntimePrimitive.Create(wood?PrimitiveType.Cylinder:PrimitiveType.Sphere);
                piece.name=wood?"Log":"Stone";piece.transform.SetParent(model.transform,false);
                if(wood)
                {
                    int row=i<3?0:1;int column=i<3?i:i-3;
                    piece.transform.localPosition=new Vector3(0,.10f+row*.16f,(column-(row==0?1f:.5f))*.20f);
                    piece.transform.localRotation=Quaternion.Euler(0,0,90);piece.transform.localScale=new Vector3(.19f,.39f,.19f);
                }
                else
                {
                    float angle=i*2.399963f;float radius=i==6?0:.26f;
                    piece.transform.localPosition=new Vector3(Mathf.Cos(angle)*radius,i==6?.24f:.12f,Mathf.Sin(angle)*radius);
                    piece.transform.localRotation=Quaternion.Euler(i*17,i*39,i*13);piece.transform.localScale=new Vector3(.33f,.25f,.29f);
                }
                if(mat)piece.GetComponent<Renderer>().sharedMaterial=mat;
            }
            return model;
        }
        public bool ReturnCargo(NatureNode origin,int amount,Vector2Int near)
        {
            if(origin==null||amount<=0)return false;
            if(Contains(origin)&&origin.IsPile){origin.Remaining+=amount;UpdatePile(origin);return true;}
            // If the last load removed the original pile, create a small recovered pile nearby.
            for(int radius=0;radius<=4;radius++)for(int x=-radius;x<=radius;x++)for(int y=-radius;y<=radius;y++)
            {
                if(Mathf.Max(Mathf.Abs(x),Mathf.Abs(y))!=radius)continue;
                var p=near+new Vector2Int(x,y);if(!grid.FootprintOpen(p,origin.Footprint)||!Free(p,origin.Footprint))continue;
                var n=Add(origin.Definition,p,0);if(n==null)continue;n.Remaining=n.InitialStock=amount;return BreakIntoPile(n);
            }
            return false;
        }
        // Commit the chest reward and remove the source BEFORE any Changed listener can
        // refresh UI, save the world or throw. A stale selection can never pay again.
        public bool TryCollectChest(NatureNode n,IReadOnlyDictionary<string,int> rewards)
        {
            if(!EntirelyOpen(n)||n.Definition.kind!=NatureKind.Chest)return false;
            if(!grid.Stock.CreditBatch(rewards,false))return false;
            Remove(n);grid.Stock.Notify();return true;
        }
        public bool Remove(NatureNode n)
        {
            if(!Contains(n))return false;
            for(int x=0;x<n.Footprint.x;x++)for(int y=0;y<n.Footprint.y;y++)cells[n.Anchor.x+x,n.Anchor.y+y]=null;
            if(n.Definition.kind==NatureKind.BanditCamp)grid.NavigationChanged();
            nodes.Remove(n);growing.Remove(n);grid.Seasons?.ForgetNature(n);if(n.Visual) {n.Visual.SetActive(false);Object.Destroy(n.Visual);}n.Visual=null; n.Reserved=false;return true;
        }
        public void Tick(float dt)
        { for(int i=growing.Count-1;i>=0;i--){var n=growing[i];n.GrowthRemaining=Mathf.Max(0,n.GrowthRemaining-dt);if(n.Visual)n.Visual.transform.localScale=Vector3.one*n.SizeFactor*Mathf.Lerp(.22f,1,1-Mathf.Clamp01(n.GrowthRemaining/30f));if(n.GrowthRemaining<=0)growing.RemoveAt(i);} }
        public void RefreshVisibility(RectInt changedArea)
        {
            // A node's visibility changes only if at least one occupied cell changes.
            var dirty=visibilityDirty;dirty.Clear();
            for(int x=Mathf.Max(0,changedArea.xMin);x<Mathf.Min(WorldGrid.Size,changedArea.xMax);x++)
                for(int y=Mathf.Max(0,changedArea.yMin);y<Mathf.Min(WorldGrid.Size,changedArea.yMax);y++)
                {var n=cells[x,y];if(n!=null)dirty.Add(n);}
            foreach(var n in dirty)Refresh(n);dirty.Clear();
        }
        void Refresh(NatureNode n)
        {
            int state=0;
            // Never display a multi-cell model overlapping fully hidden land.
            for(int x=0;x<n.Footprint.x;x++)for(int y=0;y<n.Footprint.y;y++)state=Mathf.Max(state,grid.Visibility(n.Anchor.x+x,n.Anchor.y+y));
            if(state==n.Visibility)return;n.Visibility=state;
            if(state==2){grid.Seasons?.ForgetNature(n);if(n.Visual){n.Visual.SetActive(false);Object.Destroy(n.Visual);n.Visual=null;}return;}
            if(!n.Visual)
            {
                var holder=new GameObject(n.Definition.id+"_"+n.Anchor);holder.transform.SetParent(root,false); holder.transform.position=grid.Center(n.Anchor,n.Footprint);
                var model=n.IsPile?CreatePile(n,holder.transform):Object.Instantiate(n.Definition.prefab,holder.transform,false);model.transform.localPosition=Vector3.zero;model.transform.localRotation=Quaternion.identity;
                if(BuildingModelFactory.TryBounds(holder.transform,model.GetComponentsInChildren<Renderer>(true),out var b))
                {
                    float f=Mathf.Min(n.Footprint.x*grid.cellSize/Mathf.Max(.001f,b.size.x),n.Footprint.y*grid.cellSize/Mathf.Max(.001f,b.size.z))*n.Definition.visualFill;
                    model.transform.localScale*=f;model.transform.localPosition=-new Vector3(b.center.x,b.min.y,b.center.z)*f;
                }
                foreach(var c in holder.GetComponentsInChildren<Collider>(true))c.enabled=false;
                n.Visual=holder;if(!n.IsPile)holder.transform.localScale=Vector3.one*n.SizeFactor*(n.GrowthRemaining>0?.22f:1f);
                if(n.IsPile)UpdatePile(n);
            }
            var block=new MaterialPropertyBlock();
            foreach(var r in n.Visual.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode=state==0?UnityEngine.Rendering.ShadowCastingMode.On:UnityEngine.Rendering.ShadowCastingMode.Off;
                var mats=r.sharedMaterials;
                for(int i=0;i<mats.Length;i++)if(mats[i])
                {
                    string prop=mats[i].HasProperty("_BaseColor")?"_BaseColor":"_Color";
                    if(!mats[i].HasProperty(prop))continue;
                    block.Clear();r.GetPropertyBlock(block,i);Color c=mats[i].GetColor(prop);if(state==1)c=new Color(c.r*.43f,c.g*.43f,c.b*.43f,c.a);block.SetColor(prop,c);r.SetPropertyBlock(block,i);
                }
            }
            grid.Seasons?.RefreshNature(n);
        }
    }
}
