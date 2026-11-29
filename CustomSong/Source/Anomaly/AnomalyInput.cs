using System;

namespace CustomSong
{
    internal static class AnomalyInput
    {
        private const int InstanceFallback = 0x10;
        private const int StateFallback = 0x50;
        private const int Bytes = 32;
        private static bool _resolved;
        private static bool _failed;
        private static IntPtr _klass;
        private static int _instanceOffset = -1;
        private static int _stateOffset = -1;
        private static readonly byte[] Previous = new byte[Bytes];
        private static bool _hasPrevious;

        internal static void Snapshot()
        {
            Read(Previous);
            _hasPrevious = true;
        }

        internal static bool AnyNewKey()
        {
            if (!Resolve()) return false;
            var current = new byte[Bytes];
            if (!Read(current))
            {
                _hasPrevious = false;
                return false;
            }

            if (!_hasPrevious)
            {
                Buffer.BlockCopy(current, 0, Previous, 0, Bytes);
                _hasPrevious = true;
                return false;
            }

            bool pressed = false;
            for (int i = 0; i < Bytes; i++)
            {
                if ((current[i] & ~Previous[i]) != 0) pressed = true;
            }

            Buffer.BlockCopy(current, 0, Previous, 0, Bytes);
            return pressed;
        }

        private static bool Read(byte[] into)
        {
            if (!Resolve()) return false;

            try
            {
                IntPtr statics = FieldResolver.Statics(_klass);
                if (statics == IntPtr.Zero) return false;
                IntPtr instance = Memory.Ptr(statics + _instanceOffset);
                if (!Memory.LooksLikeObject(instance)) return false;

                for (int i = 0; i < Bytes; i++)
                    into[i] = Memory.U8(instance + _stateOffset + i);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool Resolve()
        {
            if (_resolved) return !_failed;
            _resolved = true;
            _klass = MethodResolver.ClassByFullName("ifapp.Game.Input", "InputManager");
            if (_klass == IntPtr.Zero)
                _klass = Il2CppInterop.Runtime.IL2CPP.GetIl2CppClass(
                    "Game.Input.dll", "ifapp.Game.Input", "InputManager");
            if (_klass == IntPtr.Zero)
            {
                _failed = true;
                return false;
            }

            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_class_init(_klass);
            _instanceOffset = Offset(_klass, "Instance", InstanceFallback);
            _stateOffset = Offset(_klass, "currentKeyboardState", StateFallback);

            if (_instanceOffset < 0 || _stateOffset < 0)
            {
                _failed = true;
                ModLog.Warn("anomaly: the game's keyboard state could not be found; the unlock " +
                            "animation cannot be skipped");
                return false;
            }

            return true;
        }

        private static int Offset(IntPtr klass, string name, int fallback)
        {
            try
            {
                IntPtr field = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_field_from_name(klass, name);
                if (field == IntPtr.Zero) return fallback;
                return (int)Il2CppInterop.Runtime.IL2CPP.il2cpp_field_get_offset(field);
            }
            catch (Exception)
            {
                return fallback;
            }
        }
    }
}
