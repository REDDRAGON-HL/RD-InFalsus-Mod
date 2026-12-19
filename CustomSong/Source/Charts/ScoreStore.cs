using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace CustomSong
{
    internal static unsafe class ScoreStore
    {
        private static int SaveContainer = Offsets.Unresolved;
        private static int FieldFullPath = Offsets.Unresolved;
        private const string FileName = "cs.sav";
        private const string TempFileName = "cs_temp.sav";
        private static bool _resolved;
        internal static IntPtr Table;
        internal static IntPtr Container;
        internal static string FilePath;
        internal static long Reads, Served, Updates, Merged, Saves;
        internal static long Late;
        internal static long EncounterWrites, EncounterDropped;
        internal static bool EncounterRan;
        private static bool _writeFailed;
        private static IntPtr _tableHandle;
        internal static bool Ready => Table != IntPtr.Zero;

        internal static void Refile()
        {
            if (!Ready) return;
            long before = ScoreKeys.Refiled;
            ScoreKeys.Migrate(Table);
            if (ScoreKeys.Refiled > before)
            {
            }
        }

        internal static bool IsOurs(IntPtr songInfo)
        {
            if (songInfo == IntPtr.Zero) return false;
            if (!Offsets.Ready) return false;
            return SongCatalog.CustomSongIds.Contains(Memory.U16(songInfo + Offsets.Song.Id));
        }

        internal static bool HasAny(IntPtr songInfo)
        {
            if (!Ready || songInfo == IntPtr.Zero) return false;
            return WithResults.Contains(Memory.U16(songInfo + Offsets.Song.Id));
        }

        private static readonly HashSet<ushort> WithResults = new HashSet<ushort>();
        internal static int ResultCount => WithResults.Count;

        internal static void ScanResults(IntPtr songData)
        {
            WithResults.Clear();
            if (!Ready || !Offsets.Ready || songData == IntPtr.Zero) return;
            IntPtr songs = Memory.Ptr(songData + Offsets.SongData.AllSongs);
            if (!Memory.LooksLikeObject(songs)) return;
            int count = Memory.I32(songs + Offsets.Runtime.ArrayLength);
            int size = Offsets.Song.Size;
            int found = 0;
            if (size <= 0) return;

            foreach (ushort id in SongCatalog.CustomSongIds)
            {
                if (id >= count) continue;
                IntPtr slot = songs + Offsets.Runtime.ArrayDataOffset + id * size;
                if (!Hooks.StoredHasAny(Table, slot)) continue;
                WithResults.Add(id);
                found++;
            }
        }

        internal static void NoteResult(IntPtr songInfo)
        {
            if (songInfo == IntPtr.Zero) return;
            WithResults.Add(Memory.U16(songInfo + Offsets.Song.Id));
        }

        internal static void Prepare()
        {
            if (Ready) return;

            try
            {
                IntPtr save = PlayerSave();
                int containerField = FieldResolver.Field("_qI", "_hOb");
                if (containerField < 0) { PrepareFailed("no field"); return; }
                SaveContainer = containerField;
                IntPtr official = save == IntPtr.Zero ? IntPtr.Zero : Memory.Ptr(save + SaveContainer);
                if (!Memory.LooksLikeObject(official))
                {
                    ModLog.Error("the game's save could not be reached; the custom songs' scores " +
                                      "will not be read or saved");
                    return;
                }

                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(official);
                if (!Resolve(klass)) { PrepareFailed("no field"); return; }

                string officialPath = Memory.Text(Memory.Ptr(official + FieldFullPath), 512);
                string folder = officialPath == null ? null : Path.GetDirectoryName(officialPath);
                if (string.IsNullOrEmpty(folder))
                {
                    ModLog.Error("the save folder could not be read; the custom songs' scores " +
                                      "will not be read or saved");
                    return;
                }

                string path = Path.Combine(folder, FileName);
                bool exists = File.Exists(path);
                byte[] raw = exists ? ReadBytes(path) : null;
                IntPtr table = raw != null && raw.Length > 0 ? Deserialize(raw) : IntPtr.Zero;
                byte[] results = table != IntPtr.Zero ? raw : null;
                bool converted = false;

                if (raw != null && raw.Length > 0 && table == IntPtr.Zero &&
                    LegacyResults.TryExtract(raw, out byte[] oldSlice, out int _, out int _))
                {
                    IntPtr oldTable = Deserialize(oldSlice);
                    if (oldTable != IntPtr.Zero)
                    {
                        table = oldTable;
                        results = oldSlice;
                        converted = true;
                        ModLog.Load("custom results: read the old cs.sav results container");
                    }
                }

                if (exists && table == IntPtr.Zero)
                {
                    string aside = path + ".unreadable";
                    try { if (File.Exists(aside)) File.Delete(aside); File.Move(path, aside); }
                    catch (Exception e)
                    {
                        ModLog.Warn("the unreadable custom results file could not be moved aside: " +
                                    ModLog.Describe(e));
                    }

                    ModLog.Warn("the custom results file could not be read; it was moved to '" +
                                aside + "' and a new one will be written");
                    exists = false;
                    raw = null;
                    results = null;
                }

                if (table == IntPtr.Zero)
                {
                    table = NewResults();
                    if (table == IntPtr.Zero) { PrepareFailed("no table"); return; }
                }

                Root(ref _tableHandle, table);
                string failed = SelfCheck(table);
                if (failed != null) { PrepareFailed(failed); return; }

                Container = table;
                Table = table;
                FilePath = path;
                SelfRoundtrip(table);
                if (!exists || converted) Save();
                ScoreKeys.Migrate(table);
                if (ScoreKeys.Refiled > 0)
                {
                    Save();
                }
            }
            catch (Exception e)
            {
                PrepareFailed(ModLog.Describe(e));
            }
        }

        private static void PrepareFailed(string why) =>
            ModLog.Error("the custom results could not be prepared; the custom songs' scores " +
                              "will not be read or saved: " + why);

        private static IntPtr PlayerSave()
        {
            IntPtr klass = FieldResolver.ClassPointer("_qI");
            if (klass == IntPtr.Zero) return IntPtr.Zero;
            IntPtr statics = FieldResolver.Statics(klass);
            if (statics == IntPtr.Zero) return IntPtr.Zero;
            IntPtr save = Memory.Ptr(statics);
            return Memory.LooksLikeObject(save) ? save : IntPtr.Zero;
        }

        private static void Root(ref IntPtr handle, IntPtr obj)
        {
            if (handle != IntPtr.Zero || obj == IntPtr.Zero) return;

            try
            {
                handle = Il2CppInterop.Runtime.IL2CPP.il2cpp_gchandle_new(obj, false);
                IntPtr back = Il2CppInterop.Runtime.IL2CPP.il2cpp_gchandle_get_target(handle);
                if (back != obj)
                {
                    ModLog.Warn($"a gc handle answered with 0x{back.ToInt64():X} for an object at " +
                                     $"0x{obj.ToInt64():X}; the custom results are not safe this session");
                }
            }
            catch (Exception e)
            {
                ModLog.Warn("an object could not be rooted: " + ModLog.Describe(e));
            }
        }

        private static string SelfCheck(IntPtr table)
        {
            IntPtr klass = FieldResolver.ClassPointer("GameResultsV4");
            IntPtr method = klass == IntPtr.Zero ? IntPtr.Zero : MethodOn(klass, "TryGetResult", 3);
            if (method == IntPtr.Zero) return "no self-test (the record reader could not be found)";

            try
            {
                byte* song = stackalloc byte[Offsets.Song.Size];
                for (int i = 0; i < Offsets.Song.Size; i++) song[i] = 0;
                *(IntPtr*)(song + Offsets.Song.BaseName) = Str("Custom Song self test");
                byte difficulty = 1;
                int record = FieldResolver.ValueSize("GameResultV4");
                if (record <= 0) return "no self-test (the result record's size could not be asked of the game)";
                byte* result = stackalloc byte[record];
                IntPtr* args = stackalloc IntPtr[3];
                args[0] = (IntPtr)song;
                args[1] = (IntPtr)(&difficulty);
                args[2] = (IntPtr)result;
                IntPtr raised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, table, (void**)args, ref raised);
                if (raised != IntPtr.Zero) return "the table failed its self-test: " + Raised.Text(raised);
                return null;
            }
            catch (Exception e)
            {
                return "the self-test could not be run: " + ModLog.Describe(e);
            }
        }

        internal static void Save()
        {
            if (Table == IntPtr.Zero || string.IsNullOrEmpty(FilePath)) return;
            try
            {
                byte[] bytes = SerializeTable(Table, out string why);
                if (bytes == null)
                {
                    SaveFailed(why);
                    return;
                }

                string path = FilePath;
                string temp = Path.Combine(Path.GetDirectoryName(path), TempFileName);
                try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception) { }
                File.WriteAllBytes(temp, bytes);
                File.Move(temp, path, true);
                Saves++;
                _writeFailed = false;
            }
            catch (Exception e)
            {
                SaveFailed(ModLog.Describe(e));
            }
        }

        private static byte[] SerializeTable(IntPtr table, out string why)
        {
            why = null;
            IntPtr serializer = MemoryPackSerializer();
            IntPtr definition = serializer == IntPtr.Zero
                ? IntPtr.Zero
                : MethodOn(serializer, "Serialize", 2, genericOnly: true);
            if (definition == IntPtr.Zero)
            {
                why = "MemoryPackSerializer.Serialize could not be found";
                return null;
            }

            IntPtr tableClass = FieldResolver.ClassPointer("GameResultsV4");
            IntPtr method = MethodResolver.InflatedMethod(serializer, definition, "MemoryPackSerializer",
                                                          "Serialize", tableClass);
            if (method == IntPtr.Zero)
            {
                why = "MemoryPackSerializer.Serialize could not be instantiated for GameResultsV4";
                return null;
            }

            IntPtr value = table;
            IntPtr* args = stackalloc IntPtr[2];
            args[0] = (IntPtr)(&value);
            args[1] = SerializerOptions();
            IntPtr raised = IntPtr.Zero;
            IntPtr array = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                method, IntPtr.Zero, (void**)args, ref raised);
            if (raised != IntPtr.Zero)
            {
                why = "serialize raised: " + Raised.Text(raised);
                return null;
            }
            if (!Memory.LooksLikeObject(array))
            {
                why = "serialize answered with nothing";
                return null;
            }

            int length = Memory.I32(array + Offsets.Runtime.ArrayLength);
            if (length <= 0 || length > 32 * 1024 * 1024)
            {
                why = $"serialize answered with a bad length {length} (class {Memory.ClassName(array)})";
                return null;
            }

            var bytes = new byte[length];
            System.Runtime.InteropServices.Marshal.Copy(array + Offsets.Runtime.ArrayDataOffset,
                                                         bytes, 0, length);
            return bytes;
        }

        private static void SelfRoundtrip(IntPtr table)
        {
            byte[] bytes = SerializeTable(table, out string why);
            if (bytes == null)
            {
                ModLog.Warn("custom results: the save format check failed: " + why);
                return;
            }

            IntPtr back = Deserialize(bytes);
            string failed = back == IntPtr.Zero ? "it read back as nothing" : SelfCheck(back);
            if (failed != null)
            {
                ModLog.Warn($"custom results: the save format check failed on the way back ({bytes.Length} byte(s)): {failed}");
            }
            else
            {
            }
        }

        private static void SaveFailed(string why)
        {
            if (_writeFailed) return;
            _writeFailed = true;
            ModLog.Warn("the custom results file could not be written: " + why);
        }

        private static byte[] ReadBytes(string path)
        {
            try
            {
                return File.ReadAllBytes(path);
            }
            catch (Exception e)
            {
                ModLog.Warn($"reading {FileName} failed: {ModLog.Describe(e)}");
                return null;
            }
        }

        private static IntPtr Deserialize(byte[] bytes)
        {
            IntPtr tableClass = FieldResolver.ClassPointer("GameResultsV4");
            if (tableClass == IntPtr.Zero)
            {
                ModLog.Warn("GameResultsV4 could not be found; the custom results file cannot be read");
                return IntPtr.Zero;
            }

            IntPtr serializer = MemoryPackSerializer();
            if (serializer == IntPtr.Zero)
            {
                ModLog.Warn("MemoryPackSerializer could not be found; the custom results file " +
                                 "cannot be read");
                return IntPtr.Zero;
            }

            IntPtr definition = MethodOn(serializer, "Deserialize", 3, genericOnly: true);
            if (definition == IntPtr.Zero)
            {
                ModLog.Warn("MemoryPackSerializer.Deserialize could not be found; the custom " +
                                 "results file cannot be read");
                return IntPtr.Zero;
            }

            IntPtr method = MethodResolver.InflatedMethod(serializer, definition, "MemoryPackSerializer",
                                                          "Deserialize", tableClass);
            if (method == IntPtr.Zero)
            {
                ModLog.Warn("MemoryPackSerializer.Deserialize could not be instantiated for GameResultsV4");
                return IntPtr.Zero;
            }

            IntPtr value = IntPtr.Zero;
            fixed (byte* data = bytes)
            {
                byte* span = stackalloc byte[Offsets.Runtime.SpanSize];
                *(IntPtr*)span = (IntPtr)data;
                *(int*)(span + Offsets.Runtime.SpanLength) = bytes.Length;
                IntPtr* args = stackalloc IntPtr[3];
                args[0] = (IntPtr)span;
                args[1] = (IntPtr)(&value);
                args[2] = SerializerOptions();
                IntPtr raised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, IntPtr.Zero, (void**)args, ref raised);
                if (raised != IntPtr.Zero)
                    ModLog.Warn($"reading {FileName} raised: {Raised.Text(raised)}");
            }

            if (value == IntPtr.Zero) ModLog.Warn($"reading {FileName} answered with nothing");
            return Memory.LooksLikeObject(value) ? value : IntPtr.Zero;
        }

        private static IntPtr MemoryPackSerializer()
        {
            IntPtr serializer = FieldResolver.ClassPointer("MemoryPackSerializer");
            if (serializer == IntPtr.Zero)
                serializer = Il2CppInterop.Runtime.IL2CPP.GetIl2CppClass("MemoryPack.dll", "MemoryPack",
                                                                       "MemoryPackSerializer");
            return serializer;
        }

        private static IntPtr SerializerOptions()
        {
            IntPtr klass = FieldResolver.ClassPointer("_qI");
            if (klass == IntPtr.Zero) return IntPtr.Zero;
            IntPtr statics = FieldResolver.Statics(klass);
            if (statics == IntPtr.Zero) return IntPtr.Zero;
            int at = FieldResolver.Field("_qI", "_GOb");
            return at < 0 ? IntPtr.Zero : Memory.Ptr(statics + at);
        }

        private static IntPtr NewResults()
        {
            IntPtr klass = FieldResolver.ClassPointer("GameResultsV4");
            if (klass == IntPtr.Zero)
            {
                ModLog.Warn("GameResultsV4 could not be found, so an empty table cannot be made");
                return IntPtr.Zero;
            }

            IntPtr method = MethodOn(klass, "Create", 0);
            if (method == IntPtr.Zero)
            {
                ModLog.Warn("GameResultsV4.Create could not be found");
                return IntPtr.Zero;
            }

            IntPtr raised = IntPtr.Zero;
            IntPtr table = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, IntPtr.Zero, null, ref raised);
            if (raised != IntPtr.Zero)
            {
                ModLog.Warn($"making an empty result table raised: {Raised.Text(raised)}");
                return IntPtr.Zero;
            }
            return table;
        }

        private static bool _fieldsMissing;

        private static bool Resolve(IntPtr containerClass)
        {
            if (_fieldsMissing) return false;
            if (_resolved) return true;
            _resolved = true;
            FieldFullPath = FieldOn(containerClass, "_nOb");

            if (FieldFullPath < 0)
            {
                _fieldsMissing = true;
                return false;
            }

            return true;
        }

        private static int FieldOn(IntPtr klass, string name)
        {
            if (klass == IntPtr.Zero) return -1;

            try
            {
                IntPtr field = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_field_from_name(klass, name);
                if (field == IntPtr.Zero)
                {
                    ModLog.Error($"{name}: no usable field by that name in this build");
                    return -1;
                }

                int offset = (int)Il2CppInterop.Runtime.IL2CPP.il2cpp_field_get_offset(field);
                if (offset <= 0)
                {
                    ModLog.Error($"{name}: no usable field by that name in this build");
                    return -1;
                }

                return offset;
            }
            catch (Exception)
            {
                ModLog.Error($"{name}: no usable field by that name in this build");
                return -1;
            }
        }

        internal static IntPtr MethodOn(IntPtr klass, string name, int parameters, bool genericOnly = false)
        {
            if (klass == IntPtr.Zero) return IntPtr.Zero;
            IntPtr iter = IntPtr.Zero;
            IntPtr method;
            while ((method = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_methods(klass, ref iter)) != IntPtr.Zero)
            {
                if (Il2CppInterop.Runtime.IL2CPP.il2cpp_method_get_name_(method) != name) continue;
                if ((int)Il2CppInterop.Runtime.IL2CPP.il2cpp_method_get_param_count(method) != parameters) continue;
                if (genericOnly && !Il2CppInterop.Runtime.IL2CPP.il2cpp_method_is_generic(method)) continue;
                return method;
            }
            return IntPtr.Zero;
        }

        private static IntPtr Str(string text) =>
            Il2CppInterop.Runtime.IL2CPP.ManagedStringToIl2Cpp(text);
    }
}
