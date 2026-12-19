using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CustomSong
{
    internal static class LegacyResults
    {
        private sealed class Entry
        {
            internal byte[] Raw;
            internal string Name;
            internal ushort SongId;
            internal byte Difficulty;
            internal int KeyAt;
            internal int ValueAt;
            internal ulong Score;
        }

        private sealed class Parsed
        {
            internal Entry[] High = new Entry[0];
            internal byte[][] History = new byte[0][];
            internal byte[] Tail;
            internal int Capacity = 1024;
        }

        internal static bool TryExtract(byte[] data, out byte[] slice, out int start, out int end)
        {
            slice = null;
            start = 0;
            end = 0;
            if (data == null || data.Length < 8) return false;

            for (int at = 0; at + 8 <= data.Length; at++)
            {
                if (data[at] != 4) continue;
                if (!Parse(data, at, out Parsed parsed, out int sliceEnd)) continue;
                if (parsed.High.Length == 0 && parsed.History.Length == 0) continue;
                slice = new byte[sliceEnd - at];
                Array.Copy(data, at, slice, 0, slice.Length);
                start = at;
                end = sliceEnd;
                return true;
            }

            return false;
        }

        internal static byte[] Merge(byte[] current, byte[] legacy, out int highAdded, out int historyAdded)
        {
            highAdded = 0;
            historyAdded = 0;
            if (!Parse(legacy, 0, out Parsed old, out int legacyEnd)) return null;
            Parsed now = null;
            if (current != null && current.Length > 0)
            {
                if (!Parse(current, 0, out now, out int end)) return null;
            }

            var byName = new Dictionary<string, ushort>();
            foreach (KeyValuePair<ushort, ChartInfo> song in SongCatalog.ById)
                byName[song.Value.BaseName] = song.Key;
            var oldIdToName = new Dictionary<ushort, string>();
            foreach (Entry entry in old.High)
                if (!oldIdToName.ContainsKey(entry.SongId)) oldIdToName[entry.SongId] = entry.Name;
            Entry[] oldHigh = PatchHigh(old.High, byName);
            byte[][] oldHistory = PatchHistory(old.History, oldIdToName, byName);
            var highs = new List<Entry>();
            var highIndex = new Dictionary<string, int>();
            if (now != null)
                for (int i = 0; i < now.High.Length; i++)
                {
                    Entry entry = now.High[i];
                    string key = entry.Name + "\n" + entry.Difficulty;
                    if (highIndex.ContainsKey(key)) continue;
                    highIndex[key] = highs.Count;
                    highs.Add(entry);
                }

            foreach (Entry entry in oldHigh)
            {
                string key = entry.Name + "\n" + entry.Difficulty;
                if (!highIndex.TryGetValue(key, out int at))
                {
                    highIndex[key] = highs.Count;
                    highs.Add(entry);
                    highAdded++;
                    continue;
                }

                if (entry.Score > highs[at].Score)
                {
                    highs[at] = entry;
                    highAdded++;
                }
            }

            foreach (byte[] record in oldHistory)
            {
                if (now == null || IndexOf(now.History, record) < 0) historyAdded++;
            }

            var history = new List<byte[]>();
            foreach (byte[] record in oldHistory) AddUnique(history, record);
            if (now != null)
                for (int i = 0; i < now.History.Length; i++) AddUnique(history, now.History[i]);
            int capacity = 1024;
            if (now != null && now.Capacity > capacity) capacity = now.Capacity;
            if (old.Capacity > capacity) capacity = old.Capacity;
            while (capacity < history.Count) capacity *= 2;
            byte[] tail = now != null ? now.Tail : old.Tail;
            return Build(highs, history, capacity, tail);
        }

        private static Entry[] PatchHigh(Entry[] entries, Dictionary<string, ushort> byName)
        {
            var copy = new Entry[entries.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                Entry source = entries[i];
                var entry = new Entry
                {
                    Raw = (byte[])source.Raw.Clone(),
                    Name = source.Name,
                    SongId = source.SongId,
                    Difficulty = source.Difficulty,
                    KeyAt = source.KeyAt,
                    ValueAt = source.ValueAt,
                    Score = source.Score,
                };

                if (byName.TryGetValue(entry.Name, out ushort id))
                {
                    WriteU16(entry.Raw, entry.KeyAt, id);
                    WriteU16(entry.Raw, entry.ValueAt, id);
                    entry.SongId = id;
                }

                copy[i] = entry;
            }
            return copy;
        }

        private static byte[][] PatchHistory(byte[][] records, Dictionary<ushort, string> oldIdToName,
                                             Dictionary<string, ushort> byName)
        {
            var copy = new byte[records.Length][];
            for (int i = 0; i < records.Length; i++)
            {
                byte[] record = (byte[])records[i].Clone();
                ushort old = U16(record, 0);
                if (oldIdToName.TryGetValue(old, out string name) && byName.TryGetValue(name, out ushort id))
                    WriteU16(record, 0, id);
                copy[i] = record;
            }
            return copy;
        }

        private static void AddUnique(List<byte[]> list, byte[] record)
        {
            if (IndexOf(list, record) < 0) list.Add(record);
        }

        private static int IndexOf(List<byte[]> list, byte[] record)
        {
            for (int i = 0; i < list.Count; i++)
                if (Same(list[i], record)) return i;
            return -1;
        }

        private static int IndexOf(byte[][] list, byte[] record)
        {
            for (int i = 0; i < list.Length; i++)
                if (Same(list[i], record)) return i;
            return -1;
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        private static bool Parse(byte[] data, int start, out Parsed parsed, out int end)
        {
            parsed = new Parsed();
            end = start;
            int length = data.Length;
            int pos = start;

            try
            {
                if (pos + 5 > length || data[pos] != 4) return false;
                pos++;
                int count = I32(data, pos);
                pos += 4;
                if (count < 0 || count > 4096) return false;
                var highs = new Entry[count];
                for (int i = 0; i < count; i++)
                {
                    if (pos + 8 >= length || data[pos] != 3) return false;
                    int entryStart = pos;
                    pos++;
                    int neg = I32(data, pos);
                    int chars = I32(data, pos + 4);
                    pos += 8;
                    if (neg >= -1 || chars < 0 || chars > 4096) return false;
                    int byteLength = -neg - 1;
                    if (byteLength < 0 || byteLength > 512 || pos + byteLength + 99 > length) return false;
                    int nameAt = pos;
                    string name = Encoding.UTF8.GetString(data, nameAt, byteLength);
                    pos += byteLength;
                    int keyAt = pos;
                    ushort id = U16(data, pos);
                    byte difficulty = data[pos + 2];
                    int valueAt = pos + 3;
                    ushort id2 = U16(data, valueAt);
                    byte difficulty2 = data[valueAt + 2];
                    if (id != id2 || difficulty != difficulty2) return false;
                    if (difficulty != 1 && difficulty != 2 && difficulty != 4 && difficulty != 8) return false;
                    pos = valueAt + 96;
                    int rawLength = pos - entryStart;
                    var raw = new byte[rawLength];
                    Array.Copy(data, entryStart, raw, 0, rawLength);

                    highs[i] = new Entry
                    {
                        Raw = raw,
                        Name = name,
                        SongId = id,
                        Difficulty = difficulty,
                        KeyAt = keyAt - entryStart,
                        ValueAt = valueAt - entryStart,
                        Score = U64(data, valueAt + 0x50),
                    };
                }

                if (pos + 1 > length || data[pos] != 2) return false;
                pos++;
                if (pos + 4 > length) return false;
                int capacity = I32(data, pos);
                pos += 4;
                if (capacity < 1 || capacity > (1 << 20)) return false;
                int slotsAt = pos;
                if ((long)pos + (long)capacity * 96 + 4 > length) return false;
                pos += capacity * 96;
                int used = I32(data, pos);
                pos += 4;
                if (used < 0 || used > capacity) return false;
                var history = new List<byte[]>();
                for (int i = 0; i < capacity; i++)
                {
                    int at = slotsAt + i * 96;
                    if (IsZero(data, at)) continue;
                    var record = new byte[96];
                    Array.Copy(data, at, record, 0, 96);
                    history.Add(record);
                }

                if (pos + 25 > length) return false;
                if (data[pos] != 2 || I32(data, pos + 1) != 8 || I64(data, pos + 5) != -1 ||
                    I32(data, pos + 13) != 0) return false;
                var tail = new byte[25];
                Array.Copy(data, pos, tail, 0, 25);
                pos += 25;
                parsed.High = highs;
                parsed.History = history.ToArray();
                parsed.Tail = tail;
                parsed.Capacity = capacity;
                end = pos;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static byte[] Build(List<Entry> highs, List<byte[]> history, int capacity, byte[] tail)
        {
            int length = 1 + 4;
            for (int i = 0; i < highs.Count; i++) length += highs[i].Raw.Length;
            length += 1 + 4 + capacity * 96 + 4 + tail.Length;
            var data = new byte[length];
            int pos = 0;
            data[pos++] = 4;
            PutI32(data, ref pos, highs.Count);

            for (int i = 0; i < highs.Count; i++)
            {
                Entry entry = highs[i];
                Array.Copy(entry.Raw, 0, data, pos, entry.Raw.Length);
                pos += entry.Raw.Length;
            }

            data[pos++] = 2;
            PutI32(data, ref pos, capacity);
            int slotsAt = pos;
            pos += capacity * 96;
            for (int i = 0; i < history.Count && i < capacity; i++)
            {
                int at = slotsAt + i * 96;
                Array.Copy(history[i], 0, data, at, 96);
            }
            PutI32(data, ref pos, history.Count);
            Array.Copy(tail, 0, data, pos, tail.Length);
            pos += tail.Length;
            return data;
        }

        private static void PutI32(byte[] data, ref int pos, int value)
        {
            data[pos] = (byte)value;
            data[pos + 1] = (byte)(value >> 8);
            data[pos + 2] = (byte)(value >> 16);
            data[pos + 3] = (byte)(value >> 24);
            pos += 4;
        }

        private static int I32(byte[] data, int at) =>
            data[at] | data[at + 1] << 8 | data[at + 2] << 16 | data[at + 3] << 24;

        private static long I64(byte[] data, int at)
        {
            long value = 0;
            for (int i = 7; i >= 0; i--) value = (value << 8) | data[at + i];
            return value;
        }

        private static ushort U16(byte[] data, int at) =>
            (ushort)(data[at] | data[at + 1] << 8);

        private static ulong U64(byte[] data, int at)
        {
            ulong value = 0;
            for (int i = 7; i >= 0; i--) value = (value << 8) | data[at + i];
            return value;
        }

        private static void WriteU16(byte[] data, int at, ushort value)
        {
            data[at] = (byte)value;
            data[at + 1] = (byte)(value >> 8);
        }

        private static bool IsZero(byte[] data, int at)
        {
            for (int i = 0; i < 96; i++)
                if (data[at + i] != 0) return false;
            return true;
        }
    }
}
