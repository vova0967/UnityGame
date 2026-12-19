using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CityBuilder
{
    // Only visuals are touched. No resource, pathfinding or time mutations.
    internal sealed class SeasonVisuals : IDisposable
    {
        const int FoliageBudget = 48, RoofBudget = 4, MaxRoofRenderers = 48;
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap"), MainTex = Shader.PropertyToID("_MainTex");
        static readonly int Weights = Shader.PropertyToID("_SeasonWeights"), SnowAmount = Shader.PropertyToID("_SnowAmount"), SnowMinY = Shader.PropertyToID("_SnowMinY");
        readonly WorldGrid grid;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly List<Material> ownedMaterials = new List<Material>();
        readonly List<GroundTexture> groundTextures = new List<GroundTexture>();
        readonly List<GroundBinding> groundBindings = new List<GroundBinding>();
        Mesh bareBranchMesh;
        readonly Dictionary<NatureNode, FoliageVisual> foliage = new Dictionary<NatureNode, FoliageVisual>();
        readonly Queue<FoliageVisual> foliageJobs = new Queue<FoliageVisual>();
        readonly Dictionary<PlacedBuilding, RoofVisual> roofs = new Dictionary<PlacedBuilding, RoofVisual>();
        readonly Queue<PlacedBuilding> roofJobs = new Queue<PlacedBuilding>();
        readonly HashSet<PlacedBuilding> queuedRoofs = new HashSet<PlacedBuilding>();
        Material bakeMaterial, snowMaterial;
        SeasonAppearance current = SeasonAppearance.ForSeason(SettlementSeason.Spring);
        bool foliageDirty, disposed;
        readonly bool enabled;
        readonly int textureLimit;
#if UNITY_EDITOR
        SettlementSeason? preview;
        internal void Preview(SettlementSeason? season) { preview = season; }
#endif
        sealed class GroundTexture
        {
            internal Texture Source;
            internal RenderTexture Output;
        }
        sealed class GroundBinding
        {
            internal Material Material;
            internal GroundTexture Texture;
            internal int Property;
        }
        sealed class Leaf
        {
            internal Renderer Renderer;
            internal int Slot;
            internal string Property;
            internal Color Original;
            internal bool Evergreen;
        }
        sealed class Crown
        {
            internal Transform Transform;
            internal Vector3 Scale;
            internal Renderer Renderer;
            internal bool Enabled;
        }
        sealed class FoliageVisual
        {
            internal GameObject Root;
            internal int Visibility;
            internal float Variety;
            internal bool Active = true;
            internal Transform BranchParent;
            internal Material BranchMaterial;
            internal GameObject Branches;
            internal readonly List<Leaf> Leaves = new List<Leaf>();
            internal readonly List<Crown> Crowns = new List<Crown>();
        }
        sealed class RoofVisual
        {
            internal Transform Model;
            internal readonly List<GameObject> Overlays = new List<GameObject>();
        }
        public Material[] GroundMaterials { get; }
        internal SeasonVisuals(WorldGrid grid, bool enabled, bool roofSnow, int maxTextureSize)
        {
            Shader.SetGlobalVector("_SunvaleCalendar", current.Weights);
            this.grid = grid; this.enabled = enabled; textureLimit = Mathf.Clamp(maxTextureSize, 256, 2048);
            GroundMaterials = new[] {grid.openMaterial, grid.frontierMaterial, grid.hiddenMaterial};
            if (!enabled) return;
            var bake = Resources.Load<Shader>("SeasonGroundBake");
            if (bake && bake.isSupported && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGB32))
            {
                bakeMaterial = Own(new Material(bake));
                GroundMaterials[0] = Ground(grid.openMaterial);
                GroundMaterials[1] = Ground(grid.frontierMaterial);
                BakeGround();
            }
            else Debug.LogWarning("CityBuilder: seasonal ground shader unavailable; original ground retained.", grid);
            if (roofSnow)
            {
                var snow = Resources.Load<Shader>("SeasonRoofSnow");
                if (snow && snow.isSupported) { snowMaterial = Own(new Material(snow)); snowMaterial.SetFloat(SnowAmount, 0); }
                else Debug.LogWarning("CityBuilder: roof snow shader unavailable; roof snow disabled.", grid);
            }
        }
        Material Own(Material material) { ownedMaterials.Add(material); return material; }
        Material Ground(Material source)
        {
            if (!source) return source;
            int property = source.HasProperty(BaseMap) ? BaseMap : MainTex;
            if (!source.HasProperty(property)) return source;
            var texture = source.GetTexture(property);
            if (!texture) texture = Texture2D.whiteTexture;
            GroundTexture item = groundTextures.Find(x => x.Source == texture);
            if (item == null)
            {
                // The two visible ground materials normally share one baked texture. Original UV scale stays intact.
                int width = Mathf.Clamp(texture.width, 256, textureLimit), height = Mathf.Clamp(texture.height, 256, textureLimit);
                var output = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default)
                {name = "Season_Ground_Runtime", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = Mathf.Max(1, texture.anisoLevel), useMipMap = true, autoGenerateMips = false};
                if (!output.Create()) { Object.Destroy(output); return source; }
                item = new GroundTexture {Source = texture, Output = output}; groundTextures.Add(item);
            }
            var copy = Own(new Material(source) {name = source.name + " (Season runtime)"});
            groundBindings.Add(new GroundBinding { Material = copy, Texture = item, Property = property });
            return copy;
        }
        static readonly Unity.Profiling.ProfilerMarker BakeMarker=new Unity.Profiling.ProfilerMarker("WildTown.Season.BakeGround");
        void BakeGround()
        {
            using var profile=BakeMarker.Auto();
            if (!bakeMaterial) return;
            // Keep the full-resolution original meadow in pure spring, even on mobile.
            bool spring = current.Weights.x >= 1f;
            foreach (var binding in groundBindings)
            {
                Texture texture = spring ? binding.Texture.Source : (Texture)binding.Texture.Output;
                binding.Material.SetTexture(binding.Property, texture);
                if (binding.Property == BaseMap && binding.Material.HasProperty(MainTex)) binding.Material.SetTexture(MainTex, texture);
            }
            if (spring) return;
            bakeMaterial.SetVector(Weights, current.Weights);
            var previous = RenderTexture.active;
            bool srgb = GL.sRGBWrite;
            try
            {
                foreach (var item in groundTextures)
                {
                    if (!item.Output.IsCreated() && !item.Output.Create()) continue;
                    GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear && item.Output.sRGB;
                    Graphics.Blit(item.Source, item.Output, bakeMaterial, 0);
                    item.Output.GenerateMips();
                }
            }
            finally { RenderTexture.active = previous; GL.sRGBWrite = srgb; }
        }
        static bool Contains(string value, string term) => value.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
        static bool LeafName(string name) => Contains(name,"crown") || Contains(name,"leaves") || Contains(name,"foliage") || Contains(name,"leaf") || Contains(name,"крона") || Contains(name,"листва");
        static bool PineName(string name) => Contains(name,"needles") || Contains(name,"pine") || Contains(name,"conifer") || Contains(name,"хвоя");
        static bool DeciduousMaterial(string name) => Contains(name,"Nature_Oak") || Contains(name,"Nature_Bush") || LeafName(name);
        internal void RefreshNature(NatureNode node)
        {
            if (!enabled || node == null) return;
            if (!node.Visual || node.IsPile || (node.Definition.kind != NatureKind.Tree && node.Definition.kind != NatureKind.Bush)) { ForgetNature(node); return; }
            if (!foliage.TryGetValue(node, out var item) || item.Root != node.Visual)
            {
                ForgetNature(node);
                item = new FoliageVisual {Root = node.Visual, Variety = ((node.Anchor.x * 73 + node.Anchor.y * 137) % 101) / 100f};
                foreach (var renderer in node.Visual.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = renderer.sharedMaterials;
                    bool allDeciduous = mats.Length > 0;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var mat = mats[i];
                        if (!mat) { allDeciduous = false; continue; }
                        bool pine = PineName(mat.name) || PineName(renderer.name);
                        bool deciduous = !pine && (DeciduousMaterial(mat.name) || LeafName(renderer.name));
                        allDeciduous &= deciduous;
                        if (!pine && !deciduous) continue;
                        string property = mat.HasProperty("_BaseColor") ? "_BaseColor" : "_Color";
                        if (!mat.HasProperty(property)) continue;
                        item.Leaves.Add(new Leaf {Renderer = renderer, Slot = i, Property = property, Original = mat.GetColor(property), Evergreen = pine});
                    }
                    // Shrink only an explicitly named separate crown, never a combined imported tree mesh.
                    if (allDeciduous && LeafName(renderer.name) && renderer.transform != node.Visual.transform && renderer.transform.parent != node.Visual.transform && renderer.transform.childCount == 0)
                        item.Crowns.Add(new Crown {Transform = renderer.transform, Scale = renderer.transform.localScale, Renderer = renderer, Enabled = renderer.enabled});
                    // The original oak is a trunk and two separate crowns. A shared, low-poly branch mesh
                    // supplies its winter silhouette; imported/custom trees are not modified by this fallback.
                    if (node.Definition.kind == NatureKind.Tree && renderer.name == "Trunk" && renderer.transform.parent &&
                        node.Definition.prefab && node.Definition.prefab.name == "PF_Oak" &&
                        (renderer.transform.localScale - new Vector3(.17f,.96f,.17f)).sqrMagnitude < .00001f && mats.Length == 1 && mats[0])
                    { item.BranchParent = renderer.transform.parent; item.BranchMaterial = mats[0]; }
                }
                if (item.Leaves.Count == 0 && item.Crowns.Count == 0) return;
                foliage.Add(node, item);
            }
            item.Visibility = node.Visibility;
            ApplyFoliage(item);
        }
        internal void ForgetNature(NatureNode node)
        {
            if (node != null && foliage.TryGetValue(node, out var item)) { item.Active = false; foliage.Remove(node); }
        }
        void ApplyFoliage(FoliageVisual item)
        {
            if (!item.Active || !item.Root) return;
            foreach (var leaf in item.Leaves)
            {
                if (!leaf.Renderer) continue;
                var tint = current.Foliage(leaf.Original, leaf.Evergreen, item.Variety);
                if (item.Visibility == 1) { tint.r *= .43f; tint.g *= .43f; tint.b *= .43f; }
                block.Clear(); leaf.Renderer.GetPropertyBlock(block, leaf.Slot); block.SetColor(leaf.Property, tint); leaf.Renderer.SetPropertyBlock(block, leaf.Slot);
            }
            foreach (var crown in item.Crowns) if (crown.Transform)
            {
                crown.Transform.localScale = crown.Scale * current.LeafRetention;
                if (crown.Renderer) crown.Renderer.enabled = crown.Enabled && current.LeafRetention > .035f;
            }
            ApplyBranches(item);
        }
        void ApplyBranches(FoliageVisual item)
        {
            if (!item.BranchParent || !item.BranchMaterial || item.Crowns.Count == 0) return;
            if (current.Snow <= .06f)
            {
                if (item.Branches) { item.Branches.SetActive(false); Object.Destroy(item.Branches); item.Branches = null; }
                return;
            }
            if (!item.Branches)
            {
                if (!bareBranchMesh) bareBranchMesh = CreateBranches();
                item.Branches = new GameObject("Season_BareBranches");
                item.Branches.transform.SetParent(item.BranchParent, false);
                item.Branches.transform.localRotation = Quaternion.Euler(0, item.Variety * 360f, 0);
                item.Branches.AddComponent<MeshFilter>().sharedMesh = bareBranchMesh;
                item.Branches.AddComponent<MeshRenderer>().sharedMaterial = item.BranchMaterial;
            }
            var renderer = item.Branches.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = item.Visibility == 0 ? ShadowCastingMode.On : ShadowCastingMode.Off;
            string property = item.BranchMaterial.HasProperty("_BaseColor") ? "_BaseColor" : "_Color";
            if (item.BranchMaterial.HasProperty(property))
            {
                var c = item.BranchMaterial.GetColor(property);
                if (item.Visibility == 1) { c.r *= .43f; c.g *= .43f; c.b *= .43f; }
                block.Clear(); block.SetColor(property,c); renderer.SetPropertyBlock(block,0);
            }
        }
        static Mesh CreateBranches()
        {
            var vertices = new List<Vector3>(); var triangles = new List<int>();
            void Branch(Vector3 a, Vector3 b, float radiusA, float radiusB)
            {
                var axis = (b-a).normalized;
                var u = Vector3.Cross(axis, Mathf.Abs(axis.y) > .9f ? Vector3.right : Vector3.up).normalized;
                var v = Vector3.Cross(axis,u);
                int first = vertices.Count;
                const int sides=5;
                for(int ring=0;ring<2;ring++) for(int i=0;i<sides;i++)
                {
                    float angle=i*Mathf.PI*2/sides;
                    vertices.Add((ring==0?a:b)+(u*Mathf.Cos(angle)+v*Mathf.Sin(angle))*(ring==0?radiusA:radiusB));
                }
                for(int i=0;i<sides;i++)
                {
                    int x=first+i,y=first+(i+1)%sides;
                    triangles.Add(x);triangles.Add(y);triangles.Add(x+sides);
                    triangles.Add(y);triangles.Add(y+sides);triangles.Add(x+sides);
                }
                // Close tapered tip; the base is embedded in the trunk or preceding branch.
                for(int i=1;i<sides-1;i++){triangles.Add(first+sides);triangles.Add(first+sides+i);triangles.Add(first+sides+i+1);}
            }
            Branch(new Vector3(0,.70f,0),new Vector3(.04f,1.42f,0),.075f,.012f);
            for(int i=0;i<5;i++)
            {
                float angle=i*2.399963f;var direction=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                float y=.75f+i*.095f;var start=new Vector3(0,y,0);var end=direction*(.31f-i*.018f)+Vector3.up*(y+.28f);
                Branch(start,end,.045f,.009f);
                Branch(Vector3.Lerp(start,end,.58f),end+Vector3.up*.16f+Vector3.Cross(Vector3.up,direction)*.11f,.018f,.004f);
            }
            var mesh=new Mesh {name="Season_BareOak_Shared"};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
        }
        internal void BuildingChanged(PlacedBuilding building)
        {
            if (snowMaterial && current.Snow > 0 && building && building.IsComplete) EnqueueRoof(building);
        }
        void EnqueueRoof(PlacedBuilding building) { if (building && queuedRoofs.Add(building)) roofJobs.Enqueue(building); }
        internal void ForgetBuilding(PlacedBuilding building)
        {
            if (building && roofs.TryGetValue(building, out var item)) { DestroyRoof(item); roofs.Remove(building); }
        }
        static void DestroyRoof(RoofVisual roof)
        {
            foreach (var go in roof.Overlays) if (go) { go.SetActive(false); Object.Destroy(go); }
            roof.Overlays.Clear();
        }
        static bool NamedRoof(Renderer renderer)
        {
            bool Match(string s) => Contains(s,"roof") || Contains(s,"ridge") || Contains(s,"thatch") || Contains(s,"awning") || Contains(s,"canopy") || Contains(s,"крыш") || Contains(s,"кровл");
            if (Match(renderer.name)) return true;
            foreach (var m in renderer.sharedMaterials) if (m && Match(m.name)) return true;
            return false;
        }
        static bool OpaqueMesh(MeshRenderer renderer, out Mesh mesh)
        {
            mesh = null;
            if (!renderer || !renderer.enabled || renderer.name == "__SeasonSnow" || !renderer.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) return false;
            // Crop meshes and changing warehouse cargo are not roof surfaces.
            for(var t=renderer.transform;t;t=t.parent)
                if(t.name.StartsWith("Crop_",System.StringComparison.Ordinal) || t.name=="WarehouseCargo")return false;
            var materials = renderer.sharedMaterials;
            if (materials.Length == 0) return false;
            foreach (var m in materials) if (!m || m.renderQueue > 2500 || (m.HasProperty("_AlphaClip") && m.GetFloat("_AlphaClip") > .5f) || (m.HasProperty("_Surface") && m.GetFloat("_Surface") > .5f)) return false;
            mesh = filter.sharedMesh; return true;
        }
        void SyncRoof(PlacedBuilding building)
        {
            if (!building) { if (roofs.TryGetValue(building, out var lost)) { DestroyRoof(lost); roofs.Remove(building); } return; }
            roofs.TryGetValue(building, out var old);
            if (!snowMaterial || current.Snow <= 0 || !building.IsComplete || building.Definition.isRoad || building.Definition.isWolfPit || building.transform.childCount == 0)
            { if (old != null) { DestroyRoof(old); roofs.Remove(building); } return; }
            var model = building.transform.GetChild(0);
            if (old != null && old.Model == model) return;
            if (old != null) DestroyRoof(old);
            var item = new RoofVisual {Model = model}; roofs[building] = item;
            var candidates = model.GetComponentsInChildren<MeshRenderer>(true);
            bool hasNamed = false; Bounds bounds = default; bool hasBounds = false;
            foreach (var r in candidates)
            {
                if (!OpaqueMesh(r,out _)) continue;
                hasNamed |= NamedRoof(r);
                if (!hasBounds) { bounds = r.bounds; hasBounds = true; } else bounds.Encapsulate(r.bounds);
            }
            if (!hasBounds) return;
            // Fallback for imported single-mesh buildings: only upper surfaces above 55% of model height.
            // For flat decorative objects without a roof, avoid painting their entire surface white.
            if (!hasNamed && bounds.size.y < .45f * grid.cellSize) return;
            float minY = bounds.min.y + bounds.size.y * .55f;
            foreach (var r in candidates)
            {
                if (item.Overlays.Count >= MaxRoofRenderers) break;
                if (!OpaqueMesh(r, out var mesh)) continue;
                bool named = NamedRoof(r);
                if (hasNamed && !named || !named && r.bounds.max.y < minY) continue;
                var go = new GameObject("__SeasonSnow"); go.transform.SetParent(r.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var overlay = go.AddComponent<MeshRenderer>();
                var materials = new Material[mesh.subMeshCount]; for (int i=0; i<materials.Length; i++) materials[i]=snowMaterial;
                overlay.sharedMaterials = materials; overlay.shadowCastingMode = ShadowCastingMode.Off; overlay.receiveShadows = true;
                overlay.lightProbeUsage = LightProbeUsage.Off; overlay.reflectionProbeUsage = ReflectionProbeUsage.Off;
                block.Clear(); block.SetFloat(SnowMinY, named ? -100000f : minY); overlay.SetPropertyBlock(block);
                item.Overlays.Add(go);
            }
        }
        internal void Tick(SettlementDate date)
        {
            if (!enabled || disposed) return;
            var next = SeasonAppearance.FromDate(date);
#if UNITY_EDITOR
            if (preview.HasValue) next = SeasonAppearance.ForSeason(preview.Value);
#endif
            if (next.Weights != current.Weights)
            {
                bool hadSnow = current.Snow > 0; current = next; Shader.SetGlobalVector("_SunvaleCalendar", current.Weights); BakeGround(); foliageDirty = true;
                if (snowMaterial)
                {
                    snowMaterial.SetFloat(SnowAmount, current.Snow);
                    if (hadSnow != (current.Snow > 0))
                    {
                        if (current.Snow > 0) foreach (var b in grid.PlacedBuildings) BuildingChanged(b);
                        else foreach (var b in roofs.Keys) EnqueueRoof(b);
                    }
                }
            }
            else if (current.Weights.x < 1f && groundTextures.Exists(x => !x.Output.IsCreated())) BakeGround(); // Android graphics context restoration.
            if (foliageDirty && foliageJobs.Count == 0) { foreach (var f in foliage.Values) foliageJobs.Enqueue(f); foliageDirty = false; }
            for (int i=0; i<FoliageBudget && foliageJobs.Count>0; i++) ApplyFoliage(foliageJobs.Dequeue());
            for (int i=0; i<RoofBudget && roofJobs.Count>0; i++) { var b=roofJobs.Dequeue(); queuedRoofs.Remove(b); SyncRoof(b); }
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true;
            foreach (var item in roofs.Values) DestroyRoof(item);
            foreach (var item in groundTextures) if (item.Output) { item.Output.Release(); Object.Destroy(item.Output); }
            foreach (var material in ownedMaterials) if (material) Object.Destroy(material);
            if (bareBranchMesh) Object.Destroy(bareBranchMesh);
            groundBindings.Clear(); roofs.Clear(); foliage.Clear(); roofJobs.Clear(); foliageJobs.Clear(); queuedRoofs.Clear(); ownedMaterials.Clear(); groundTextures.Clear();
        }
    }
}
