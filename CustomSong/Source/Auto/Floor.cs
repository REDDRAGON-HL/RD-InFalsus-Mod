using System;
using System.Collections.Generic;

namespace CustomSong.Auto
{
    internal sealed unsafe class Floor
    {
        private const double CatchUpMs = 1.0e12;
        private const double NotHeld = -1.0;
        private const double PressLeadMs = 0.0;
        private const double TapHoldMs = 50.0;
        private const double HoldSlackMs = 40.0;
        private readonly Chart _chart;
        private readonly double[] _releaseAtMs = new double[AutoOffsets.Plane.LaneCount];
        private const double FadeWindowMs = 300.0;
        private readonly double[] _fadeUntilMs = new double[AutoOffsets.Plane.LaneCount];
        private readonly double[] _fadeFrom = new double[AutoOffsets.Plane.LaneCount];
        private bool _inherited;
        private bool _clearAll;
        private readonly HashSet<long> _pressed = new HashSet<long>();
        private int _next;
        private int _revision = -1;
        private int _flagReports;
        internal long Presses;

        internal Floor(Chart chart, Floor previous)
        {
            _chart = chart;
            _inherited = previous != null && previous.HoldsAny;
            ClearLanes();
        }

        internal void ClearLanes()
        {
            for (int i = 0; i < _releaseAtMs.Length; i++) _releaseAtMs[i] = NotHeld;
            _clearAll = true;
        }

        internal bool HoldsAny
        {
            get
            {
                if (_inherited) return true;

                for (int i = 0; i < _releaseAtMs.Length; i++)
                    if (_releaseAtMs[i] != NotHeld) return true;
                return false;
            }
        }

        internal void LetGo(IntPtr lanes)
        {
            if (!HoldsAny) return;
            ClearLanes();
            Release(lanes, double.PositiveInfinity);
        }

        internal void Tick(IntPtr lanes, double nowMs)
        {
            bool resynced = _chart.Revision != _revision;

            if (resynced)
            {
                Release(lanes, nowMs);
                Resync(nowMs);
            }
            else
            {
                SkipBacklog(nowMs);
            }

            Release(lanes, nowMs);

            if (_chart.Loaded)
            {
                Press(lanes, nowMs);
                KeepHolds(lanes, nowMs);
                ClearEarlyFlags(AutoSong.Current.Engine, nowMs);
            }
        }

        private void KeepHolds(IntPtr lanes, double nowMs)
        {
            ChartNote[] notes = _chart.Notes;
            for (int i = 0; i < notes.Length; i++)
            {
                ChartNote note = notes[i];
                if (note.StartMs > nowMs) break;
                if (!note.IsHold) continue;
                if (note.EndMs + HoldSlackMs < nowMs) continue;
                if (note.Side < AutoOffsets.Plane.Main || note.Side > AutoOffsets.Plane.Space) continue;
                if (note.Address == IntPtr.Zero || !AutoMemory.LooksLikeNote(note.Address)) continue;
                if (Memory.U8(note.Address + AutoOffsets.Note.Finished) != 0) continue;
                if (!_chart.Records.TryGetValue(note.NoteId, out Chart.RecordRange records)) continue;
                if (Memory.U8(records.First + AutoOffsets.JudgementRecord.Judged) == 0) continue;
                int lane = Math.Max(0, Math.Min(AutoOffsets.Plane.LaneCount - 1, note.LaneFirst));
                double release = note.EndMs + HoldSlackMs;
                if (release > _releaseAtMs[lane]) _releaseAtMs[lane] = release;
                _pressed.Add(note.NoteId);
                IntPtr e = AutoMemory.Lane(lanes, lane);
                *(byte*)(e + AutoOffsets.InputLane.Held) = 1;
            }
        }

        private void ClearEarlyFlags(IntPtr engine, double nowMs)
        {
            if (!Memory.LooksLikeObject(engine)) return;
            IntPtr table = Memory.Ptr(engine + AutoOffsets.Engine.NoteFlags);
            if (!Memory.LooksLikeObject(table)) return;
            int len = Memory.I32(table + AutoOffsets.Runtime.ListSize);
            ChartNote[] notes = _chart.Notes;
            for (int i = 0; i < notes.Length; i++)
            {
                ChartNote note = notes[i];
                if (note.StartMs > nowMs) break;
                if (!note.IsHold) continue;
                if (note.EndMs + HoldSlackMs < nowMs) continue;
                if (note.Side < AutoOffsets.Plane.Main || note.Side > AutoOffsets.Plane.Space) continue;
                if (note.NoteId < 0 || note.NoteId >= len) continue;
                IntPtr at = table + AutoOffsets.Runtime.ArrayDataOffset + (int)note.NoteId;
                byte flags = Memory.U8(at);
                if ((flags & 2) == 0) continue;
                Memory.WriteU8(at, (byte)(flags & ~2));
                if (_flagReports++ < 12)
                {
                }
            }
        }

        internal void MarkPressed(long id) => _pressed.Add(id);

        internal void HoldFor(long id, int laneFirst, int endMs)
        {
            _pressed.Add(id);
            int lane = Math.Max(0, Math.Min(AutoOffsets.Plane.LaneCount - 1, laneFirst));
            double release = endMs + HoldSlackMs;
            if (release > _releaseAtMs[lane]) _releaseAtMs[lane] = release;
        }

        private void Press(IntPtr lanes, double nowMs)
        {
            ChartNote[] notes = _chart.Notes;
            uint pressedThisTick = 0;

            while (_next < notes.Length && notes[_next].StartMs <= nowMs + PressLeadMs)
            {
                ChartNote n = notes[_next];

                if (n.Side < AutoOffsets.Plane.Main || n.Side > AutoOffsets.Plane.Space)
                {
                    _next++;
                    continue;
                }

                if (_pressed.Contains(n.NoteId))
                {
                    _next++;
                    continue;
                }

                if (nowMs - n.StartMs > CatchUpMs)
                {
                    _next++;
                    continue;
                }

                int first = Math.Max(0, n.LaneFirst);
                int last = Math.Min(AutoOffsets.Plane.LaneCount - 1, n.LaneLast);
                if (last < first) { _next++; continue; }

                uint mask = 1u << first;
                if ((pressedThisTick & mask) != 0) return;
                pressedThisTick |= mask;
                _fadeUntilMs[first] = NotHeld;
                _next++;
                _pressed.Add(n.NoteId);
                IntPtr e = AutoMemory.Lane(lanes, first);
                *(byte*)(e + AutoOffsets.InputLane.PressEdge) = 1;
                *(byte*)(e + AutoOffsets.InputLane.Held) = 1;
                AutoMark.Ran = true;

                _releaseAtMs[first] = Math.Max(_releaseAtMs[first],
                    n.IsHold ? n.EndMs + HoldSlackMs : n.StartMs + TapHoldMs);
                Presses++;
            }
        }

        private void Release(IntPtr lanes, double nowMs)
        {
            bool clearAll = _clearAll;
            _clearAll = false;
            if (clearAll) _inherited = false;

            for (int lane = 0; lane < AutoOffsets.Plane.LaneCount; lane++)
            {
                bool releasing = _releaseAtMs[lane] != NotHeld &&
                                 (clearAll || nowMs >= _releaseAtMs[lane]);
                if (clearAll || Expired(lane, nowMs)) _releaseAtMs[lane] = NotHeld;
                IntPtr e = AutoMemory.Lane(lanes, lane);
                *(byte*)(e + AutoOffsets.InputLane.PressEdge) = 0;
                *(byte*)(e + AutoOffsets.InputLane.Consumed) = 0;

                if (_releaseAtMs[lane] == NotHeld)
                {
                    *(byte*)(e + AutoOffsets.InputLane.Held) = 0;

                    if (releasing)
                    {
                        double at = Math.Max(Memory.F64(e + AutoOffsets.InputLane.LastInput),
                                             Memory.F64(e + AutoOffsets.InputLane.JudgeTime));

                        if (!double.IsNaN(at) && at > 0.0)
                        {
                            *(double*)(e + AutoOffsets.InputLane.LastInput) = at;
                            *(double*)(e + AutoOffsets.InputLane.JudgeTime) = at;
                            _fadeFrom[lane] = at;
                            _fadeUntilMs[lane] = nowMs + FadeWindowMs;
                        }
                    }
                    else if (clearAll)
                        *(double*)(e + AutoOffsets.InputLane.LastInput) = 0.0;
                }
                else
                {
                    *(byte*)(e + AutoOffsets.InputLane.Held) = 1;
                    *(byte*)(e + AutoOffsets.InputLane.PressEdge) = 1;
                    *(byte*)(e + AutoOffsets.InputLane.Consumed) = 1;
                }
            }
        }

        internal void ShowFadeFrame(IntPtr track)
        {
            IntPtr engine = Memory.Ptr(track + AutoOffsets.Track.Engine);
            IntPtr lanes = AutoMemory.InputLanes(engine);
            if (lanes == IntPtr.Zero) return;
            double nowMs = Memory.F64(engine + AutoOffsets.Engine.ChartTime) * 1000.0;

            for (int lane = 0; lane < AutoOffsets.Plane.LaneCount; lane++)
            {
                bool held = _releaseAtMs[lane] != NotHeld;
                bool fading = _fadeUntilMs[lane] != NotHeld && nowMs <= _fadeUntilMs[lane];
                IntPtr e = AutoMemory.Lane(lanes, lane);

                if (!held && !fading)
                {
                    *(double*)(e + AutoOffsets.InputLane.LastInput) = 0.0;
                    continue;
                }

                if (held)
                {
                    *(byte*)(e + AutoOffsets.InputLane.PressEdge) = 1;
                    *(byte*)(e + AutoOffsets.InputLane.Consumed) = 1;
                    *(byte*)(e + AutoOffsets.InputLane.Held) = 1;
                    continue;
                }

                *(double*)(e + AutoOffsets.InputLane.LastInput) = _fadeFrom[lane];
                *(double*)(e + AutoOffsets.InputLane.JudgeTime) = _fadeFrom[lane];
            }
        }

        private bool Expired(int lane, double nowMs) =>
            _releaseAtMs[lane] != NotHeld && nowMs >= _releaseAtMs[lane];

        private void Resync(double nowMs)
        {
            _revision = _chart.Revision;
            ChartNote[] notes = _chart.Notes;
            int index = 0;
            while (index < notes.Length && Closed(notes[index])) index++;
            _next = index;
            Rehold(nowMs);
        }

        private void Rehold(double nowMs)
        {
            ChartNote[] notes = _chart.Notes;

            for (int i = 0; i < notes.Length; i++)
            {
                ChartNote note = notes[i];
                if (note.StartMs > nowMs) break;
                if (!note.IsHold) continue;
                if (note.EndMs + HoldSlackMs < nowMs) continue;
                if (note.Side < AutoOffsets.Plane.Main || note.Side > AutoOffsets.Plane.Space) continue;
                if (Closed(note)) continue;
                if (!_chart.Records.TryGetValue(note.NoteId, out Chart.RecordRange records)) continue;
                IntPtr head = records.First;
                if (Memory.U8(head + AutoOffsets.JudgementRecord.Judged) == 0) continue;
                int lane = Math.Max(0, Math.Min(AutoOffsets.Plane.LaneCount - 1, note.LaneFirst));
                double release = note.EndMs + HoldSlackMs;
                if (release > _releaseAtMs[lane]) _releaseAtMs[lane] = release;
                _pressed.Add(note.NoteId);
            }
        }

        internal void SkipTo(double nowMs) => DropClosed(nowMs, 0.0);
        private void SkipBacklog(double nowMs) => DropClosed(nowMs, BacklogMs);
        private const double BacklogMs = 2000.0;

        private void DropClosed(double nowMs, double ageMs)
        {
            ChartNote[] notes = _chart.Notes;

            while (_next < notes.Length &&
                   notes[_next].StartMs <= nowMs - ageMs &&
                   Closed(notes[_next])) _next++;
        }

        private bool Closed(ChartNote note)
        {
            if (!_chart.Records.TryGetValue(note.NoteId, out Chart.RecordRange records))
                return false;

            for (int i = 0; i < records.Count; i++)
            {
                IntPtr point = records.First + i * AutoOffsets.JudgementRecord.Size;
                if (Memory.U8(point + AutoOffsets.JudgementRecord.Judged) == 0) return false;
            }

            return records.Count > 0;
        }
    }
}
