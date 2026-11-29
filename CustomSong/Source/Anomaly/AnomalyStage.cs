using System;
using System.Collections.Generic;

namespace CustomSong
{
    internal static unsafe class AnomalyStage
    {
        private static int _offController = -1;
        private static int _offSpecial = -1;
        private static bool _armed;
        private static string _className;
        private static string _baseName;
        private static bool _asked;
        private static bool _failed;
        private static IntPtr _installed;
        private static IntPtr _oldController;
        private static IntPtr _root;

        private static readonly Dictionary<string, string> Classes =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["chronophobia"] = "_Be",
                ["codeleviathan"] = "_de",
                ["coldsea"] = "_Fe",
                ["enigma"] = "_ke",
                ["kiretsu"] = "_pe",
                ["kuukaku"] = "_Qe",
                ["latentduality"] = "_se",
                ["memoire"] = "_Te",
                ["phylaxron"] = "_Xe",
                ["tactom"] = "_ze",
                ["tokonagi"] = "_bE",
                ["zetta"] = "_CE",
            };

        internal static void Arm(string baseName)
        {
            _armed = false;
            _installed = IntPtr.Zero;
            _oldController = IntPtr.Zero;
            _className = null;
            _baseName = baseName;

            if (!Classes.TryGetValue(baseName, out _className))
            {
                ModLog.Warn($"anomaly: '{baseName}' has no special background class");
                return;
            }

            if (!Resolve()) return;
            IntPtr statics = FieldResolver.Statics(FieldResolver.ClassPointer("GameScene"));
            _oldController = statics == IntPtr.Zero ? IntPtr.Zero : Memory.Ptr(statics + _offController);
            _armed = true;
        }

        internal static void Tick()
        {
            if (!_armed) return;

            try
            {
                IntPtr klass = FieldResolver.ClassPointer("GameScene");
                IntPtr statics = klass == IntPtr.Zero ? IntPtr.Zero : FieldResolver.Statics(klass);
                if (statics == IntPtr.Zero) return;
                IntPtr controller = Memory.Ptr(statics + _offController);
                if (!Memory.LooksLikeObject(controller)) return;
                if (controller == _oldController) return;

                if (_installed != IntPtr.Zero && Memory.Ptr(controller + _offSpecial) == _installed)
                {
                    _armed = false;
                    return;
                }

                IntPtr feature = Build();
                if (feature == IntPtr.Zero)
                {
                    _armed = false;
                    return;
                }

                Memory.WritePtr(controller + _offSpecial, feature);
                _installed = feature;
                _armed = false;
            }
            catch (Exception e)
            {
                ModLog.Warn("anomaly: the special background could not be installed: " + ModLog.Describe(e));
                _armed = false;
            }
        }

        private static IntPtr Build()
        {
            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.GetIl2CppClass("Game.dll", "_E", _className);
                if (klass == IntPtr.Zero)
                {
                    ModLog.Warn($"anomaly: {_className} is not in this build");
                    return IntPtr.Zero;
                }

                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_class_init(klass);
                IntPtr instance = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_new(klass);
                if (instance == IntPtr.Zero) return IntPtr.Zero;

                IntPtr ctor = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(
                    klass, ".ctor", 0);
                if (ctor == IntPtr.Zero)
                {
                    ModLog.Warn($"anomaly: {_className} has no parameterless constructor");
                    return IntPtr.Zero;
                }

                IntPtr raised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(ctor, instance, null, ref raised);
                if (raised != IntPtr.Zero)
                {
                    ModLog.Warn($"anomaly: {_className} raised while being built: {Raised.Text(raised)}");
                    return IntPtr.Zero;
                }

                if (_root != IntPtr.Zero) Il2CppInterop.Runtime.IL2CPP.il2cpp_gchandle_free(_root);
                _root = Il2CppInterop.Runtime.IL2CPP.il2cpp_gchandle_new(instance, false);
                return instance;
            }
            catch (Exception e)
            {
                ModLog.Warn("anomaly: the special background could not be built: " + ModLog.Describe(e));
                return IntPtr.Zero;
            }
        }

        private static bool Resolve()
        {
            if (_asked) return !_failed;
            _asked = true;
            _offController = FieldResolver.Lookup("GameScene", "_DN");
            _offSpecial = FieldResolver.Lookup("_VD", "_wEA");

            if (_offController < 0 || _offSpecial < 0)
            {
                _failed = true;
                ModLog.Warn($"anomaly: the play's fields were not resolved " +
                            $"(controller=0x{_offController:X}, special=0x{_offSpecial:X})");
                return false;
            }

            return true;
        }
    }
}
