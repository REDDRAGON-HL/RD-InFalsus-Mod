using System;

namespace CustomSong
{
    internal static unsafe class AnomalySound
    {
        private const int UnlockLayer = 0;
        private static IntPtr _instance;
        private static IntPtr _unlock;
        private static string _name;
        private static bool _asked;
        private static bool _failed;

        internal static void Begin(string wavName)
        {
            if (!Resolve()) return;
            MutePreview();
            if (wavName != null) Play(wavName);
        }

        internal static void MutePreview()
        {
            if (!Resolve()) return;
            IntPtr scene = Hooks.SongSelect;
            if (!Memory.LooksLikeObject(scene)) return;
            IntPtr handle = Memory.Ptr(scene + PreviewHandleOffset());
            if (!Memory.LooksLikeObject(handle))
            {
                return;
            }

            Mute(handle);
        }

        private static int _previewOffset = int.MinValue;

        private static int PreviewHandleOffset()
        {
            if (_previewOffset == int.MinValue)
            {
                _previewOffset = FieldResolver.Lookup("SongSelectScene", "_Kq");
                if (_previewOffset < 0) _previewOffset = 0x1B8;
            }
            return _previewOffset;
        }

        private static bool Mute(IntPtr handle)
        {
            if (!Memory.LooksLikeObject(handle)) return false;

            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(_instance);
                IntPtr method = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, "_RsA", 2);
                if (method == IntPtr.Zero) return false;
                IntPtr local = handle;
                float zero = 0f;
                IntPtr* args = stackalloc IntPtr[2];
                args[0] = (IntPtr)(&local);
                args[1] = (IntPtr)(&zero);
                IntPtr raised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, _instance, (void**)args, ref raised);
                return raised == IntPtr.Zero;
            }
            catch (Exception e)
            {
                ModLog.Warn("anomaly: the sound could not be muted: " + ModLog.Describe(e));
                return false;
            }
        }

        internal static void End()
        {
            if (_unlock != IntPtr.Zero)
            {
                Mute(_unlock);

                try
                {
                    IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(_unlock);
                    InvokeOn(klass, _unlock, "_FiA");
                    InvokeOn(klass, _unlock, "Dispose");
                }
                catch (Exception e)
                {
                    ModLog.Warn("anomaly: the animation's sound could not be released: " + ModLog.Describe(e));
                }
            }

            _unlock = IntPtr.Zero;
            _name = null;
        }

        private static void Play(string name, float level = 1f)
        {
            try
            {
                _name = name;
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(_instance);
                IntPtr method = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, "_FsA", 3);
                if (method == IntPtr.Zero)
                {
                    ModLog.Warn("anomaly: the audio player's play-by-name was not found");
                    return;
                }

                IntPtr text = Il2CppInterop.Runtime.IL2CPP.ManagedStringToIl2Cpp(name);
                int layer = UnlockLayer;
                float volume = level;
                IntPtr* args = stackalloc IntPtr[3];
                args[0] = text;
                args[1] = (IntPtr)(&layer);
                args[2] = (IntPtr)(&volume);
                IntPtr raised = IntPtr.Zero;
                IntPtr handle = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                    method, _instance, (void**)args, ref raised);
                if (raised != IntPtr.Zero)
                {
                    ModLog.Warn("anomaly: the unlock music could not be started: " + Raised.Text(raised));
                    return;
                }

                _unlock = handle;
            }
            catch (Exception e)
            {
                ModLog.Warn("anomaly: the unlock music could not be started: " + ModLog.Describe(e));
            }
        }

        private static void Invoke(string name, int parameters)
        {
            IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(_instance);
            InvokeOn(klass, _instance, name, parameters);
        }

        private static void InvokeOn(IntPtr klass, IntPtr instance, string name, int parameters = 0)
        {
            IntPtr method = klass == IntPtr.Zero
                ? IntPtr.Zero
                : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, name, parameters);
            if (method == IntPtr.Zero) return;
            IntPtr raised = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, instance, null, ref raised);
        }

        private static bool Resolve()
        {
            if (_asked) return !_failed;
            _asked = true;
            IntPtr klass = Il2CppInterop.Runtime.IL2CPP.GetIl2CppClass("Game.Audio.dll", "_k", "_Zg");
            if (klass == IntPtr.Zero)
            {
                _failed = true;
                ModLog.Warn("anomaly: the audio player is not in this build");
                return false;
            }

            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_class_init(klass);
            IntPtr statics = FieldResolver.Statics(klass);
            int offset = FieldResolver.Lookup("_Zg", "_wBb");
            IntPtr instance = statics == IntPtr.Zero || offset < 0
                ? IntPtr.Zero
                : Memory.Ptr(statics + offset);
            if (!Memory.LooksLikeObject(instance))
            {
                _failed = true;
                ModLog.Warn("anomaly: the audio player has no instance");
                return false;
            }

            _instance = instance;
            return true;
        }
    }
}
