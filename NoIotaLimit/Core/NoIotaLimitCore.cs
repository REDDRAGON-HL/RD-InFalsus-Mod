using System;
using System.Runtime.CompilerServices;
using System.Reflection;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;

namespace InFalsusNoIotaLimit
{
    internal static class NoIotaLimitCore
    {
        internal static Action<string> Info;
        internal static Action<string> Warn;
        internal static Action<string> Error;

        private static IntPtr _iotaFieldPtr;
        private static IntPtr _arcadeFieldPtr;
        private static bool _loggedError;
        private static bool _resolveWarned;

        internal static void SetCap()
        {
            SetField(ref _iotaFieldPtr,
                "IotaInventory",
                "ifapp.Game.Data.IotaInventory", "Il2Cppifapp.Game.Data.IotaInventory",
                "MaxTotalIotaCount", "NativeFieldInfoPtr_MaxTotalIotaCount");

            SetField(ref _arcadeFieldPtr,
                "ArcadeModeSaveStateV2",
                "ifapp.Game.Data.ArcadeModeSaveStateV2", "Il2Cppifapp.Game.Data.ArcadeModeSaveStateV2",
                "MaxNumArcadeCurrency", "NativeFieldInfoPtr_MaxNumArcadeCurrency");
        }

        /// <summary>
        /// Raises one static UInt16 field to the UInt16 max. Runs every frame: whatever the game
        /// resets the field to is raised again. The getter/setter here are the same
        /// `il2cpp_field_static_*` pair the interop's own `get_/set_` accessors call.
        /// </summary>
        private static void SetField(ref IntPtr fieldPtr, string simpleType, string bepType, string melonType,
                                     string field, string nativeField)
        {
            try
            {
                if (fieldPtr == IntPtr.Zero)
                    ResolveField(ref fieldPtr, simpleType, bepType, melonType, field, nativeField);
                if (fieldPtr == IntPtr.Zero) return;

                unsafe
                {
                    ushort current;
                    IL2CPP.il2cpp_field_static_get_value(fieldPtr, &current);
                    if (current == ushort.MaxValue) return;

                    ushort cap = ushort.MaxValue;
                    IL2CPP.il2cpp_field_static_set_value(fieldPtr, &cap);
                    Info?.Invoke($"{simpleType}.{field} {current} -> {cap}");
                }
            }
            catch (Exception e)
            {
                if (_loggedError) return;
                _loggedError = true;
                Error?.Invoke(e.ToString());
            }
        }

        private static void ResolveField(ref IntPtr fieldPtr, string simpleType, string bepType, string melonType,
                                         string field, string nativeField)
        {
            Type type = FindType(simpleType, bepType, melonType);
            if (type == null) return;

            FieldInfo native = type.GetField(nativeField,
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (native != null)
            {
                IntPtr info = (IntPtr)native.GetValue(null);
                if (info != IntPtr.Zero)
                {
                    fieldPtr = info;
                    Info?.Invoke($"resolved {simpleType}.{field}");
                    return;
                }
            }

            IntPtr cls = Il2CppClassPointerStore.GetNativeClassPointer(type);
            if (cls != IntPtr.Zero)
            {
                fieldPtr = IL2CPP.GetIl2CppField(cls, field);
                if (fieldPtr != IntPtr.Zero) return;
            }

            if (!_resolveWarned)
            {
                _resolveWarned = true;
                Warn?.Invoke($"could not resolve {simpleType}.{field}");
            }
        }

        private static Type FindType(string simpleName, string bepName, string melonName)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    Type type = asm.GetType(bepName, false) ?? asm.GetType(melonName, false);
                    if (type != null) return type;
                }
                catch (Exception)
                {
                }
            }

            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try { types = asm.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types; }

                foreach (Type type in types)
                    if (type != null && type.Name == simpleName) return type;
            }

            return null;
        }

        /// <summary>
        /// The hub (particle inventory) page still compares the total against the hard-coded 9999
        /// in two places — `cmp r14d, 0x270F` in `HubScene._bj` — for the count label and for
        /// greying out the inventory entries. Both become 65535 along with the field.
        ///
        /// `il2cpp` is its own executable section, so every executable section is scanned.
        /// </summary>
        internal static unsafe void PatchUiCapCode()
        {
            try
            {
                byte* image = (byte*)GetModuleHandleW("GameAssembly.dll");
                if (image == null || *(ushort*)image != 0x5A4D)
                {
                    Warn?.Invoke("GameAssembly.dll not loaded; UI cap not patched");
                    return;
                }

                byte* pe = image + *(int*)(image + 0x3C);
                if (*(uint*)pe != 0x00004550)
                {
                    Warn?.Invoke("GameAssembly.dll is not a PE image; UI cap not patched");
                    return;
                }

                byte[] pattern = { 0x41, 0x81, 0xFE, 0x0F, 0x27, 0x00, 0x00 };        // cmp r14d, 9999
                byte[] replacement = { 0x41, 0x81, 0xFE, 0xFF, 0xFF, 0x00, 0x00 };    // cmp r14d, 65535

                int patched = 0;
                int sections = *(ushort*)(pe + 6);
                byte* section = pe + 24 + *(ushort*)(pe + 20);
                for (int s = 0; s < sections; s++, section += 40)
                {
                    if ((*(uint*)(section + 36) & 0x20000000) == 0) continue;   // not executable

                    byte* start = image + *(uint*)(section + 12);
                    uint size = *(uint*)(section + 8);
                    if (size == 0 || start == null) continue;

                    byte* end = start + size;
                    for (byte* at = start; at + pattern.Length <= end; at++)
                    {
                        bool match = true;
                        for (int j = 0; j < pattern.Length; j++)
                            if (at[j] != pattern[j]) { match = false; break; }
                        if (!match) continue;

                        if (!Swap(at, pattern.Length, replacement)) continue;
                        patched++;
                    }
                }

                Info?.Invoke($"UI cap patch: {patched} site(s)");
                if (patched != 2)
                    Warn?.Invoke($"expected 2 UI cap compare site(s), patched {patched}");
            }
            catch (Exception e)
            {
                Error?.Invoke(e.ToString());
            }
        }

        private static unsafe bool Swap(byte* at, int length, byte[] replacement)
        {
            if (!VirtualProtect((IntPtr)at, (UIntPtr)length, PageExecuteReadWrite, out uint previous))
                return false;

            for (int j = 0; j < length; j++) at[j] = replacement[j];
            VirtualProtect((IntPtr)at, (UIntPtr)length, previous, out uint _);

            for (int j = 0; j < length; j++)
                if (at[j] != replacement[j]) return false;

            return true;
        }

        private const uint PageExecuteReadWrite = 0x40;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = false)]
        private static extern IntPtr GetModuleHandleW(string moduleName);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool VirtualProtect(IntPtr address, UIntPtr size, uint protect,
                                                  out uint previous);
    }
}
