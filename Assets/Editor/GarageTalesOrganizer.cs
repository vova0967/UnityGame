#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;

namespace GarageTales.EditorTools
{
    public sealed class GarageTalesOrganizer : EditorWindow
    {
        const string Target = "Assets/_Game/";
        const string History = ".GarageTalesMoves";
        const int PageSize = 40;
        static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
        static readonly HashSet<string> Protected = new HashSet<string>(new[] {
            "Editor","Editor Default Resources","Plugins","Resources","StreamingAssets",
            "Gizmos","Standard Assets","Pro Standard Assets","WebGLTemplates","ThirdParty",
            "Third Party","Packages","AddressableAssetsData","TextMesh Pro","EasyRoads3D",
            "EasyRoads3D Assets","Industrial_Zone_Modular_Pack","GeneratedRailway",
            "_TerrainAutoUpgrade","ProBuilder Data","Settings","Generated"
        }, IgnoreCase);

        [Serializable] public class Move
        {
            public string from, to, guid;
            public long bytes;
            public int folderFiles;
            public bool emptyBranch;
            [NonSerialized] public bool selected;
            [NonSerialized] public string issue;
        }
        [Serializable] public class EmptyFolder { public string path, guid; }
        [Serializable] public class Batch
        {
            public List<Move> moves = new List<Move>();
            public List<EmptyFolder> folders = new List<EmptyFolder>();
        }

        readonly List<Move> rows = new List<Move>();
        DefaultAsset folder;
        Vector2 scroll;
        int page, groupIndex, layout;
        bool ByType => layout != 2;
        bool FinalPass => layout == 0;
        static readonly string[] Layouts = { "Финальная сортировка", "По типам — текстуры, материалы, модели, префабы", "По группам — прежняя схема" };
        string[] groups = Array.Empty<string>();

        string GroupOf(Move move)
        {
            var parts = move.to.Substring(Target.Length).Split('/');
            if (ByType) return parts[0];
            return (parts.Length > 2 || move.folderFiles > 0) && parts[0] != "UI" ? parts[0] + "/" + parts[1] : parts[0];
        }
        string summary = "Выберите папку или нажмите «Сканировать всю Assets».";
        string filter = "";

        [MenuItem("Tools/Garage Tales/Project Organizer")]
        static void Open()
        {
            var window = GetWindow<GarageTalesOrganizer>("Порядок в проекте");
            window.minSize = new Vector2(640, 430);
        }

        static string Category(string path)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".fbx": case ".obj": case ".dae": return "Models";
                case ".png": case ".jpg": case ".jpeg": case ".tga": case ".psd":
                case ".tif": case ".tiff": case ".exr": case ".hdr": return "Textures";
                case ".wav": case ".mp3": case ".ogg": case ".aiff": return "Audio";
                case ".mat": return "Materials";
                case ".prefab": return "Prefabs";
                case ".anim": case ".controller": case ".overridecontroller": return "Animations";
                case ".physicmaterial": case ".physicsmaterial": case ".physicsmaterial2d": return "PhysicsMaterials";
                default: return null;
            }
        }

        static bool Safe(string path, bool allowProtected = false)
        {
            if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/", StringComparison.Ordinal)
                || path.Contains("\\") || path.Contains(":")) return false;
            string current = "";
            foreach (var part in path.Split('/'))
            {
                if (part.Length == 0 || part.StartsWith(".") || part.EndsWith("~") ||
                    part.TrimEnd(' ', '.') != part || (!allowProtected && Protected.Contains(part))) return false;
                current = current.Length == 0 ? part : current + "/" + part;
                if ((Directory.Exists(current) || File.Exists(current)) &&
                    (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return false;
            }
            return true;
        }

        // Match folder boundaries, most specific route first. Keep unknown sources in place.
        static readonly (string source, string destination)[] Routes =
        {
            ("Assets/Models/car/ENGINE/", "Vehicles/Car/Engine"),
            ("Assets/Models/car/", "Vehicles/Car"),
            ("Assets/Models/garage/", "Environment/Garage"),
            ("Assets/Models/railway/", "Environment/Railway"),
            ("Assets/Models/EVRIMOMENT/Home/", "Environment/Home"),
            ("Assets/Models/EVRIMOMENT/Petrovish_Home/", "Environment/Buildings/Petrovish_Home"),
            ("Assets/Models/EVRIMOMENT/postOffice/", "Environment/Buildings/PostOffice"),
            ("Assets/Models/EVRIMOMENT/dushevaya/", "Environment/Buildings/Shower"),
            ("Assets/Models/EVRIMOMENT/Electrical Substation/", "Environment/Buildings/Substation"),
            ("Assets/Models/EVRIMOMENT/country house01/", "Environment/Buildings/CountryHouse01"),
            ("Assets/Art/Environment/Cliffs/", "Environment/Cliffs"),
            ("Assets/Art/Environment/Ground/", "Environment/Ground"),
            ("Assets/Models/PROPS/electrostolb/", "Environment/PowerPoles"),
            ("Assets/Models/PROPS/letter/", "Props/Letter"),
            ("Assets/Models/PROPS/cubicRubic/", "Props/RubiksCube"),
            ("Assets/Models/PROPS/veshalka/", "Props/Hanger"),
            ("Assets/Models/PROPS/T-shirrts/", "Props/Shirts"),
            ("Assets/Models/Materials/", "Props/Posters"),
            ("Assets/Models/EAT/drojji/", "Props/Food/Yeast"),
            ("Assets/Models/EAT/sugar/", "Props/Food/Sugar"),
            ("Assets/START GAME/Models/", "Intro/Props"),
            ("Assets/START GAME/Sounds/", "Intro/Audio"),
            ("Assets/sound/wather/", "Audio/Weather"),
            ("Assets/sound/carBuilder/", "Audio/CarBuilder"),
            ("Assets/sound/Music/", "Audio/Music"),
            ("Assets/sound/ambient/", "Audio/Ambience"),
            ("Assets/UI/", "UI"),
            ("Assets/PhysicMaterials/", "PhysicsMaterials")
        };

        static readonly HashSet<string> TypeFolders = new HashSet<string>(new[] {
            "Materials", "Materals", "Materiaals", "Textures", "texturesAndMat",
            "Models", "Meshes", "Prefab", "Prefabs", "prebaf", "Prebad"
        }, IgnoreCase);

        static readonly HashSet<string> Bundles = new HashSet<string>(new[] {
            "NatureManufacture Assets", "Flooded_Grounds", "_ExternalContent",
            "Footsteps - Essentials", "Door, Cabinet and Locker Sound Pack (Free)",
            "FencesPack", "Farm Props Pack", "Julliretta 3D"
        }, IgnoreCase);

        static bool Under(string path, string prefix) =>
            path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);

        static string Destination(string path, out string reason)
        {
            string name = Path.GetFileName(path);
            reason = "Данные сцены или запечённое освещение";
            if (Under(name, "ReflectionProbe-") || Under(name, "Lightmap-") ||
                Under(path, "Assets/OutdoorsScene/")) return null;

            reason = "Защищённая папка";
            var parts = path.Split('/');
            if (parts.Any(Protected.Contains)) return null;
            reason = "Набор ресурсов оставлен целиком";
            if (parts.Any(Bundles.Contains)) return null;
            reason = "Уже в _Game";
            if (Under(path, Target)) return null;
            reason = "Аудио с контейнерами и микшером";
            if (Under(path, "Assets/Audio/")) return null;
            reason = "Смешанная группа с кодом или настройками";
            if (Under(path, "Assets/START GAME/Models/beer/") ||
                Under(path, "Assets/START GAME/Models/beer (1) Variant.prefab") ||
                Under(path, "Assets/Models/EVRIMOMENT/Home/VERANDA/")) return null;

            reason = "Тип не сортируется";
            string category = Category(path);
            if (category == null) return null;
            reason = "Нет правила для исходной папки";
            foreach (var route in Routes)
            {
                if (!Under(path, route.source)) continue;
                reason = "Исключённый путь или ссылка";
                if (!Safe(path)) return null;

                string group = route.destination;
                var relative = path.Substring(route.source.Length).Split('/');
                for (int i = 0; i < relative.Length - 1; i++)
                    if (!TypeFolders.Contains(relative[i])) group += "/" + relative[i];

                // Keep the content group first, then the type. Audio and UI already have a type.
                if (category != "Audio" && category != "PhysicsMaterials" && route.destination != "UI")
                    group += "/" + category;
                reason = null;
                return Target + group + "/" + name;
            }
            return null;
        }

        // Old journals used extension-first destinations. Only accept those for rollback.
        static string LegacyDestination(string path)
        {
            var category = Category(path);
            if (category == null || !Safe(path)) return null;
            string relative = path.Substring(7);
            if (relative.StartsWith("_Game/", StringComparison.OrdinalIgnoreCase))
                relative = relative.Substring(6);
            if (relative.StartsWith(category + "/", StringComparison.OrdinalIgnoreCase))
                return Target + relative;
            return Target + category + "/" + relative;
        }

        static bool Occupied(string path)
        {
            return File.Exists(path) || Directory.Exists(path) || File.Exists(path + ".meta")
                || !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets));
        }

        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        // Non-overlapping roots. Move each directory once so its .meta and layout survive.
        static readonly Dictionary<string, string> WholeFolders = new Dictionary<string, string>(IgnoreCase)
        {
            ["Assets/Audio"] = "Audio/Soundscape",
            ["Assets/sound/Footsteps - Essentials"] = "Audio/Footsteps - Essentials",
            ["Assets/sound/Door, Cabinet and Locker Sound Pack (Free)"] = "Audio/Door, Cabinet and Locker Sound Pack (Free)",
            ["Assets/Models/EVRIMOMENT/Flooded_Grounds"] = "Environment/Flooded_Grounds",
            ["Assets/Models/EVRIMOMENT/Abandoned buildings"] = "Environment/Buildings/Abandoned buildings",
            ["Assets/Models/EVRIMOMENT/russian_buildings"] = "Environment/Buildings/russian_buildings",
            ["Assets/Models/EVRIMOMENT/Village_010"] = "Environment/Buildings/Village_010",
            ["Assets/Models/EVRIMOMENT/Village_020"] = "Environment/Buildings/Village_020",
            ["Assets/Models/EVRIMOMENT/Village_021"] = "Environment/Buildings/Village_021",
            ["Assets/Models/PROPS/FENCES"] = "Environment/Fences",
            ["Assets/Models/PROPS/Farm Props Pack"] = "Props/Farm Props Pack",
            ["Assets/Models/PROPS/Couch_vintage"] = "Props/Couch_vintage",
            ["Assets/Models/PROPS/DS 80s Television"] = "Props/DS 80s Television",
            ["Assets/Models/PROPS/Wood_Boat"] = "Props/Wood_Boat",
            ["Assets/Models/NPS"] = "Characters/NPC",
            ["Assets/Models/Player"] = "Characters/Player",
            ["Assets/PlayerHandInteraction"] = "Characters/PlayerHands",
            ["Assets/Models/EAT/beer"] = "Props/Food/Beer",
            ["Assets/Models/EAT/Cucumber-c412f7d4"] = "Props/Food/Cucumber",
            ["Assets/Models/EAT/Pastry-eedd4dc3"] = "Props/Food/Pastry",
            ["Assets/Models/EAT/Smoked_Sausage-ead83b2b"] = "Props/Food/SmokedSausage",
            ["Assets/Art/Environment/Vegetation"] = "Environment/Vegetation",
            ["Assets/Art/Environment/_ExternalContent"] = "Environment/ExternalContent",
            ["Assets/Art/Environment/DetailMap"] = "Environment/DetailMap",
            ["Assets/Art/Environment/GenericMaterials"] = "Environment/GenericMaterials",
            ["Assets/Art/Environment/Hive_Tish"] = "Environment/Hive_Tish",
            ["Assets/Art/Environment/Phys_Objects"] = "Environment/Phys_Objects",
            ["Assets/Art/FX"] = "VFX/Effects",
            ["Assets/Art/LensFlarePresets"] = "VFX/LensFlarePresets",
            ["Assets/Art/LUTs"] = "VFX/LUTs",
            ["Assets/Art/UnityHDRI"] = "Environment/UnityHDRI",
            ["Assets/Art/UI"] = "UI/Art",
            ["Assets/START GAME/videoPC"] = "Intro/VideoPC"
        };

        // Match standalone resources. Embedded FBX sub-assets stay with the model.
        static string ResourceType(string path)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".blend": case ".max": case ".ma": case ".mb": case ".3ds":
                case ".dxf": case ".glb": case ".c4d": return "Models";
                case ".dds": case ".psb": case ".bmp": case ".gif": case ".iff":
                case ".pict": case ".ktx": case ".ktx2": case ".cubemap":
                case ".rendertexture": case ".customrendertexture": return "Textures";
                case ".asset":
                    var type = AssetDatabase.GetMainAssetTypeAtPath(path);
                    if (type != null && typeof(Texture).IsAssignableFrom(type)) return "Textures";
                    if (type == typeof(Material)) return "Materials";
                    if (type == typeof(Mesh)) return "Models";
                    return null;
                default:
                    string category = Category(path);
                    return category == "Models" || category == "Materials" ||
                        category == "Textures" || category == "Prefabs" ? category : null;
            }
        }

        // Reconstruct the same object path before and after the previous group sort.
        static string ObjectPath(string path)
        {
            if (Under(path, Target)) return path.Substring(Target.Length);
            foreach (var folderRoute in WholeFolders)
                if (Under(path, folderRoute.Key + "/"))
                    return folderRoute.Value + path.Substring(folderRoute.Key.Length);
            foreach (var route in Routes)
                if (Under(path, route.source))
                    return route.destination + "/" + path.Substring(route.source.Length);
            return path.Substring("Assets/".Length);
        }

        static string TypeDestination(string path, string current, out string reason)
        {
            reason = "Защищённая папка";
            if (path.Split('/').Any(Protected.Contains)) return null;
            string name = Path.GetFileName(path);
            reason = "Данные сцены или запечённое освещение";
            if (Under(name, "ReflectionProbe-") || Under(name, "Lightmap-") ||
                Under(path, "Assets/OutdoorsScene/")) return null;

            reason = "Другой тип ресурса";
            string category = ResourceType(current);
            if (category == null) return null;
            string root = Target + category + "/";
            reason = "Уже в папке своего типа";
            if (Under(path, root)) return null;
            reason = "Исключённый путь или ссылка";
            if (!Safe(path)) return null;

            var parts = ObjectPath(path).Split('/');
            string result = root;
            for (int i = 0; i < parts.Length - 1; i++)
                if (!TypeFolders.Contains(parts[i])) result += parts[i] + "/";
            reason = null;
            return result + name;
        }

        static readonly HashSet<string> CompanionTypes = new HashSet<string>(new[] {
            ".asset", ".mask", ".mixer", ".json", ".mtl", ".max", ".dds", ".txt",
            ".ttf", ".terrainlayer", ".shadergraph", ".rendertexture", ".mp4"
        }, IgnoreCase);

        // A directory move includes files Unity may not list. Reject hidden/untracked
        // contents, links, special folders and code rather than silently moving them.
        static bool CheckTree(string root, ref int remaining)
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(root))
            {
                string path = entry.Replace('\\', '/');
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return false;
                if (path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                if (!Safe(path) || !File.Exists(path + ".meta")) return false;
                if (Directory.Exists(path))
                {
                    if (!CheckTree(path, ref remaining)) return false;
                    continue;
                }
                string name = Path.GetFileName(path);
                if (Under(name, "ReflectionProbe-") || Under(name, "Lightmap-")) return false;
                if (Category(path) == null && !CompanionTypes.Contains(Path.GetExtension(path))
                    && name != "metadata") return false;
                remaining--;
            }
            return true;
        }

        static bool TreeMatches(string path, int expected)
        {
            return Safe(path) && AssetDatabase.IsValidFolder(path) &&
                CheckTree(path, ref expected) && expected == 0;
        }

        static List<Move> FolderPlan(string root, List<Move> files, bool expandForReport)
        {
            var result = new List<Move>();
            foreach (var route in WholeFolders)
            {
                string src = route.Key;
                if (!IgnoreCase.Equals(root, src) && !Under(src, root + "/")) continue;
                if (!AssetDatabase.IsValidFolder(src)) continue;
                var contents = files.Where(m => Under(m.from, src + "/")).ToList();
                if (contents.Count == 0 || contents.Any(m => m.to != null)) continue;
                var item = new Move { from = src, to = Target + route.Value, folderFiles = contents.Count,
                    bytes = contents.Sum(m => m.bytes), guid = AssetDatabase.AssetPathToGUID(src) };
                if (Occupied(item.to)) item.issue = "Целевая папка занята";
                else if (string.IsNullOrEmpty(item.guid) || !File.Exists(src + ".meta")) item.issue = "Нет GUID или .meta";
                else if (!TreeMatches(src, item.folderFiles)) item.issue = "Состав папки требует проверки";
                result.Add(item);
                if (expandForReport)
                    foreach (var child in contents)
                    {
                        child.to = item.to + child.from.Substring(src.Length);
                        child.issue = item.issue;
                    }
            }
            return result;
        }

        const string Nature = "Assets/Models/VEGETATION/NatureManufacture Assets/";
        static readonly HashSet<string> ShaderExtensions = new HashSet<string>(new[] {
            ".shader", ".shadergraph", ".shadersubgraph", ".hlsl", ".cginc", ".compute",
            ".hlslinc", ".glslinc", ".raytrace"
        }, IgnoreCase);

        static bool ShaderFile(string path) => ShaderExtensions.Contains(Path.GetExtension(path));

        static string FinalDestination(string path, string current)
        {
            string name = Path.GetFileName(path);
            string ext = Path.GetExtension(path).ToLowerInvariant();
            string type = ext == ".asset" ? AssetDatabase.GetMainAssetTypeAtPath(current)?.FullName : null;
            if (type == "UnityEngine.TerrainData") return Target + "Terrain/Data/" + name;
            if (ext == ".terrainlayer" || type == "UnityEngine.TerrainLayer")
                return Target + "Terrain/Layers/" + name;
            if (Category(path) == "PhysicsMaterials" || type == "UnityEngine.PhysicsMaterial" ||
                type == "UnityEngine.PhysicMaterial" || type == "UnityEngine.PhysicsMaterial2D")
                return Target + "PhysicsMaterials/" + name;

            if (ShaderFile(path))
            {
                if (Under(path, Target + "Shaders/")) return path;
                string relative = Under(path, Nature) ? "NatureManufacture/" + path.Substring(Nature.Length)
                    : Under(path, "Assets/Shaders/") ? path.Substring("Assets/Shaders/".Length) : ObjectPath(path);
                return Target + "Shaders/" + relative;
            }
            if (Under(path, Nature))
            {
                if (ext == ".vfx") return Target + "VFX/NatureManufacture/" + name;
                if (ext == ".playable" || Category(path) == "Animations")
                    return Target + "Animations/NatureManufacture/" + name;
            }
            if (type == "UnityEngine.Rendering.VolumeProfile")
                return Target + "Rendering/VolumeProfiles/" + name;
            if (type == "UnityEngine.Rendering.HighDefinition.DiffusionProfileSettings")
                return Target + "Rendering/DiffusionProfiles/" + name;
            if (type == "UnityEngine.Rendering.HighDefinition.HDRenderPipelineAsset" ||
                path == "Assets/HDRenderPipelineAsset.asset" || path == "Assets/Shaders/HDRenderPipelineAsset-BotD.asset")
                return Target + "Rendering/Pipelines/" + name;

            if (path == "Assets/InputSystem_Actions.inputactions" &&
                !File.Exists(Path.ChangeExtension(current, ".cs")) && File.Exists(current + ".meta") &&
                File.ReadLines(current + ".meta").Any(line => line.Trim() == "generateWrapperCode: 0"))
                return Target + "Input/" + name;
            if (path == "Assets/DialoguesTable.asset") return Target + "Data/Dialogues/" + name;
            if (ext == ".asset" && name.Contains("_baked_") &&
                (Under(path, Target + "Environment/ExternalContent/Quixel/") ||
                 Under(path, Target + "Environment/Vegetation/Trees/")))
                return Target + "Data/Vegetation/" + path.Substring((Target + "Environment/").Length);
            if (path == Target + "Scripts/SETUP.txt" || path == Target + "Scripts/TEST_1_FIXES_RU.md" ||
                (Under(path, Target + "Environment/UnityHDRI/") && name == "Info.txt"))
                return Target + "Documentation/" + path.Substring(Target.Length);
            return ExtraDestination(path);
        }

        // GUIDs cannot repair literal #include paths. Compare the resolved paths on
        // both sides of each link, including consumers outside the selected folder.
        static void CheckShaderLinks(List<Move> moves, string[] paths)
        {
            var plan = moves.Where(m => m.to != null && m.issue == null && ShaderFile(m.from))
                .ToDictionary(m => m.from, IgnoreCase);
            if (plan.Count == 0) return;
            var links = new List<(string source, string reference, string target)>();
            var includes = new System.Text.RegularExpressions.Regex(
                @"^\s*#\s*include(?:_with_pragmas)?\s*[""<]([^"">]+)["">]");
            foreach (string source in paths)
            {
                if (!Under(source, "Assets/") || !ShaderFile(source) || !File.Exists(source) ||
                    !Safe(source, allowProtected: true)) continue;
                foreach (string line in File.ReadLines(source))
                {
                    var match = includes.Match(line);
                    if (!match.Success) continue;
                    string reference = match.Groups[1].Value.Replace('\\', '/');
                    if (Under(reference, "Packages/") || Path.IsPathRooted(reference)) continue;
                    string target = ResolveInclude(source, reference);
                    if (target != null && File.Exists(target)) links.Add((source, reference, target));
                }
            }
            // Blocking one move can invalidate a relative include in another shader.
            bool changed;
            do
            {
                changed = false;
                foreach (var link in links)
                {
                    plan.TryGetValue(link.source, out Move source);
                    plan.TryGetValue(link.target, out Move target);
                    if (source == null && target == null) continue;
                    if (IgnoreCase.Equals(ResolveInclude(source?.to ?? link.source, link.reference),
                        target?.to ?? link.target)) continue;
                    foreach (var item in new[] { source, target })
                        if (item != null && plan.Remove(item.from))
                        {
                            item.issue = "Изменится #include " + link.reference + " в " + link.source;
                            changed = true;
                        }
                }
            } while (changed);
        }

        static string ResolveInclude(string source, string reference)
        {
            string path = Under(reference, "Assets/") ? reference : Path.Combine(Path.GetDirectoryName(source), reference);
            string root = Path.GetFullPath("Assets") + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(path);
            return Under(full, root) ? "Assets/" + full.Substring(root.Length).Replace('\\', '/') : null;
        }

        // Only independent resources from the Garage Tales audit get extra routes.
        // Leave scene companions, imported code, localization tables intact.
        static string ExtraDestination(string path)
        {
            if (path == "Assets/Floor.physicMaterial") return Target + "PhysicsMaterials/Floor.physicMaterial";
            if (path == "Assets/Bluecurve-Regular.ttf" || path == "Assets/Bluecurve-Regular SDF.asset")
                return Target + "Fonts/" + Path.GetFileName(path);
            if (path == "Assets/Art/DiffusionProfileFoliage.asset" ||
                path == "Assets/Art/DiffusionProfileFoliageBillboards.asset")
                return Target + "Rendering/DiffusionProfiles/" + Path.GetFileName(path);
            if (!Under(path, Target)) return null;
            string relative = path.Substring(Target.Length);
            if (!Under(relative, "Environment/") && !Under(relative, "Characters/") &&
                !Under(relative, "Intro/") && !Under(relative, "Vehicles/") &&
                !Under(relative, "Props/") && !Under(relative, "UI/Art/Fonts/")) return null;

            string category = Category(path);
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".mask": category = "Animations"; break;
                case ".ttf": case ".otf": category = "Fonts"; break;
                case ".mp4": case ".mov": category = "Video"; break;
                case ".terrainlayer": category = "Terrain/Layers"; break;
                case ".shadergraph": category = "Shaders"; break;
                default:
                    if (category != "Audio" && category != "Animations" && category != "PhysicsMaterials")
                        return null;
                    break;
            }
            if (category == "Fonts") return Target + "Fonts/" + Path.GetFileName(path);
            var parts = relative.Split('/');
            string result = Target + category + "/";
            for (int i = 0; i < parts.Length - 1; i++)
                if (!TypeFolders.Contains(parts[i]) && !IgnoreCase.Equals(parts[i], category))
                    result += parts[i] + "/";
            return result + parts[parts.Length - 1];
        }

        // Reuse the spelling Unity has on disk, including Fence vs fence on Windows.
        static string ExistingParentCase(string path, Dictionary<string, string> folders)
        {
            int slash = path.LastIndexOf('/');
            while (slash > 0)
            {
                if (folders.TryGetValue(path.Substring(0, slash), out string parent))
                    return parent + path.Substring(slash);
                slash = path.LastIndexOf('/', slash - 1);
            }
            return path;
        }

        const string EmptyArchive = Target + "_EmptyFolders/";
        static readonly string[] OldRoots = {
            "Assets/Art", Target + "Environment", Target + "Characters", Target + "Vehicles",
            Target + "Intro", Target + "Props", Target + "UI", Target + "prefab"
        };

        // Keep the protected package intact except for this audited empty leaf.
        const string EmptyRoadFolder = "Assets/EasyRoads3D/Scripts/World";

        static bool CleanupAllowed(string path) =>
            !IgnoreCase.Equals(path, Target.TrimEnd('/')) && Safe(path, path == EmptyRoadFolder);

        static List<EmptyFolder> PlanEmptyFolders(List<Move> ready)
        {
            var result = new List<EmptyFolder>();
            var leaving = new HashSet<string>(StringComparer.Ordinal);
            var incoming = new HashSet<string>(IgnoreCase);
            foreach (var m in ready)
            {
                leaving.Add(m.from);
                leaving.Add(m.from + ".meta");
                for (int i = m.to.LastIndexOf('/'); i > 0; i = m.to.LastIndexOf('/', i - 1))
                    incoming.Add(m.to.Substring(0, i));
            }
            foreach (var path in AssetDatabase.GetAllAssetPaths().Where(p => Under(p, "Assets/") &&
                AssetDatabase.IsValidFolder(p)).OrderByDescending(p => p.Length))
            {
                if (incoming.Contains(path) || !CleanupAllowed(path) ||
                    (File.GetAttributes(path) & (FileAttributes.Hidden | FileAttributes.System)) != 0 ||
                    Directory.EnumerateFileSystemEntries(path).Any(p => !leaving.Contains(p.Replace('\\', '/')))) continue;
                string guid = MetaGuid(path);
                if (!Guid.TryParseExact(guid, "N", out _) || !IndexedAt(guid, path)) continue;
                result.Add(new EmptyFolder { path = path, guid = guid });
                leaving.Add(path);
                leaving.Add(path + ".meta");
            }
            return result;
        }

        // Never use recursive deletion. Move only the verified folder's own .meta
        // outside Assets so undo can recreate the original directory identity.
        static int ApplyFolders(List<EmptyFolder> folders, string journal, bool undo, List<string> errors)
        {
            string backup = journal + ".folders";
            if (!undo) Directory.CreateDirectory(backup);
            if (undo)
                foreach (var folder in folders)
                {
                    Require(CleanupAllowed(folder.path) && Guid.TryParseExact(folder.guid, "N", out _),
                        "Некорректная запись папки.");
                    Require((Directory.Exists(folder.path) && IgnoreCase.Equals(MetaGuid(folder.path), folder.guid)) ||
                        IgnoreCase.Equals(MetaGuid(Path.Combine(backup, folder.guid)), folder.guid),
                        "Не найдена исходная .meta папки " + folder.path);
                }
            if (!Directory.Exists(backup)) return 0;
            Require((File.GetAttributes(backup) & FileAttributes.ReparsePoint) == 0, "Каталог копий является ссылкой.");
            int count = 0;
            try
            {
                foreach (var folder in undo ? folders.AsEnumerable().Reverse() : folders.AsEnumerable())
                {
                    string path = folder.path;
                    Require(CleanupAllowed(path) && Guid.TryParseExact(folder.guid, "N", out _),
                        "Некорректная запись папки " + path);
                    string saved = Path.Combine(backup, folder.guid);
                    if (undo)
                    {
                        if (!File.Exists(saved + ".meta")) continue;
                        Require(IgnoreCase.Equals(MetaGuid(saved), folder.guid), "Повреждена копия .meta " + path);
                        if (Directory.Exists(path) && IgnoreCase.Equals(MetaGuid(path), folder.guid)) continue;
                        string owner = AssetDatabase.GUIDToAssetPath(folder.guid);
                        Require(!Occupied(path) && (string.IsNullOrEmpty(owner) || IgnoreCase.Equals(owner, path))
                            && Directory.Exists(Path.GetDirectoryName(path)), "Невозможно восстановить папку " + path);
                        Directory.CreateDirectory(path);
                        File.Copy(saved + ".meta", path + ".meta", false);
                    }
                    else
                    {
                        if (!Directory.Exists(path)) continue;
                        try
                        {
                            if (Directory.EnumerateFileSystemEntries(path).Any()) continue;
                            Require(IndexedAt(folder.guid, path) && IgnoreCase.Equals(MetaGuid(path), folder.guid),
                                "Изменился GUID папки");
                            Directory.Delete(path, false);
                            try { File.Move(path + ".meta", saved + ".meta"); }
                            catch { Directory.CreateDirectory(path); throw; }
                        }
                        catch (Exception ex) { errors.Add(path + " — " + ex.Message); continue; }
                    }
                    count++;
                }
            }
            finally
            {
                if (count > 0) AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }
            if (undo)
                foreach (var folder in folders)
                    if (File.Exists(Path.Combine(backup, folder.guid + ".meta")))
                        Require(IndexedAt(folder.guid, folder.path), "Проверьте GUID папки " + folder.path);
            return count;
        }

        static bool IsEmptyBranch(string path)
        {
            if (!Safe(path) || !AssetDatabase.IsValidFolder(path)) return false;
            foreach (string entry in Directory.GetFileSystemEntries(path))
            {
                string child = entry.Replace('\\', '/');
                if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0) return false;
                if (Directory.Exists(child))
                {
                    if (!File.Exists(child + ".meta") || !IsEmptyBranch(child)) return false;
                }
                else if (!child.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) ||
                         !Directory.Exists(child.Substring(0, child.Length - 5))) return false;
            }
            return true;
        }

        static int FileCount(Move m) => m.emptyBranch ? 0 : Math.Max(m.folderFiles, 1);

        void QuickSortAssets()
        {
            if (!Scan("Assets")) return;
            EditorUtility.ClearProgressBar();
            var ready = rows.Where(m => m.issue == null).ToList();
            var blocked = rows.Where(m => m.issue != null).ToList();
            var batch = new Batch { moves = ready };
            if (FinalPass) batch.folders = PlanEmptyFolders(ready);
            if (ready.Count == 0 && batch.folders.Count == 0)
            {
                summary += " Нет доступных операций.";
                return;
            }
            Execute(batch, History + "/" + DateTime.UtcNow.Ticks + ".json", false,
                blocked.Count, FinalPass);
        }

        bool Scan(string root)
        {
            rows.Clear();
            page = 0;
            filter = "";
            summary = "Сканирование не завершено.";
            scroll = Vector2.zero;
            Require(root == "Assets" || (AssetDatabase.IsValidFolder(root) && Safe(root)),
                "Выберите Assets или разрешённую подпапку.");
            var files = Collect(root, ByType, finish: FinalPass);
            if (files == null)
            {
                summary = "Сканирование отменено. Файлы не изменены.";
                return false;
            }
            if (!ByType) rows.AddRange(FolderPlan(root, files, false));
            rows.AddRange(files.Where(m => m.to != null));
            groupIndex = 0;
            groups = new[] { "Все группы" }.Concat(rows.Select(GroupOf).Distinct(IgnoreCase)
                .OrderBy(x => x, IgnoreCase)).ToArray();
            summary = $"{root} • Файлов Unity {files.Count}   •   В плане {rows.Sum(FileCount)} ({EditorUtility.FormatBytes(rows.Sum(m => m.bytes))})   •   Пропущено {files.Count - rows.Sum(FileCount)}   •   Конфликтов {rows.Count(m => m.issue != null)}";
            return true;
        }

        // A missing destination means the file is for the report only.
        static List<Move> Collect(string root, bool byType, Dictionary<string, long> disk = null, bool finish = false)
        {
            var files = new List<Move>();
            var paths = AssetDatabase.GetAllAssetPaths();
            var occupied = new HashSet<string>(paths, IgnoreCase);
            var folders = new Dictionary<string, string>(IgnoreCase);
            foreach (var existing in paths)
                if (Under(existing, "Assets/") && AssetDatabase.IsValidFolder(existing))
                    folders[existing] = existing;
            // MTL can refer to adjacent textures by filename, outside Unity's GUID system.
            var linkedFolders = new HashSet<string>(IgnoreCase);
            if (byType)
                foreach (string obj in paths)
                    if (obj.EndsWith(".obj", StringComparison.OrdinalIgnoreCase) &&
                        occupied.Contains(Path.ChangeExtension(obj, ".mtl")))
                        linkedFolders.Add(Path.GetDirectoryName(obj));
            for (int i = 0; i < paths.Length; i++)
            {
                var path = paths[i];
                if (i % 256 == 0 && EditorUtility.DisplayCancelableProgressBar(
                    "Сканирование " + root, path, (float)i / paths.Length))
                    return null;
                if (!path.StartsWith(root + "/", StringComparison.Ordinal)) continue;
                long bytes;
                if (disk != null)
                {
                    if (!disk.TryGetValue(path, out bytes) || path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                }
                else
                {
                    if (!File.Exists(path)) continue;
                    bytes = new FileInfo(path).Length;
                }
                var m = new Move { from = path, bytes = bytes };
                files.Add(m);
                string to = byType ? TypeDestination(path, path, out m.issue) : Destination(path, out m.issue);
                if (finish && to == null && m.issue == "Другой тип ресурса" && Safe(path))
                {
                    to = FinalDestination(path, path);
                    if (IgnoreCase.Equals(to, path))
                    {
                        m.issue = "Уже в папке своего типа";
                        continue;
                    }
                    if (to != null) m.issue = null;
                }
                if (to == null) continue;
                to = ExistingParentCase(to, folders);
                if (byType && linkedFolders.Contains(Path.GetDirectoryName(path)) &&
                    (Under(to, Target + "Models/") || Under(to, Target + "Textures/")))
                {
                    m.issue = "Комплект OBJ с внешним MTL";
                    continue;
                }
                m.to = to;
                m.guid = AssetDatabase.AssetPathToGUID(path);
                if (occupied.Contains(to) || Occupied(to)) m.issue = "Путь занят";
                if (string.IsNullOrEmpty(m.guid) || !File.Exists(path + ".meta")) m.issue = "Нет GUID или .meta";
            }
            foreach (var group in files.Where(m => m.to != null).GroupBy(m => m.to, IgnoreCase).Where(g => g.Count() > 1))
                foreach (var m in group) m.issue = "Совпадение путей";
            if (finish) CheckShaderLinks(files, paths);
            return files.OrderBy(m => m.from, IgnoreCase).ToList();
        }

        static string ReportField(string value)
        {
            return (value ?? "").Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n");
        }

        static void WriteReport(TextWriter writer, List<Move> files)
        {
            int skipped = files.Count(m => m.to == null);
            int conflicts = files.Count(m => m.to != null && m.issue != null);
            writer.WriteLine($"Garage Tales • Unity {Application.unityVersion} • Assets");
            writer.WriteLine($"Файлов Unity {files.Count} • Байт {files.Sum(m => m.bytes)}");
            writer.WriteLine($"В плане {files.Count - skipped} (из них конфликтов {conflicts}) • Пропущено {skipped}");
            writer.WriteLine("Причины пропуска");
            foreach (var group in files.Where(m => m.to == null).GroupBy(m => m.issue).OrderByDescending(g => g.Count()))
                writer.WriteLine($"{group.Key}\t{group.Count()}");
            writer.WriteLine();
            writer.WriteLine("Исходный путь\tБайт\tСтатус\tПричина\tПредлагаемый путь");
            foreach (var m in files)
            {
                string status = m.to == null ? "Пропущено" : m.issue != null ? "Конфликт" : "В плане";
                writer.WriteLine($"{ReportField(m.from)}\t{m.bytes}\t{status}\t{m.issue}\t{ReportField(m.to)}");
            }
        }

        // A separate read-only pass includes physical files and directories Unity ignores.
        sealed class AssetsAudit
        {
            readonly Dictionary<string, long> files = new Dictionary<string, long>(StringComparer.Ordinal);
            readonly HashSet<string> directories = new HashSet<string>(StringComparer.Ordinal);
            readonly List<string> empty = new List<string>();
            readonly List<string> warnings = new List<string>();
            readonly HashSet<string> metadata = new HashSet<string>(StringComparer.Ordinal);
            readonly List<(string path, string status, string reason, string target)> entries =
                new List<(string, string, string, string)>();

            static string Parent(string path) => path.Substring(0, path.LastIndexOf('/'));

            bool ReadDirectory(string path)
            {
                directories.Add(path);
                if (directories.Count % 32 == 1 && EditorUtility.DisplayCancelableProgressBar(
                    "Проверка каталогов", path, 0f)) return false;
                try
                {
                    var items = new DirectoryInfo(path).GetFileSystemInfos();
                    if (items.Length == 0) empty.Add(path);
                    foreach (var item in items)
                    {
                        string child = path + "/" + item.Name;
                        if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                            warnings.Add("Ссылка пропущена\t" + ReportField(child));
                        else if (item is DirectoryInfo)
                        {
                            if (!ReadDirectory(child)) return false;
                        }
                        else
                        {
                            files.Add(child, ((FileInfo)item).Length);
                            if (child.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                                metadata.Add(child.Substring(0, child.Length - 5));
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    warnings.Add("Неполное чтение (" + ex.GetType().Name + ")\t" + ReportField(path));
                }
                return true;
            }

            // Hints only. Scripts, scenes and audio must never become moves from this audit.
            static string OtherCategory(string path)
            {
                switch (Path.GetExtension(path).ToLowerInvariant())
                {
                    case ".cs": return "Scripts";
                    case ".unity": return "Scenes";
                    case ".mask": case ".playable": return "Animations";
                    case ".shader": case ".shadergraph": case ".shadersubgraph":
                    case ".hlsl": case ".cginc": return "Shaders";
                    case ".mixer": case ".flac": case ".aif": return "Audio";
                    case ".ttf": case ".otf": return "Fonts";
                    case ".vfx": return "VFX";
                    case ".mp4": case ".mov": return "Video";
                    default: return Category(path);
                }
            }

            void Classify(Move m)
            {
                string path = m.from;
                string status, reason = m.issue, proposed = m.to;
                if (m.to != null)
                    status = m.issue == null ? "К переносу" : "Конфликт";
                else if (reason == "Уже в папке своего типа")
                    status = "На месте";
                else if (reason != "Другой тип ресурса")
                    status = "Исключено";
                else
                {
                    string category = OtherCategory(path);
                    if (Under(path, Target + "Documentation/")) category = "Documentation";
                    if (Under(path, Target + "Input/")) category = "Input";
                    if (category == null && Under(path, Target) && path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                    {
                        string group = path.Substring(Target.Length).Split('/')[0];
                        if (group == "Audio" || group == "Data" || group == "Rendering" ||
                            group == "VFX" || group == "Fonts") category = group;
                    }
                    if (category != null)
                    {
                        bool placed = Under(path, Target + category + "/");
                        status = placed ? "На месте" : "Проверить вручную";
                        reason = placed ? category : "Возможная категория " + category;
                    }
                    else
                    {
                        status = "Без правила";
                        reason = Path.GetExtension(path);
                    }
                }
                entries.Add((path, status, reason, proposed));
            }

            public bool Read()
            {
                Require((File.GetAttributes("Assets") & FileAttributes.ReparsePoint) == 0,
                    "Корневая папка Assets является ссылкой.");
                if (!ReadDirectory("Assets")) return false;
                var records = Collect("Assets", true, files, true);
                if (records == null) return false;
                var indexed = new HashSet<string>(StringComparer.Ordinal);
                foreach (var m in records)
                {
                    indexed.Add(m.from);
                    Classify(m);
                    if (!metadata.Contains(m.from))
                        warnings.Add("Нет .meta файла\t" + ReportField(m.from));
                }
                foreach (var dir in directories)
                    if (dir != "Assets" && !metadata.Contains(dir) && AssetDatabase.IsValidFolder(dir))
                        warnings.Add("Нет .meta папки\t" + ReportField(dir));
                foreach (var pair in files)
                {
                    string path = pair.Key;
                    if (path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                    {
                        string owner = path.Substring(0, path.Length - 5);
                        if (!files.ContainsKey(owner) && !directories.Contains(owner))
                            warnings.Add("Нет пары для .meta\t" + ReportField(path));
                    }
                    else if (!indexed.Contains(path))
                        entries.Add((path, "Вне индекса Unity", "Проверить назначение", null));
                }
                return true;
            }

            public string Summary => $"Файлов (не считая .meta) {entries.Count} • Папок {directories.Count - 1} • Пустых {empty.Count}\n" +
                $"К переносу {entries.Count(e => e.status == "К переносу")} • Конфликтов {entries.Count(e => e.status == "Конфликт")} • Предупреждений {warnings.Count}";

            public void Write(TextWriter writer)
            {
                writer.WriteLine($"Garage Tales • Unity {Application.unityVersion} • {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                writer.WriteLine(Summary);
                writer.WriteLine($"Всего файлов на диске {files.Count}, включая .meta {files.Count - entries.Count} • Байт {files.Values.Sum()}");
                writer.WriteLine("Статус «К переносу» относится к финальной сортировке. Остальные рекомендации требуют проверки.");
                foreach (var group in entries.GroupBy(e => e.status).OrderBy(g => g.Key))
                    writer.WriteLine($"{group.Key}\t{group.Count()}\t{group.Sum(e => files[e.path])} байт");

                writer.WriteLine("\nЧТО ОСТАЛОСЬ • статус / папка / расширение / количество");
                var pending = entries.Where(e => e.status != "Исключено" && e.status != "На месте");
                foreach (var group in pending.GroupBy(e => (status: e.status, dir: Parent(e.path), ext: Path.GetExtension(e.path).ToLowerInvariant()))
                    .OrderByDescending(g => g.Count()).ThenBy(g => g.Key.dir, IgnoreCase))
                    writer.WriteLine($"{group.Key.status}\t{ReportField(group.Key.dir)}\t{ReportField(group.Key.ext)}\t{group.Count()}");

                writer.WriteLine("\nПРЕДУПРЕЖДЕНИЯ • ссылки, ошибки чтения и пары .meta");
                foreach (var message in warnings.OrderBy(s => s, IgnoreCase)) writer.WriteLine(message);
                writer.WriteLine("\nПУСТЫЕ ПАПКИ • без файлов и подпапок");
                foreach (var path in empty.OrderBy(s => s, IgnoreCase)) writer.WriteLine(ReportField(path));

                writer.WriteLine("\nКАТАЛОГИ • файлы и байты непосредственно в каталоге, включая .meta");
                var direct = files.ToLookup(pair => Parent(pair.Key));
                foreach (var path in directories.OrderBy(s => s, IgnoreCase))
                    writer.WriteLine($"{ReportField(path)}\t{direct[path].Count()}\t{direct[path].Sum(pair => pair.Value)}");

                writer.WriteLine("\nФАЙЛЫ\nПуть\tБайт\tСтатус\tПричина\tПредлагаемый путь");
                foreach (var e in entries.OrderBy(item => item.path, IgnoreCase))
                    writer.WriteLine($"{ReportField(e.path)}\t{files[e.path]}\t{e.status}\t{ReportField(e.reason)}\t{ReportField(e.target)}");
                writer.WriteLine("\nМЕТАДАННЫЕ • путь / байт");
                foreach (var path in files.Keys.Where(s => s.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)).OrderBy(s => s, IgnoreCase))
                    writer.WriteLine($"{ReportField(path)}\t{files[path]}");
            }
        }

        void Export(bool audit)
        {
            string directory = EditorUtility.OpenFolderPanel("Куда сохранить отчёт вне проекта?",
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "");
            if (string.IsNullOrEmpty(directory)) return;
            string project = Directory.GetParent(Application.dataPath).FullName + Path.DirectorySeparatorChar;
            directory = Path.GetFullPath(directory);
            Require(!(directory + Path.DirectorySeparatorChar).StartsWith(project, StringComparison.OrdinalIgnoreCase),
                "Выберите папку за пределами проекта, например Рабочий стол.");

            string label;
            Action<TextWriter> write;
            if (audit)
            {
                var report = new AssetsAudit();
                if (!report.Read()) return;
                label = report.Summary;
                write = report.Write;
            }
            else
            {
                var files = Collect("Assets", ByType, finish: FinalPass);
                if (files == null) return;
                if (!ByType) FolderPlan("Assets", files, true);
                label = $"Файлов Unity {files.Count}";
                write = writer => WriteReport(writer, files);
            }
            EditorUtility.ClearProgressBar();
            string kind = audit ? "Audit" : "Assets";
            string output = Path.Combine(directory, $"GarageTales-{kind}-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
            using (var stream = new FileStream(output, FileMode.CreateNew, FileAccess.Write))
            using (var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(true)))
                write(writer);
            if (EditorUtility.DisplayDialog("Отчёт сохранён", $"{label}\n{output}",
                "Показать в папке", "Закрыть"))
                EditorUtility.RevealInFinder(output);
        }

        static bool OnDisk(string path) => File.Exists(path) || Directory.Exists(path);

        static string MetaGuid(string path)
        {
            string meta = path + ".meta";
            if (!File.Exists(meta) || (File.GetAttributes(meta) & FileAttributes.ReparsePoint) != 0)
                return "";
            // Read only the top-level Unity GUID, never references in importer settings.
            foreach (string line in File.ReadLines(meta))
                if (line.StartsWith("guid:", StringComparison.Ordinal)) return line.Substring(5).Trim();
            return "";
        }

        static bool IndexedAt(string guid, string path)
        {
            return IgnoreCase.Equals(AssetDatabase.GUIDToAssetPath(guid), path) &&
                IgnoreCase.Equals(AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets), guid);
        }

        static void VerifyIdentity(Move m, string expected, string journal)
        {
            string other = expected == m.to ? m.from : m.to;
            bool exists = m.emptyBranch || m.folderFiles > 0 ? Directory.Exists(expected) : File.Exists(expected);
            string meta = MetaGuid(expected);
            bool diskMatches = exists && !OnDisk(other) && !File.Exists(other + ".meta") &&
                !string.IsNullOrEmpty(m.guid) && IgnoreCase.Equals(meta, m.guid);
            if (diskMatches && IndexedAt(m.guid, expected)) return;

            // After MoveAsset an importer can still report the old path. Never import
            // if the disk identity differs, or if another live asset owns this GUID.
            string actual = AssetDatabase.GUIDToAssetPath(m.guid);
            string reverse = AssetDatabase.AssetPathToGUID(expected, AssetPathToGUIDOptions.OnlyExistingAssets);
            if (diskMatches && (string.IsNullOrEmpty(actual) || IgnoreCase.Equals(actual, other) ||
                IgnoreCase.Equals(actual, expected)) && (string.IsNullOrEmpty(reverse) || IgnoreCase.Equals(reverse, m.guid)))
            {
                AssetDatabase.ImportAsset(expected, ImportAssetOptions.ForceSynchronousImport);
                meta = MetaGuid(expected);
                if (IgnoreCase.Equals(meta, m.guid) && IndexedAt(m.guid, expected) &&
                    OnDisk(expected) && !OnDisk(other) && !File.Exists(other + ".meta")) return;
                actual = AssetDatabase.GUIDToAssetPath(m.guid);
                reverse = AssetDatabase.AssetPathToGUID(expected, AssetPathToGUIDOptions.OnlyExistingAssets);
            }

            string report = journal + ".guid.txt";
            string details = $"Исходный путь    {m.from}\nЦелевой путь    {m.to}\nОжидался    {expected}\n" +
                $"GUID журнала    {m.guid}\nGUID в .meta    {meta}\nGUID в Unity    {reverse}\nПуть в Unity    {actual}\n" +
                $"Исходный объект найден    {OnDisk(m.from)}\nЦелевой объект найден    {OnDisk(m.to)}\n" +
                $"Исходный .meta найден    {File.Exists(m.from + ".meta")}\nЦелевой .meta найден    {File.Exists(m.to + ".meta")}";
            File.WriteAllText(report, details, new System.Text.UTF8Encoding(true));
            throw new InvalidOperationException($"Не удалось подтвердить GUID. Перенос остановлен.\n{expected}\n" +
                $"Отчёт в {report}\nСохраните журнал и оба .meta, если они есть.");
        }

        static string LastJournal()
        {
            var last = Directory.Exists(History) ? Directory.GetFiles(History, "*.json")
                .Where(x => Path.GetExtension(x) == ".json" && long.TryParse(Path.GetFileNameWithoutExtension(x), out _))
                .OrderByDescending(x => x, StringComparer.Ordinal).FirstOrDefault() : null;
            Require(last != null, "Журнал сортировки не найден в " + History);
            return last;
        }

        void Resume()
        {
            string journal = LastJournal();
            Require(!File.Exists(journal + ".result.txt"), "Последняя операция уже дошла до итоговой проверки. См. " + journal + ".result.txt");
            var batch = JsonUtility.FromJson<Batch>(File.ReadAllText(journal));
            Require(batch != null && batch.moves != null && (batch.moves.Count > 0 || batch.folders?.Count > 0), "Журнал не содержит плана.");
            var remaining = new Batch { folders = batch.folders };
            for (int i = 0; i < batch.moves.Count; i++)
            {
                var m = batch.moves[i];
                Require(m != null && Safe(m.from) && Safe(m.to) && !IgnoreCase.Equals(m.from, m.to)
                    && !string.IsNullOrEmpty(m.guid), "Повреждена запись журнала " + (i + 1));
                if (i % 64 == 0 && EditorUtility.DisplayCancelableProgressBar(
                    "Проверка GUID по журналу", m.from, (float)i / batch.moves.Count)) return;
                bool transferred = OnDisk(m.to);
                VerifyIdentity(m, transferred ? m.to : m.from, journal);
                if (!transferred) remaining.moves.Add(m);
            }
            EditorUtility.ClearProgressBar();
            if (remaining.moves.Count == 0 && !(remaining.folders?.Count > 0))
            {
                summary = "Проверка GUID завершена. Все переносы последнего журнала уже выполнены.";
                return;
            }
            Execute(remaining, journal, false, finish: true, resume: true);
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            Require(Safe(path) && !Occupied(path), "Папка недоступна " + path);
            int i = path.LastIndexOf('/');
            string parent = path.Substring(0, i);
            EnsureFolder(parent);
            string id = AssetDatabase.CreateFolder(parent, path.Substring(i + 1));
            Require(!string.IsNullOrEmpty(id) && Directory.Exists(path) && IndexedAt(id, path), "Не удалось создать " + path);
        }

        static void Check(Move m, bool undo)
        {
            Require(Safe(m.from) && Safe(m.to) && !IgnoreCase.Equals(m.from, m.to) &&
                (m.emptyBranch
                    ? OldRoots.Any(root => m.from == root || Under(m.from, root + "/")) &&
                      m.to == EmptyArchive + m.from.Substring("Assets/".Length)
                    : m.folderFiles > 0
                    ? WholeFolders.TryGetValue(m.from, out var target) && Target + target == m.to
                    : IgnoreCase.Equals(TypeDestination(m.from, undo ? m.to : m.from, out _), m.to) ||
                      IgnoreCase.Equals(FinalDestination(m.from, undo ? m.to : m.from), m.to) ||
                      IgnoreCase.Equals(ExtraDestination(m.from), m.to) ||
                      Destination(m.from, out _) == m.to || (undo && LegacyDestination(m.from) == m.to)),
                "Недопустимый маршрут " + m.from);
            string src = undo ? m.to : m.from;
            string dst = undo ? m.from : m.to;
            Require((m.emptyBranch ? IsEmptyBranch(src) : m.folderFiles > 0 ? TreeMatches(src, m.folderFiles) : File.Exists(src)) && File.Exists(src + ".meta") && IndexedAt(m.guid, src),
                "Исходный файл изменился или отсутствует " + src);
            Require(!Occupied(dst), "Путь занят " + dst);
        }

        void Execute(Batch batch, string journal, bool undo, int blocked = 0, bool finish = false, bool resume = false)
        {
            var work = batch.moves.ToList();
            var folders = batch.folders ?? new List<EmptyFolder>();
            if (!undo && !resume && work.Any(m => ShaderFile(m.from)))
            {
                CheckShaderLinks(work, AssetDatabase.GetAllAssetPaths());
                var conflict = work.FirstOrDefault(m => m.issue != null);
                Require(conflict == null, conflict?.issue + ". Выберите связанные шейдеры вместе.");
            }
            if (undo)
            {
                work.Reverse();
                // A journal records the entire plan before the first move.
                work.RemoveAll(m =>
                {
                    Require(Safe(m.from) && Safe(m.to), "Недопустимый путь в журнале.");
                    bool original = OnDisk(m.from);
                    VerifyIdentity(m, original ? m.from : m.to, journal);
                    return original;
                });
            }
            string title = undo ? "Вернуть файлы" : resume ? "Продолжить сортировку" : finish ? "Завершить сортировку" : "Переместить файлы";
            string details = $"Файлов {work.Sum(FileCount)}, целых папок {work.Count(m => m.folderFiles > 0)}. " +
                $"Объём {EditorUtility.FormatBytes(work.Sum(m => m.bytes))}.";
            if (!undo && ByType)
                details += "\n" + string.Join(" • ", work.Where(m => !m.emptyBranch).GroupBy(GroupOf).Select(g => $"{g.Key} {g.Count()}")) +
                    "\nБудут разделены и ранее перенесённые наборы в _Game.";
            if (resume) details += "\nGUID проверены. Перенесённые ранее файлы пропущены.";
            if (work.Any(m => Under(m.from, Nature)))
                details += "\nВключены ресурсы NatureManufacture. Обновление пакета может вернуть старые пути.";
            if (work.Any(m => m.emptyBranch))
                details += $"\nПустых веток {work.Count(m => m.emptyBranch)}. " +
                    (undo ? "Вернуть из _EmptyFolders." : "Собрать в _Game/_EmptyFolders без удаления.");
            if (folders.Count > 0)
            {
                details += undo ? "\nВосстановить удалённые папки с исходными .meta." :
                    $"\nУдалить только пустые папки (до {folders.Count}). Их .meta сохранятся рядом с журналом.";
                if (folders.Any(f => f.path == EmptyRoadFolder)) details += "\nВ том числе " + EmptyRoadFolder;
            }
            if (blocked > 0) details += $" Пропущено операций с конфликтами {blocked}.";
            if (!EditorUtility.DisplayDialog(title, $"{details}\nСохраните сцены и сделайте резервную копию. Ссылки по пути могут перестать работать.", title, "Отмена")) return;
            // Keep each shader pass together. Do not stop midway between headers and consumers.
            work = work.OrderBy(m => !ShaderFile(m.from) ? 0 :
                Path.GetExtension(m.from).ToLowerInvariant() == ".shader" ? 2 : 1).ToList();
            foreach (var m in work)
                if (!finish || ShaderFile(m.from)) Check(m, undo);
            if (!undo && !resume)
            {
                Directory.CreateDirectory(History);
                using (var stream = new FileStream(journal, FileMode.CreateNew, FileAccess.Write))
                using (var writer = new StreamWriter(stream)) writer.Write(JsonUtility.ToJson(batch, true));
            }
            rows.Clear();
            summary = "Операция прервана. Журнал сохранён в " + journal;
            var errors = new List<string>();
            int changedFolders = undo && folders.Count > 0 ? ApplyFolders(folders, journal, true, errors) : 0;
            int moved = 0, archived = 0, movedFiles = 0;
            bool cancelled = false, inShaders = false;
            foreach (var m in work)
            {
                string src = undo ? m.to : m.from;
                string dst = undo ? m.from : m.to;
                if (!inShaders && EditorUtility.DisplayCancelableProgressBar(title, src,
                    (float)(moved + archived + errors.Count) / work.Count))
                {
                    cancelled = true;
                    break;
                }
                inShaders = ShaderFile(m.from);
                Require(Safe(src) && Safe(dst), "Недопустимый путь в журнале.");
                VerifyIdentity(m, src, journal);
                try
                {
                    Check(m, undo);
                    EnsureFolder(dst.Substring(0, dst.LastIndexOf('/')));
                    string error = AssetDatabase.ValidateMoveAsset(src, dst);
                    Require(string.IsNullOrEmpty(error), src + " — " + error);
                    error = AssetDatabase.MoveAsset(src, dst);
                    Require(string.IsNullOrEmpty(error), src + " — " + error);
                }
                catch (Exception ex) when (finish && !inShaders && IndexedAt(m.guid, src) && !OnDisk(dst))
                {
                    errors.Add(src + " → " + dst + " — " + ex.Message);
                    continue;
                }
                VerifyIdentity(m, dst, journal);
                if (m.emptyBranch) archived++;
                else { moved++; movedFiles += FileCount(m); }
            }
            EditorUtility.ClearProgressBar();
            if (!cancelled && !undo && folders.Count > 0)
                changedFolders = ApplyFolders(folders, journal, false, errors);
            if (!cancelled && undo) File.Move(journal, journal + ".restored");
            if (errors.Count > 0) File.WriteAllLines(journal + ".errors.txt", errors);
            summary = (cancelled ? "Прервано. " : "Операция завершена. ") +
                $"Перенесено файлов {movedFiles}." +
                (archived > 0 ? $" Пустых веток {archived}." : "") +
                (undo ? $" Восстановлено папок {changedFolders}." : $" Удалено пустых папок {changedFolders}.");
            if (finish && !cancelled)
            {
                var pending = Collect("Assets", true, finish: true);
                if (pending != null)
                {
                    string result = journal + ".result.txt";
                    using (var writer = new StreamWriter(result, false, new System.Text.UTF8Encoding(true)))
                    {
                        writer.WriteLine($"Удалено пустых папок {changedFolders}");
                        foreach (var folder in folders)
                            if (File.Exists(Path.Combine(journal + ".folders", folder.guid + ".meta")))
                                writer.WriteLine("Удалена папка\t" + ReportField(folder.path));
                        WriteReport(writer, pending);
                    }
                    summary += $" Осталось переносов {pending.Count(m => m.to != null)}. Отчёт в {result}";
                }
                else summary += " Итоговая проверка отменена.";
            }
            if (errors.Count > 0) summary += $" Ошибок {errors.Count}. См. {journal}.errors.txt";
        }

        static void Dependencies(List<Move> chosen)
        {
            var sources = new HashSet<string>(chosen.Where(m => m.folderFiles == 0).Select(m => m.from), IgnoreCase);
            var folders = chosen.Where(m => m.folderFiles > 0).Select(m => m.from + "/").ToArray();
            if (folders.Length > 0)
                foreach (string path in AssetDatabase.GetAllAssetPaths())
                    if (folders.Any(prefix => Under(path, prefix)) && File.Exists(path)) sources.Add(path);
            var dependencies = AssetDatabase.GetDependencies(sources.ToArray(), true)
                .Where(path => !sources.Contains(path)).OrderBy(path => path, IgnoreCase).ToArray();
            string preview = string.Join("\n", dependencies.Take(12));
            EditorUtility.DisplayDialog("Зависимости вне выбранных файлов",
                $"Всего {dependencies.Length}. Первые 12 или меньше показаны ниже. Это исходящие ссылки Unity. Строковые пути и обратные ссылки не проверяются.\n" + preview, "Закрыть");
        }

        void Restore()
        {
            string last = LastJournal();
            Execute(JsonUtility.FromJson<Batch>(File.ReadAllText(last)), last, true);
        }

        void Run(Action operation)
        {
            try { operation(); }
            catch (Exception ex) { EditorUtility.DisplayDialog("Операция остановлена", ex.Message, "Закрыть"); }
            finally { EditorUtility.ClearProgressBar(); }
            GUIUtility.ExitGUI();
        }

        void OnGUI()
        {
            GUILayout.Label("Garage Tales  •  Сортировка    /    Unity " + Application.unityVersion, EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Работайте на копии. Выбирайте только свои ресурсы. Проверьте пути в коде, Addressables и внешние связи моделей. Сторонние пакеты могут быть не распознаны.", MessageType.Warning);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isUpdating || EditorApplication.isCompiling))
            {
                if (GUILayout.Button("Проверить GUID и продолжить по журналу")) Run(Resume);
                int next = EditorGUILayout.Popup("Схема", layout, Layouts);
                if (next != layout)
                {
                    layout = next;
                    rows.Clear();
                    summary = "Схема изменена. Запустите сканирование.";
                }
                if (GUILayout.Button(FinalPass ? "Завершить сортировку и удалить пустые папки" : ByType ? "Разложить всю Assets по четырём типам" :
                    "Быстрая сортировка всей Assets — файлы и целые папки")) Run(QuickSortAssets);
                EditorGUI.BeginChangeCheck();
                folder = (DefaultAsset)EditorGUILayout.ObjectField("Исходная папка", folder, typeof(DefaultAsset), false);
                if (EditorGUI.EndChangeCheck()) { rows.Clear(); summary = "Запустите сканирование."; }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Сканировать папку")) Run(() => Scan(AssetDatabase.GetAssetPath(folder)));
                    if (GUILayout.Button("Сканировать всю Assets")) Run(() => Scan("Assets"));
                    if (GUILayout.Button("Откатить последнюю операцию")) Run(Restore);
                }
                if (GUILayout.Button("Проверить все файлы и папки Assets — отчёт TXT")) Run(() => Export(true));
                if (GUILayout.Button("Экспорт структуры проекта (вся Assets, TXT)")) Run(() => Export(false));
                GUILayout.Label(summary, EditorStyles.wordWrappedLabel);
                if (rows.Count == 0) return;
                int index = EditorGUILayout.Popup("Группа в _Game", groupIndex, groups);
                if (index != groupIndex)
                {
                    groupIndex = index;
                    scroll = Vector2.zero;
                    page = 0;
                    filter = "";
                    foreach (var m in rows) m.selected = false;
                }
                var search = EditorGUILayout.TextField("Фильтр по пути", filter);
                if (filter != search)
                {
                    filter = search;
                    page = 0;
                    scroll = Vector2.zero;
                    foreach (var m in rows) m.selected = false;
                }
                var visible = rows.Where(m => (groupIndex == 0 ||
                    IgnoreCase.Equals(GroupOf(m), groups[groupIndex])) &&
                    (m.to.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    m.from.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
                int pages = Math.Max(1, (visible.Count + PageSize - 1) / PageSize);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button($"Выбрать по фильтру ({visible.Count})"))
                        foreach (var m in visible) m.selected = m.issue == null;
                    if (GUILayout.Button("Снять все")) foreach (var m in rows) m.selected = false;
                    if (GUILayout.Button("◀")) page = Math.Max(0, page - 1);
                    GUILayout.Label($"{page+1} / {pages}");
                    if (GUILayout.Button("▶")) page = Math.Min(pages - 1, page + 1);
                }
                scroll = EditorGUILayout.BeginScrollView(scroll);
                foreach (var m in visible.Skip(page * PageSize).Take(PageSize))
                {
                    using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                    {
                        using (new EditorGUI.DisabledScope(m.issue != null))
                            m.selected = EditorGUILayout.ToggleLeft(m.folderFiles > 0 ? $"[Папка • {m.folderFiles}] {m.from}" : m.from, m.selected);
                        GUILayout.Label("→ " + m.to + "    " + (m.issue ?? EditorUtility.FormatBytes(m.bytes)));
                    }
                }
                EditorGUILayout.EndScrollView();
                var chosen = visible.Where(m => m.selected && m.issue == null).ToList();
                using (new EditorGUI.DisabledScope(chosen.Count == 0))
                {
                    if (GUILayout.Button("Проверить зависимости выбранных"))
                        Run(() => Dependencies(chosen));
                    if (GUILayout.Button($"Переместить выбранные по фильтру со всех страниц (файлов {chosen.Sum(FileCount)})"))
                        Run(() => Execute(new Batch { moves = chosen }, History + "/" + DateTime.UtcNow.Ticks + ".json", false));
                }
            }
        }
    }
}
#endif
