using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEditor;

namespace Ivaj.ClassicEditor.Patches
{
    // Unity 2022's 19px dock tab rows on Unity 6 (24px). DockArea.kTabHeight is a const, so the compiler
    // copied 24 straight into every method that uses it; this rewrites exactly those constants to 19 with Harmony.
    // Only compiled when Harmony is available (this assembly's define constraint, set by the VRChat SDK package that
    // ships it). Each method is patched only if it contains exactly the expected number of 24s, otherwise it is left
    // untouched -- so a Unity version with different code is never patched blindly.
    internal static class TabSizesPatch
    {
        private const string HarmonyId = "Ivaj.ClassicEditor.TabSizes";
        private const float Unity6TabHeight = 24f;
        private const float Unity2022TabHeight = 19f;

        // Method -> expected (float, int) kTabHeight constants, from the Unity 6000.0 C# reference source
        private static readonly (string type, string method, Type[] parameters, int floats, int ints)[] Targets =
        {
            ("UnityEditor.DockArea", "DragOver", null, 1, 0),
            ("UnityEditor.DockArea", "OldOnGUI", Type.EmptyTypes, 2, 0),
            ("UnityEditor.DockArea", "GetTabAtMousePos", new[] { typeof(UnityEngine.GUIStyle), typeof(UnityEngine.Vector2) }, 1, 0),
            ("UnityEditor.DockArea", "GetBorderSizeInternal", Type.EmptyTypes, 0, 1),
            ("UnityEditor.MaximizedHostView", "OldOnGUI", Type.EmptyTypes, 1, 0),
            ("UnityEditor.MaximizedHostView", "GetBorderSize", Type.EmptyTypes, 0, 1),
            ("UnityEditor.PaneDragTab", "OldOnGUI", Type.EmptyTypes, 1, 0),
        };

        private static Harmony harmony;
        private static readonly Dictionary<MethodBase, (int floats, int ints)> expected = new Dictionary<MethodBase, (int floats, int ints)>();

        public static bool IsApplied => harmony != null && Harmony.HasAnyPatches(HarmonyId);

        // Returns how many methods were patched and a description of anything skipped
        public static string Apply(out int patched)
        {
            patched = 0;
            if (IsApplied)
            {
                patched = Targets.Length;
                return null;
            }

            harmony = new Harmony(HarmonyId);
            var skipped = new List<string>();
            MethodInfo transpiler = typeof(TabSizesPatch).GetMethod(nameof(Transpiler), BindingFlags.Static | BindingFlags.NonPublic);

            foreach (var target in Targets)
            {
                MethodBase method = FindMethod(target.type, target.method, target.parameters);
                if (method == null)
                {
                    skipped.Add($"{target.type}.{target.method} (not found)");
                    continue;
                }

                expected[method] = (target.floats, target.ints);
                try
                {
                    harmony.Patch(method, transpiler: new HarmonyMethod(transpiler));
                    if (lastPatchMatched)
                        patched++;
                    else
                        skipped.Add($"{target.type}.{target.method} (code differs from Unity 6000.0, left untouched)");
                }
                catch (Exception e)
                {
                    skipped.Add($"{target.type}.{target.method} ({e.Message})");
                }
            }

            return skipped.Count > 0 ? string.Join("\n", skipped) : null;
        }

        public static void Remove()
        {
            harmony?.UnpatchAll(HarmonyId);
            harmony = null;
        }

        private static MethodBase FindMethod(string typeName, string methodName, Type[] parameters)
        {
            Type type = typeof(Editor).Assembly.GetType(typeName);
            if (type == null)
                return null;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            return parameters != null
                ? type.GetMethod(methodName, flags, null, parameters, null)
                : type.GetMethods(flags).FirstOrDefault(m => m.Name == methodName);
        }

        private static bool lastPatchMatched;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            List<CodeInstruction> code = instructions.ToList();
            expected.TryGetValue(original, out var wanted);

            bool IsFloat24(CodeInstruction i) => i.opcode == OpCodes.Ldc_R4 && i.operand is float f && f == Unity6TabHeight;
            bool IsInt24(CodeInstruction i) => (i.opcode == OpCodes.Ldc_I4_S && Convert.ToInt32(i.operand) == 24) ||
                                               (i.opcode == OpCodes.Ldc_I4 && Convert.ToInt32(i.operand) == 24);

            // Only touch the method if it looks exactly like the one this was written against
            lastPatchMatched = code.Count(IsFloat24) == wanted.floats && code.Count(IsInt24) == wanted.ints;
            if (!lastPatchMatched)
                return code;

            foreach (CodeInstruction instruction in code)
            {
                if (IsFloat24(instruction))
                    instruction.operand = Unity2022TabHeight;
                else if (IsInt24(instruction))
                {
                    instruction.opcode = OpCodes.Ldc_I4_S;
                    instruction.operand = (sbyte)Unity2022TabHeight;
                }
            }
            return code;
        }
    }
}
