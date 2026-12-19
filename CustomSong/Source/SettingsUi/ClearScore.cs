using System;
using System.Reflection;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.InteropTypes;

namespace CustomSong
{
    internal static unsafe class ClearScore
    {
        private static IntPtr _bodyText;
        private static IntPtr _bodyHandle;
        private static bool _pressed;
        private static bool _said;

        internal static void AfterMenuBuilt(Il2CppObjectBase __instance)
        {
            try
            {
                IntPtr container = HarmonyHooks.Pointer(__instance);
                if (!Memory.LooksLikeObject(container)) return;
                IntPtr body = HelpRow.Add(container, Caption, Slot());
                if (body == IntPtr.Zero) return;

                if (_bodyHandle != IntPtr.Zero)
                    Il2CppInterop.Runtime.IL2CPP.il2cpp_gchandle_free(_bodyHandle);
                _bodyText = body;
                _bodyHandle = Il2CppInterop.Runtime.IL2CPP.il2cpp_gchandle_new(body, false);

                if (!_said)
                {
                    _said = true;
                }
            }
            catch (Exception e)
            {
                ModLog.Warn("clear score: the row could not be added: " + ModLog.Describe(e));
            }
        }

        private const string Caption = "清除成绩";

        private static string Slot()
        {
            try
            {
                if (!CurrentSong.TryRead(out IntPtr song, out int difficulty)) return "";
                string name = Memory.Text(Memory.Ptr(song + Offsets.Song.BaseName), 128);
                if (string.IsNullOrEmpty(name)) return "";
                string[] flags = { "4-KEY", "NO-SPEED", "6-KEY", "FBD" };
                return $"{name}  [{flags[difficulty]}]";
            }
            catch (Exception)
            {
                return "";
            }
        }

        internal static bool Install()
        {
            MethodInfo built = HarmonyHooks.Target("TutorialReplayContainer", "_SH", "ifapp.Game.Scenes");
            if (built == null)
            {
                ModLog.Warn("clear score: the help menu was not found; the row cannot be added");
                return false;
            }

            bool patched = HarmonyHooks.Patch(built, null,
                HarmonyHooks.Handler(typeof(ClearScore), nameof(AfterMenuBuilt)));
            return patched && InstallAnswer();
        }

        private static bool InstallAnswer()
        {
            MethodInfo press = HarmonyHooks.Target("TutorialReplayContainer._vb", "_ci",
                                                   "ifapp.Game.Scenes");
            if (press == null)
            {
                ModLog.Warn("clear score: the menu's press handler was not found; the row " +
                                   "cannot be told apart");
                return false;
            }

            bool patched = HarmonyHooks.Patch(press, null,
                HarmonyHooks.Handler(typeof(ClearScore), nameof(AfterPress)));
            return patched && InstallConfirm();
        }

        private static bool InstallConfirm()
        {
            MethodInfo confirm = HarmonyHooks.Target("TutorialReplayContainer._vb", "_Ci",
                                                     "ifapp.Game.Scenes");
            if (confirm == null)
            {
                ModLog.Warn("clear score: the box's confirm handler was not found; a yes will " +
                                   "clear nothing");
                return false;
            }

            bool patched = HarmonyHooks.Patch(confirm, null,
                HarmonyHooks.Handler(typeof(ClearScore), nameof(AfterConfirm)));
            return patched;
        }

        private static void AfterConfirm(Il2CppObjectBase __instance)
        {
            try
            {
                IntPtr closure = HarmonyHooks.Pointer(__instance);
                if (closure == IntPtr.Zero) return;
                if (!_pressed || !HelpRow.Pressed(closure, _bodyText)) return;
                Forget();
            }
            catch (Exception e)
            {
                ModLog.Warn("clear score: the score could not be cleared: " + ModLog.Describe(e));
            }
        }

        private static ushort _songId;
        private static byte _flag;
        private static bool _aimed;
        private static byte[] _key;

        private static void Remember()
        {
            _aimed = false;

            try
            {
                IntPtr scene = Hooks.SongSelect;
                if (!Memory.LooksLikeObject(scene))
                {
                    ModLog.Warn("clear score: the song-select page is not up; the row will do nothing");
                    return;
                }

                ushort id = Memory.U16(scene + SelectedId);
                byte flag = Memory.U8(scene + SelectedDifficulty);

                if ((flag & 0x0F) == 0 || (flag & 0xF0) != 0)
                {
                    ModLog.Warn($"clear score: the page's difficulty byte is {flag:X2}; " +
                                       "the row will do nothing");
                    return;
                }

                if (id == 0)
                {
                    ModLog.Warn("clear score: the page has no song selected; the row will do nothing");
                    return;
                }

                IntPtr record = Record(scene, id);
                if (record == IntPtr.Zero)
                {
                    ModLog.Warn($"clear score: song {id} is not in the page's list; " +
                                       "the row will do nothing");
                    return;
                }

                _songId = id;
                _flag = flag;
                var key = new byte[0x10];
                BitConverter.GetBytes(Memory.Ptr(record + Offsets.Song.BaseName).ToInt64()).CopyTo(key, 0);
                BitConverter.GetBytes(id).CopyTo(key, 8);
                key[0xA] = flag;
                _key = key;
                _aimed = true;
            }
            catch (Exception e)
            {
                ModLog.WarnRelease("clear score: the selection could not be read: " + ModLog.Describe(e));
            }
        }

        private static IntPtr Record(IntPtr scene, ushort id)
        {
            int size = Offsets.Song.Size;
            if (size <= 0) return IntPtr.Zero;
            IntPtr list = Memory.Ptr(scene + SongList);
            if (!Memory.TryList(list, out IntPtr items, out int count)) return IntPtr.Zero;

            for (int i = 0; i < count; i++)
            {
                IntPtr at = items + i * size;
                if (Memory.U16(at + Offsets.Song.Id) == id) return at;
            }

            return IntPtr.Zero;
        }

        private static int SongList => FieldResolver.Lookup("SongSelectScene", "_gq");
        private static int SelectedId => FieldResolver.Lookup("SongSelectScene", "_Hq");
        private static int SelectedDifficulty => FieldResolver.Lookup("SongSelectScene", "_iq");

        private static void AfterPress(Il2CppObjectBase __instance)
        {
            _pressed = false;

            try
            {
                IntPtr closure = HarmonyHooks.Pointer(__instance);
                if (closure == IntPtr.Zero) return;
                if (!HelpRow.Pressed(closure, _bodyText)) return;
                _pressed = true;
                Remember();
                HelpRow.Reword(Question);
            }
            catch (Exception e)
            {
                ModLog.Warn("clear score: the box could not be reworded: " +
                                   ModLog.Describe(e));
            }
        }

        private const string Question = "确定删除该谱成绩？";
        private const int ResultsHistory = 0x18;
        private const int ResultsHighscores = 0x10;
        private const int ResultSong = 0x0;
        private const int ResultDifficulty = 0x2;
        private const int RvaLength = 0x4FF8F0;
        private const int RvaItem = 0xF9BB40;
        private const int RvaRemoveAt = 0xF9B520;

        private static void Forget()
        {
            if (!ScoreStore.Ready)
            {
                ModLog.Warn("clear score: the custom results are not open; nothing was removed");
                return;
            }

            if (!_aimed)
            {
                ModLog.Warn("clear score: the row was not aimed at anything; nothing was removed");
                return;
            }

            int history = ForgetHistory(ScoreStore.Table, _songId, _flag);
            bool highscore = ForgetHighscore(ScoreStore.Table, _key);
            ScoreStore.Save();
            _aimed = false;
        }

        private static int ForgetHistory(IntPtr table, ushort songId, byte flag)
        {
            IntPtr list = Memory.Ptr(table + ResultsHistory);
            if (!Memory.LooksLikeObject(list)) return 0;
            if (!HistoryMethods()) return 0;
            int removed = 0;
            for (int i = _length(list) - 1; i >= 0; i--)
            {
                IntPtr result = _item(list, i);
                if (result == IntPtr.Zero) continue;
                if (Memory.U16(result + ResultSong) != songId) continue;
                if (Memory.U8(result + ResultDifficulty) != flag) continue;
                _removeAt(list, i);
                removed++;
            }

            return removed;
        }

        private static bool HistoryMethods()
        {
            if (_length != null && _item != null && _removeAt != null) return true;
            IntPtr length = Generic("get_Length", 0);
            IntPtr item = Generic("get_Item", 1);
            IntPtr removeAt = Generic("RemoveAt", 1);

            if (length == IntPtr.Zero || item == IntPtr.Zero || removeAt == IntPtr.Zero)
            {
                ModLog.Warn("clear score: the history list's methods were not found; the runs " +
                                   "stay in it");
                return false;
            }

            _length = (delegate* unmanaged[Cdecl]<IntPtr, int>)*(IntPtr*)length;
            _item = (delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr>)*(IntPtr*)item;
            _removeAt = (delegate* unmanaged[Cdecl]<IntPtr, int, void>)*(IntPtr*)removeAt;
            return true;
        }

        private static bool ForgetHighscore(IntPtr table, byte[] key)
        {
            IntPtr scores = Memory.Ptr(table + ResultsHighscores);
            if (!Memory.LooksLikeObject(scores) || key == null) return false;

            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(scores);
                IntPtr remove = klass == IntPtr.Zero ? IntPtr.Zero : ScoreStore.MethodOn(klass, "Remove", 1);
                if (remove == IntPtr.Zero)
                {
                    ModLog.Warn("clear score: the best-result table has no Remove in this build; " +
                                       "the score stays on the song cards");
                    return false;
                }

                fixed (byte* keyPointer = key)
                {
                    IntPtr* args = stackalloc IntPtr[1];
                    args[0] = (IntPtr)keyPointer;
                    IntPtr raised = IntPtr.Zero;
                    Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(remove, scores, (void**)args, ref raised);
                    if (raised != IntPtr.Zero)
                    {
                        ModLog.Warn("clear score: the best-result table raised on the removal: " +
                                           Raised.Text(raised));
                        return false;
                    }
                }

                return true;
            }
            catch (Exception e)
            {
                ModLog.Warn("clear score: the best result could not be removed: " + ModLog.Describe(e));
                return false;
            }
        }

        private static delegate* unmanaged[Cdecl]<IntPtr, int> _length;
        private static delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr> _item;
        private static delegate* unmanaged[Cdecl]<IntPtr, int, void> _removeAt;

        private static IntPtr Generic(string methodName, int parameters)
        {
            if (!ScoreStore.Ready) return IntPtr.Zero;
            IntPtr list = Memory.Ptr(ScoreStore.Table + ResultsHistory);
            if (!Memory.LooksLikeObject(list)) return IntPtr.Zero;
            IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(list);
            return klass == IntPtr.Zero ? IntPtr.Zero : ScoreStore.MethodOn(klass, methodName, parameters);
        }
    }
}
