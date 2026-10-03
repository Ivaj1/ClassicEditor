# Classic Editor

The Unity 2022 editor look on Unity 6, a compact top bar and dark Windows title bars, for Unity 6 and Unity 2022.3 on Windows.

Everything is optional and off by default: you choose what you want in **Edit > Preferences > Classic Editor**. Choices are saved
per user (EditorPrefs), never in the project, so sharing a project with this package doesn't change anyone else's editor.

## Features

### Look (Unity 6)

Three presets, applied as soon as you click them (Ctrl+Z undoes them), with a preview of each one:

| Preset | What you get |
| --- | --- |
| **Unity 6** | The editor exactly as Unity 6 ships it. |
| **Unity 2022 Look** | Unity 2022's theme colours, 30px main toolbar, overlay sizes and Layers dropdown, and floating windows without the Windows title bar (with 2022's ⋮ □ ✕ in the tab row instead). |
| **Unity 2022 Exact** | Unity 2022 Look plus Unity 2022's toolbar items (Account and Cloud on the left, no Asset Store / Package Manager / AI buttons) and tab sizes (19px tab rows). Needs Harmony, see below. |

Each part is also a separate option.

### Top bar (Unity 6 and 2022)

- **Standard**: Unity's main toolbar row.
- **Compact**: no main toolbar row; Play / Pause / Step, Undo History, Search, Layers and Layout move into the free part of the menu bar, centred like the real toolbar.

### Title bars, menus and dialogs (Unity 6 and 2022)

- **Windows default** or **Dark**: dark Windows title bars, menu bar, context menus and native dialogs.

### Scene view (Unity 6)

- **Disable the right-click menu** Unity 2023.1 added to the Scene view. This only unbinds the "Scene View/Menu" shortcut in your
  shortcut profile (a "Classic Editor" profile is created if the read-only Default one is active), and is never touched by presets.

## Requirements

- Windows (the title bars, compact top bar and floating windows use a small native plugin, included).
- Unity 2022.3 or Unity 6. On Unity 2022.3, only the compact top bar and dark title bars apply; the editor already has the 2022 look.
- **Unity 2022 tab sizes** (part of "Unity 2022 Exact") patch Unity's dock code with [Harmony](https://github.com/pardeike/Harmony),
  which isn't included: it's used when the project has it, as VRChat SDK projects do (`com.vrchat.base`). Without it the option is
  shown disabled.

## Installation

### VRChat Creator Companion (VCC) / ALCOM

1. Add the repository: open the **[listing page](https://ivaj1.github.io/ClassicEditor/)** and click **Add to VCC**, or in
   Settings > Packages > Add Repository, paste `https://ivaj1.github.io/ClassicEditor/index.json`.
2. In your project, add **Classic Editor**.

### Unity Package Manager

**Window > Package Manager > + > Add package from git URL...** and paste:

```
https://github.com/Ivaj1/ClassicEditor.git
```

Add `#1.0.0` (or any other version tag) at the end to pin a version.

## Notes

- Turning options off reverts them right away, without restarting Unity.
- After **updating** the package, restart Unity once: the native plugin of the previous version stays loaded until then.
- The Unity 2022 values (colours, sizes, offsets) come from the Unity 2022.3.22 and 6000.0.84 editors and their C# reference source.
  Other Unity 6 versions may differ slightly; anything the tab size patch can't match exactly is left untouched and reported in
  Preferences.

## Building the native plugin

The prebuilt `Editor/Plugins/ClassicEditorNative.dll` (x64) is built from `Native~/ClassicEditorNative.cpp`. To rebuild it, close
Unity and run `Native~/build.bat` (needs Visual Studio with the C++ tools).

## License

[MIT](LICENSE.md)
