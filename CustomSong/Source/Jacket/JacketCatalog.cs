using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CustomSong
{
    internal static class JacketCatalog
    {
        private static int SongInfoBaseName => Offsets.Song.BaseName;

        private static readonly Dictionary<string, IntPtr[]> ByBase =
            new Dictionary<string, IntPtr[]>(StringComparer.Ordinal);

        private static readonly Dictionary<string, IntPtr[]> ByBaseTextures =
            new Dictionary<string, IntPtr[]>(StringComparer.Ordinal);

        private static readonly Dictionary<string, string[]> Paths =
            new Dictionary<string, string[]>(StringComparer.Ordinal);
        private static readonly HashSet<string> Imported = new HashSet<string>(StringComparer.Ordinal);
        internal static string PlayingBase;
        internal static int PlayingDifficulty = -1;
        internal static IntPtr ChartTextture;
        internal static IntPtr ChartGuid;

        private static readonly Dictionary<string, string> TexttureFiles =
            new Dictionary<string, string>(StringComparer.Ordinal);

        internal static string PathOfTextture(IntPtr texture)
        {
            if (texture == IntPtr.Zero) return null;
            return TexttureFiles.TryGetValue($"{texture.ToInt64()}", out string path) ? path : null;
        }

        internal static string ChartImagePath;

        private sealed class PendingLoad
        {
            internal IntPtr Reference;
            internal IntPtr Value;
            internal bool Background;
            internal bool Textture;
        }

        private static readonly List<PendingLoad> PendingLoads = new List<PendingLoad>();

        internal static void WarmAll()
        {
            if (Interlocked.Exchange(ref _warming, 1) == 1) return;
            var paths = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string[] byDifficulty in Paths.Values)
            {
                for (int d = 0; d < byDifficulty.Length; d++)
                {
                    string path = byDifficulty[d];
                    if (path != null && seen.Add(path)) paths.Add(path);
                }
            }

            if (paths.Count == 0)
            {
                _warming = 0;
                return;
            }

            Task.Run(() =>
            {
                try
                {
                    int lanes = Math.Max(1, Math.Min(3, Environment.ProcessorCount / 2));
                    var options = new ParallelOptions { MaxDegreeOfParallelism = lanes };

                    Parallel.ForEach(paths, options, path =>
                    {
                        MainThread.DecodeAndBuild(
                            () => JacketFactory.DecodeFile(path, out _),
                            image => JacketFactory.BuildFrom(image, path, "jacket", out _));
                    });
                }
                finally
                {
                    _warming = 0;
                }
            });
        }

        private static int _warming;
        internal static int Count => Paths.Count;

        internal static void Reset()
        {
            ByBase.Clear();
            ByBaseTextures.Clear();
            Paths.Clear();
            Imported.Clear();
            ChartArrays.Clear();
            TexttureFiles.Clear();
            ChartTextture = IntPtr.Zero;
            ChartImagePath = null;
            _warming = 0;
            Disarm();
        }

        internal static long Asked, Claimed;
        private static int ChartInfoSize => Offsets.Chart.Size;

        private static readonly List<(IntPtr Charts, ChartInfo Info)> ChartArrays =
            new List<(IntPtr, ChartInfo)>();

        internal static void RegisterCharts(IntPtr charts, ChartInfo info)
        {
            if (info == null || !Memory.LooksLikeObject(charts)) return;
            ChartArrays.Add((charts, info));
        }

        internal static bool FindByChart(IntPtr chartInfo, out IntPtr material)
        {
            material = IntPtr.Zero;
            if (!Memory.LooksLikeObject(chartInfo)) return false;

            foreach ((IntPtr charts, ChartInfo info) in ChartArrays)
            {
                IntPtr first = charts + Offsets.Runtime.ArrayDataOffset;
                for (int d = 0; d < ChartInfo.Difficulties; d++)
                {
                    if (first + d * ChartInfoSize != chartInfo) continue;
                    IntPtr[] byDifficulty = Materials(info.BaseName);
                    if (byDifficulty == null) return false;
                    material = At(byDifficulty, d);
                    return material != IntPtr.Zero;
                }
            }

            string id = Memory.Text(Memory.Ptr(chartInfo), 128);
            if (id == null) return false;
            if (!Offsets.Ready) return false;
            int at = SongCatalog.DifficultyIndexOf(Memory.U8(chartInfo + Offsets.Chart.Difficulty));
            if (at < 0) return false;

            if (PlayingBase != null && SongCatalog.TryByName(PlayingBase, out ChartInfo playing) &&
                playing.ChartNames != null && at < playing.ChartNames.Length &&
                string.Equals(playing.ChartNames[at], id, StringComparison.Ordinal))
            {
                IntPtr[] byName = Materials(playing.BaseName);
                if (byName != null)
                {
                    material = At(byName, at);
                    if (material != IntPtr.Zero) return true;
                }
            }

            if (!CurrentSong.TryReadSong(out IntPtr playingSong))
            {
                ModLog.Warn($"no song is selected to match the chart '{id}' against; the game's own " +
                                 "picture is used");
                return false;
            }

            if (!SongCatalog.ById.TryGetValue(Memory.U16(playingSong + Offsets.Song.Id), out ChartInfo owner))
                return false;

            if (owner.ChartNames[at] != id)
            {
                ModLog.Warn($"the song being played does not file a chart called '{id}' at this " +
                                 "difficulty; the game's own picture is used");
                return false;
            }

            IntPtr[] ownerMaterials = Materials(owner.BaseName);
            if (ownerMaterials == null) return false;
            material = At(ownerMaterials, at);
            return material != IntPtr.Zero;
        }

        internal static void RememberChart(string name)
        {
            PlayingBase = null;
            PlayingDifficulty = -1;
            if (string.IsNullOrEmpty(name) || !name.EndsWith(".spc", StringComparison.Ordinal))
                return;
            int end = name.Length - ".spc".Length;
            if (end < 2) return;
            char last = name[end - 1];
            if (last < '0' || last > '3') return;
            PlayingBase = name.Substring(0, end - 1);
            PlayingDifficulty = last - '0';
        }

        internal static void ForgetPlayingSong()
        {
            PlayingBase = null;
            PlayingDifficulty = -1;
        }

        private static IntPtr At(IntPtr[] materials, int difficulty)
        {
            if (difficulty >= 0 && difficulty < materials.Length) return materials[difficulty];
            IntPtr only = IntPtr.Zero;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] == IntPtr.Zero) return IntPtr.Zero;
                if (i == 0) only = materials[i];
                else if (materials[i] != only) return IntPtr.Zero;
            }

            return only;
        }

        internal static bool Add(ChartInfo info, out string reason)
        {
            reason = null;
            Imported.Add(info.BaseName);
            Paths[info.BaseName] = info.JacketPaths;
            ByBase.Remove(info.BaseName);
            ByBaseTextures.Remove(info.BaseName);

            for (int d = 0; d < ChartInfo.Difficulties; d++)
            {
                string path = info.JacketPaths[d];
                if (path != null && System.IO.File.Exists(path)) continue;
                reason = $"difficulty {d} has no picture";
                return false;
            }

            return true;
        }

        internal static bool FindTextture(IntPtr songInfo, out IntPtr texture)
        {
            texture = IntPtr.Zero;
            string baseName = NameOf(songInfo);
            if (baseName == null) return false;
            IntPtr[] textures = Texttures(baseName);
            if (textures != null)
            {
                texture = At(textures, CurrentSong.Difficulty());
                if (texture != IntPtr.Zero) return true;
            }

            return false;
        }

        internal static bool FindByChartTextture(IntPtr chartInfo, out IntPtr texture)
        {
            texture = IntPtr.Zero;
            if (!Memory.LooksLikeObject(chartInfo)) return false;

            foreach ((IntPtr charts, ChartInfo info) in ChartArrays)
            {
                IntPtr first = charts + Offsets.Runtime.ArrayDataOffset;
                for (int d = 0; d < ChartInfo.Difficulties; d++)
                {
                    if (first + d * ChartInfoSize != chartInfo) continue;
                    IntPtr[] byDifficulty = Texttures(info.BaseName);
                    if (byDifficulty == null) return false;
                    texture = At(byDifficulty, d);
                    if (texture == IntPtr.Zero) return false;
                    ChartImagePath = Paths.TryGetValue(info.BaseName, out string[] chartPaths) &&
                                     d < chartPaths.Length ? chartPaths[d] : null;
                    return true;
                }
            }

            string id = Memory.Text(Memory.Ptr(chartInfo), 128);
            if (id == null) return false;
            if (!Offsets.Ready) return false;
            int at = SongCatalog.DifficultyIndexOf(Memory.U8(chartInfo + Offsets.Chart.Difficulty));
            if (at < 0) return false;

            if (PlayingBase != null && SongCatalog.TryByName(PlayingBase, out ChartInfo playing) &&
                playing.ChartNames != null && at < playing.ChartNames.Length &&
                string.Equals(playing.ChartNames[at], id, StringComparison.Ordinal))
            {
                IntPtr[] byName = Texttures(playing.BaseName);
                if (byName != null)
                {
                    texture = At(byName, at);
                    if (texture != IntPtr.Zero)
                    {
                        ChartImagePath = Paths.TryGetValue(playing.BaseName, out string[] playingPaths) &&
                                         at < playingPaths.Length ? playingPaths[at] : null;
                        return true;
                    }
                }
            }

            if (!CurrentSong.TryReadSong(out IntPtr playingSong)) return false;
            if (!SongCatalog.ById.TryGetValue(Memory.U16(playingSong + Offsets.Song.Id), out ChartInfo owner))
                return false;
            if (owner.ChartNames[at] != id) return false;
            IntPtr[] ownerTextures = Texttures(owner.BaseName);
            if (ownerTextures == null) return false;
            texture = At(ownerTextures, at);
            if (texture == IntPtr.Zero) return false;
            ChartImagePath = Paths.TryGetValue(owner.BaseName, out string[] ownerPaths) &&
                             at < ownerPaths.Length ? ownerPaths[at] : null;
            return true;
        }

        private static IntPtr[] Texttures(string baseName)
        {
            if (ByBaseTextures.TryGetValue(baseName, out IntPtr[] built)) return built;
            if (!Paths.TryGetValue(baseName, out string[] paths)) return null;
            var textures = new IntPtr[ChartInfo.Difficulties];
            var made = new Dictionary<string, IntPtr>(StringComparer.Ordinal);

            for (int d = 0; d < textures.Length; d++)
            {
                string path = paths[d];
                if (path == null) continue;

                if (!made.TryGetValue(path, out IntPtr texture))
                {
                    texture = JacketFactory.Textture(path, out string why);
                    made[path] = texture;
                    if (texture != IntPtr.Zero) TexttureFiles[$"{texture.ToInt64()}"] = path;
                    if (texture == IntPtr.Zero)
                    {
                        ModLog.Warn($"jacket texture '{System.IO.Path.GetFileName(path)}' could not be " +
                                    "built: " + why);
                    }
                }

                textures[d] = texture;
            }

            ByBaseTextures[baseName] = textures;
            return textures;
        }

        private static IntPtr[] Materials(string baseName)
        {
            if (ByBase.TryGetValue(baseName, out IntPtr[] built)) return built;
            if (!Paths.TryGetValue(baseName, out string[] paths)) return null;
            var materials = new IntPtr[ChartInfo.Difficulties];
            var made = new Dictionary<string, IntPtr>(StringComparer.Ordinal);

            for (int d = 0; d < materials.Length; d++)
            {
                string path = paths[d];
                if (path == null) continue;

                if (!made.TryGetValue(path, out IntPtr material))
                {
                    material = JacketFactory.Build(path, out string why);
                    made[path] = material;

                    if (material == IntPtr.Zero)
                        {
                        ModLog.Warn($"jacket '{System.IO.Path.GetFileName(path)}' could not be " +
                                           "built: " + why);
                        }
                }

                materials[d] = material;
            }

            ByBase[baseName] = materials;
            return materials;
        }

        internal static bool IsOurs(IntPtr songInfo)
        {
            string baseName = NameOf(songInfo);
            return baseName != null && Imported.Contains(baseName);
        }

        internal static string NameOf(IntPtr songInfo)
        {
            if (!Offsets.Ready) return null;
            if (!Memory.LooksLikeObject(songInfo)) return null;
            return Memory.Text(Memory.Ptr(songInfo + SongInfoBaseName), 128);
        }

        internal static bool Find(IntPtr songInfo, out IntPtr material)
        {
            material = IntPtr.Zero;
            string baseName = NameOf(songInfo);
            if (baseName == null) return false;
            IntPtr[] materials = Materials(baseName);
            if (materials != null)
            {
                material = At(materials, CurrentSong.Difficulty());
                if (material != IntPtr.Zero)
                {
                    Asked++;
                    return true;
                }
            }

            if (Imported.Contains(baseName))
            {
                Hooks.ApaAsked++;
                ModLog.Warn($"jacket asked for '{baseName}' - ours, but no picture was available " +
                                 "for the selected difficulty");
            }

            return false;
        }

        internal static void Arm(IntPtr reference, IntPtr material, bool background, bool textture = false)
        {
            if (reference == IntPtr.Zero) return;

            for (int i = PendingLoads.Count - 1; i >= 0; i--)
                if (PendingLoads[i].Reference == reference) PendingLoads.RemoveAt(i);
            if (PendingLoads.Count >= 32) PendingLoads.RemoveAt(0);
            PendingLoads.Add(new PendingLoad
            {
                Reference = reference,
                Value = material,
                Background = background,
                Textture = textture,
            });
        }

        internal static void Disarm() => PendingLoads.Clear();

        internal static void Disarm(IntPtr reference)
        {
            if (reference == IntPtr.Zero)
            {
                PendingLoads.Clear();
                return;
            }

            for (int i = PendingLoads.Count - 1; i >= 0; i--)
                if (PendingLoads[i].Reference == reference) PendingLoads.RemoveAt(i);
        }

        private static bool _saidClaimMiss;
        private static int _claimsSaid;

        internal static bool Lookup(IntPtr reference, out IntPtr value)
        {
            value = IntPtr.Zero;
            if (reference == IntPtr.Zero) return false;

            for (int i = PendingLoads.Count - 1; i >= 0; i--)
            {
                if (PendingLoads[i].Reference != reference || !PendingLoads[i].Textture) continue;
                value = PendingLoads[i].Value;
                return true;
            }
            return false;
        }

        internal static int PendingCount => PendingLoads.Count;

        internal static bool TryClaim(IntPtr reference, out IntPtr material, out bool background)
        {
            material = IntPtr.Zero;
            background = false;

            for (int i = 0; i < PendingLoads.Count; i++)
            {
                if (PendingLoads[i].Reference != reference) continue;
                material = PendingLoads[i].Value;
                background = PendingLoads[i].Background;
                PendingLoads.RemoveAt(i);
                Claimed++;
                if (_claimsSaid < 6)
                {
                    _claimsSaid++;
                }
                return true;
            }

            if (PendingLoads.Count > 0 && !_saidClaimMiss)
            {
                _saidClaimMiss = true;
            }

            return false;
        }
    }
}
