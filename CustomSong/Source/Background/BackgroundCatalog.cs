using System;
using System.Collections.Generic;

namespace CustomSong
{
    internal static class BackgroundCatalog
    {
        private static readonly string[] GameNames =
        {
            "Mindscape1Dark", "Mindscape1Light", "Mindscape2Dark", "Mindscape2Light",
            "Mindscape3Dusk", "Mindscape3Light", "Mindscape4", "Mindscape5Red",
            "Mindscape5Generic", "Albedo", "MechanicalAbstract", "GrandMechanical",
            "Cryogenic", "Ordirehv", "MeiStudio", "Enigma",
            "Mindscape2DarkFlashy", "MindscapeChaos", "Underwater", "B2Io",
            "B3Aria", "B3bAria", "Gothic", "GrandAbstract",
            "GrandCrystal", "MeiStudioOld", "CamelliaBoss", "CloudyMoody",
            "Fell", "MindscapeChaosBright", "Raine", "SpacePositive",
            "B10Tokonagi", "B7Fell", "Spooky", "B6Keats",
            "B4Ayame", "B4bLynn", "B6KeatsFinal", "B7bFell",
            "B8Raine", "B9FellV2", "IrisFlashy", "Japan",
            "MindscapeChaosBoss", "SliceOfLife", "SpookyToccata", "EdgyCool",
            "StreetBright", "Otherworldly", "Scifi",
            "TanoCParty", "TanoCRed", "TanoCHopeRewrites",
        };

        internal static bool TryGameIndex(string name, out int index)
        {
            index = -1;
            if (string.IsNullOrEmpty(name)) return false;

            for (int i = 0; i < GameNames.Length; i++)
            {
                if (string.Equals(GameNames[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    index = i;
                    return true;
                }
            }

            return false;
        }

        internal static string GameName(int index) =>
            index >= 0 && index < GameNames.Length ? GameNames[index] : null;

        internal struct Entry
        {
            internal IntPtr Material;
            internal string Video;
            internal string Still;
            internal int GameBackground;

            internal bool Said =>
                Material != IntPtr.Zero || Video != null || Still != null || GameBackground >= 0;
        }

        private static readonly Dictionary<string, Entry[]> ByBase =
            new Dictionary<string, Entry[]>(StringComparer.Ordinal);
        internal static int Count => ByBase.Count;
        internal static void Reset() => ByBase.Clear();

        internal static bool Add(ChartInfo info, out string reason)
        {
            reason = null;
            if (info.BackgroundPaths == null) return true;
            var entries = new Entry[ChartInfo.Difficulties];

            for (int d = 0; d < entries.Length; d++)
            {
                entries[d].GameBackground = -1;
                string path = info.BackgroundPaths[d];
                if (path == null) continue;

                if (TryGameIndex(path, out int game))
                {
                    entries[d].GameBackground = game;
                }
                else if (IsVideo(path)) entries[d].Video = path;
                else entries[d].Still = path;
            }

            ByBase[info.BaseName] = entries;
            return true;
        }

        internal static bool Find(IntPtr songInfo, int difficulty, out Entry entry, out string why)
        {
            entry = default(Entry);
            entry.GameBackground = -1;
            why = null;
            string baseName = JacketCatalog.NameOf(songInfo);
            if (baseName == null) return false;
            return Find(baseName, difficulty, out entry, out why);
        }

        internal static bool Find(string baseName, int difficulty, out Entry entry, out string why)
        {
            entry = default(Entry);
            entry.GameBackground = -1;
            why = null;
            if (string.IsNullOrEmpty(baseName)) return false;
            if (!ByBase.TryGetValue(baseName, out Entry[] entries)) return false;
            int chosen;
            if (difficulty >= 0 && difficulty < entries.Length)
            {
                chosen = difficulty;
            }
            else
            {
                for (int i = 0; i < entries.Length; i++)
                {
                    if (i == 0) continue;
                    if (entries[i].Material != entries[0].Material ||
                        entries[i].Video != entries[0].Video ||
                        entries[i].Still != entries[0].Still ||
                        entries[i].GameBackground != entries[0].GameBackground)
                    {
                        return false;
                    }
                }

                chosen = 0;
            }

            Entry found = entries[chosen];
            if (!found.Said) return false;

            if (found.GameBackground >= 0)
            {
                entry = found;
                return true;
            }

            if (found.Video != null)
            {
                IntPtr material = VideoBackground.Material(found.Video, out why);
                if (material == IntPtr.Zero) return false;
                found.Material = material;
                found.Video = null;
            }
            else if (found.Material == IntPtr.Zero && found.Still != null)
            {
                string path = found.Still;
                found.Still = null;
                IntPtr material = JacketFactory.Build(path, "background", out why);
                if (material == IntPtr.Zero)
                {
                    entries[chosen] = found;
                    return false;
                }

                found.Material = material;
            }

            entries[chosen] = found;
            entry = found;
            return true;
        }

        private static bool IsVideo(string path) =>
            string.Equals(System.IO.Path.GetExtension(path), ".mp4", StringComparison.OrdinalIgnoreCase);
    }
}
