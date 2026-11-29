using System;

namespace CustomSong
{
    internal static class DataAccessField
    {
        private const int StaticField = 0x10;

        internal static IntPtr Read(IntPtr access, string typeName)
        {
            if (!Memory.LooksLikeObject(access)) return IntPtr.Zero;

            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(access);
                if (klass == IntPtr.Zero) return IntPtr.Zero;
                IntPtr iter = IntPtr.Zero;
                IntPtr field;
                while ((field = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_fields(klass, ref iter)) != IntPtr.Zero)
                {
                    if ((Il2CppInterop.Runtime.IL2CPP.il2cpp_field_get_flags(field) & StaticField) != 0) continue;
                    IntPtr type = Il2CppInterop.Runtime.IL2CPP.il2cpp_field_get_type(field);
                    if (type == IntPtr.Zero) continue;
                    IntPtr fieldClass = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_from_type(type);
                    if (fieldClass == IntPtr.Zero) continue;
                    string name = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_name_(fieldClass);
                    if (name != typeName) continue;
                    int offset = (int)Il2CppInterop.Runtime.IL2CPP.il2cpp_field_get_offset(field);
                    IntPtr value = Memory.Ptr(access + offset);
                    if (Memory.LooksLikeObject(value)) return value;
                }
            }
            catch (Exception e)
            {
                ModLog.Warn($"anomaly: DataAccess.{typeName} could not be read: " + ModLog.Describe(e));
            }

            return IntPtr.Zero;
        }
    }
}
