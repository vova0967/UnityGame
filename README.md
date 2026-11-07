# UnityGame

Private Unity 6.6 game development repository.

## Project layout

Place your existing Unity project contents here at the repository root:

- `Assets/` (including `.meta` files)
- `Packages/` (including `manifest.json` and `packages-lock.json`)
- `ProjectSettings/`

`Library/`, `Temp/`, `Logs/`, `Obj/`, and `UserSettings/` are generated locally and must not be committed.

## Recommended workflow

1. Clone this repository with GitHub Desktop.
2. Copy your Unity project's `Assets`, `Packages`, and `ProjectSettings` into the cloned directory.
3. Open that directory in Unity Hub, and verify the project loads correctly.
4. Commit and push from GitHub Desktop.
5. Install MCP for Unity using Unity Package Manager; configure a supported MCP AI client such as Codex in VS Code.

Use Unity Editor serialization mode **Force Text** and ensure `.meta` files are visible to Git.

For larger source artwork and 3D binaries, consider Git LFS after verifying the storage limits.
