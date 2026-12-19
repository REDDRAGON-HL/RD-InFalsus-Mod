using System;
using CustomSong.Replay;

namespace CustomSong.Auto
{
    internal sealed class AutoSong
    {
        private const double RewindMs = 500.0;
        private const double RestartDropMs = 1500.0;
        private const double SeekJumpMs = 5000.0;
        internal static AutoSong Current { get; private set; } = new AutoSong(IntPtr.Zero);
        private readonly IntPtr _owner;
        private double _lastMs = -1.0;
        internal IntPtr Engine;
        internal Chart Chart { get; } = new Chart();
        internal Floor Floor { get; }
        internal Sky Sky { get; } = new Sky();
        internal SkyBar Bar { get; } = new SkyBar();

        internal AutoSong(IntPtr owner, Floor previous = null)
        {
            _owner = owner;
            JudgementPoint.Reset();
            Floor = new Floor(Chart, previous);
        }

        internal static void Observe(IntPtr lnp, double chartSeconds)
        {
            if (lnp != Current._owner)
            {
                AutoMark.Ran = false;
                bool auto = AutoSwitch.On || LatencyCalibration.ForcedAuto;
                AutoResults.BlockParticles(auto);
                IntPtr engine = Current.Engine;
                Current = new AutoSong(lnp, Current.Floor);
                Current.Engine = engine;
                ReplayCore.OnSong();
            }

            Current.Chart.TryLoad(lnp, chartSeconds * 1000.0);
        }

        internal static void Frame(IntPtr engine)
        {
            Current.Engine = engine;
            if (!Memory.LooksLikeObject(engine)) return;
            FrameAt(engine, Memory.F64(engine + AutoOffsets.Engine.ChartTime) * 1000.0);
        }

        internal static void FrameAt(IntPtr engine, double nowMs)
        {
            if (!Memory.LooksLikeObject(engine)) return;
            if (nowMs <= 0.0) return;
            double dropMs = Current._lastMs - nowMs;

            if (Current._lastMs >= 0.0 && dropMs > RewindMs && IsRestart(Current.Chart, dropMs, nowMs))
            {
                Current = new AutoSong(Current._owner, Current.Floor);
                ReplayCore.OnSong();
            }

            if (Current._lastMs >= 0.0 && -dropMs > SeekJumpMs) Current.Floor.SkipTo(nowMs);
            AutoSong song = Current;
            song._lastMs = nowMs;
            song.Engine = engine;
            if (AutoHooks.Writing) song.Play(engine, nowMs);
            else song.LetGoLanes(engine);
        }

        private static bool IsRestart(Chart chart, double dropMs, double nowMs)
        {
            if (dropMs > RestartDropMs) return true;
            if (!chart.Loaded) return true;
            double opening = Math.Max(chart.Notes[0].StartMs, RewindMs);
            return nowMs <= opening;
        }

        internal static void LetGo(IntPtr engine) => Current.LetGoLanes(engine);

        private void LetGoLanes(IntPtr engine)
        {
            if (!Floor.HoldsAny) return;
            IntPtr lanes = AutoMemory.InputLanes(engine);
            if (lanes != IntPtr.Zero) Floor.LetGo(lanes);
        }

        private void Play(IntPtr engine, double nowMs)
        {
            Sky.AimAtBar(Chart, nowMs);
            Sky.Hold(engine);
            IntPtr lanes = AutoMemory.InputLanes(engine);
            if (lanes != IntPtr.Zero) Floor.Tick(lanes, nowMs);
        }
    }
}
