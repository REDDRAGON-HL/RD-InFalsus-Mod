using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.InteropTypes;

namespace CustomSong
{
    internal static unsafe class AnomalySceneRoute
    {
        private const int EnvelopeSize = 0x1B8;
        private const int PlayTypeAt = 0x18;
        private const byte BossPlay = 2;
        private const int Flags = 2;
        private const int EncounterAt = 0x20;
        private const int EncounterEnd = 0x168;
        private const string SongList = "SongSelectScene";
        private const string Transition = "StorySongTransitionScene";
        private const string Gameplay = "GameScene";
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte, void> _fillSong;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, void> _fillStory;
        private static delegate* unmanaged[Cdecl]<IntPtr, byte, void> _queue;
        private static delegate* unmanaged[Cdecl]<IntPtr, void> _start;
        private static int _wanted;
        private static bool _answered;
        private static NativeHook<RequirementFn> _requirement;
        private static RequirementFn _requirementTramp;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte RequirementFn(IntPtr self, IntPtr storyId, IntPtr requirement, IntPtr methodInfo);
        private const int RequirementEncounterAt = 0x4;
        private static delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr> _routine;
        private static IntPtr _startCoroutine;
        private static IntPtr _core;
        private static IntPtr _scene;
        private static bool _watching;
        private static bool _seenScene;
        private static bool _seenPlaying;
        private static bool _leaving;
        private static long _startedAt;
        private static byte _flag;
        private static bool _noAnimation;
        private static string _video;
        private static ushort _songId;
        private static readonly byte[] Plain = new byte[EnvelopeSize];
        private static bool _asked;
        private static bool _failed;
        private static bool _listening;

        internal static bool Install()
        {
            if (_listening) return true;
            MethodInfo start = HarmonyHooks.Target(Transition, "Start", "ifapp.Game.Scenes");
            MethodInfo destroy = HarmonyHooks.Target(Transition, "OnDestroy", "ifapp.Game.Scenes");
            if (start == null)
            {
                ModLog.Warn("anomaly: the transition scene's Start was not found; the page cannot be " +
                            "driven");
                return false;
            }

            bool patched = HarmonyHooks.Patch(start, null,
                HarmonyHooks.Handler(typeof(AnomalySceneRoute), nameof(AfterStart)));

            patched &= HarmonyHooks.Patch(destroy,
                HarmonyHooks.Handler(typeof(AnomalySceneRoute), nameof(BeforeDestroy)), null);
            if (patched) _listening = true;
            return patched;
        }

        internal static bool Begin(IntPtr record, string baseName, int storyId, byte flag,
                                   string video, ushort songId, bool hasAnimation = true)
        {
            _watching = false;
            _seenScene = false;
            _seenPlaying = false;
            _leaving = false;
            _scene = IntPtr.Zero;
            _flag = flag;
            _video = video;
            _songId = songId;
            _noAnimation = !hasAnimation;
            _wanted = video != null ? -1 : 0;
            _answered = false;
            if (!Resolve()) return false;
            if (video != null) AnomalyStart.Select(Hooks.SongSelect, songId, flag);

            try
            {
                byte* envelope = stackalloc byte[EnvelopeSize];
                new Span<byte>(envelope, EnvelopeSize).Clear();

                if (storyId != 0)
                {
                    FillStory((IntPtr)envelope, storyId);
                    new Span<byte>(envelope + EncounterAt, EncounterEnd - EncounterAt).Clear();
                }

                _fillSong((IntPtr)envelope, record, flag);
                _queue((IntPtr)envelope, flag);

                fixed (byte* plain = Plain)
                {
                    new Span<byte>(plain, EnvelopeSize).Clear();

                    if (_video != null && storyId != 0)
                    {
                        FillStory((IntPtr)plain, storyId);
                        new Span<byte>(plain + EncounterAt, EncounterEnd - EncounterAt).Clear();
                    }

                    _fillSong((IntPtr)plain, record, flag);
                }

                ChangeScene();
                AnomalyStage.Arm(baseName);
                _watching = true;
                _startedAt = Environment.TickCount64;
                ModLog.Load($"anomaly: entering the story transition for '{baseName}'");
                return true;
            }
            catch (Exception e)
            {
                ModLog.Warn("anomaly: the transition scene could not be entered: " + ModLog.Describe(e));
                _watching = false;
                return false;
            }
        }

        private static void ChangeScene()
        {
            IntPtr fromScene = Il2CppInterop.Runtime.IL2CPP.ManagedStringToIl2Cpp(SongList);
            IntPtr toScene = Il2CppInterop.Runtime.IL2CPP.ManagedStringToIl2Cpp(Transition);

            IntPtr routine = _routine(_core, Flags, fromScene, toScene,
                                      IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (routine == IntPtr.Zero)
            {
                ModLog.Warn("anomaly: the scene change produced no coroutine");
                return;
            }

            Run(routine);
        }

        private static void FillStory(IntPtr envelope, int storyId)
        {
            IntPtr access = AnomalyVideo.DataAccess();
            if (access == IntPtr.Zero)
            {
                ModLog.Warn("anomaly: the data tables are not reachable, so the page will be the plain one");
                return;
            }

            _fillStory(envelope, access, storyId);
            byte type = Memory.U8(envelope + PlayTypeAt);
            if (type != BossPlay)
            {
                ModLog.Warn($"anomaly: story {storyId} is not the boss entry (play type {type}); the page " +
                            "will be the plain one and the unlock animation will not play");
            }
        }

        private static void AfterStart(Il2CppObjectBase __instance)
        {
            IntPtr scene = HarmonyHooks.Pointer(__instance);
            if (!Memory.LooksLikeObject(scene)) return;
            _scene = scene;
            ModLog.Load("anomaly: the transition scene is up");
            if (_video == null) return;
            string sound = AnomalyClip.Register(_video);
            AnomalyVideo.PlayFile(_video, () => Leave("the unlock animation is over"), sound);
        }

        private static void BeforeDestroy(Il2CppObjectBase __instance)
        {
            if (HarmonyHooks.Pointer(__instance) != _scene) return;
            _scene = IntPtr.Zero;
            _wanted = 0;
        }

        internal static void Tick()
        {
            if (!_watching) return;

            if (_leaving)
            {
                if (!Memory.LooksLikeObject(_scene))
                {
                    _watching = false;
                    _leaving = false;
                }
                else if (Environment.TickCount64 - _startedAt > 8000)
                {
                    ModLog.Warn("anomaly: the page stayed up after its start was run");
                    _watching = false;
                    _leaving = false;
                }
                return;
            }

            try
            {
                IntPtr scene = _scene;
                if (!Memory.LooksLikeObject(scene))
                {
                    if (_seenScene || Environment.TickCount64 - _startedAt > 30000)
                    {
                        if (!_seenScene) ModLog.Warn("anomaly: the transition scene never came up");
                        _watching = false;
                        _seenScene = false;
                    }
                    return;
                }

                _seenScene = true;

                if (_noAnimation)
                {
                    Leave("there is no unlock animation");
                    return;
                }

                long elapsed = Environment.TickCount64 - _startedAt;

                if (_video != null)
                {
                    if (elapsed > 180000)
                    {
                        ModLog.Warn("anomaly: the animation never finished; going on without it");
                        Leave("the animation never finished");
                    }
                    return;
                }

                IntPtr player = VideoPlayer(scene);
                bool playing = player != IntPtr.Zero && Flag(player, "get_isPlaying");
                if (playing) _seenPlaying = true;

                if (_seenPlaying && !playing)
                {
                    Leave("the unlock animation is over");
                    return;
                }

                if (player == IntPtr.Zero && elapsed > 5000)
                {
                    Leave("there is no unlock animation");
                    return;
                }

                if (!_seenPlaying && player != IntPtr.Zero && elapsed > 20000)
                {
                    ModLog.Warn("anomaly: the transition's video never started");
                    Leave("the video never started");
                    return;
                }

                if (elapsed > 60000)
                {
                    ModLog.Warn("anomaly: the transition scene did not finish within 60 s");
                    _watching = false;
                }
            }
            catch (Exception e)
            {
                ModLog.Warn("anomaly: the transition scene could not be watched: " + ModLog.Describe(e));
                _watching = false;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte RequirementDetour(IntPtr self, IntPtr storyId, IntPtr requirement, IntPtr methodInfo)
        {
            byte found = _requirementTramp(self, storyId, requirement, methodInfo);
            int wanted = _wanted;
            if (wanted == 0 || requirement == IntPtr.Zero) return found;
            Memory.WriteI32(requirement + RequirementEncounterAt, wanted > 0 ? wanted : 0);

            if (!_answered)
            {
                _answered = true;
            }

            return 1;
        }

        private static void Leave(string why)
        {
            fixed (byte* plain = Plain)
            {
                _queue((IntPtr)plain, _flag);
            }

            ChooseDifficulty();

            try
            {
                _start(_scene);
                ModLog.Load($"anomaly: the page's start was run ({why})");
            }
            catch (Exception e)
            {
                ModLog.Warn("anomaly: the page's start could not be run: " + ModLog.Describe(e));
                _watching = false;
                return;
            }

            _startedAt = Environment.TickCount64;
            _leaving = true;
        }

        private static void ChooseDifficulty()
        {
            if (_flag == 0 || !Memory.LooksLikeObject(_scene)) return;
            IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(_scene);
            IntPtr handler = klass == IntPtr.Zero
                ? IntPtr.Zero
                : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, "_vP", 2);
            if (handler == IntPtr.Zero)
            {
                ModLog.Warn("anomaly: the page's difficulty handler was not found; it starts its own pick");
                return;
            }

            IntPtr button = DifficultyButton();
            int flag = _flag;
            IntPtr* args = stackalloc IntPtr[2];
            args[0] = button;
            args[1] = (IntPtr)(&flag);
            IntPtr raised = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(handler, _scene, (void**)args, ref raised);
            if (raised != IntPtr.Zero)
            {
                ModLog.Warn("anomaly: the page's difficulty could not be chosen: " + Raised.Text(raised));
            }
            else
            {
            }
        }

        private static IntPtr DifficultyButton()
        {
            int index = _flag switch { 1 => 0, 2 => 1, 4 => 2, 8 => 3, _ => -1 };
            if (index < 0) return IntPtr.Zero;
            int at = FieldResolver.Lookup(Transition, "difficultyButtons");
            if (at < 0) at = 0xB0;
            IntPtr array = Memory.Ptr(_scene + at);
            if (!Memory.LooksLikeObject(array)) return IntPtr.Zero;
            int length = Memory.I32(array + Offsets.Runtime.ArrayLength);
            if (index >= length) return IntPtr.Zero;
            return Memory.Ptr(array + Offsets.Runtime.ArrayDataOffset + index * IntPtr.Size);
        }

        private static void Run(IntPtr routine)
        {
            if (_startCoroutine == IntPtr.Zero)
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.GetIl2CppClass(
                    "UnityEngine.CoreModule.dll", "UnityEngine", "MonoBehaviour");
                if (klass == IntPtr.Zero)
                {
                    ModLog.Warn("anomaly: MonoBehaviour is not in this build");
                    return;
                }

                IntPtr iter = IntPtr.Zero;
                IntPtr method;
                while ((method = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_methods(klass, ref iter)) != IntPtr.Zero)
                {
                    if (Il2CppInterop.Runtime.IL2CPP.il2cpp_method_get_name_(method) != "StartCoroutine") continue;
                    if ((int)Il2CppInterop.Runtime.IL2CPP.il2cpp_method_get_param_count(method) != 1) continue;
                    IntPtr type = Il2CppInterop.Runtime.IL2CPP.il2cpp_method_get_param(method, 0);
                    IntPtr parameter = type == IntPtr.Zero
                        ? IntPtr.Zero
                        : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_from_type(type);
                    if (parameter != IntPtr.Zero &&
                        Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_name_(parameter) == "IEnumerator")
                    {
                        _startCoroutine = method;
                        break;
                    }
                }

                if (_startCoroutine == IntPtr.Zero)
                {
                    ModLog.Warn("anomaly: MonoBehaviour.StartCoroutine could not be found");
                    return;
                }
            }

            IntPtr* args = stackalloc IntPtr[1];
            args[0] = routine;
            IntPtr raised = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                _startCoroutine, _core, (void**)args, ref raised);

            if (raised != IntPtr.Zero)
            {
                ModLog.Warn("anomaly: the transition could not be started: " + Raised.Text(raised));
            }
        }

        private static IntPtr VideoPlayer(IntPtr scene)
        {
            int playerAt = FieldResolver.Lookup(Transition, "bossIntroBgaPlayer");
            int videoAt = FieldResolver.Lookup("C2DVideoPlayer", "videoPlayer");
            if (playerAt < 0) playerAt = 0x50;
            if (videoAt < 0) videoAt = 0x20;
            IntPtr c2d = Memory.Ptr(scene + playerAt);
            if (!Memory.LooksLikeObject(c2d)) return IntPtr.Zero;
            IntPtr player = Memory.Ptr(c2d + videoAt);
            return Memory.LooksLikeObject(player) ? player : IntPtr.Zero;
        }

        private static bool Flag(IntPtr instance, string name)
        {
            IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(instance);
            IntPtr method = klass == IntPtr.Zero
                ? IntPtr.Zero
                : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, name, 0);
            if (method == IntPtr.Zero) return false;
            IntPtr raised = IntPtr.Zero;
            IntPtr boxed = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, instance, null, ref raised);
            return raised == IntPtr.Zero && Memory.LooksLikeObject(boxed) &&
                   Memory.U8(boxed + Offsets.Runtime.BoxedData) != 0;
        }

        private static bool Resolve()
        {
            if (_asked) return !_failed;
            _asked = true;
            IntPtr fill = MethodResolver.ByRuntime("_nG", "_eKA", "Game.dll", "_b");
            IntPtr story = MethodResolver.ByRuntime("_nG", "_fKA", "Game.dll", "_b");
            IntPtr queue = MethodResolver.ByRuntime(Transition, "_pP", "Game.dll", "ifapp.Game.Scenes");
            IntPtr start = MethodResolver.ByRuntime(Transition, "_rP", "Game.dll", "ifapp.Game.Scenes");
            IntPtr routine = MethodResolver.ByName("CoreScene", "_bj");
            IntPtr getCore = MethodResolver.ByRuntime("CoreScene", "_YI", "Game.dll", "ifapp.Game.Scenes");
            IntPtr requirement = MethodResolver.ByRuntime("StoryDetails", "_rpA", "Game.Data.dll",
                                                          "ifapp.Game.Data.Story");

            if (fill == IntPtr.Zero || story == IntPtr.Zero || queue == IntPtr.Zero ||
                start == IntPtr.Zero || routine == IntPtr.Zero || getCore == IntPtr.Zero ||
                requirement == IntPtr.Zero)
            {
                _failed = true;
                ModLog.Warn($"anomaly: the transition entry points were not all found " +
                            $"(fill=0x{fill.ToInt64():X}, story=0x{story.ToInt64():X}, " +
                            $"queue=0x{queue.ToInt64():X}, start=0x{start.ToInt64():X}, " +
                            $"routine=0x{routine.ToInt64():X}, core=0x{getCore.ToInt64():X}, " +
                            $"requirement=0x{requirement.ToInt64():X})");
                return false;
            }

            _requirement = new NativeHook<RequirementFn>
            {
                Target = requirement,
                Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, byte>)&RequirementDetour,
            };
            _requirement.Attach();
            _requirementTramp = _requirement.Trampoline;
            _fillSong = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte, void>)fill;
            _fillStory = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, void>)story;
            _queue = (delegate* unmanaged[Cdecl]<IntPtr, byte, void>)queue;
            _start = (delegate* unmanaged[Cdecl]<IntPtr, void>)start;
            _routine = (delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr, IntPtr, IntPtr, IntPtr,
                IntPtr, IntPtr, IntPtr>)routine;
            _core = ((delegate* unmanaged[Cdecl]<IntPtr>)getCore)();
            if (!Memory.LooksLikeObject(_core))
            {
                _failed = true;
                ModLog.Warn("anomaly: the core scene has no instance");
                return false;
            }

            return true;
        }
    }
}
