using System;
using System.Reflection;
using Il2CppInterop.Runtime.InteropTypes;

namespace CustomSong
{
    internal static unsafe class HelpRow
    {
        private const int RvaAddRow = 0x6F4EB0;
        internal const int TextSize = 0x50;
        private const int ClosureBody = 0x10;
        private const int TextString = 0x10;
        private const int TitleBlock = 0x128;
        private const int BodyBlock = 0x178;
        private const int HeadingText = 0xB8;
        private const int SecondText = 0xC0;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void> _addRow;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr> _createText;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, void> _setText;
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
            byte* words = stackalloc byte[TextSize];
            new Span<byte>(words, TextSize).Clear();
            _createText((IntPtr)words, Il2CppInterop.Runtime.IL2CPP.ManagedStringToIl2Cpp(question));
            Buffer.MemoryCopy(words, (void*)(modal + TitleBlock), TextSize, TextSize);
            Buffer.MemoryCopy(words, (void*)(modal + BodyBlock), TextSize, TextSize);
            if (_setText == null) return;
            IntPtr heading = Memory.Ptr(modal + HeadingText);
            if (Memory.LooksLikeObject(heading)) _setText(heading, (IntPtr)words, 0);
            IntPtr second = Memory.Ptr(modal + SecondText);
            if (Memory.LooksLikeObject(second)) _setText(second, (IntPtr)words, 0);
        }

        private static IntPtr Modal()
        {
            IntPtr klass = FieldResolver.ClassPointer("UiModal");
            if (klass == IntPtr.Zero) return IntPtr.Zero;
            IntPtr statics = FieldResolver.Statics(klass);
            if (statics == IntPtr.Zero) return IntPtr.Zero;
            return Memory.Ptr(statics);
        }

        private static bool Resolve()
        {
            if (_asked) return Ready;
            _asked = true;
            IntPtr add = MethodResolver.ByName("TutorialReplayContainer", "_VJ");
            if (add == IntPtr.Zero)
                add = MethodResolver.ByRuntime("TutorialReplayContainer", "_VJ", "Game.dll",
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
            IntPtr setter = TextSetter();
            if (setter != IntPtr.Zero)
                _setText = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, void>)*(IntPtr*)setter;
            else
            {
                    ModLog.Warn("help rows: the box keeps the game's own words");
            }

            return true;
        }

        private static IntPtr TextSetter()
        {
            IntPtr klass = Il2CppInterop.Runtime.IL2CPP.GetIl2CppClass("FastText.dll", "FastText", "FastText");
            if (klass == IntPtr.Zero) return IntPtr.Zero;

            try
            {
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_class_init(klass);
                IntPtr iter = IntPtr.Zero;
                IntPtr method;
                while ((method = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_methods(klass, ref iter)) != IntPtr.Zero)
                {
                    if (Il2CppInterop.Runtime.IL2CPP.il2cpp_method_get_name_(method) != "SetText") continue;
                    if ((int)Il2CppInterop.Runtime.IL2CPP.il2cpp_method_get_param_count(method) != 2) continue;
                    IntPtr type = Il2CppInterop.Runtime.IL2CPP.il2cpp_method_get_param(method, 0);
                    if (type == IntPtr.Zero) continue;
                    IntPtr typeClass = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_from_type(type);
                    if (typeClass == IntPtr.Zero) continue;
                    if (Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_name_(typeClass) != "TextParameters") continue;
                    return method;
                }
            }
            catch (Exception e)
            {
                ModLog.Warn("help rows: the text setter could not be walked: " + ModLog.Describe(e));
            }

            return IntPtr.Zero;
        }
    }
}
