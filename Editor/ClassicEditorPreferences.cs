using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Ivaj.ClassicEditor
{
    // Edit > Preferences > Classic Editor. Every option is a per-user preference (EditorPrefs / the user's shortcut
    // profile), so cloning the project never imposes anyone else's choices.
    //
    // Three independent choices at the top (look, top bar, title bars), each a row of cards that applies on click and can
    // be undone with Ctrl+Z, with a preview of whatever card is hovered; the individual options below.
    internal static class ClassicEditorPreferences
    {
        private const string SettingsPath = "Preferences/Classic Editor";


        private static GUIStyle cardStyle;

        // Card rects are only known on repaint. Hover is always tested against the rects stored by the previous repaint
        // (and only updated afterwards) so the Layout and Repaint passes of a frame agree on it -- otherwise they'd lay
        // out different controls below and the whole page would break
        private static readonly Rect[] cardRects = new Rect[16];
        private static int cardIndex;
        private static bool hasHovered;
        private static Presets.Options hoveredTarget;
        private static string hoveredName;

        private struct Card
        {
            public string Name;
            public string Tooltip;
            public Presets.Options Target;
            public bool Active;
            public bool Enabled;
        }

        [SettingsProvider]
        private static SettingsProvider CreateProvider()
        {
            return new SettingsProvider(SettingsPath, SettingsScope.User)
            {
                label = "Classic Editor",
                guiHandler = _ => DrawGUI(),
                keywords = new HashSet<string>(new[]
                {
                    "preset", "look", "dark", "title bar", "menu bar", "toolbar", "play", "layers", "layout", "floating",
                    "window", "2022", "theme", "compact", "tab", "scene", "right click", "context menu"
                })
            };
        }

        private static void DrawGUI()
        {
            using (new EditorGUILayout.VerticalScope(new GUIStyle { margin = new RectOffset(10, 10, 10, 10) }))
            {
                EditorGUILayout.LabelField("These settings are stored per user, not in the project. Click to apply, Ctrl+Z to undo.", EditorStyles.miniLabel);

                EnsureStyles();
                TrackMouseMoves();
                cardIndex = 0;
                hasHovered = false;

                DrawRestartNotice();
                Presets.Options current = Presets.Current;
                if (EditorVersion.IsUnity6OrNewer)
                    DrawLooks(current);
                DrawTopBar(current);
                DrawTitleBars(current);
                DrawPreview(current);
                DrawOptions(current);
            }
        }

        // ---------------------------------------------------------------------------------------------------------------

        private static void DrawRestartNotice()
        {
            List<string> reasons = Presets.RestartReasons();
            if (reasons.Count == 0)
                return;

            EditorGUILayout.Space(6);
            EditorGUILayout.HelpBox("Restart Unity to finish applying your changes (the editor is still running an older version of the native plugin):" +
                                    System.Environment.NewLine + "• " + string.Join(System.Environment.NewLine + "• ", reasons), MessageType.Warning);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Restart Unity", GUILayout.Width(120)))
                    EditorApplication.delayCall += Presets.RestartEditor;
            }
        }

        private static void DrawLooks(Presets.Options current)
        {
            Section("Look");
            var cards = new List<Card>();
            foreach (Presets.Preset look in Presets.Looks)
            {
                cards.Add(new Card
                {
                    Name = look.Name,
                    Tooltip = look.Available ? look.Description : look.Description + " Needs Harmony (included with the VRChat SDK), which this project doesn't have.",
                    Target = current.WithLookOf(look.Options),
                    Active = look.Options.SameLook(current),
                    Enabled = look.Available
                });
            }
            CardRow(cards, current);
        }

        private static void DrawTopBar(Presets.Options current)
        {
            Section("Top bar");
            Presets.Options standard = current, compact = current;
            standard.CompactTopBar = false;
            compact.CompactTopBar = true;
            CardRow(new List<Card>
            {
                new Card { Name = "Standard", Tooltip = "Unity's main toolbar row under the menu bar.", Target = standard, Active = !current.CompactTopBar, Enabled = true },
                new Card
                {
                    Name = "Compact", Tooltip = "No main toolbar row: Play, Undo History, Search, Layers and Layout move into the menu bar.",
                    Target = compact, Active = current.CompactTopBar, Enabled = MainToolbarVisibility.Available
                }
            }, current);
        }

        private static void DrawTitleBars(Presets.Options current)
        {
            Section("Title bars, menus and dialogs");
            Presets.Options light = current, dark = current;
            light.DarkChrome = false;
            dark.DarkChrome = true;
            CardRow(new List<Card>
            {
                new Card { Name = "Windows default", Tooltip = "Windows' own title bars, menus and dialogs, as in Unity 6 and Unity 2022.", Target = light, Active = !current.DarkChrome, Enabled = true },
                new Card { Name = "Dark", Tooltip = "Dark Windows title bars, menus and dialogs.", Target = dark, Active = current.DarkChrome, Enabled = DarkChrome.Available }
            }, current);
        }

        // One row of cards: the active one is highlighted, clicking another applies it straight away
        private static void CardRow(List<Card> cards, Presets.Options current)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                foreach (Card card in cards)
                {
                    int index = cardIndex++;
                    bool clicked;
                    using (new EditorGUI.DisabledScope(!card.Enabled))
                    {
                        clicked = GUILayout.Toggle(card.Active, new GUIContent(card.Name, card.Tooltip), cardStyle,
                            GUILayout.Height(30), GUILayout.MinWidth(80)) != card.Active;
                    }

                    if (card.Enabled && cardRects[index].Contains(Event.current.mousePosition))
                    {
                        hasHovered = true;
                        hoveredTarget = card.Target;
                        hoveredName = card.Name;
                    }
                    if (Event.current.type == EventType.Repaint)
                    {
                        Rect rect = GUILayoutUtility.GetLastRect();
                        if (rect != cardRects[index])
                        {
                            cardRects[index] = rect;
                            RepaintPreferences(); // re-run with the real rects
                        }
                    }

                    if (clicked && !card.Active && card.Enabled)
                    {
                        Change(card.Target, "Classic Editor: " + card.Name);
                        GUIUtility.ExitGUI();
                    }
                }
            }
        }

        // Preview: the hovered card (what clicking it gives), otherwise the current setup
        private static void DrawPreview(Presets.Options current)
        {
            Presets.Options shown = current;
            string caption = "Preview of your current setup";
            List<string> changes = null;
            if (hasHovered && Presets.Differences(current, hoveredTarget).Count > 0)
            {
                shown = hoveredTarget;
                caption = "Preview of " + hoveredName + " (click to apply)";
                changes = Presets.Differences(current, shown);
            }

            // Unity 2022 already is the Unity 2022 look
            if (!EditorVersion.IsUnity6OrNewer)
                shown = shown.WithLookOf(Presets.Looks[Presets.Looks.Length - 1].Options);

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField(caption, EditorStyles.miniBoldLabel);
            float width = Mathf.Min(EditorGUIUtility.currentViewWidth - 40f, 820f);
            Rect previewRect = GUILayoutUtility.GetRect(width, width * 0.6f, GUILayout.ExpandWidth(false));
            Presets.DrawPreview(previewRect, shown);

            // What clicking the hovered card changes. Always the same reserved height, whatever is hovered, so the
            // Layout and Repaint passes of IMGUI always lay out the same controls below it
            const int maxLines = 5;
            float lineHeight = EditorGUIUtility.singleLineHeight;
            Rect changesRect = GUILayoutUtility.GetRect(width, lineHeight * maxLines, GUILayout.ExpandWidth(false));
            if (Event.current.type == EventType.Repaint && changes != null)
            {
                for (int i = 0; i < changes.Count && i < maxLines; i++)
                    EditorStyles.miniLabel.Draw(new Rect(changesRect.x, changesRect.y + i * lineHeight, changesRect.width, lineHeight),
                        "• " + changes[i], false, false, false, false);
            }
        }

        // Applies a full set of options as one undoable step (Ctrl+Z / Ctrl+Y)
        private static void Change(Presets.Options target, string undoName)
        {
            PreferencesUndoState.Change(target, undoName);
        }

        private static void RepaintPreferences()
        {
            EditorWindow window = EditorWindow.mouseOverWindow ?? EditorWindow.focusedWindow;
            if (window != null)
                window.Repaint();
        }

        // The preview follows the hovered card, which needs repaints on mouse moves
        private static void TrackMouseMoves()
        {
            EditorWindow window = EditorWindow.mouseOverWindow;
            if (window == null || window != EditorWindow.focusedWindow && window.GetType().Name != "PreferenceSettingsWindow")
                return;

            window.wantsMouseMove = true;
            if (Event.current.type == EventType.MouseMove)
                window.Repaint();
        }

        private static void EnsureStyles()
        {
            if (cardStyle != null)
                return;

            cardStyle = new GUIStyle(EditorStyles.miniButton)
            {
                fixedHeight = 0,
                wordWrap = true,
                fontSize = 11,
                alignment = TextAnchor.MiddleCenter
            };
        }

        // ---------------------------------------------------------------------------------------------------------------

        private static void DrawOptions(Presets.Options current)
        {
            Section("Options");
            Presets.Options target = current;

            Group("Windows");
            using (new EditorGUI.DisabledScope(!DarkChrome.Available))
                target.DarkChrome = Toggle("Dark title bars, menus and dialogs", current.DarkChrome, DarkChrome.Available ? null : "Windows only.");

            Group("Top bar");
            using (new EditorGUI.DisabledScope(!MainToolbarVisibility.Available))
            {
                target.CompactTopBar = Toggle("Compact top bar", current.CompactTopBar,
                    "Hides Unity's main toolbar row and puts Play, Undo History, Search, Layers and Layout in the menu bar.");
            }

            // Unity 6 only: Unity 2022 already looks like this
            if (EditorVersion.IsUnity6OrNewer)
            {
                Group("Unity 2022 look");
                using (new EditorGUI.DisabledScope(!FloatingWindowChrome.Available))
                {
                    target.FloatingWindows2022 = Toggle("Floating windows without the Windows title bar", current.FloatingWindows2022,
                        FloatingWindowChrome.Available ? null : "Windows only.");
                }
                using (new EditorGUI.DisabledScope(!Theme2022.Available))
                {
                    target.Theme2022 = Toggle("Unity 2022 theme colours and toolbar", current.Theme2022,
                        Theme2022.Available ? null : "Only for the dark editor theme.");
                }
                target.ToolbarLayers2022 = Toggle("Layers dropdown in the main toolbar", current.ToolbarLayers2022,
                    "Unity 6 moved it into a Scene view overlay.");
                target.ToolbarItems2022 = Toggle("Unity 2022 toolbar items", current.ToolbarItems2022,
                    "Account and Cloud on the left, Layout without icon; no product caption, Asset Store, Package Manager or AI buttons.");
                using (new EditorGUI.DisabledScope(!TabSizes2022.Available))
                {
                    target.TabHeight2022 = Toggle("Unity 2022 tab sizes", current.TabHeight2022,
                        TabSizes2022.Available
                            ? "19px tab rows instead of Unity 6's 24px, by patching Unity's dock code with Harmony."
                            : "Needs Harmony (included with the VRChat SDK); not available in this project.");
                }
                if (!string.IsNullOrEmpty(TabSizes2022.Report))
                    EditorGUILayout.HelpBox("Tab sizes: some parts were left untouched:" + System.Environment.NewLine + TabSizes2022.Report, MessageType.Info);
            }

            // The Scene view right-click menu was added in Unity 2023.1
            if (SceneContextMenu.Available)
            {
                Group("Scene view");
                target.NoSceneRightClickMenu = Toggle("Disable the right-click menu", current.NoSceneRightClickMenu,
                    "Unbinds the \"Scene View/Menu\" shortcut. If the read-only Default shortcut profile is active, " +
                    "a \"Classic Editor\" profile based on it is created and selected.");
            }

            // Every change is one undoable step
            if (!target.Equals(current))
            {
                Change(target, "Change Classic Editor option");
                GUIUtility.ExitGUI();
            }
        }

        private static void Section(string title)
        {
            EditorGUILayout.Space(12);
            EditorGUILayout.LabelField(title, EditorStyles.largeLabel);
        }

        private static void Group(string title)
        {
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        }

        private static bool Toggle(string label, bool value, string note = null)
        {
            bool result = EditorGUILayout.ToggleLeft(label, value);
            if (!string.IsNullOrEmpty(note))
            {
                using (new EditorGUI.IndentLevelScope())
                    EditorGUILayout.LabelField(note, EditorStyles.wordWrappedMiniLabel);
            }
            return result;
        }
    }
}
