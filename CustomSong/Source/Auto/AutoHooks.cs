extern alias UnityEngineCore;
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngineCore::UnityEngine;
using CustomSong.Replay;

namespace CustomSong.Auto
{
    internal static unsafe class AutoHooks
    {
        private static bool Faulted;
        internal static int Faults;

        internal static bool Writing =>
            (AutoSwitch.On || LatencyCalibration.ForcedAuto) && !Faulted && !ReplayCore.Playing;
        private static bool _asked;

        private delegate byte NzFn(IntPtr self, IntPtr noteDict, IntPtr note, byte cursorOnNote,
                                   IntPtr outGrade, IntPtr methodInfo);
        private delegate void OzTimerFn(IntPtr self, double delta, byte inWindow, IntPtr methodInfo);
        private delegate void HbFn(IntPtr lnp, double chartTime, double trackTime, double unitsPerSecond,
                                   IntPtr laneLists, double window);
        private delegate void TrackFn(IntPtr self);
        private static NativeHook<NzFn> _nz;
        private static NzFn _nzTramp;
        private static NativeHook<OzTimerFn> _ozTimer;
        private static OzTimerFn _ozTimerTramp;
        private static NativeHook<HbFn> _hb;
        private static HbFn _hbTramp;
        private static NativeHook<TrackFn> _trackOnEnable;
        private static TrackFn _trackOnEnableTramp;

        internal static void Install()
        {
            if (_asked) return;
            _asked = true;
            AutoOffsets.Resolve();
            int installed = 0;
            int attempted = 0;
            void Count(bool ok) { attempted++; if (ok) installed++; }

            Count(HarmonyHooks.Patch(
                HarmonyHooks.Target("_lD", "_BY", "_d"),
                HarmonyHooks.Handler(typeof(AutoHooks), nameof(OzPrefix)),
                HarmonyHooks.Handler(typeof(AutoHooks), nameof(OzPostfix))));

            Count(HarmonyHooks.Patch(
                HarmonyHooks.Target("_lD", "_DY", "_d"),
                HarmonyHooks.Handler(typeof(AutoHooks), nameof(QzPrefix))));

            Count(Attach(ref _nz, "_lD", "_aY", "_d", 0x51ADE0,
                         (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, byte, IntPtr, IntPtr, byte>)&NzDetour,
                         out _nzTramp));
            Count(Attach(ref _ozTimer, "_lD", "_bY", "_d", 0x51B120,
                         (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, double, byte, IntPtr, void>)&OzTimerDetour,
                         out _ozTimerTramp));
            Count(Attach(ref _hb, "LogicalNotePlayer", "_qb", "ifapp.Game", 0x454730,
                         (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, double, double, double, IntPtr, double, void>)&HbDetour,
                         out _hbTramp));
            Count(Attach(ref _trackOnEnable, "Track", "OnEnable", "ifapp.Game.Scenes.Game", 0x5909F0,
                         (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, void>)&TrackOnEnableDetour,
                         out _trackOnEnableTramp));

            Count(HarmonyHooks.Patch(
                HarmonyHooks.Target("Track", "Update", "ifapp.Game.Scenes.Game"),
                HarmonyHooks.Handler(typeof(AutoHooks), nameof(UpdatePrefix)),
                HarmonyHooks.Handler(typeof(AutoHooks), nameof(UpdatePostfix))));

            Count(HarmonyHooks.Patch(
                HarmonyHooks.Target("HoldNoteV2", "_PY", "ifapp.Game.Scenes.Game"),
                finalizer: HarmonyHooks.Handler(typeof(AutoHooks), nameof(HoldFinalizer))));
            ModLog.Load($"autoplay: {installed}/{attempted} hooks installed");
            if (installed < attempted)
                {
                ModLog.Warn("autoplay: a hook is missing; whatever it drives will silently do nothing");
                }
        }

        internal static void Uninstall()
        {
            _nz?.Detach(); _nz = null; _nzTramp = null;
            _ozTimer?.Detach(); _ozTimer = null; _ozTimerTramp = null;
            _hb?.Detach(); _hb = null; _hbTramp = null;
            _trackOnEnable?.Detach(); _trackOnEnable = null; _trackOnEnableTramp = null;
            _asked = false;
        }

        private static bool Attach<T>(ref NativeHook<T> hook, string type, string method, string namespaze,
                                      int rva, IntPtr detour, out T trampoline) where T : Delegate
        {
            trampoline = null;
            IntPtr target = MethodResolver.ByName(type, method);
            if (target == IntPtr.Zero)
                target = MethodResolver.ByRuntime(type, method, "Game.dll", namespaze);
            if (target == IntPtr.Zero)
            {
                IntPtr image = GameAssembly.Base;
                if (image != IntPtr.Zero) target = image + rva;
            }
            if (target == IntPtr.Zero) return false;
            hook = new NativeHook<T> { Target = target, Detour = detour };
            if (!hook.Attach())
            {
                hook = null;
                return false;
            }

            trampoline = hook.Trampoline;
            return true;
        }

        private static void Fault(string where, Exception e)
        {
            Faulted = true;
            Faults++;
            if (Faults > 1) return;
            ModLog.Error($"autoplay: {where} detour faulted, autoplay disabled: {ModLog.Describe(e)}");
        }

        private static void OzPrefix(Il2CppObjectBase __instance, double __0)
        {
            Hooks.Alive("_VD._Oz");
            IntPtr self = HarmonyHooks.Pointer(__instance);
            LatencyCalibration.Tick(self);

            try
            {
                if (!Faulted) AutoSong.Frame(self);
                else AutoSong.LetGo(self);
                ReplayCore.Frame(self, __0);
            }
            catch (Exception e)
            {
                Fault("_Oz", e);
            }
        }

        private static void OzPostfix(Il2CppObjectBase __instance)
        {
            ReplayCore.OzPost(HarmonyHooks.Pointer(__instance));
        }

        private static Exception HoldFinalizer(Exception __exception)
        {
            if (__exception is ArgumentException && __exception.Message.Contains("cannot be greater"))
            {
                if (_holdClampReports++ < 4)
                {
                        ModLog.Warn("autoplay: a hold's tail clamped negative; that frame's draw was skipped");
                }
                return null;
            }

            return __exception;
        }

        private static int _holdClampReports;
        private static bool QzPrefix() => !ReplayCore.Playing;

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte NzDetour(IntPtr self, IntPtr noteDict, IntPtr note, byte cursorOnNote,
                                     IntPtr outGrade, IntPtr methodInfo)
        {
            Hooks.Alive("_VD._nz");

            if (Writing)
            {
                double delta = AutoMemory.LooksLikeNote(note)
                    ? Memory.F64(note + AutoOffsets.Note.DeltaMs)
                    : double.PositiveInfinity;

                if (!double.IsNaN(delta) && !double.IsInfinity(delta) && delta <= 0.0)
                {
                    cursorOnNote = 1;

                    try
                    {
                        Exact.Flick(note);
                        AutoSong.Current.Sky.AimAt(self, note);
                    }
                    catch (Exception e)
                    {
                        Fault("_nz", e);
                    }
                }
                else
                {
                    cursorOnNote = 0;
                }
            }

            if (ReplayCore.Playing)
            {
                int wish = ReplayCore.Flick(note);
                if (wish > 0) cursorOnNote = 1;
                else if (wish < 0) cursorOnNote = 0;
            }

            return _nzTramp(self, noteDict, note, cursorOnNote, outGrade, methodInfo);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void OzTimerDetour(IntPtr self, double delta, byte inWindow, IntPtr methodInfo)
        {
            Hooks.Alive("_VD._oz");
            _ozTimerTramp(self, delta, inWindow, methodInfo);
            if (!Writing) return;

            try
            {
                AutoSong.Current.Bar.Pin(self);
            }
            catch (Exception e)
            {
                Fault("_oz", e);
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void HbDetour(IntPtr lnp, double chartTime, double trackTime, double unitsPerSecond,
                                     IntPtr laneLists, double window)
        {
            Hooks.Alive("LogicalNotePlayer._hb");

            if (!Faulted)
            {
                try
                {
                    AutoSong.Observe(lnp, chartTime);
                }
                catch (Exception e)
                {
                    Fault("_hb", e);
                }
            }

            try
            {
                GroupSpeed.Observe(laneLists);

                if (GroupSpeed.Any)
                {
                    if (GroupSpeed.IsRenderPass(laneLists))
                        GroupSpeed.Apply(lnp, chartTime * 1000.0);
                    else
                        GroupSpeed.Restore();
                }
            }
            catch (Exception e)
            {
                Fault("_hb", e);
            }

            _hbTramp(lnp, chartTime, trackTime, unitsPerSecond, laneLists, window);

            if (!Faulted)
            {
                try
                {
                    Exact.FloorTick(lnp, AutoSong.Current.Engine, chartTime * 1000.0);
                }
                catch (Exception e)
                {
                    Fault("_hb", e);
                }
            }

            ReplayCore.Hb(AutoSong.Current.Engine, chartTime * 1000.0);
        }

        private static IntPtr _track;
        private static IntPtr _keyIndicator;
        private static bool _keyIndicatorMissing;

        internal static void KeyIndicator(int lane, bool pressed)
        {
            IntPtr track = _track;
            if (track == IntPtr.Zero || !Memory.LooksLikeObject(track)) return;
            if (lane < 0 || lane >= AutoOffsets.Plane.LaneCount) return;

            if (_keyIndicator == IntPtr.Zero && !_keyIndicatorMissing)
            {
                _keyIndicator = MethodResolver.ByName("Track", "_UAA");
                if (_keyIndicator == IntPtr.Zero && GameAssembly.Base != IntPtr.Zero)
                    _keyIndicator = GameAssembly.Base + 0x596710;

                if (_keyIndicator == IntPtr.Zero)
                {
                    _keyIndicatorMissing = true;
                    ModLog.Warn("autoplay: Track._GBA not found; the key indicators stay " +
                                       "dark");
                    return;
                }
            }
            if (_keyIndicatorMissing) return;

            try
            {
                ((delegate* unmanaged[Cdecl]<IntPtr, int, byte, IntPtr, void>)_keyIndicator)(
                    track, lane, pressed ? (byte)1 : (byte)0, IntPtr.Zero);
            }
            catch (Exception e)
            {
                ModLog.Warn("autoplay: the key indicator could not be set: " + ModLog.Describe(e));
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void TrackOnEnableDetour(IntPtr self)
        {
            Hooks.Alive("Track.OnEnable");
            _track = self;
            _trackOnEnableTramp(self);

            try
            {
                JudgementPoint.SuppressAt(self);
            }
            catch (Exception e)
            {
                JudgementPoint.NoteFailure(e);
            }
        }

        private static void UpdatePrefix(Il2CppObjectBase __instance)
        {
            Hooks.Alive("Track.Update");

            try
            {
                _track = HarmonyHooks.Pointer(__instance);
                if (!Memory.LooksLikeObject(_track)) return;
                if (Writing) AutoSong.Current.Floor.ShowFadeFrame(_track);
                else if (ReplayCore.Playing) ReplayCore.ShowFadeFrame(_track);
            }
            catch (Exception e)
            {
                JudgementPoint.NoteFailure(e);
            }
        }

        private static void UpdatePostfix(Il2CppObjectBase __instance)
        {
            Hooks.Alive("Track.Update");

            try
            {
                _track = HarmonyHooks.Pointer(__instance);
                JudgementPoint.KeepOff(_track);
            }
            catch (Exception e)
            {
                JudgementPoint.NoteFailure(e);
            }
        }
    }
}
