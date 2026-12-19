using System;

namespace CustomSong
{
    internal static unsafe class LayerText
    {
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr> _direct;
        private static bool _missing;

        private static bool ResolveDirect()
        {
            if (_direct != null) return true;
            if (_missing) return false;

            IntPtr code = MethodResolver.ByRuntime("TextSource", "Direct",
                                                   "Lowiro.LayerCanvas.Runtime.dll", "Lowiro.LayerCanvas");
            if (code == IntPtr.Zero)
            {
                _missing = true;
                ModLog.Warn("layer text: TextSource.Direct was not found; text cannot be written");
                return false;
            }

            _direct = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)code;
            return _direct != null;
        }

        internal static bool Set(IntPtr node, string value)
        {
            if (!Memory.LooksLikeObject(node)) return false;
            if (!ResolveDirect()) return false;

            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(node);
                IntPtr setter = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(
                        klass, "SetTextSourceExplicit", 1);
                if (setter == IntPtr.Zero) return false;
                IntPtr text = Il2CppInterop.Runtime.IL2CPP.ManagedStringToIl2Cpp(value ?? "");
                byte* source = stackalloc byte[32];
                new Span<byte>(source, 32).Clear();
                _direct((IntPtr)source, text);
                IntPtr* args = stackalloc IntPtr[1];
                args[0] = (IntPtr)source;
                IntPtr raised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(setter, node, (void**)args, ref raised);
                return raised == IntPtr.Zero;
            }
            catch (Exception e)
            {
                ModLog.Warn("layer text: the text node could not be written: " + ModLog.Describe(e));
                return false;
            }
        }

        internal static bool SetFont(IntPtr node, IntPtr family)
        {
            if (!Memory.LooksLikeObject(node) || !Memory.LooksLikeObject(family)) return false;

            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(node);
                IntPtr setter = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(
                        klass, "set_Font", 1);
                if (setter == IntPtr.Zero) return false;
                IntPtr* args = stackalloc IntPtr[1];
                args[0] = family;
                IntPtr raised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(setter, node, (void**)args, ref raised);
                return raised == IntPtr.Zero;
            }
            catch (Exception e)
            {
                ModLog.Warn("layer text: the text node's font could not be set: " + ModLog.Describe(e));
                return false;
            }
        }
    }
}
