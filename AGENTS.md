# UnityGame development guidelines

- Engine: Unity 6.6 (use the actual installed Editor and package versions).
- Programming language: C#. Follow the existing project architecture and naming.
- Before changing code, inspect the relevant files, their usages, and existing components.
- Prefer small, coherent changes. Avoid rewrites that remove working features.
- Preserve Unity asset GUIDs and keep every asset together with its .meta file.
- Never modify Library, Temp, Obj, Logs, UserSettings or generated solution files.
- Do not silently upgrade Unity packages or project rendering pipeline.
- When editing scene/prefab/component state, use the configured Unity MCP tools when available. Read first, change, save, then check for Unity Console errors.
- Do not claim to have run Unity tests or compiled scripts unless a tool actually confirmed it.
- Explain Unity Inspector setup steps clearly in Russian, with exact object, component, and field names.
- For code fixes, provide complete changed scripts/files rather than isolated snippets where possible.
- Do not remove or mass-rename assets, scenes, or project settings without explicit approval.
- Use Git commits to group related changes, keeping the working baseline restorable.

## Unity scene authoring rule

- Deliver gameplay, mechanics, NPCs, vehicles and props as fully configured, editable objects in the target scene or as ready-to-use prefabs. They must be visible and configurable in the Inspector before Play. Serialize references, tuning, physics, scripts, attachment points, model parts and authored data.
- Never bootstrap gameplay or spawn, rebuild, replace or auto-install models and components during scene loading, Awake, OnEnable, Start or the first frame. Do not shift this work into an automatic editor hook. If an editor tool is used for authoring, commit the finished scene or prefab with its dependencies and metadata.
- Runtime code may validate references, read saves, bind existing animation data and operate authored objects. Respect Inspector values. Represent intentional gameplay spawns with configured prefabs and explicit in-game triggers.
