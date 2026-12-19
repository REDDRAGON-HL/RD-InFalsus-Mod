using System;
using System.Reflection;
using Il2CppInterop.Runtime.InteropTypes;

namespace CustomSong
{
    internal static unsafe class HelpRow
    {
        private const int RvaAddRow = 0x677510;
        internal const int TextSize = 0x50;
        private const int ClosureBody = 0x10;
        private const int TextString = 0x10;
        private const int MainBodyText = 0x30;
        private const int SubBodyText = 0x38;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void> _addRow;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr> _createText;
        private static bool _asked;
        internal static bool Ready => _addRow != null && _createText != null;

        internal static IntPtr Add(IntPtr container, string title, string body)
        {
            if (!Resolve()) return IntPtr.Zero;
            byte* titleBlock = stackalloc byte[TextSize];
            byte* bodyBlock = stackalloc byte[TextSize];
            new Span<byte>(titleBlock, TextSize).Clear();
            new Span<byte>(bodyBlock, TextSize).Clear();
            IntPtr bodyText = Il2CppInterop.Runtime.IL2CPP.ManagedStringToIl2Cpp(body ?? "");
            _createText((IntPtr)titleBlock, Il2CppInterop.Runtime.IL2CPP.ManagedStringToIl2Cpp(title ?? ""));
            _createText((IntPtr)bodyBlock, bodyText);
            _addRow(container, (IntPtr)titleBlock, (IntPtr)bodyBlock, IntPtr.Zero);
            return bodyText;
        }

        internal static bool Pressed(IntPtr closure, IntPtr bodyText)
        {
            if (closure == IntPtr.Zero || bodyText == IntPtr.Zero) return false;
            return Memory.Ptr(closure + ClosureBody + TextString) == bodyText;
        }

        internal static void Reword(string question)
        {
            IntPtr modal = Modal();
            if (!Memory.LooksLikeObject(modal)) return;
            int mainAt = FieldResolver.Lookup("LayerCanvasModal", "mainBodyText");
            if (mainAt < 0) mainAt = MainBodyText;
            int subAt = FieldResolver.Lookup("LayerCanvasModal", "subBodyText");
            if (subAt < 0) subAt = SubBodyText;
            IntPtr main = Memory.Ptr(modal + mainAt);
            IntPtr sub = Memory.Ptr(modal + subAt);
            bool one = LayerText.Set(main, question);
            bool two = LayerText.Set(sub, question);
            if (!one && !two)
                ModLog.Warn("help rows: the box's text nodes could not be written; the game's own words stay");
        }

        internal static void Hide(IntPtr menu)
        {
            if (!Memory.LooksLikeObject(menu)) return;

            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(menu);
                IntPtr getGameObject = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(
                        klass, "get_gameObject", 0);
                if (getGameObject == IntPtr.Zero) return;
                IntPtr raised = IntPtr.Zero;
                IntPtr layer = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                    getGameObject, menu, null, ref raised);
                if (raised != IntPtr.Zero || !Memory.LooksLikeObject(layer)) return;
                IntPtr layerClass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(layer);
                IntPtr setActive = layerClass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(
                        layerClass, "SetActive", 1);
                if (setActive == IntPtr.Zero) return;
                bool off = false;
                IntPtr* args = stackalloc IntPtr[1];
                args[0] = (IntPtr)(&off);
                raised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(setActive, layer, (void**)args, ref raised);
            }
            catch (Exception e)
            {
                ModLog.Warn("help rows: the help menu's layer could not be hidden: " +
                            ModLog.Describe(e));
            }
        }

        private static IntPtr Modal()
        {
            try
            {
                IntPtr scene = Il2CppInterop.Runtime.IL2CPP.GetIl2CppClass(
                    "Game.dll", "ifapp.Game.Scenes", "CoreScene");
                if (scene != IntPtr.Zero)
                {
                    IntPtr statics = FieldResolver.Statics(scene);
                    IntPtr instance = statics == IntPtr.Zero ? IntPtr.Zero : Memory.Ptr(statics);
                    if (Memory.LooksLikeObject(instance))
                    {
                        int at = FieldResolver.Lookup("CoreScene", "LayerCanvasModal");
                        if (at < 0) at = 0x40;
                        IntPtr modal = Memory.Ptr(instance + at);
                        if (Memory.LooksLikeObject(modal)) return modal;
                    }
                }

                IntPtr getter = MethodResolver.MethodInfoByRuntime(
                    "LayerCanvasModal", "_SjA", "Game.dll", "ifapp.Game.UI.LayerCanvas", 0);
                if (getter == IntPtr.Zero) return IntPtr.Zero;
                IntPtr raised = IntPtr.Zero;
                IntPtr current = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                    getter, IntPtr.Zero, null, ref raised);
                return raised == IntPtr.Zero && Memory.LooksLikeObject(current) ? current : IntPtr.Zero;
            }
            catch (Exception)
            {
                return IntPtr.Zero;
            }
        }

        private static bool Resolve()
        {
            if (_asked) return Ready;
            _asked = true;
            IntPtr add = MethodResolver.ByName("TutorialReplayContainer", "_tH");
            if (add == IntPtr.Zero)
                add = MethodResolver.ByRuntime("TutorialReplayContainer", "_tH", "Game.dll",
                                               "ifapp.Game.Scenes");
            if (add == IntPtr.Zero && GameAssembly.Base != IntPtr.Zero)
                add = GameAssembly.Base + RvaAddRow;

            _createText = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)
                MethodResolver.ByRuntime("TextParameters", "CreateDirectString", "Str", "Str");

            if (add == IntPtr.Zero || _createText == null)
            {
                ModLog.Warn("help rows: the menu's row entry or the game's string builder was not " +
                            "found; the rows cannot be added");
                return false;
            }

            _addRow = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)add;
            return true;
        }
    }
}
