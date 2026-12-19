using System;

namespace CustomSong
{
    internal static unsafe class AnomalyStart
    {
        private static int PlayButton = -1;
        private static int MainButton = -1;
        private static readonly string[] ClickFields = { "_qtb", "_Qtb", "_rtb", "_Rtb", "_stb" };

        internal static void Play(IntPtr scene, ushort songId, byte flag)
        {
            try
            {
                if (!Memory.LooksLikeObject(scene))
                {
                    ModLog.Warn("anomaly: the song-select page is gone; nothing was started");
                    return;
                }

                Anomaly.SilenceGameAudio(600);
                if (!Select(scene, songId, flag)) return;
                Anomaly.SilencePreview(2000);
                AnomalySound.MutePreview();
                if (!Click(scene)) return;
            }
            catch (Exception e)
            {
                ModLog.Warn("anomaly: the chart could not be started: " + ModLog.Describe(e));
            }
        }

        internal static bool Select(IntPtr scene, ushort songId, byte flag)
        {
            IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(scene);
            if (klass == IntPtr.Zero) return false;
            IntPtr on = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, "_Um", 1);
            IntPtr pn = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, "_vm", 1);
            if (on == IntPtr.Zero || pn == IntPtr.Zero)
            {
                ModLog.Warn("anomaly: the page's song/difficulty setters were not found in this build");
                return false;
            }

            IntPtr raised = IntPtr.Zero;
            int id = songId;
            IntPtr* args = stackalloc IntPtr[1];
            args[0] = (IntPtr)(&id);
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(on, scene, (void**)args, ref raised);
            if (raised != IntPtr.Zero)
            {
                ModLog.Warn("anomaly: the song could not be selected: " + Raised.Text(raised));
                return false;
            }

            int difficulty = flag;
            args[0] = (IntPtr)(&difficulty);
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(pn, scene, (void**)args, ref raised);
            if (raised != IntPtr.Zero)
            {
                ModLog.Warn("anomaly: the difficulty could not be selected: " + Raised.Text(raised));
                return false;
            }

            return true;
        }

        private static bool Click(IntPtr scene)
        {
            if (PlayButton < 0) PlayButton = FieldResolver.Lookup("SongSelectScene", "songSelectPlayButton");
            if (PlayButton < 0) PlayButton = 0xC8;
            IntPtr action = Memory.Ptr(scene + PlayButton);
            if (!Memory.LooksLikeObject(action))
            {
                ModLog.Warn("anomaly: the play button is not on the page");
                return false;
            }

            if (MainButton < 0) MainButton = FieldResolver.Lookup("MainActionButton", "button");
            if (MainButton < 0) MainButton = 0x20;
            IntPtr button = Memory.Ptr(action + MainButton);
            if (!Memory.LooksLikeObject(button))
            {
                ModLog.Warn("anomaly: the play button has no UIButton inside it");
                return false;
            }

            try
            {
                IntPtr uiClass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(button);
                IntPtr press = uiClass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(uiClass, "_bgb", 1);
                IntPtr release = uiClass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(uiClass, "_Ggb", 0);
                if (press != IntPtr.Zero)
                {
                    byte* hit = stackalloc byte[0x100];
                    new Span<byte>(hit, 0x100).Clear();
                    Memory.WriteI32(button + 0x74, 4);
                    Memory.WriteI32(button + 0x70, 1);
                    IntPtr* args = stackalloc IntPtr[1];
                    args[0] = (IntPtr)hit;
                    IntPtr raised = IntPtr.Zero;
                    Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(press, button, (void**)args, ref raised);
                    if (raised != IntPtr.Zero)
                        ModLog.Warn("anomaly: UIButton._bgb raised: " + Raised.Text(raised));

                    if (release != IntPtr.Zero)
                    {
                        IntPtr raised2 = IntPtr.Zero;
                        Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(release, button, null, ref raised2);
                        if (raised2 != IntPtr.Zero)
                            ModLog.Warn("anomaly: UIButton._Ggb raised: " + Raised.Text(raised2));
                    }

                    return true;
                }
            }
            catch (Exception e)
            {
                ModLog.Warn("anomaly: the play button's click dispatch could not be called: " + ModLog.Describe(e));
            }

            for (int i = 0; i < ClickFields.Length; i++)
            {
                int offset = FieldResolver.Lookup("UIButton", ClickFields[i]);
                if (offset < 0) continue;
                IntPtr callback = Memory.Ptr(button + offset);
                if (!Memory.LooksLikeObject(callback)) continue;

                if (Raise(callback, button))
                {
                    return true;
                }
            }

            ModLog.Warn("anomaly: the play button has no usable click callback");
            return false;
        }

        private static bool Raise(IntPtr callback, IntPtr button)
        {
            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(callback);
                IntPtr invoke1 = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, "Invoke", 1);
                IntPtr invoke2 = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, "Invoke", 2);
                if (invoke1 == IntPtr.Zero && invoke2 == IntPtr.Zero) return false;
                byte* hit = stackalloc byte[0x80];
                new Span<byte>(hit, 0x80).Clear();
                IntPtr* args = stackalloc IntPtr[2];
                args[0] = button;
                args[1] = (IntPtr)hit;
                IntPtr raised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                    invoke1 != IntPtr.Zero ? invoke1 : invoke2, callback, (void**)args, ref raised);
                if (raised != IntPtr.Zero)
                {
                    ModLog.Warn("anomaly: the play button's callback raised: " + Raised.Text(raised));
                    return false;
                }

                return true;
            }
            catch (Exception e)
            {
                ModLog.Warn("anomaly: the play button's callback could not be called: " + ModLog.Describe(e));
                return false;
            }
        }
    }
}
