using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Il2CppInterop.Runtime.InteropTypes;

namespace CustomSong
{
    internal static unsafe class Anomaly
    {
        private static readonly Dictionary<string, int> BossStories =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["latentduality"] = 421668872,
                ["enigma"] = 430477336,
                ["memoire"] = 445810704,
                ["coldsea"] = 456267776,
                ["codeleviathan"] = 456271872,
                ["kuukaku"] = 459999264,
                ["kiretsu"] = 484706320,
                ["tactom"] = 556931096,
                ["zetta"] = 556935176,
                ["chronophobia"] = 556959776,
                ["phylaxron"] = 556961792,
                ["tokonagi"] = 556967936,
            };
        private static readonly string[] FlagNames = { "4-KEY", "NO-SPEED", "6-KEY", "FBD" };
        private static int SelectedId => FieldResolver.Lookup("SongSelectScene", "_Hq");
        private static int SelectedDifficulty => FieldResolver.Lookup("SongSelectScene", "_iq");

        private sealed class Target
        {
            internal ushort SongId;
            internal byte Flag;
            internal int Index;
            internal IntPtr Record;
            internal string BaseName;
            internal int StoryId;
            internal bool Custom;
            internal bool Boss;
            internal string CustomVideo;
            internal string Problem;
            internal byte PlayFlag;
        }

        private static IntPtr _bodyText;
        private static IntPtr _bodyHandle;
        private static IntPtr _menu;
        private static bool _pressed;
        private static Target _target;
        private static bool _said;

        internal static bool Install()
        {
            MethodInfo built = HarmonyHooks.Target("TutorialReplayContainer", "_SH", "ifapp.Game.Scenes");
            MethodInfo press = HarmonyHooks.Target("TutorialReplayContainer._vb", "_ci", "ifapp.Game.Scenes");
            MethodInfo confirm = HarmonyHooks.Target("TutorialReplayContainer._vb", "_Ci", "ifapp.Game.Scenes");
            bool patched = built != null && press != null && confirm != null;
            if (!patched)
            {
                ModLog.Warn("anomaly: the help menu's entry points were not all found; the row " +
                            "cannot be added");
                return false;
            }

            patched &= HarmonyHooks.Patch(built, null,
                HarmonyHooks.Handler(typeof(Anomaly), nameof(AfterMenuBuilt)));
            patched &= HarmonyHooks.Patch(press, null,
                HarmonyHooks.Handler(typeof(Anomaly), nameof(AfterPress)));
            patched &= HarmonyHooks.Patch(confirm, null,
                HarmonyHooks.Handler(typeof(Anomaly), nameof(AfterConfirm)));
            patched &= AnomalySceneRoute.Install();
            return patched;
        }

        private static void AfterMenuBuilt(Il2CppObjectBase __instance)
        {
            try
            {
                IntPtr container = HarmonyHooks.Pointer(__instance);
                if (!Memory.LooksLikeObject(container)) return;
                _menu = container;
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
                ModLog.Warn("anomaly: the row could not be added: " + ModLog.Describe(e));
            }
        }

        private const string Caption = "异象回放";
        private const int BorrowedEntry = 556961792;

        private static string Slot()
        {
            Target target = Resolve(false);
            if (target == null) return "";
            string flag = target.Flag < (1 << FlagNames.Length) ? FlagNames[target.Index] : "?";
            string tail = target.Custom
                ? (target.CustomVideo != null ? "  · 解锁动画" : "  · 无解锁动画")
                : (target.Boss ? "  · 异象" : "  · 无异象");
            return $"{target.BaseName}  [{flag}]{tail}";
        }

        private static Target Resolve(bool loud)
        {
            try
            {
                IntPtr scene = Hooks.SongSelect;
                if (!Memory.LooksLikeObject(scene))
                {
                    if (loud) ModLog.Warn("anomaly: the song-select page is not up");
                    return null;
                }

                ushort id = Memory.U16(scene + SelectedId);
                byte flag = Memory.U8(scene + SelectedDifficulty);
                int index = SongCatalog.DifficultyIndexOf(flag);
                if (id == 0 || index < 0)
                {
                    if (loud) ModLog.Warn("anomaly: the page has no song or no valid difficulty");
                    return null;
                }

                IntPtr record = Record(scene, id);
                if (record == IntPtr.Zero)
                {
                    if (loud) ModLog.Warn($"anomaly: song {id} is not in the page's list");
                    return null;
                }

                string baseName = Memory.Text(Memory.Ptr(record + Offsets.Song.BaseName), 128);
                if (string.IsNullOrEmpty(baseName))
                {
                    if (loud) ModLog.Warn($"anomaly: song {id} has no base name");
                    return null;
                }

                var target = new Target
                {
                    SongId = id,
                    Flag = flag,
                    Index = index,
                    Record = record,
                    BaseName = baseName,
                };

                if (SongCatalog.ById.TryGetValue(id, out ChartInfo info))
                {
                    target.Custom = true;
                    target.CustomVideo = CustomVideo(info, index);
                    if (target.CustomVideo == null) target.Problem = "这首自制谱没有配置解锁动画";
                    target.PlayFlag = Playable(info, index);
                }
                else
                {
                    target.Boss = BossStories.TryGetValue(baseName, out int storyId);
                    target.StoryId = target.Boss ? storyId : 0;
                    target.PlayFlag = flag;

                    if (!target.Boss && !AnomalyVideo.HasVideo(baseName + "_bga.mp4"))
                        target.Problem = "这首官谱没有异象演出";
                }

                if (loud)
                {
                }

                return target;
            }
            catch (Exception e)
            {
                if (loud) ModLog.Warn("anomaly: the selection could not be read: " + ModLog.Describe(e));
                return null;
            }
        }

        private static string CustomVideo(ChartInfo info, int index)
        {
            if (info.AnomalyPaths == null || index >= info.AnomalyPaths.Length) return null;
            string named = info.AnomalyPaths[index];
            return !string.IsNullOrEmpty(named) && File.Exists(named) ? named : null;
        }

        private static byte Playable(ChartInfo info, int index)
        {
            if (index < 0 || index >= ChartInfo.Difficulties) return 1;
            if (info.NoChart == null || index >= info.NoChart.Length || !info.NoChart[index])
                return (byte)(1 << index);

            for (int d = ChartInfo.Difficulties - 1; d >= 0; d--)
            {
                if (d < info.NoChart.Length && !info.NoChart[d]) return (byte)(1 << d);
            }

            return (byte)(1 << index);
        }

        private static IntPtr Record(IntPtr scene, ushort id)
        {
            int size = Offsets.Song.Size;
            if (size <= 0) return IntPtr.Zero;
            IntPtr list = Memory.Ptr(scene + FieldResolver.Lookup("SongSelectScene", "_gq"));
            if (!Memory.TryList(list, out IntPtr items, out int count)) return IntPtr.Zero;

            for (int i = 0; i < count; i++)
            {
                IntPtr at = items + i * size;
                if (Memory.U16(at + Offsets.Song.Id) == id) return at;
            }

            return IntPtr.Zero;
        }

        private static void AfterPress(Il2CppObjectBase __instance)
        {
            _pressed = false;

            try
            {
                IntPtr closure = HarmonyHooks.Pointer(__instance);
                if (closure == IntPtr.Zero) return;
                if (!HelpRow.Pressed(closure, _bodyText)) return;
                _pressed = true;
                _target = Resolve(true);
                if (_target == null)
                {
                    HelpRow.Reword("无法读取当前曲目");
                    return;
                }

                if (_target.Problem != null)
                {
                    HelpRow.Reword(_target.Problem);
                    _target = null;
                    return;
                }

                if (!_target.Boss && !_target.Custom)
                {
                    HelpRow.Reword("播放该曲的 PV？");
                    return;
                }

                HelpRow.Reword(_target.Custom ? "回放该曲的解锁动画？" : "回放该曲的异象演出？");
            }
            catch (Exception e)
            {
                ModLog.Warn("anomaly: the row's press failed: " + ModLog.Describe(e));
            }
        }

        private static void AfterConfirm(Il2CppObjectBase __instance)
        {
            try
            {
                IntPtr closure = HarmonyHooks.Pointer(__instance);
                if (closure == IntPtr.Zero) return;
                if (!_pressed || !HelpRow.Pressed(closure, _bodyText)) return;
                Target target = _target;
                _target = null;
                if (target == null) return;
                ModLog.Load("anomaly: the box was confirmed");
                Begin(target);
            }
            catch (Exception e)
            {
                ModLog.Warn("anomaly: the box's answer failed: " + ModLog.Describe(e));
            }
        }

        private static void HideMenu()
        {
            if (!Memory.LooksLikeObject(_menu)) return;

            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(_menu);
                IntPtr getGameObject = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, "get_gameObject", 0);
                if (getGameObject == IntPtr.Zero) return;
                IntPtr raised = IntPtr.Zero;
                IntPtr layer = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                    getGameObject, _menu, null, ref raised);
                if (raised != IntPtr.Zero || !Memory.LooksLikeObject(layer)) return;
                IntPtr layerClass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(layer);
                IntPtr setActive = layerClass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(layerClass, "SetActive", 1);
                if (setActive == IntPtr.Zero) return;
                bool off = false;
                IntPtr* args = stackalloc IntPtr[1];
                args[0] = (IntPtr)(&off);
                raised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(setActive, layer, (void**)args, ref raised);
            }
            catch (Exception e)
            {
                ModLog.Warn("anomaly: the help menu's layer could not be hidden: " + ModLog.Describe(e));
            }
        }

        private static void Begin(Target target)
        {
            if (!target.Boss && !target.Custom)
            {
                HideMenu();
                AnomalyVideo.PlayOfficial(target.BaseName, false, () => AfterVideo(target));
                return;
            }

            HideMenu();

            if (target.Boss)
            {
                bool animation = AnomalyVideo.HasVideo(target.BaseName + "_bga.mp4");
                if (!animation)
                {
                }

                AnomalySceneRoute.Begin(target.Record, target.BaseName, target.StoryId, target.Flag,
                                        null, target.SongId, animation);
                return;
            }

            string sound = AnomalyClip.Register(target.CustomVideo);
            AnomalyVideo.PlayFile(target.CustomVideo, () => AfterVideo(target), sound);
        }

        private static void AfterVideo(Target target)
        {
            try
            {
                IntPtr scene = Hooks.SongSelect;
                if (!Memory.LooksLikeObject(scene))
                {
                    ModLog.Warn("anomaly: the song-select page went away; nothing was started");
                    return;
                }

                ushort id = Memory.U16(scene + SelectedId);
                byte flag = Memory.U8(scene + SelectedDifficulty);
                if (id != target.SongId || flag != target.Flag)
                {
                    ModLog.Warn($"anomaly: the selection changed during the animation " +
                                $"({target.SongId}/{target.Flag} -> {id}/{flag}); nothing was started");
                    return;
                }

                AnomalyStart.Play(scene, target.SongId, target.PlayFlag);
            }
            catch (Exception e)
            {
                ModLog.Warn("anomaly: the chart could not be started: " + ModLog.Describe(e));
            }
        }

        internal static void Tick()
        {
            long now = Environment.TickCount64;
            if (_busSilent && now >= _busSilentUntil)
            {
                _busSilent = false;
                AnomalyVideo.MuteMasterBus(false);
            }

            if (_silentUntil != 0)
            {
                if (now >= _silentUntil) _silentUntil = 0;
                else if (now >= _silentNext)
                {
                    _silentNext = now + 500;
                    AnomalySound.MutePreview();
                }
            }

            AnomalyVideo.Tick();
            AnomalySceneRoute.Tick();
            AnomalyStage.Tick();
        }

        private static bool _busSilent;
        private static long _busSilentUntil;
        private static long _silentUntil;
        private static long _silentNext;

        internal static void SilenceGameAudio(int ms)
        {
            if (!_busSilent)
            {
                _busSilent = true;
                AnomalyVideo.MuteMasterBus(true);
            }

            _busSilentUntil = Environment.TickCount64 + ms;
        }

        internal static void SilencePreview(int ms)
        {
            _silentUntil = Environment.TickCount64 + ms;
            _silentNext = 0;
        }

        private static bool GameReady()
        {
            try
            {
                IntPtr klass = FieldResolver.ClassPointer("GameScene");
                IntPtr statics = klass == IntPtr.Zero ? IntPtr.Zero : FieldResolver.Statics(klass);
                if (statics == IntPtr.Zero) return false;
                int offset = FieldResolver.Lookup("GameScene", "_QL");
                return offset >= 0 && Memory.LooksLikeObject(Memory.Ptr(statics + offset));
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
