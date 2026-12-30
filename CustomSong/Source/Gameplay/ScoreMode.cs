using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace CustomSong
{
    internal static unsafe class ScoreMode
    {
        internal static bool Countdown;
        private const string ScoreImage = "Game.dll";
        private const string ScoreNamespace = "ifapp.Game.Scenes.Game.UI";
        private const long BaseScore = 100_000_000L;
        private const string PrefsKey = "custom_song_score_countdown";
        private const int ScoreTextArray = 0x20;
        private const int TotalField = 0x1C8;
        private const int ExactAField = 0x200;
        private const int ExactBField = 0x204;
        private const int NearAField = 0x208;
        private const int NearBField = 0x20C;
        private const int ExactPlusField = 0x210;
        private const int BreakField = 0x214;
        private static int _engineField = Offsets.Unresolved;
        private static int _stateField = Offsets.Unresolved;
        private static int _sceneField = Offsets.Unresolved;
        private static int _scoreContainerField = Offsets.Unresolved;
        private static IntPtr _gameSceneClass;
        private static bool _resolved, _missing;
        private static bool _loaded;
        private static bool _loadLogged;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void ScoreSetFn(IntPtr self, long value);
        private static NativeHook<ScoreSetFn> _hook;
        private static ScoreSetFn _tramp;
        private static IntPtr _paintedContainer;
        private static long _painted = long.MinValue;
        private static int _paintedRevision = -1;
        private static int _totalRevision = -1;
        private static int _totalRecords;
        private static int _prints;
        private static int _faults;

        internal static bool Install()
        {
            Load();
            IntPtr target = MethodResolver.ByRuntime("ScoreContainer", "_dcA", ScoreImage, ScoreNamespace);
            if (target == IntPtr.Zero)
                target = MethodResolver.ByRuntime("ScoreContainer", "_pCA", ScoreImage, ScoreNamespace);
            if (target == IntPtr.Zero)
            {
                ModLog.Warn("score mode: ScoreContainer._pCA could not be found; countdown score " +
                            "will not be available");
                return false;
            }

            _hook = new NativeHook<ScoreSetFn>
            {
                Target = target,
                Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, long, void>)&ScoreSetDetour,
            };
            _hook.Attach();
            _tramp = _hook.Trampoline;
            return _tramp != null;
        }

        internal static void Uninstall()
        {
            _hook?.Detach();
            _hook = null;
            _tramp = null;
        }

        private static void Load()
        {
            if (!LatencyCalibration.TryReadInt(PrefsKey, 0, out int stored)) return;
            _loaded = true;
            Countdown = stored != 0;
            if (!_loadLogged)
            {
                _loadLogged = true;
            }
        }

        internal static void Save()
        {
            bool ok = LatencyCalibration.WriteInt(PrefsKey, Countdown ? 1 : 0, true);
        }

        internal static void Reset()
        {
            _paintedContainer = IntPtr.Zero;
            _painted = long.MinValue;
            _paintedRevision = -1;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void ScoreSetDetour(IntPtr self, long value)
        {
            Hooks.Alive("ScoreContainer._pCA");
            if (Hooks.Faulted || !Countdown)
            {
                if (_tramp != null) _tramp(self, value);
                return;
            }

            try
            {
                if (TryProjection(out long shown) && Paint(self, shown)) return;
            }
            catch (Exception e)
            {
                Report(e);
            }
        }

        internal static void Tick()
        {
            if (!_loaded) Load();
            if (!Countdown || Hooks.Faulted) return;

            try
            {
                IntPtr container = CurrentContainer();
                if (!Memory.LooksLikeObject(container)) return;
                PaintIfChanged(container);
            }
            catch (Exception e)
            {
                Report(e);
            }
        }

        private static bool PaintIfChanged(IntPtr container)
        {
            if (!Memory.LooksLikeObject(container)) return false;
            if (!TryProjection(out long shown)) return false;

            if (container == _paintedContainer && shown == _painted &&
                Auto.AutoSong.Current.Chart.Revision == _paintedRevision) return true;
            return Paint(container, shown);
        }

        private static bool TryProjection(out long shown)
        {
            shown = 0;
            if (!Resolve()) return false;
            IntPtr statics = FieldResolver.Statics(_gameSceneClass);
            if (!Memory.LooksLikeObject(statics)) return false;
            IntPtr engine = Memory.Ptr(statics + _engineField);
            if (!Memory.LooksLikeObject(engine)) return false;
            IntPtr state = Memory.Ptr(engine + _stateField);
            if (!Memory.LooksLikeObject(state)) return false;
            int total = Memory.I32(state + TotalField);
            if (total <= 0 || total > 4_000_000) total = TotalRecords();
            if (total <= 0 || total > 4_000_000) return false;
            int exactA = Memory.I32(state + ExactAField);
            int exactB = Memory.I32(state + ExactBField);
            int nearA = Memory.I32(state + NearAField);
            int nearB = Memory.I32(state + NearBField);
            int exactPlus = Memory.I32(state + ExactPlusField);
            int breakCount = Memory.I32(state + BreakField);
            if (exactA < 0 || exactB < 0 || nearA < 0 || nearB < 0 || exactPlus < 0 ||
                breakCount < 0)
                return false;
            long judged = (long)exactA + exactB + nearA + nearB + exactPlus + breakCount;
            if (judged > total) return false;
            long remaining = total - judged;
            double earned = (double)exactA + exactB + exactPlus + (nearA + nearB) * 0.5 + remaining;
            double projected = BaseScore * earned / total + (exactPlus + remaining);
            if (double.IsNaN(projected) || projected < 0.0) return false;
            shown = (long)projected;
            if ((double)shown < projected) shown++;
            return true;
        }

        private static bool Paint(IntPtr container, long shown)
        {
            IntPtr array = Memory.Ptr(container + ScoreTextArray);
            if (!Memory.LooksLikeObject(array)) return false;
            int count = Memory.I32(array + Offsets.Runtime.ArrayLength);
            if (count <= 0 || count > 8) return false;
            string words = shown.ToString(System.Globalization.CultureInfo.InvariantCulture);
            int written = 0;
            for (int i = 0; i < count; i++)
            {
                IntPtr text = Memory.Ptr(array + Offsets.Runtime.ArrayDataOffset + i * IntPtr.Size);
                if (!Memory.LooksLikeObject(text)) continue;
                if (Auto.AutoResults.SetText(text, words)) written++;
            }
            if (written == 0) return false;
            _paintedContainer = container;
            _painted = shown;
            _paintedRevision = Auto.AutoSong.Current.Chart.Revision;
            return true;
        }

        private static IntPtr CurrentContainer()
        {
            if (!Resolve()) return IntPtr.Zero;
            IntPtr statics = FieldResolver.Statics(_gameSceneClass);
            if (!Memory.LooksLikeObject(statics)) return IntPtr.Zero;
            IntPtr scene = Memory.Ptr(statics + _sceneField);
            if (!Memory.LooksLikeObject(scene)) return IntPtr.Zero;
            IntPtr container = Memory.Ptr(scene + _scoreContainerField);
            return Memory.LooksLikeObject(container) ? container : IntPtr.Zero;
        }

        private static int TotalRecords()
        {
            Auto.Chart chart = Auto.AutoSong.Current.Chart;
            if (!chart.Loaded || chart.Records.Count == 0) return 0;
            if (chart.Revision == _totalRevision) return _totalRecords;
            int sum = 0;
            foreach (var entry in chart.Records) sum += entry.Value.Count;
            _totalRevision = chart.Revision;
            _totalRecords = sum;
            return sum;
        }

        private static bool Resolve()
        {
            if (_resolved) return true;
            if (_missing) return false;
            _gameSceneClass = FieldResolver.ClassPointer("GameScene");
            if (_gameSceneClass == IntPtr.Zero)
            {
                _missing = true;
                ModLog.Warn("score mode: GameScene could not be found; countdown score will stay off");
                return false;
            }

            _engineField = FieldResolver.Lookup("GameScene", "_xL");
            _stateField = FieldResolver.Lookup("_lD", "_yeA");
            if (_stateField < 0) _stateField = 0xB0;
            _sceneField = FieldResolver.Lookup("GameScene", "_QL");
            _scoreContainerField = FieldResolver.Lookup("GameScene", "scoreContainer");
            if (_scoreContainerField < 0) _scoreContainerField = 0x38;

            if (_engineField < 0 || _sceneField < 0)
            {
                _missing = true;
                ModLog.Warn($"score mode: GameScene fields could not be read (_xL={_engineField}, " +
                            $"_QL={_sceneField}); countdown score will stay off");
                return false;
            }

            _resolved = true;
            return true;
        }

        private static void Report(Exception e)
        {
            if (_faults++ > 2) return;
            ModLog.Warn("score mode: " + ModLog.Describe(e));
        }
    }
}
