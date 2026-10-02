using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Ivaj.ClassicEditor
{
    // Presets for the Classic Editor options, plus a schematic preview of what the editor looks like with a given set
    // of options (drawn in Preferences > Classic Editor before applying one). Presets only choose the look; the compact
    // top bar and the dark title bars are separate choices that combine with any look.
    internal static class Presets
    {
        [System.Serializable]
        public struct Options
        {
            public bool DarkChrome;
            public bool CompactTopBar; // main toolbar hidden, its controls in the menu bar
            public bool FloatingWindows2022;
            public bool Theme2022;
            public bool ToolbarLayers2022;
            public bool ToolbarItems2022;
            public bool TabHeight2022; // needs Harmony
            // Not part of any preset (kept as the user set it); only used so the preview shows it as it really is
            public bool NoSceneRightClickMenu;

            // Everything a look preset controls
            public bool SameLook(Options other)
            {
                return FloatingWindows2022 == other.FloatingWindows2022 && Theme2022 == other.Theme2022 &&
                       ToolbarLayers2022 == other.ToolbarLayers2022 && ToolbarItems2022 == other.ToolbarItems2022 &&
                       TabHeight2022 == other.TabHeight2022;
            }

            // This look on top of "current": the choices presets don't make are kept
            public Options WithLookOf(Options look)
            {
                Options result = this;
                result.FloatingWindows2022 = look.FloatingWindows2022;
                result.Theme2022 = look.Theme2022;
                result.ToolbarLayers2022 = look.ToolbarLayers2022;
                result.ToolbarItems2022 = look.ToolbarItems2022;
                result.TabHeight2022 = look.TabHeight2022;
                return result;
            }
        }

        public class Preset
        {
            public string Name;
            public string Description;
            public Options Options;
            public bool NeedsHarmony;
            public bool Available => !NeedsHarmony || TabSizes2022.Available;
        }

        public static readonly Preset[] Looks =
        {
            new Preset
            {
                Name = "Unity 6",
                Description = "The editor exactly as Unity 6 ships it.",
                Options = new Options()
            },
            new Preset
            {
                Name = "Unity 2022 Look",
                Description = "Unity 2022 colours, toolbar, Layers dropdown and floating windows.",
                Options = new Options
                {
                    FloatingWindows2022 = true,
                    Theme2022 = true,
                    ToolbarLayers2022 = true
                }
            },
            new Preset
            {
                Name = "Unity 2022 Exact",
                Description = "Unity 2022 Look plus Unity 2022's toolbar items and tab sizes (the tab sizes patch Unity's dock code with Harmony).",
                NeedsHarmony = true,
                Options = new Options
                {
                    FloatingWindows2022 = true,
                    Theme2022 = true,
                    ToolbarLayers2022 = true,
                    ToolbarItems2022 = true,
                    TabHeight2022 = true
                }
            }
        };

        public static Options Current => new Options
        {
            DarkChrome = DarkChrome.Enabled,
            CompactTopBar = MenuBarControls.Enabled,
            FloatingWindows2022 = FloatingWindowChrome.Enabled,
            Theme2022 = Theme2022.Enabled,
            ToolbarLayers2022 = ToolbarLayers2022.Enabled,
            ToolbarItems2022 = ToolbarItems2022.Enabled,
            TabHeight2022 = TabSizes2022.Enabled,
            NoSceneRightClickMenu = SceneContextMenu.Disabled
        };

        public static void Apply(Options options)
        {
            DarkChrome.Enabled = options.DarkChrome;
            MenuBarControls.Enabled = options.CompactTopBar;
            FloatingWindowChrome.Enabled = options.FloatingWindows2022;
            Theme2022.Enabled = options.Theme2022;
            ToolbarLayers2022.Enabled = options.ToolbarLayers2022;
            ToolbarItems2022.Enabled = options.ToolbarItems2022;
            TabSizes2022.Enabled = options.TabHeight2022 && TabSizes2022.Available;
            SceneContextMenu.Disabled = options.NoSceneRightClickMenu;
        }

        // Options already applied natively this session that were turned off since: only a restart reverts them.
        // Empty when nothing needs a restart (e.g. an option turned off and on again before restarting).
        public static List<string> RestartReasons()
        {
            var reasons = new List<string>();
            if (SessionState.GetBool(DarkChrome.AppliedThisSessionKey, false) && !DarkChrome.Enabled)
                reasons.Add("Dark title bars, menus and dialogs were turned off.");
            if (SessionState.GetBool(FloatingWindowChrome.AppliedThisSessionKey, false) && !FloatingWindowChrome.Enabled)
                reasons.Add("Floating windows without the Windows title bar were turned off.");
            return reasons;
        }

        // Reopens the project (asks to save modified scenes first)
        public static void RestartEditor()
        {
            if (UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorApplication.OpenProject(System.IO.Directory.GetCurrentDirectory());
        }

        // Human-readable list of what applying "target" would change compared to "from"
        public static List<string> Differences(Options from, Options target)
        {
            var changes = new List<string>();
            void Add(bool a, bool b, string label)
            {
                if (a != b)
                    changes.Add((b ? "Turn on: " : "Turn off: ") + label);
            }

            Add(from.DarkChrome, target.DarkChrome, "dark title bars, menus and dialogs");
            Add(from.CompactTopBar, target.CompactTopBar, "compact top bar (main toolbar hidden, its controls in the menu bar)");
            Add(from.FloatingWindows2022, target.FloatingWindows2022, "floating windows without the Windows title bar");
            Add(from.Theme2022, target.Theme2022, "Unity 2022 theme colours");
            Add(from.ToolbarLayers2022, target.ToolbarLayers2022, "Layers dropdown in the main toolbar");
            Add(from.ToolbarItems2022, target.ToolbarItems2022, "Unity 2022 toolbar items");
            Add(from.TabHeight2022, target.TabHeight2022, "Unity 2022 tab sizes");
            Add(from.NoSceneRightClickMenu, target.NoSceneRightClickMenu, "no Scene view right-click menu");
            return changes;
        }

        // ---------------------------------------------------------------------------------------------------------------
        // Preview: a scaled-down editor window drawn with the colours each option really produces (Unity 6 / Unity 2022
        // dark skin values, Windows 11 light / dark chrome) and the editor's own icons (the ones Unity's toolbar, tabs and
        // windows load), so it looks like the real thing.

        private static readonly Color WinLight = new Color32(0xFF, 0xFF, 0xFF, 255);
        private static readonly Color WinLightText = new Color32(0x1A, 0x1A, 0x1A, 255);
        private static readonly Color WinDarkTitle = new Color32(0x20, 0x20, 0x20, 255);
        private static readonly Color WinDarkMenu = new Color32(0x19, 0x19, 0x19, 255);
        private static readonly Color WinDarkText = new Color32(0xD2, 0xD2, 0xD2, 255);
        private static readonly Color WinBorder = new Color32(0x0D, 0x0D, 0x0D, 255);

        private static readonly Color Toolbar6 = new Color32(0x14, 0x14, 0x14, 255);
        private static readonly Color Toolbar2022 = new Color32(0x19, 0x19, 0x19, 255);
        private static readonly Color Dock6 = new Color32(0x14, 0x14, 0x14, 255);
        private static readonly Color Dock2022 = new Color32(0x19, 0x19, 0x19, 255);
        private static readonly Color TabHeader2022 = new Color32(0x28, 0x28, 0x28, 255);
        private static readonly Color TabHeaderLine = new Color32(0x23, 0x23, 0x23, 255);
        private static readonly Color TabSelected = new Color32(0x3C, 0x3C, 0x3C, 255);
        private static readonly Color TabAccent = new Color32(0x3A, 0x79, 0xBB, 255);
        private static readonly Color TabText = new Color32(0xC4, 0xC4, 0xC4, 255);
        private static readonly Color TabTextDim = new Color32(0x9A, 0x9A, 0x9A, 255);
        private static readonly Color Panel = new Color32(0x38, 0x38, 0x38, 255);
        private static readonly Color PanelToolbar = new Color32(0x3C, 0x3C, 0x3C, 255);
        private static readonly Color Selection = new Color32(0x2C, 0x5D, 0x87, 255);
        private static readonly Color SceneSky = new Color32(0x5E, 0x6B, 0x7A, 255);
        private static readonly Color SceneHorizon = new Color32(0x6E, 0x6E, 0x6E, 255);
        private static readonly Color SceneFloor = new Color32(0x47, 0x47, 0x47, 255);
        private static readonly Color SceneGrid = new Color32(0x55, 0x55, 0x55, 255);
        private static readonly Color Overlay = new Color32(0x28, 0x28, 0x28, 235);
        private static readonly Color PlayButton6 = new Color32(0x50, 0x50, 0x50, 255);
        private static readonly Color ToolbarButton = new Color32(0x38, 0x38, 0x38, 255);
        private static readonly Color StatusBar = new Color32(0x19, 0x19, 0x19, 255);
        private static readonly Color MenuBox = new Color32(0x2B, 0x2B, 0x2B, 255);
        private static readonly Color MenuBorder = new Color32(0x50, 0x50, 0x50, 255);

        private static GUIStyle tinyText;
        private static float unit;
        private static readonly Dictionary<string, Texture> icons = new Dictionary<string, Texture>();

        public static void DrawPreview(Rect area, Options options)
        {
            if (Event.current.type != EventType.Repaint)
                return;

            tinyText ??= new GUIStyle(EditorStyles.miniLabel) { padding = new RectOffset(), alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
            unit = area.width / 100f;
            tinyText.fontSize = Mathf.Clamp(Mathf.RoundToInt(1.4f * unit), 7, 11);

            Color chromeBack = options.DarkChrome ? WinDarkTitle : WinLight;
            Color menuBack = options.DarkChrome ? WinDarkMenu : WinLight;
            Color chromeText = options.DarkChrome ? WinDarkText : WinLightText;

            EditorGUI.DrawRect(area, WinBorder);
            Rect inner = Inset(area, 1f);
            float y = inner.y;

            // Windows title bar
            Rect title = Take(inner, ref y, 3.8f);
            EditorGUI.DrawRect(title, chromeBack);
            float logo = title.height * 0.5f;
            if (!Icon(new Rect(title.x + 1.1f * unit, title.center.y - logo * 0.5f, logo, logo), "UnityLogo", options.DarkChrome ? Color.white : Color.black))
                EditorGUI.DrawRect(new Rect(title.x + 1.1f * unit, title.center.y - logo * 0.5f, logo, logo), chromeText);
            Text(new Rect(title.x + 1.1f * unit + logo + 1f * unit, title.y, 60f * unit, title.height), "MyProject - SampleScene - Windows, Mac, Linux - Unity " + Application.unityVersion + " <DX11>", chromeText);
            CaptionButtons(title, chromeText, true);

            // Windows menu bar (with the play / tool buttons when they live there)
            Rect menu = Take(inner, ref y, 3.0f);
            EditorGUI.DrawRect(menu, menuBack);
            float menuEnd = MenuItems(menu, chromeText);
            if (options.CompactTopBar)
            {
                float rightStart = RightGroup(menu, 0.8f, true, false, true);
                PlayGroup(menu, 0.8f, menuEnd, rightStart, PlayButton6);
            }

            // Unity's main toolbar (36px in Unity 6, 30px with the 2022 theme)
            if (!options.CompactTopBar)
            {
                Rect toolbar = Take(inner, ref y, options.Theme2022 ? 4.6f * 30f / 36f : 4.6f);
                EditorGUI.DrawRect(toolbar, options.Theme2022 ? Toolbar2022 : Toolbar6);
                float leftEnd = LeftToolbarItems(toolbar, options.ToolbarItems2022);
                float rightStart = RightGroup(toolbar, 0.64f, options.ToolbarLayers2022, !options.ToolbarItems2022, !options.ToolbarItems2022);
                PlayGroup(toolbar, 0.64f, leftEnd, rightStart, options.Theme2022 ? ToolbarButton : PlayButton6);
            }

            // Status bar at the bottom
            Rect status = new Rect(inner.x, inner.yMax - 2.4f * unit, inner.width, 2.4f * unit);
            EditorGUI.DrawRect(status, StatusBar);

            // Dock area: Scene / Game (top left), Hierarchy + Project (bottom left), Inspector (right)
            Rect dock = new Rect(inner.x, y, inner.width, status.y - y);
            EditorGUI.DrawRect(dock, options.Theme2022 ? Dock2022 : Dock6);
            float gap = Mathf.Max(1f, 0.3f * unit);

            Rect left = new Rect(dock.x, dock.y, dock.width * 0.74f, dock.height);
            Rect inspector = new Rect(left.xMax + gap, dock.y, dock.xMax - left.xMax - gap, dock.height);
            Rect sceneArea = new Rect(left.x, left.y, left.width, left.height * 0.62f);
            Rect bottom = new Rect(left.x, sceneArea.yMax + gap, left.width, left.yMax - sceneArea.yMax - gap);
            Rect hierarchy = new Rect(bottom.x, bottom.y, bottom.width * 0.36f, bottom.height);
            Rect project = new Rect(hierarchy.xMax + gap, bottom.y, bottom.xMax - hierarchy.xMax - gap, bottom.height);

            Rect scene = Pane(sceneArea, new[] { ("Scene", "UnityEditor.SceneView"), ("Game", "UnityEditor.GameView") }, options, true);
            SceneContents(scene);
            Pane(inspector, new[] { ("Inspector", "UnityEditor.InspectorWindow") }, options, false);
            Pane(hierarchy, new[] { ("Hierarchy", "UnityEditor.SceneHierarchyWindow") }, options, false);
            Pane(project, new[] { ("Project", "Project"), ("Console", "UnityEditor.ConsoleWindow") }, options, false);

            // Scene view right-click menu (unless disabled)
            if (!options.NoSceneRightClickMenu)
                ContextMenu(new Rect(scene.x + scene.width * 0.1f, scene.y + scene.height * 0.18f, 15f * unit, 15f * unit));

            // A floating window
            Rect floating = new Rect(scene.x + scene.width * 0.5f, scene.y + scene.height * 0.26f, 24f * unit, scene.height * 0.66f);
            FloatingWindow(floating, options, chromeBack, chromeText);
        }

        // --- Rows / helpers ---------------------------------------------------------------------------------------------

        private static Rect Take(Rect inner, ref float y, float heightPercent)
        {
            Rect row = new Rect(inner.x, y, inner.width, Mathf.Round(heightPercent * unit));
            y += row.height;
            return row;
        }

        private static Rect Inset(Rect rect, float amount)
        {
            return new Rect(rect.x + amount, rect.y + amount, rect.width - amount * 2f, rect.height - amount * 2f);
        }

        private static void Text(Rect rect, string text, Color color, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            tinyText.normal.textColor = color;
            tinyText.alignment = anchor;
            tinyText.Draw(rect, text, false, false, false, false);
        }

        private static float TextWidth(string text)
        {
            return tinyText.CalcSize(new GUIContent(text)).x;
        }

        // The editor's own icon: dark-skin variant first, then the name as is, then an editor resource path
        private static Texture LoadIcon(string name)
        {
            if (icons.TryGetValue(name, out Texture cached) && cached != null)
                return cached;

            Texture icon = null;
            if (name.EndsWith(".png"))
            {
                if (EditorGUIUtility.isProSkin)
                {
                    int slash = name.LastIndexOf('/') + 1;
                    icon = EditorGUIUtility.Load(name.Substring(0, slash) + "d_" + name.Substring(slash)) as Texture;
                }
                if (icon == null)
                    icon = EditorGUIUtility.Load(name) as Texture;
            }
            else
            {
                if (EditorGUIUtility.isProSkin)
                    icon = EditorGUIUtility.FindTexture("d_" + name);
                if (icon == null)
                    icon = EditorGUIUtility.FindTexture(name);
            }

            icons[name] = icon;
            return icon;
        }

        // Draws the icon fitted into "rect"; false if Unity has no such icon
        private static bool Icon(Rect rect, string name, Color? tint = null)
        {
            Texture icon = LoadIcon(name);
            if (icon == null)
                return false;

            Color previous = GUI.color;
            GUI.color = tint ?? Color.white;
            GUI.DrawTexture(rect, icon, ScaleMode.ScaleToFit);
            GUI.color = previous;
            return true;
        }

        private static Rect Square(float centerX, float centerY, float size)
        {
            return new Rect(Mathf.Round(centerX - size * 0.5f), Mathf.Round(centerY - size * 0.5f), size, size);
        }

        // Returns where the items end
        private static float MenuItems(Rect menu, Color color)
        {
            string[] items = { "File", "Edit", "Assets", "GameObject", "Component", "Services", "Jobs", "Window", "Help" };
            float x = menu.x + 1.2f * unit;
            foreach (string item in items)
            {
                Text(new Rect(x, menu.y, TextWidth(item) + 1f, menu.height), item, color);
                x += TextWidth(item) + 1.4f * unit;
            }
            return x;
        }

        // Play / Pause / Step, centred like the real controls, but slides right of "minX" / left of "maxX" when there is no room
        private static void PlayGroup(Rect row, float heightFactor, float minX, float maxX, Color back)
        {
            float height = Mathf.Round(row.height * heightFactor);
            float width = Mathf.Round(height * 1.45f);
            float groupWidth = width * 3f + 2f;
            float x = Mathf.Round(Mathf.Clamp(row.center.x - groupWidth * 0.5f, minX + unit, Mathf.Max(minX + unit, maxX - groupWidth - 1.5f * unit)));
            float y = Mathf.Round(row.center.y - height * 0.5f);

            string[] names = { "PlayButton", "PauseButton", "StepButton" };
            for (int i = 0; i < 3; i++)
            {
                Rect button = new Rect(x + i * (width + 1f), y, width, height);
                EditorGUI.DrawRect(button, back);
                Icon(Square(button.center.x, button.center.y, height * 0.8f), names[i]);
            }
        }

        // [Cloud,] Undo History, Search, [Layers,] Layout -- right to left; returns the left edge
        private static float RightGroup(Rect row, float heightFactor, bool layers, bool cloud, bool layoutIcon)
        {
            float height = Mathf.Round(row.height * heightFactor);
            float y = Mathf.Round(row.center.y - height * 0.5f);
            float x = row.xMax - 0.8f * unit;

            x = Dropdown(x, y, height, "Default", layoutIcon ? "StyleSheets/Northstar/Images/layout.png" : null) - 0.5f * unit;
            if (layers)
                x = Dropdown(x, y, height, "Layers", null) - 0.5f * unit;
            foreach (string icon in cloud ? new[] { "Search Icon", "UndoHistory", "CloudConnect" } : new[] { "Search Icon", "UndoHistory" })
            {
                Rect box = new Rect(x - height * 1.25f, y, height * 1.25f, height);
                EditorGUI.DrawRect(box, ToolbarButton);
                Icon(Square(box.center.x, box.center.y, height * 0.8f), icon);
                x = box.x - 0.5f * unit;
            }
            return x;
        }

        // A toolbar dropdown ending at "right"; returns its left edge
        private static float Dropdown(float right, float y, float height, string label, string icon)
        {
            float iconSize = height * 0.8f;
            float width = Mathf.Round((icon != null ? iconSize + 0.3f * unit : 0f) + TextWidth(label) + height * 1.3f);
            Rect box = new Rect(right - width, y, width, height);
            EditorGUI.DrawRect(box, ToolbarButton);
            float x = box.x + height * 0.3f;
            if (icon != null)
            {
                Icon(new Rect(x, box.center.y - iconSize * 0.5f, iconSize, iconSize), icon);
                x += iconSize + 0.3f * unit;
            }
            Text(new Rect(x, box.y, box.xMax - x, height), label, TabText);
            Arrow(box);
            return box.x;
        }

        private static void Arrow(Rect box)
        {
            float size = box.height * 0.5f;
            if (!Icon(Square(box.xMax - box.height * 0.45f, box.center.y, size), "StyleSheets/Northstar/Images/dropdown.png"))
                Triangle(new Rect(box.xMax - box.height * 0.65f, box.center.y - size * 0.15f, size * 0.6f, size * 0.35f), TabText, true);
        }

        // Unity 6: Account, Asset Store, Package Manager and AI. Unity 2022: Account and Cloud. Returns the right edge
        private static float LeftToolbarItems(Rect toolbar, bool items2022)
        {
            float height = Mathf.Round(toolbar.height * 0.64f);
            float y = Mathf.Round(toolbar.center.y - height * 0.5f);
            float x = toolbar.x + 0.8f * unit;

            x = LeftDropdown(x, y, height, "StyleSheets/Northstar/Images/account.png", "IV") + 0.5f * unit;
            if (items2022)
            {
                Rect cloud = new Rect(x, y, height * 1.25f, height);
                EditorGUI.DrawRect(cloud, ToolbarButton);
                Icon(Square(cloud.center.x, cloud.center.y, height * 0.8f), "CloudConnect");
                return cloud.xMax;
            }

            x = LeftDropdown(x, y, height, "AssetStore Icon", "Asset Store") + 0.5f * unit;

            Rect packages = new Rect(x, y, height * 1.25f, height);
            EditorGUI.DrawRect(packages, ToolbarButton);
            Icon(Square(packages.center.x, packages.center.y, height * 0.8f), "Icons/PackageManagerDefault.png");
            x = packages.xMax + 0.5f * unit;

            return LeftDropdown(x, y, height, "AISparkle Icon", "AI");
        }

        private static float LeftDropdown(float x, float y, float height, string icon, string label)
        {
            float iconSize = height * 0.75f;
            float width = Mathf.Round(iconSize + 0.3f * unit + TextWidth(label) + height * 1.3f);
            Rect box = new Rect(x, y, width, height);
            EditorGUI.DrawRect(box, ToolbarButton);
            Icon(new Rect(box.x + height * 0.3f, box.center.y - iconSize * 0.5f, iconSize, iconSize), icon);
            Text(new Rect(box.x + height * 0.3f + iconSize + 0.3f * unit, box.y, width, height), label, TabText);
            Arrow(box);
            return box.xMax;
        }

        // Tab header + content; returns the content rect. The first tab is the selected one.
        private static Rect Pane(Rect area, (string title, string icon)[] tabs, Options options, bool focused)
        {
            float tabHeight = Mathf.Round((options.TabHeight2022 ? 3.3f * 19f / 24f : 3.3f) * unit); // 19px tab rows in 2022, 24px in Unity 6
            Rect header = new Rect(area.x, area.y, area.width, tabHeight);

            // Unity 2022 drew a grey tab header with a bottom line; Unity 6 shows the near-black dock behind the tabs
            if (options.Theme2022)
            {
                EditorGUI.DrawRect(header, TabHeader2022);
                EditorGUI.DrawRect(new Rect(header.x, header.yMax - 1f, header.width, 1f), TabHeaderLine);
            }

            float iconSize = Mathf.Round(tabHeight * 0.55f);
            float x = header.x;
            for (int i = 0; i < tabs.Length; i++)
            {
                float width = Mathf.Round(iconSize + TextWidth(tabs[i].title) + 2.6f * unit);
                Rect tab = new Rect(x, header.y, width, header.height);
                if (i == 0)
                {
                    EditorGUI.DrawRect(tab, TabSelected);
                    if (focused)
                        EditorGUI.DrawRect(new Rect(tab.x, tab.y, tab.width, Mathf.Max(1f, Mathf.Round(0.25f * unit))), TabAccent);
                }
                Color color = i == 0 ? TabText : TabTextDim;
                Icon(new Rect(tab.x + 0.9f * unit, tab.center.y - iconSize * 0.5f, iconSize, iconSize), tabs[i].icon, i == 0 ? Color.white : new Color(1f, 1f, 1f, 0.7f));
                Text(new Rect(tab.x + 0.9f * unit + iconSize + 0.4f * unit, tab.y, width, tab.height), tabs[i].title, color);
                x += width;
            }

            // Pane menu
            float menuSize = Mathf.Round(tabHeight * 0.6f);
            if (!Icon(Square(header.xMax - 1.2f * unit, header.center.y, menuSize), "_Menu"))
                Text(new Rect(header.xMax - 2f * unit, header.y, 2f * unit, header.height), "⋮", TabTextDim);

            Rect body = new Rect(area.x, header.yMax, area.width, area.yMax - header.yMax);
            EditorGUI.DrawRect(body, Panel);
            return body;
        }

        private static void SceneContents(Rect scene)
        {
            // Scene view toolbar row
            Rect bar = new Rect(scene.x, scene.y, scene.width, Mathf.Round(2.6f * unit));
            EditorGUI.DrawRect(bar, PanelToolbar);
            float x = bar.x + 0.8f * unit;
            foreach (string icon in new[] { "ToolHandleCenter", "ToolHandleGlobal", "SceneViewSnap-Off" })
            {
                Icon(Square(x + bar.height * 0.5f, bar.center.y, bar.height * 0.7f), icon);
                x += bar.height + 0.3f * unit;
            }
            float rx = bar.xMax - 0.8f * unit;
            foreach (string icon in new[] { "SceneViewCamera", "SceneViewFx", "SceneViewAudioOff", "SceneViewLighting", "SceneView2D" })
            {
                rx -= bar.height;
                Icon(Square(rx + bar.height * 0.5f, bar.center.y, bar.height * 0.7f), icon);
                rx -= 0.3f * unit;
            }

            // Sky, horizon and a gridded floor
            Rect view = new Rect(scene.x, bar.yMax, scene.width, scene.yMax - bar.yMax);
            EditorGUI.DrawRect(view, SceneSky);
            Rect floor = new Rect(view.x, view.y + view.height * 0.48f, view.width, view.height * 0.52f);
            EditorGUI.DrawRect(new Rect(view.x, floor.y - 2f * unit, view.width, 2f * unit), SceneHorizon);
            EditorGUI.DrawRect(floor, SceneFloor);
            for (float gx = floor.x + 4f * unit; gx < floor.xMax; gx += 4f * unit)
                EditorGUI.DrawRect(new Rect(gx, floor.y, 1f, floor.height), SceneGrid);
            for (float gy = floor.y + 2.5f * unit; gy < floor.yMax; gy += 2.5f * unit)
                EditorGUI.DrawRect(new Rect(floor.x, gy, floor.width, 1f), SceneGrid);

            // Tools overlay on the left
            string[] tools = { "ViewToolOrbit", "MoveTool", "RotateTool", "ScaleTool", "RectTool", "TransformTool" };
            float size = Mathf.Round(2.3f * unit);
            Rect overlay = new Rect(view.x + 0.6f * unit, view.y + 0.6f * unit, size + 0.6f * unit, tools.Length * size + 0.6f * unit);
            if (overlay.yMax < view.yMax)
            {
                EditorGUI.DrawRect(overlay, Overlay);
                for (int i = 0; i < tools.Length; i++)
                {
                    Rect button = new Rect(overlay.x + 0.3f * unit, overlay.y + 0.3f * unit + i * size, size, size);
                    if (i == 1)
                        EditorGUI.DrawRect(button, Selection);
                    Icon(Square(button.center.x, button.center.y, size * 0.75f), tools[i]);
                }
            }
        }

        private static void ContextMenu(Rect rect)
        {
            EditorGUI.DrawRect(rect, MenuBorder);
            EditorGUI.DrawRect(Inset(rect, 1f), MenuBox);
            string[] items = { "Cut", "Copy", "Paste", "Duplicate", "Delete", "Isolate", "Properties..." };
            float line = (rect.height - 2f) / items.Length;
            for (int i = 0; i < items.Length; i++)
                Text(new Rect(rect.x + 1.4f * unit, rect.y + 1f + line * i, rect.width, line), items[i], TabText);
        }

        private static void FloatingWindow(Rect rect, Options options, Color chromeBack, Color chromeText)
        {
            EditorGUI.DrawRect(rect, WinBorder);
            Rect inner = Inset(rect, 1f);
            float y = inner.y;

            // Unity 2023+ gives floating windows a Windows title bar; Unity 2022 had none (pane menu, maximise, close in the tab row)
            if (!options.FloatingWindows2022)
            {
                Rect title = new Rect(inner.x, y, inner.width, Mathf.Round(3.4f * unit));
                EditorGUI.DrawRect(title, chromeBack);
                Text(new Rect(title.x + 1.1f * unit, title.y, title.width, title.height), "Lighting", chromeText);
                CaptionButtons(title, chromeText, false);
                y = title.yMax;
            }

            Rect pane = new Rect(inner.x, y, inner.width, inner.yMax - y);
            EditorGUI.DrawRect(pane, options.Theme2022 ? Dock2022 : Dock6);
            Rect body = Pane(pane, new[] { ("Lighting", "Lighting") }, options, false);

            // Unity 2022's own ⋮ □ ✕ in the tab row, left of the pane menu
            if (options.FloatingWindows2022)
            {
                float tabHeight = body.y - pane.y;
                float size = Mathf.Round(tabHeight * 0.6f);
                float x = pane.xMax - 2.4f * unit;
                foreach (WindowButtonIcons.Glyph glyph in new[] { WindowButtonIcons.Glyph.Close, WindowButtonIcons.Glyph.Maximize })
                {
                    Texture icon = WindowButtonIcons.Get(glyph);
                    if (icon != null)
                        GUI.DrawTexture(Square(x - size * 0.5f, pane.y + tabHeight * 0.5f, size), icon, ScaleMode.ScaleToFit);
                    x -= size + 0.4f * unit;
                }
            }
        }

        // Minimise / maximise / close glyphs at the right of a Windows title bar
        private static void CaptionButtons(Rect bar, Color color, bool withMinimise)
        {
            float size = Mathf.Max(3f, Mathf.Round(bar.height * 0.28f));
            float y = Mathf.Round(bar.center.y - size * 0.5f);
            float x = Mathf.Round(bar.xMax - 2f * unit - size);

            Line(new Vector2(x, y), new Vector2(x + size, y + size), color);
            Line(new Vector2(x + size, y), new Vector2(x, y + size), color);
            x -= size + 3.2f * unit;

            Outline(new Rect(x, y, size, size), color);
            x -= size + 3.2f * unit;

            if (withMinimise)
                EditorGUI.DrawRect(new Rect(x, Mathf.Round(bar.center.y), size, 1f), color);
        }

        private static void Outline(Rect rect, Color color)
        {
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 1f), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, 1f, rect.height), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - 1f, rect.y, 1f, rect.height), color);
        }

        private static void Line(Vector2 from, Vector2 to, Color color)
        {
            Handles.BeginGUI();
            Color previous = Handles.color;
            Handles.color = color;
            Handles.DrawAAPolyLine(1.2f, from, to);
            Handles.color = previous;
            Handles.EndGUI();
        }

        // Right-pointing (or down-pointing) filled triangle
        private static void Triangle(Rect rect, Color color, bool pointingDown = false)
        {
            Handles.BeginGUI();
            Color previous = Handles.color;
            Handles.color = color;
            if (pointingDown)
                Handles.DrawAAConvexPolygon(new Vector3(rect.xMin, rect.yMin), new Vector3(rect.xMax, rect.yMin), new Vector3(rect.center.x, rect.yMax));
            else
                Handles.DrawAAConvexPolygon(new Vector3(rect.xMin, rect.yMin), new Vector3(rect.xMax, rect.center.y), new Vector3(rect.xMin, rect.yMax));
            Handles.color = previous;
            Handles.EndGUI();
        }
    }
}
