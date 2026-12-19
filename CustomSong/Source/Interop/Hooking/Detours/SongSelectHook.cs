using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace CustomSong
{
    internal static unsafe partial class Hooks
    {
        private const string SceneImage = "Game.dll";
        private const string SceneNamespace = "ifapp.Game.Scenes";
        internal static long ApplyCalls;
        internal static long ApplyReloaded;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte ApplyFn(IntPtr self, ushort songId, byte difficulty, int transition,
                                      IntPtr methodInfo);
        private static NativeHook<ApplyFn> _apply;
        private static ApplyFn _applyTramp;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void PreviewRecordFn(IntPtr self, IntPtr songInfo, IntPtr methodInfo);
        private static NativeHook<PreviewRecordFn> _preview;
        private static PreviewRecordFn _previewTrampoline;

        private static bool InstallSongSelect()
        {
            IntPtr target = MethodResolver.ByRuntime("SongSelectScene", "_Sm", SceneImage, SceneNamespace);
            if (target == IntPtr.Zero)
            {
                ModLog.Warn("SongSelectScene._MN could not be resolved; a song with a picture per " +
                                 "difficulty will keep showing the one it was first drawn with");
                return false;
            }

            byte[] prologue = Prologue(target);
            _apply = new NativeHook<ApplyFn>
            {
                Target = target,
                Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, ushort, byte, int, IntPtr, byte>)&MnDetour,
            };
            _apply.Attach();
            _applyTramp = _apply.Trampoline;
            bool applied = Landed(Hook.SongSelectApply, target, prologue);
            return applied & InstallPreviewRecord();
        }

        private static bool InstallPreviewRecord()
        {
            IntPtr target = MethodResolver.ByRuntime("SongSelectScene", "_wm", SceneImage, SceneNamespace);
            if (target == IntPtr.Zero)
            {
                ModLog.Warn("SongSelectScene._qN could not be resolved; the preview will keep the " +
                                 "excerpt of the first difficulty this song was shown with");
                return false;
            }

            byte[] prologue = Prologue(target);
            _preview = new NativeHook<PreviewRecordFn>
            {
                Target = target,
                Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&PreviewRecordDetour,
            };
            _preview.Attach();
            _previewTrampoline = _preview.Trampoline;
            return Landed(Hook.PreviewRecord, target, prologue);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void PreviewRecordDetour(IntPtr self, IntPtr songInfo, IntPtr methodInfo)
        {
            Alive(Hook.PreviewRecord);

            if (!_saidRecord)
            {
                _saidRecord = true;
                long mark = CustomSongCore.SongSelectMark;
            }

            if (!Faulted)
            {
                try
                {
                    SongCatalog.ApplyPreviewTo(songInfo, CurrentSong.AppliedDifficulty);
                }
                catch (Exception e)
                {
                    Fault(Hook.PreviewRecord, e);
                }
            }

            _previewTrampoline(self, songInfo, methodInfo);
            Hooks.ResumeStripWindow();
        }

        private static bool _saidRecord;

        private static void DetachSongSelect()
        {
            _apply?.Detach();
            _apply = null;
            _applyTramp = null;
            _preview?.Detach();
            _preview = null;
            _previewTrampoline = null;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte MnDetour(IntPtr self, ushort songId, byte difficulty, int transition,
                                     IntPtr methodInfo)
        {
            Alive(Hook.SongSelectApply);
            ApplyCalls++;
            bool shadowed = false;
            if (!Faulted)
            {
                try
                {
                    byte wanted = SongCatalog.PlayableFlag(songId, difficulty);
                    bool changed = CurrentSong.Applying(self, songId, wanted);
                    SongCatalog.ShowForDifficulty(songId, wanted);
                    shadowed = CurrentSong.ShadowUnlessSongChanged(self, songId, changed);
                    if (shadowed) ApplyReloaded++;
                }
                catch (Exception e)
                {
                    Fault(Hook.SongSelectApply, e);
                }
            }

            byte appliedFlag = SongCatalog.PlayableFlag(songId, difficulty);
            byte applied = _applyTramp(self, songId, appliedFlag, transition, methodInfo);
            if (shadowed) CurrentSong.Unshadow(self, songId);
            return applied;
        }

        private const string SaveNamespace = "ifapp.Game";

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte DifficultyStateFn(IntPtr save, IntPtr access, IntPtr songInfo,
                                                byte difficulty, byte flags, IntPtr methodInfo);
        private static NativeHook<DifficultyStateFn> _state;
        private static DifficultyStateFn _stateTramp;
        private static NativeHook<DifficultyStateFn> _stateReason;
        private static DifficultyStateFn _stateReasonTramp;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte DifficultyLockFn(IntPtr self, IntPtr songInfo, byte difficulty, IntPtr methodInfo);
        private static NativeHook<DifficultyLockFn> _lockState;
        private static DifficultyLockFn _lockStateTramp;
        internal static long DifficultyAsked, DifficultyOurs;

        private static bool InstallDifficultyState()
        {
            IntPtr target = MethodResolver.ByRuntime("_qI", "_Wbb", SceneImage, SaveNamespace);
            if (target == IntPtr.Zero)
            {
                ModLog.Error("_NH._UoA: no method by that name in this build; a custom song's " +
                                  "difficulties will follow the game's own locks, and a fresh save may " +
                                  "leave them locked");
                return false;
            }

            byte[] prologue = Prologue(target);
            _state = new NativeHook<DifficultyStateFn>
            {
                Target = target,
                Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, byte, byte, IntPtr, byte>)&DifficultyDetour,
            };
            _state.Attach();
            _stateTramp = _state.Trampoline;
            IntPtr reason = MethodResolver.ByRuntime("_qI", "_wbb", SceneImage, SaveNamespace);
            bool reasonOk = false;
            if (reason != IntPtr.Zero)
            {
                byte[] reasonPrologue = Prologue(reason);
                _stateReason = new NativeHook<DifficultyStateFn>
                {
                    Target = reason,
                    Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, byte, byte, IntPtr, byte>)&DifficultyReasonDetour,
                };
                _stateReason.Attach();
                _stateReasonTramp = _stateReason.Trampoline;
                reasonOk = Landed(Hook.DifficultyState, reason, reasonPrologue);
            }

            IntPtr lockState = MethodResolver.ByRuntime("_qI", "_gbb", SceneImage, SaveNamespace);
            bool lockOk = false;
            if (lockState != IntPtr.Zero)
            {
                byte[] lockPrologue = Prologue(lockState);
                _lockState = new NativeHook<DifficultyLockFn>
                {
                    Target = lockState,
                    Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte, IntPtr, byte>)&DifficultyLockDetour,
                };
                _lockState.Attach();
                _lockStateTramp = _lockState.Trampoline;
                lockOk = Landed(Hook.DifficultyState, lockState, lockPrologue);
            }
            else
            {
                ModLog.Warn("_qI._gbb was not found; the new lock-state getter is not hooked");
            }

            return Landed(Hook.DifficultyState, target, prologue) & reasonOk & lockOk;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte DifficultyLockDetour(IntPtr self, IntPtr songInfo, byte difficulty, IntPtr methodInfo)
        {
            if (!Faulted)
            {
                try
                {
                    if (Ours(songInfo, difficulty, out ChartInfo info, out int index, out bool hasChart) &&
                        (hasChart || (difficulty == 1 && HasAnyChart(info))))
                        return (byte)2;
                }
                catch (Exception e)
                {
                    Fault(Hook.DifficultyState, e);
                }
            }

            return _lockStateTramp(self, songInfo, difficulty, methodInfo);
        }

        private static void DetachDifficultyState()
        {
            _state?.Detach();
            _state = null;
            _stateTramp = null;
            _stateReason?.Detach();
            _stateReason = null;
            _stateReasonTramp = null;
            _lockState?.Detach();
            _lockState = null;
            _lockStateTramp = null;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte DifficultyReasonDetour(IntPtr save, IntPtr access, IntPtr songInfo, byte difficulty,
                                                   byte flags, IntPtr methodInfo)
        {
            if (!Faulted)
            {
                try
                {
                    if (Ours(songInfo, difficulty, out ChartInfo info, out int index, out bool hasChart))
                    {
                        bool resolved = hasChart || (flags == byte.MaxValue && difficulty == 1 && HasAnyChart(info));
                        return resolved ? (byte)2 : (byte)0;
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.DifficultyState, e);
                }
            }

            return _stateReasonTramp(save, access, songInfo, difficulty, flags, methodInfo);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte DifficultyDetour(IntPtr save, IntPtr access, IntPtr songInfo, byte difficulty,
                                             byte flags, IntPtr methodInfo)
        {
            Alive(Hook.DifficultyState);
            DifficultyAsked++;

            if (!Faulted)
            {
                try
                {
                    if (Ours(songInfo, difficulty, out ChartInfo info, out int index, out bool hasChart))
                    {
                        DifficultyOurs++;
                        bool resolved = hasChart || (flags == byte.MaxValue && difficulty == 1 && HasAnyChart(info));
                        return resolved ? (byte)2 : (byte)0;
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.DifficultyState, e);
                }
            }

            return _stateTramp(save, access, songInfo, difficulty, flags, methodInfo);
        }

        private static bool Ours(IntPtr songInfo, byte difficulty, out ChartInfo info, out int index,
                                 out bool hasChart)
        {
            info = null;
            index = -1;
            hasChart = false;
            if (!Offsets.Ready || !Memory.LooksLikeObject(songInfo)) return false;
            if (!SongCatalog.ById.TryGetValue(Memory.U16(songInfo + Offsets.Song.Id), out info)) return false;
            index = SongCatalog.DifficultyIndexOf(difficulty);
            if (index < 0) return false;
            hasChart = info.NoChart == null || index >= info.NoChart.Length || !info.NoChart[index];
            return true;
        }

        private static bool HasAnyChart(ChartInfo info)
        {
            if (info.NoChart == null) return true;
            for (int d = 0; d < 4; d++)
                if (d >= info.NoChart.Length || !info.NoChart[d]) return true;
            return false;
        }
    }
}
