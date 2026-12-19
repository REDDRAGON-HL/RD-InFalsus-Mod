extern alias UnityEngineCore;
using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using UnityEngineCore::UnityEngine;

namespace CustomSong
{
    internal static unsafe class AutoSwitchHook
    {
        private const int RvaSettingsAwake = 0x5C5B30;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void AwakeFn(IntPtr self, IntPtr methodInfo);
        private static NativeHook<AwakeFn> _awake;
        private static AwakeFn _awakeTramp;
        private static bool _asked;

        internal static void Install()
        {
            if (_asked) return;
            _asked = true;

            MethodInfo awake = HarmonyHooks.Target("UiSettingGameplayPanel", "Awake",
                                                   "ifapp.Game.UI.Settings");
            bool ok = awake != null && HarmonyHooks.Patch(awake, null,
                HarmonyHooks.Handler(typeof(AutoSwitchHook), nameof(AfterAwake)));

            MethodInfo update = HarmonyHooks.Target("UiSettingGameplayPanel", "Update",
                                                    "ifapp.Game.UI.Settings");
            bool ticked = update != null && HarmonyHooks.Patch(update, null,
                HarmonyHooks.Handler(typeof(AutoSwitchHook), nameof(AfterUpdate)));

            MethodInfo layerEnable = HarmonyHooks.Target("UiSettingsLayer", "OnEnable",
                                                         "ifapp.Game.UI.Settings");
            bool layer = layerEnable != null && HarmonyHooks.Patch(layerEnable, null,
                HarmonyHooks.Handler(typeof(AutoSwitchHook), nameof(AfterLayer)));

            MethodInfo layerWake = HarmonyHooks.Target("UiSettingsLayer", "Awake",
                                                       "ifapp.Game.UI.Settings");
            bool layerAwake = layerWake != null && HarmonyHooks.Patch(layerWake, null,
                HarmonyHooks.Handler(typeof(AutoSwitchHook), nameof(AfterLayer)));

            MethodInfo newLayerWake = HarmonyHooks.Target("LayerCanvasSettingsLayer", "Awake",
                                                          "ifapp.Game.UI.LayerCanvas");
            bool newWake = newLayerWake != null && HarmonyHooks.Patch(newLayerWake, null,
                HarmonyHooks.Handler(typeof(AutoSwitchHook), nameof(AfterNewLayer)));

            MethodInfo newLayerOff = HarmonyHooks.Target("LayerCanvasSettingsLayer", "OnDisable",
                                                         "ifapp.Game.UI.LayerCanvas");
            bool newOff = newLayerOff != null && HarmonyHooks.Patch(newLayerOff, null,
                HarmonyHooks.Handler(typeof(AutoSwitchHook), nameof(AfterNewLayerOff)));

            MethodInfo newPanelUpdate = HarmonyHooks.Target("LayerCanvasSettingsGameplayPanel", "Update",
                                                         "ifapp.Game.UI.LayerCanvas");
            bool newPanelWakeOk = newPanelUpdate != null && HarmonyHooks.Patch(newPanelUpdate, null,
                HarmonyHooks.Handler(typeof(AutoSwitchHook), nameof(AfterNewPanel)));

            AutoSwitchRow.Install();
        }

        private static void AfterNewLayer(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase __instance)
        {
            AutoSwitch.NoteLayerOpen(true);
        }

        private static void AfterNewPanel(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase __instance)
        {
            IntPtr panel = HarmonyHooks.Pointer(__instance);
            AutoSwitch.Attach(panel);
            if (!Memory.LooksLikeObject(panel)) return;
            AutoSwitchRow.Attach(panel);
            AutoSwitchRow.Poll();
            if (_saidPanel) return;
            _saidPanel = true;

            try
            {
                foreach (string name in new[]
                         {
                             "listView", "listViewScrollBar", "arrowSelectorPrefab", "segmentedSelectorPrefab",
                             "resultDefaultButtonPrefab", "blankLayerGroupPrefab", "sliderPrefab",
                             "_xwA", "_XwA", "_VwA", "_wwA", "_WwA"
                         })
                {
                    int at = FieldResolver.Lookup("LayerCanvasSettingsGameplayPanel", name);
                    IntPtr value = at >= 0 ? Memory.Ptr(panel + at) : IntPtr.Zero;
                }

                DumpChildren(new Component(panel).gameObject.transform, 0);
            }
            catch (Exception e)
            {
                ModLog.Warn("AUTO panel: the hierarchy could not be read: " + ModLog.Describe(e));
            }
        }

        private static bool _saidPanel;
        private static int _dumpLines;

        private static void DumpChildren(Transform at, int depth)
        {
            if (at == null || depth > 3 || _dumpLines >= 80) return;

            try
            {
                int children = at.childCount;
                for (int i = 0; i < children; i++)
                {
                    if (_dumpLines >= 80) return;
                    Transform child = at.GetChild(i);
                    if (child == null) continue;
                    GameObject go = child.gameObject;
                    if (go == null) continue;
                    string parts = "";
                    Component[] list = go.GetComponents<Component>();
                    if (list != null)
                        foreach (Component part in list)
                            if (part != null && part.Pointer != IntPtr.Zero)
                                parts += Memory.ClassName(part.Pointer) + ",";
                    _dumpLines++;
                    DumpChildren(child, depth + 1);
                }
            }
            catch (Exception)
            {
            }
        }

        private static void AfterNewLayerOff(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase __instance)
        {
            AutoSwitch.NoteLayerOpen(false);
        }

        private static void AfterLayer(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase __instance)
        {
            IntPtr self = HarmonyHooks.Pointer(__instance);

            try
            {
                int panelField = FieldResolver.Lookup("UiSettingsLayer", "gameplayPanel");
                IntPtr panel = panelField >= 0 ? Memory.Ptr(self + panelField) : IntPtr.Zero;
                if (Memory.LooksLikeObject(panel))
                {
                    AutoSwitch.Attach(panel);
                    AutoRow.Attach(panel);
                }
            }
            catch (Exception e)
            {
                ModLog.Warn("AUTO switch: the settings layer could not be taken: " + ModLog.Describe(e));
            }
        }

        private static void AfterUpdate(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase __instance)
        {
            IntPtr self = HarmonyHooks.Pointer(__instance);
            if (_updateSeen) return;
            _updateSeen = true;

            try
            {
                AutoSwitch.Attach(self);
                AutoRow.Attach(self);
            }
            catch (Exception e)
            {
                ModLog.Warn("AUTO switch: the settings page update failed: " + ModLog.Describe(e));
            }
        }

        private static bool _updateSeen;
        private static int _scanFrames;
        private static bool _saidScan;

        internal static void Poll()
        {
            if (++_scanFrames % 120 != 0) return;
            if (AutoSwitch.PanelKnown) return;

            try
            {
                IntPtr klass = FieldResolver.ClassPointer("UiSettingGameplayPanel");
                if (klass == IntPtr.Zero)
                    klass = Il2CppInterop.Runtime.IL2CPP.GetIl2CppClass(
                        "Game.dll", "ifapp.Game.UI.Settings", "UiSettingGameplayPanel");
                if (klass == IntPtr.Zero) return;

                IntPtr type = Il2CppInterop.Runtime.IL2CPP.il2cpp_type_get_object(
                    Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_type(klass));
                if (type == IntPtr.Zero) return;

                IntPtr find = MethodResolver.MethodInfoByRuntime(
                    "Resources", "FindObjectsOfTypeAll", "UnityEngine.CoreModule.dll", "UnityEngine", 1);
                if (find == IntPtr.Zero)
                {
                    if (!_saidScan)
                    {
                        _saidScan = true;
                        ModLog.Warn("AUTO switch: Resources.FindObjectsOfTypeAll was not found; " +
                                    "the settings page can only be found by its hooks");
                    }
                    return;
                }

                IntPtr array = Invoke(find, IntPtr.Zero, type);
                if (!Memory.LooksLikeObject(array)) return;
                int count = Memory.I32(array + Offsets.Runtime.ArrayLength);
                if (count <= 0 || count > 4096) return;

                for (int i = 0; i < count; i++)
                {
                    IntPtr page = Memory.Ptr(array + Offsets.Runtime.ArrayDataOffset + i * IntPtr.Size);
                    if (!Memory.LooksLikeObject(page)) continue;
                    if (Memory.ClassName(page) != "UiSettingGameplayPanel") continue;
                    AutoSwitch.Attach(page);
                    AutoRow.Attach(page);
                    break;
                }
            }
            catch (Exception e)
            {
                if (!_saidScan)
                {
                    _saidScan = true;
                    ModLog.Warn("AUTO switch: the settings page scan failed: " + ModLog.Describe(e));
                }
            }
        }

        private static IntPtr Invoke(IntPtr method, IntPtr instance, IntPtr argument)
        {
            if (method == IntPtr.Zero) return IntPtr.Zero;
            IntPtr* args = stackalloc IntPtr[1];
            args[0] = argument;
            IntPtr raised = IntPtr.Zero;
            IntPtr result = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                method, instance, (void**)args, ref raised);
            return raised == IntPtr.Zero ? result : IntPtr.Zero;
        }

        private static void AfterAwake(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase __instance)
        {
            IntPtr self = HarmonyHooks.Pointer(__instance);

            try
            {
                AutoSwitch.Attach(self);
                AutoRow.Attach(self);
            }
            catch (Exception e)
            {
                ModLog.Warn("AUTO switch: the settings page could not be taken: " + ModLog.Describe(e));
            }
        }

        internal static void Detach()
        {
            _awake?.Detach();
            _awake = null;
            _awakeTramp = null;
            _asked = false;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void AwakeDetour(IntPtr self, IntPtr methodInfo)
        {
            _awakeTramp(self, methodInfo);

            try
            {
                AutoSwitch.Attach(self);
                AutoRow.Attach(self);
            }
            catch (Exception e)
            {
                ModLog.Warn("AUTO switch: the settings page could not be taken: " + ModLog.Describe(e));
            }
        }
    }
}
