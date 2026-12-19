using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace CustomSong
{
    internal static unsafe class ChartPoolPatch
    {
        private const int PointsRoom = 0x7E80;
        private const int BackScan = 0x200;
        private const int ForwardScan = 0x1000;
        private const int NoteRoom = 1 << 15;
        private const int EventRoom = 1 << 14;
        private const int TickRoom = 1 << 16;
        private const int PointRoom = 1 << 17;
        private const byte MovEdx = 0xBA;
        private const byte MovEax = 0xB8;
        private const byte MovEsi = 0xBE;
        private const byte MovEbx = 0xBB;

        internal static void Apply()
        {
            try
            {
                if (!Patch()) ModLog.Warn(
                    "the chart size limits could not be found in this build; a chart longer than " +
                    "the shipped ones will stop the run while it is being set up");
            }
            catch (Exception e)
            {
                ModLog.Error("patching the chart size limits failed: " + ModLog.Describe(e));
            }
        }

        private static bool Patch()
        {
            byte* image = (byte*)GameAssembly.Base;
            if (image == null || *(ushort*)image != 0x5A4D) return false;
            byte* pe = image + *(int*)(image + 0x3C);
            if (*(uint*)pe != 0x00004550) return false;
            int sections = *(ushort*)(pe + 6);
            byte* section = pe + 24 + *(ushort*)(pe + 20);

            for (int s = 0; s < sections; s++, section += 40)
            {
                if ((*(uint*)(section + 36) & 0x20000000) == 0) continue;
                byte* start = image + *(uint*)(section + 12);
                uint size = *(uint*)(section + 8);
                if (size == 0 || start == null) continue;
                byte* anchor = Find(start, size, PointsRoom);
                if (anchor != null)
                {
                    if (!Rewrite(start, anchor)) return false;
                    PatchPoints(anchor);
                    PatchJudgeTables(start, size);
                    PatchLoaderTable(start, size);
                    return true;
                }
            }

            return false;
        }

        private static byte* Find(byte* start, uint size, int value)
        {
            for (byte* at = start; at + 5 <= start + size; at++)
            {
                if (!IsSizeMove(at)) continue;
                if (*(int*)(at + 1) != value) continue;
                return at;
            }

            return null;
        }

        private static bool IsSizeMove(byte* at) =>
            *at == MovEdx || *at == MovEax || *at == MovEsi || *at == MovEbx;

        private static bool Rewrite(byte* start, byte* anchor)
        {
            var seen = new List<(IntPtr At, int Value)>();

            for (byte* at = anchor - 1; at >= start && at >= anchor - BackScan; at--)
            {
                if (!IsSizeMove(at)) continue;
                int value = *(int*)(at + 1);
                if (value == 1024 || value == 4096 || value == 8096) seen.Add(((IntPtr)at, value));
            }

            bool expected = seen.Count == 6 &&
                            seen[0].Value == 8096 && seen[1].Value == 8096 && seen[2].Value == 8096 &&
                            seen[3].Value == 4096 && seen[4].Value == 4096 && seen[5].Value == 1024;

            if (!expected)
            {
                ModLog.Warn($"{seen.Count} chart pool size(s) were found above " +
                            $"0x{((IntPtr)anchor).ToInt64():X}, but not the expected six; " +
                            "the limits are left alone");
                return false;
            }

            int patched = 0;
            foreach (var entry in seen)
            {
                int room = entry.Value == 1024 ? EventRoom
                         : entry.Value == 4096 ? NoteRoom
                         : TickRoom;
                if (!Swap(entry.At + 1, room)) continue;
                int now = *(int*)(entry.At + 1);
                if (now != room)
                {
                    ModLog.Error($"chart pool at 0x{entry.At.ToInt64():X} reads back {now}, not {room}");
                    continue;
                }

                patched++;
            }

            return patched == seen.Count;
        }

        private static void PatchLoaderTable(byte* start, uint size)
        {
            int patched = 0;
            byte* end = start + size;

            for (byte* at = start; at + 20 < end; at++)
            {
                if (*at != MovEdx || *(int*)(at + 1) != 4096) continue;
                byte* call = at + 5;
                if (call[0] != 0xE8) continue;
                byte* after = call + 5;
                if (after[0] != 0x33 || after[1] != 0xD2) continue;
                if (after[2] != 0x48 || after[3] != 0x89 || after[5] != 0x10) continue;

                if (!Swap((IntPtr)(at + 1), NoteRoom))
                {
                    ModLog.Error($"the note table at 0x{((IntPtr)at).ToInt64():X} could not be written");
                    continue;
                }

                int now = *(int*)(at + 1);
                if (now != NoteRoom)
                {
                    ModLog.Error($"note table at 0x{((IntPtr)at).ToInt64():X} reads back {now}, not {NoteRoom}");
                    continue;
                }

                patched++;
            }

            if (patched != 1)
                ModLog.Warn($"only {patched} of the chart loader's note table(s) were raised; " +
                            "a chart with more than 4096 notes on one plane will stop judging");
        }

        private static void PatchJudgeTables(byte* start, uint size)
        {
            int patched = 0;

            for (byte* at = start; at + 5 < start + size; at++)
            {
                if (*at != MovEdx || *(int*)(at + 1) != 8096) continue;
                if (!StoredAfter(at, 0x5F, 0x60) && !StoredAfter(at, 0x47, 0x68)) continue;

                if (!Swap((IntPtr)(at + 1), NoteRoom))
                {
                    ModLog.Error($"the judge table at 0x{((IntPtr)at).ToInt64():X} could not be written");
                    continue;
                }

                int now = *(int*)(at + 1);
                if (now != NoteRoom)
                {
                    ModLog.Error($"judge table at 0x{((IntPtr)at).ToInt64():X} reads back {now}, not {NoteRoom}");
                    continue;
                }

                patched++;
            }

            if (patched != 2)
            {
                    ModLog.Warn($"only {patched} of the judge's two 8096 tables were raised; " +
                                "a chart with more than 8096 notes will stop judging");
            }
        }

        private static bool StoredAfter(byte* at, byte reg, byte displacement)
        {
            for (byte* p = at + 5; p + 4 <= at + 0x18; p++)
            {
                if (p[0] != 0x48 || p[1] != 0x89) continue;
                if ((p[2] & 0xC7) != 0x47) continue;
                if (p[3] != displacement) continue;
                return true;
            }

            return false;
        }

        private static void PatchPoints(byte* anchor)
        {
            int patched = 0;

            for (byte* at = anchor - 0x40; at < anchor + 0x100; at++)
            {
                if (!IsSizeMove(at) || *(int*)(at + 1) != PointsRoom) continue;

                if (!Swap((IntPtr)(at + 1), PointRoom))
                {
                    ModLog.Error($"the points pool at 0x{((IntPtr)at).ToInt64():X} could not be written");
                    continue;
                }

                int now = *(int*)(at + 1);
                if (now != PointRoom)
                {
                    ModLog.Error($"points pool at 0x{((IntPtr)at).ToInt64():X} reads back {now}, not {PointRoom}");
                    continue;
                }

                patched++;
            }

            if (patched != 2)
            {
                    ModLog.Warn($"only {patched} of the two points pools were raised");
            }
        }

        private static bool Swap(IntPtr at, int value)
        {
            if (!VirtualProtect(at, (UIntPtr)4, PageExecuteReadWrite, out uint previous))
                return false;
            *(int*)at = value;
            VirtualProtect(at, (UIntPtr)4, previous, out uint _);
            return true;
        }

        private const uint PageExecuteReadWrite = 0x40;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool VirtualProtect(IntPtr address, UIntPtr size, uint protect,
                                                  out uint previous);
    }
}
