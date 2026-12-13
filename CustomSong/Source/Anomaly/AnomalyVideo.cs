using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace CustomSong
{
    internal static unsafe class AnomalyVideo
    {
        private const string CoreImage = "UnityEngine.CoreModule.dll";
        private const string CoreNamespace = "UnityEngine";
        private const string VideoImage = "UnityEngine.VideoModule.dll";
        private const string VideoNamespace = "UnityEngine.Video";
        private const string AudioImage = "UnityEngine.AudioModule.dll";
        private const int NearPlane = 1;

        private static readonly Dictionary<string, Clip> Cache =
            new Dictionary<string, Clip>(StringComparer.OrdinalIgnoreCase);

        private sealed class Clip
        {
            internal IntPtr Video;
            internal IntPtr VideoHandle;
            internal IntPtr Operation;
            internal IntPtr OperationHandle;
        }

        private static IntPtr _go;
        private static IntPtr _player;
        private static IntPtr _audio;
        private static IntPtr _camera;
        private static bool _cameraRectSaved;
        private static float _rectX, _rectY, _rectW = 1f, _rectH = 1f;
        private static IntPtr _hiddenTopBar;
        private static bool _aspectSet;
        private static Action _done;
        private static string _unlockName;
        private static IntPtr _loading;
        private static IntPtr _loadingHandle;
        private static string _loadingName;
        private static bool _retried;
        private static string _lastRaised;
        private static bool _playing;
        private static bool _everPlayed;
        private static long _startedAt;
        private static double _length;
        private static long _lastFrame = -1;
        private static bool _unavailable;
        private static bool _soundLogged;
        private static bool _soundStarted;
        private static IntPtr _curtainGo;
        private static IntPtr _curtainImage;
        private static bool _curtainMissing;
        private static long _curtainAt;
        private static bool _curtainFull;
        private static long _curtainLiftAt;
        private const float CurtainDownMs = 160f;
        private const float CurtainUpMs = 200f;
        private const long CurtainGiveUpMs = 15000;
        private static readonly IntPtr[] Roots = new IntPtr[16];
        private static int _rootCount;
        internal static bool Busy => _loading != IntPtr.Zero || _playing;

        internal static bool PlayOn(IntPtr player, string path)
        {
            if (!Memory.LooksLikeObject(player))
            {
                ModLog.Warn("anomaly: the page has no video player to play the file on");
                return false;
            }

            CallOn(player, "Stop", 0);
            string reason = null;
            int url = 1;
            IntPtr method = Entry(player, "set_source", 1);
            if (method != IntPtr.Zero)
            {
                IntPtr* args = stackalloc IntPtr[1];
                args[0] = (IntPtr)(&url);
                IntPtr raised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, player, (void**)args, ref raised);
            }

            if (!SetOn(player, "set_url", NewString(FileUrl(path)), out reason) ||
                !SetOn(player, "set_playOnAwake", false, out reason) ||
                !SetOn(player, "set_isLooping", false, out reason))
            {
                ModLog.Warn("anomaly: the page's player could not take the file: " + reason);
                return false;
            }

            if (!EnableTrackOn(player)) ModLog.Warn("anomaly: the page's player would not enable its track");
            CallOn(player, "Prepare", 0);
            CallOn(player, "Play", 0);
            return true;
        }

        internal static void MuteGameAudio(bool mute) => MuteGame(mute);

        internal static void PlayOfficial(string baseName, bool boss, Action done)
        {
            _unlockName = baseName + "_bga.wav";
            string name = baseName + "_bga.mp4";
            if (!FindVideo(name, out IntPtr asset))
            {
                name = boss ? "boss_song_reveal_bga.mp4" : "normal_song_reveal_bga.mp4";
                if (!FindVideo(name, out asset))
                {
                    ModLog.Warn($"anomaly: the video table has neither '{baseName}_bga.mp4' nor " +
                                $"'{name}'; starting without an animation");
                    done?.Invoke();
                    return;
                }
            }

            PlayAsset(asset, name, done);
        }

        internal static void PlayFile(string path, Action done, string sound = null)
        {
            _unlockName = sound;
            _soundStarted = false;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                ModLog.Warn($"anomaly: the unlock video '{path}' is missing; starting without it");
                done?.Invoke();
                return;
            }

            if (Cache.TryGetValue(path, out Clip cached))
            {
                PlayClip(cached.Video, path, null, done);
                return;
            }

            PlayClip(IntPtr.Zero, path, path, done);
        }

        private static void PlayAsset(IntPtr asset, string name, Action done)
        {
            _retried = false;

            if (Cache.TryGetValue(name, out Clip cached))
            {
                PlayClip(cached.Video, name, null, done);
                return;
            }

            if (!Memory.LooksLikeObject(asset))
            {
                done?.Invoke();
                return;
            }

            try
            {
                _done = done;
                _loadingName = name;
                _loading = Asset(asset, out _loadingHandle);
                if (_loading == IntPtr.Zero)
                {
                    ModLog.Warn($"anomaly: '{name}' could not be asked for its clip");
                    AbandonLoad();
                    done?.Invoke();
                }
            }
            catch (Exception e)
            {
                ModLog.Warn("anomaly: the video asset could not be loaded: " + ModLog.Describe(e));
                AbandonLoad();
                done?.Invoke();
            }
        }

        private static void PollLoad()
        {
            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(_loading);
                int status = IntCall(klass, _loading, "get_Status");

                if (status == -2)
                {
                    int done = IntCall(klass, _loading, "get_IsDone");
                    if (done == -2)
                    {
                        ModLog.Warn($"anomaly: the handle exposes neither Status nor IsDone " +
                                    $"({Memory.ClassName(_loading)}); giving up");
                        RetryOrGiveUp();
                        return;
                    }
                    if (done == -1 || done == 0) return;
                    status = 1;
                }

                if (status == -1)
                {
                    ModLog.Warn($"anomaly: reading the video handle's status raised " +
                                $"({Memory.ClassName(_loading)}): {_lastRaised ?? "?"}");
                    RetryOrGiveUp();
                    return;
                }

                if (status == 0) return;

                if (status != 1)
                {
                    ModLog.Warn($"anomaly: the video asset '{_loadingName}' failed to load " +
                                $"(status {status})");
                    RetryOrGiveUp();
                    return;
                }

                IntPtr clip = IntCallObject(klass, _loading, "get_Result");
                if (!Memory.LooksLikeObject(clip))
                {
                    ModLog.Warn($"anomaly: '{_loadingName}' loaded but its clip is null");
                    RetryOrGiveUp();
                    return;
                }

                var entry = new Clip
                {
                    Video = clip,
                    VideoHandle = Il2CppInterop.Runtime.IL2CPP.il2cpp_gchandle_new(clip, false),
                    Operation = _loading,
                    OperationHandle = _loadingHandle,
                };
                Cache[_loadingName] = entry;
                string name = _loadingName;
                _loading = IntPtr.Zero;
                _loadingHandle = IntPtr.Zero;
                _loadingName = null;
                PlayClip(entry.Video, name, null, _done);
            }
            catch (Exception e)
            {
                ModLog.Warn("anomaly: the video load could not be polled: " + ModLog.Describe(e));
                AbandonLoad();
                Finish(false);
            }
        }

        private static void AbandonLoad()
        {
            _loading = IntPtr.Zero;
            _loadingHandle = IntPtr.Zero;
            _loadingName = null;
        }

        private static void RetryOrGiveUp()
        {
            string name = _loadingName;

            if (!_retried && !string.IsNullOrEmpty(name))
            {
                _retried = true;
                AbandonLoad();

                if (FindVideo(name, out IntPtr asset) && Memory.LooksLikeObject(asset))
                {
                    PlayAsset(asset, name, _done);
                    return;
                }

                ModLog.Warn($"anomaly: '{name}' is not in the video table on the second look");
            }

            AbandonLoad();
            Finish(false);
        }

        private static IntPtr Asset(IntPtr reference, out IntPtr handle)
        {
            handle = IntPtr.Zero;
            IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(reference);
            if (klass == IntPtr.Zero) return IntPtr.Zero;
            IntPtr method = LoadMethod(klass);
            if (method == IntPtr.Zero) return IntPtr.Zero;
            IntPtr raised = IntPtr.Zero;
            IntPtr boxed = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, reference, null, ref raised);
            if (raised != IntPtr.Zero || !Memory.LooksLikeObject(boxed))
            {
                ModLog.Warn("anomaly: LoadAssetAsync did not answer" +
                            (raised == IntPtr.Zero ? "" : ": " + Raised.Text(raised)));
                return IntPtr.Zero;
            }

            handle = Il2CppInterop.Runtime.IL2CPP.il2cpp_gchandle_new(boxed, false);
            return boxed;
        }

        private static IntPtr LoadMethod(IntPtr klass)
        {
            IntPtr plain = IntPtr.Zero;
            IntPtr generic = IntPtr.Zero;
            IntPtr iter = IntPtr.Zero;
            IntPtr method;
            while ((method = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_methods(klass, ref iter)) != IntPtr.Zero)
            {
                if (Il2CppInterop.Runtime.IL2CPP.il2cpp_method_get_name_(method) != "LoadAssetAsync") continue;
                if ((int)Il2CppInterop.Runtime.IL2CPP.il2cpp_method_get_param_count(method) != 0) continue;

                if (Il2CppInterop.Runtime.IL2CPP.il2cpp_method_is_generic(method) &&
                    !Il2CppInterop.Runtime.IL2CPP.il2cpp_method_is_inflated(method))
                {
                    if (generic == IntPtr.Zero) generic = method;
                }
                else if (plain == IntPtr.Zero) plain = method;
            }

            if (plain != IntPtr.Zero) return plain;
            if (generic == IntPtr.Zero) return IntPtr.Zero;
            IntPtr clipClass = Require(VideoImage, VideoNamespace, "VideoClip", out _);
            IntPtr inflated = MethodResolver.InflatedMethod(klass, generic, "AssetReference",
                                                             "LoadAssetAsync", clipClass);
            return inflated;
        }

        internal static bool HasVideo(string name) => FindVideo(name, out _);

        private static bool FindVideo(string name, out IntPtr asset)
        {
            asset = IntPtr.Zero;
            IntPtr access = DataAccess();
            if (!Memory.LooksLikeObject(access)) return false;
            IntPtr table = DataAccessField.Read(access, "VideoFiles");
            if (!Memory.LooksLikeObject(table)) table = Property(access, "VideoFiles");
            if (!Memory.LooksLikeObject(table)) return false;
            int offEntries = FieldResolver.Lookup("VideoFiles", "entries");
            if (offEntries < 0) return false;
            IntPtr list = Memory.Ptr(table + offEntries);
            if (!Elements.Read(list, out IntPtr items, out int count, out int stride)) return false;
            int offName = FieldResolver.Lookup("FilePair", "AssetName");
            int offAsset = FieldResolver.Lookup("FilePair", "Asset");
            if (offName < 0 || offAsset < 0) return false;

            for (int i = 0; i < count; i++)
            {
                IntPtr entry = Elements.At(items, i, stride);
                if (entry == IntPtr.Zero) continue;
                string owned = Memory.Text(Memory.Ptr(entry + offName), 128);
                if (string.IsNullOrEmpty(owned)) continue;
                if (!owned.Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
                asset = Memory.Ptr(entry + offAsset);
                return Memory.LooksLikeObject(asset);
            }

            return false;
        }

        internal static IntPtr DataAccess()
        {
            int offset = FieldResolver.Lookup("SongSelectScene", "dataAccess");
            IntPtr scene = Hooks.SongSelect;
            if (offset < 0 || !Memory.LooksLikeObject(scene)) return IntPtr.Zero;
            return Memory.Ptr(scene + offset);
        }

        private static IntPtr Property(IntPtr instance, string name)
        {
            try
            {
                if (!InteropTypeIndex.ByName().TryGetValue("DataAccess", out List<Type> types))
                    return IntPtr.Zero;

                foreach (Type type in types)
                {
                    if (type.FullName == null ||
                        type.FullName.IndexOf("ifapp.Game.Data.DataAccess", StringComparison.Ordinal) < 0) continue;

                    PropertyInfo property = type.GetProperty(name,
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    MethodInfo getter = property?.GetMethod;
                    if (getter == null) continue;

                    FieldInfo field = Il2CppInterop.Common.Il2CppInteropUtils
                        .GetIl2CppMethodInfoPointerFieldForGeneratedMethod(getter);
                    if (field == null) continue;
                    IntPtr info = (IntPtr)field.GetValue(null);
                    if (info == IntPtr.Zero) continue;
                    IntPtr raised = IntPtr.Zero;
                    return Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(info, instance, null, ref raised);
                }
            }
            catch (Exception e)
            {
                ModLog.Warn("anomaly: DataAccess." + name + " could not be read: " + ModLog.Describe(e));
            }

            return IntPtr.Zero;
        }

        private static void PlayClip(IntPtr clip, string name, string url, Action done)
        {
            if (_unavailable)
            {
                done?.Invoke();
                return;
            }

            Stop();
            _done = done;

            if (!Ensure(out string reason))
            {
                _unavailable = true;
                ModLog.Error($"anomaly: the video overlay could not be built: {reason}");
                done?.Invoke();
                return;
            }

            if (url != null)
            {
                if (!Set("set_url", 1, FileUrl(url), out reason) ||
                    !Set("set_playOnAwake", 1, false, out reason) ||
                    !Set("set_isLooping", 1, false, out reason) ||
                    !Set("set_renderMode", 1, NearPlane, out reason) ||
                    !Set("set_skipOnDrop", 1, true, out reason) ||
                    !SetCamera(out reason) ||
                    !EnableTrack() ||
                    !Set("set_audioOutputMode", 1, 1, out reason) ||
                    !Call("SetTargetAudioSource", 2, _audio, 0, out reason) ||
                    !Call("Prepare", 0, out reason))
                {
                    ModLog.Warn($"anomaly: the video player could not prepare '{url}': {reason}");
                    Finish(false);
                    return;
                }

                _length = -1.0;

                BeginCurtain(name);
                return;
            }

            if (!Set("set_clip", 1, clip, out reason) ||
                !Set("set_playOnAwake", 1, false, out reason) ||
                !Set("set_isLooping", 1, false, out reason) ||
                !Set("set_renderMode", 1, NearPlane, out reason) ||
                !SetCamera(out reason) ||
                !EnableTrack() ||
                !Set("set_audioOutputMode", 1, 1, out reason) ||
                !Call("SetTargetAudioSource", 2, _audio, 0, out reason) ||
                !Call("Prepare", 0, out reason))
            {
                ModLog.Warn($"anomaly: the video player could not prepare '{name}': {reason}");
                Finish(false);
                return;
            }

            _length = ReadDouble(clip, "get_length");
            BeginCurtain(name);
        }

        private static void Started(string name)
        {
            _playing = true;
            _everPlayed = false;
            _startedAt = Environment.TickCount64;
            _lastFrame = -1;
            _aspectSet = false;
            _soundLogged = false;
            MuteGame(false);
            SetOn(_player, "set_targetCameraAlpha", 1f, out _);
            AnomalyInput.Snapshot();
        }

        private static void BeginCurtain(string name)
        {
            if (!EnsureCurtain())
            {
                StartPlayback(name);
                HideTopBar();
                return;
            }

            _curtainAt = Environment.TickCount64;
            _curtainFull = false;
            _curtainLiftAt = 0;
            SetCurtainAlpha(0f);
            StartPlayback(name);
            SetOn(_player, "set_targetCameraAlpha", 0f, out _);
        }

        private static void TickCurtain(long now)
        {
            if (_curtainLiftAt != 0)
            {
                float up = (now - _curtainLiftAt) / CurtainUpMs;
                if (up >= 1f)
                {
                    DestroyCurtain();
                    return;
                }

                SetCurtainAlpha(1f - up);
                return;
            }

            float down = (now - _curtainAt) / CurtainDownMs;
            if (down < 1f)
            {
                SetCurtainAlpha(down);
                return;
            }

            SetCurtainAlpha(1f);
            if (_curtainFull)
            {
                if (now - _curtainAt > CurtainGiveUpMs)
                {
                    ModLog.Warn("anomaly: the video never produced a first frame; giving up on it");
                    Finish(false);
                }
                return;
            }

            _curtainFull = true;
            SetOn(_player, "set_targetCameraAlpha", 1f, out _);
            HideTopBar();
        }

        private static void StartPlayback(string name)
        {
            if (!Call("Play", 0, out string reason))
            {
                ModLog.Warn($"anomaly: the video player could not play '{name}': {reason}");
                Finish(false);
                return;
            }

            Started(name);
        }

        private static void SetCurtainAlpha(float alpha)
        {
            if (!Memory.LooksLikeObject(_curtainImage)) return;
            if (alpha < 0f) alpha = 0f;
            if (alpha > 1f) alpha = 1f;
            SetColor(_curtainImage, "set_color", 0f, 0f, 0f, alpha);
        }

        private static bool EnsureCurtain()
        {
            if (Memory.LooksLikeObject(_curtainImage)) return true;
            if (_curtainMissing) return false;
            string reason = null;
            IntPtr goClass = Require(CoreImage, CoreNamespace, "GameObject", out reason);
            IntPtr objectClass = Require(CoreImage, CoreNamespace, "Object", out reason);
            IntPtr canvasClass = Require("UnityEngine.UIModule.dll", CoreNamespace, "Canvas", out reason);
            IntPtr imageClass = Require("UnityEngine.UI.dll", "UnityEngine.UI", "RawImage", out reason);
            IntPtr textureClass = Require(CoreImage, CoreNamespace, "Texture2D", out reason);
            if (goClass == IntPtr.Zero || objectClass == IntPtr.Zero || canvasClass == IntPtr.Zero ||
                imageClass == IntPtr.Zero || textureClass == IntPtr.Zero)
            {
                _curtainMissing = true;
                ModLog.Warn("anomaly: the curtain cannot be built: " + reason);
                return false;
            }

            IntPtr go = New(goClass);
            if (!Construct(go, ".ctor", NewString("CustomSong anomaly curtain"), out reason))
            {
                _curtainMissing = true;
                ModLog.Warn("anomaly: the curtain could not be created: " + reason);
                return false;
            }
            Keep(go);
            if (!Invoke(objectClass, "DontDestroyOnLoad", 1, go, out reason))
            {
                _curtainMissing = true;
                ModLog.Warn("anomaly: the curtain is not kept across scenes: " + reason);
                Destroy(go);
                return false;
            }

            IntPtr canvas = Add(go, canvasClass, out reason);
            if (canvas == IntPtr.Zero ||
                !SetOn(canvas, "set_sortingOrder", 32760, out reason))
            {
                _curtainMissing = true;
                ModLog.Warn("anomaly: the curtain canvas could not be set up: " + reason);
                Destroy(go);
                return false;
            }

            IntPtr sheet = New(goClass);
            if (!Construct(sheet, ".ctor", NewString("sheet"), out reason))
            {
                _curtainMissing = true;
                ModLog.Warn("anomaly: the curtain sheet could not be created: " + reason);
                Destroy(go);
                return false;
            }
            SetParent(sheet, go);
            IntPtr image = Add(sheet, imageClass, out reason);
            if (image == IntPtr.Zero)
            {
                _curtainMissing = true;
                ModLog.Warn("anomaly: the curtain image could not be added: " + reason);
                Destroy(go);
                return false;
            }

            IntPtr white = StaticValue(textureClass, "get_whiteTexture");
            if (white == IntPtr.Zero)
            {
                    ModLog.Warn("anomaly: the curtain has no white texture to tint");
            }
            else if (!SetOn(image, "set_texture", white, out reason))
            {
                    ModLog.Warn("anomaly: the curtain's texture was not set: " + reason);
            }
            SetOn(image, "set_raycastTarget", false, out reason);
            IntPtr rect = Get(image, "get_rectTransform");
            if (rect == IntPtr.Zero) ModLog.Warn("anomaly: the curtain image has no rect transform");
            SetVec2(rect, "set_anchorMin", 0f, 0f);
            SetVec2(rect, "set_anchorMax", 1f, 1f);
            SetVec2(rect, "set_anchoredPosition", 0f, 0f);
            SetVec2(rect, "set_sizeDelta", 0f, 0f);
            SetColor(image, "set_color", 0f, 0f, 0f, 0f);
            _curtainGo = go;
            _curtainImage = image;
            return true;
        }

        private static void DestroyCurtain()
        {
            if (_curtainGo != IntPtr.Zero) Destroy(_curtainGo);
            _curtainGo = IntPtr.Zero;
            _curtainImage = IntPtr.Zero;
            _curtainAt = 0;
            _curtainFull = false;
            _curtainLiftAt = 0;
        }

        private static bool SetCamera(out string reason)
        {
            reason = null;
            if (_camera != IntPtr.Zero)
                return SetOn(_player, "set_targetCamera", _camera, out reason);
            IntPtr cameraClass = Require(CoreImage, CoreNamespace, "Camera", out reason);
            if (cameraClass == IntPtr.Zero) return false;

            IntPtr main = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(
                cameraClass, "get_main", 0);
            if (main == IntPtr.Zero)
            {
                reason = "Camera.get_main is not available";
                return false;
            }

            IntPtr raised = IntPtr.Zero;
            IntPtr camera = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                main, IntPtr.Zero, null, ref raised);
            if (raised != IntPtr.Zero || !Memory.LooksLikeObject(camera))
            {
                reason = "there is no main camera";
                return false;
            }

            if (!_cameraRectSaved)
            {
                ReadRect(camera);
                _cameraRectSaved = true;
            }

            _camera = camera;
            return SetOn(_player, "set_targetCamera", camera, out reason);
        }

        internal static void Tick()
        {
            if (_loading != IntPtr.Zero)
            {
                PollLoad();
                return;
            }

            long now = Environment.TickCount64;
            SetAspect();

            if (_curtainAt != 0)
            {
                TickCurtain(now);
                if (!_playing) return;
            }

            if (!_playing) return;

            if (!_soundLogged && now - _startedAt > 1500)
            {
                _soundLogged = true;
            }

            bool playing = Flag("get_isPlaying");
            if (playing) _everPlayed = true;

            if (playing && !_soundStarted)
            {
                _soundStarted = true;
                AnomalySound.Begin(_unlockName);
            }

            long frame = ReadLong(_player, "get_frame");
            bool advanced = frame != _lastFrame;
            _lastFrame = frame;

            if (playing && advanced && _curtainFull && _curtainLiftAt == 0)
            {
                _curtainLiftAt = now;
            }

            if (_everPlayed && !playing && !advanced)
            {
                Hold();
                return;
            }

            if (_length > 0.0 && now - _startedAt > (long)(_length * 1000.0) + 4000)
            {
                Hold();
                return;
            }

            if (now - _startedAt > 120000)
            {
                ModLog.Warn("anomaly: the video never finished within 2 min; stopping it");
                Hold();
                return;
            }

            if (AnomalyInput.AnyNewKey())
            {
                Hold();
            }
        }

        private static void SetAspect()
        {
            if (_aspectSet || _camera == IntPtr.Zero) return;
            int width = ReadInt(_player, "get_width");
            int height = ReadInt(_player, "get_height");
            if (width <= 0 || height <= 0) return;
            int screenWidth = ScreenInt("get_width");
            int screenHeight = ScreenInt("get_height");
            if (screenWidth <= 0 || screenHeight <= 0) return;
            float video = (float)width / height;
            float screen = (float)screenWidth / screenHeight;
            float w = 1f, h = 1f;
            if (video > screen) h = screen / video;
            else w = video / screen;
            float x = (1f - w) / 2f;
            float y = (1f - h) / 2f;
            SetRect(_camera, x, y, w, h);
            _aspectSet = true;
        }

        private static int ScreenInt(string name)
        {
            IntPtr klass = Require(CoreImage, CoreNamespace, "Screen", out _);
            if (klass == IntPtr.Zero) return 0;
            IntPtr method = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, name, 0);
            if (method == IntPtr.Zero) return 0;
            IntPtr raised = IntPtr.Zero;
            IntPtr boxed = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, IntPtr.Zero, null, ref raised);
            if (raised != IntPtr.Zero || !Memory.LooksLikeObject(boxed)) return 0;
            return Memory.I32(boxed + Offsets.Runtime.BoxedData);
        }

        private static void SetRect(IntPtr camera, float x, float y, float w, float h)
        {
            IntPtr method = Entry(camera, "set_rect", 1);
            if (method == IntPtr.Zero) return;
            float* value = stackalloc float[4];
            value[0] = x;
            value[1] = y;
            value[2] = w;
            value[3] = h;
            IntPtr* args = stackalloc IntPtr[1];
            args[0] = (IntPtr)value;
            IntPtr raised = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, camera, (void**)args, ref raised);
        }

        private static void ReadRect(IntPtr camera)
        {
            IntPtr method = Entry(camera, "get_rect", 0);
            if (method == IntPtr.Zero) return;
            IntPtr raised = IntPtr.Zero;
            IntPtr boxed = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, camera, null, ref raised);
            if (raised != IntPtr.Zero || !Memory.LooksLikeObject(boxed)) return;
            IntPtr data = boxed + Offsets.Runtime.BoxedData;
            _rectX = Memory.F32(data);
            _rectY = Memory.F32(data + 4);
            _rectW = Memory.F32(data + 8);
            _rectH = Memory.F32(data + 12);
        }

        private static void SetColor(IntPtr instance, string setter, float r, float g, float b, float a)
        {
            IntPtr method = Entry(instance, setter, 1);
            if (method == IntPtr.Zero) return;
            float* value = stackalloc float[4];
            value[0] = r;
            value[1] = g;
            value[2] = b;
            value[3] = a;
            IntPtr* args = stackalloc IntPtr[1];
            args[0] = (IntPtr)value;
            IntPtr raised = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, instance, (void**)args, ref raised);
        }

        private static void SetVec2(IntPtr instance, string setter, float x, float y)
        {
            IntPtr method = Entry(instance, setter, 1);
            if (method == IntPtr.Zero) return;
            float* value = stackalloc float[2];
            value[0] = x;
            value[1] = y;
            IntPtr* args = stackalloc IntPtr[1];
            args[0] = (IntPtr)value;
            IntPtr raised = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, instance, (void**)args, ref raised);
        }

        private static void SetParent(IntPtr child, IntPtr parent)
        {
            IntPtr childTransform = Get(child, "get_transform");
            IntPtr parentTransform = Get(parent, "get_transform");
            if (childTransform == IntPtr.Zero || parentTransform == IntPtr.Zero) return;
            IntPtr method = Entry(childTransform, "SetParent", 2);
            if (method == IntPtr.Zero) return;
            byte worldPositionStays = 0;
            IntPtr* args = stackalloc IntPtr[2];
            args[0] = parentTransform;
            args[1] = (IntPtr)(&worldPositionStays);
            IntPtr raised = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, childTransform, (void**)args, ref raised);
        }

        private static IntPtr StaticValue(IntPtr klass, string name)
        {
            IntPtr method = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, name, 0);
            if (method == IntPtr.Zero) return IntPtr.Zero;
            IntPtr raised = IntPtr.Zero;
            return Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, IntPtr.Zero, null, ref raised);
        }

        private static void Hold()
        {
            _playing = false;
            Finish(true);
        }

        private static void Finish(bool completed)
        {
            Action done = _done;
            _done = null;

            try
            {
                CallOn(_player, "Stop", 0);
            }
            catch (Exception)
            {
            }

            if (Memory.LooksLikeObject(_camera) && _cameraRectSaved)
                SetRect(_camera, _rectX, _rectY, _rectW, _rectH);
            DestroyCurtain();
            Destroy(_go);
            _go = _player = _audio = IntPtr.Zero;
            _camera = IntPtr.Zero;
            _playing = false;
            _everPlayed = false;
            _aspectSet = false;

            if (Memory.LooksLikeObject(_hiddenTopBar))
            {
                SetActive(_hiddenTopBar, true);
                _hiddenTopBar = IntPtr.Zero;
            }

            MuteGame(false);
            AnomalySound.End();
            done?.Invoke();
        }

        private static void Stop()
        {
            if (_player == IntPtr.Zero && _loading == IntPtr.Zero) return;
            _done = null;
            Finish(false);
        }

        private static bool Ensure(out string reason)
        {
            reason = null;
            if (_player != IntPtr.Zero) return true;
            IntPtr goClass = Require(CoreImage, CoreNamespace, "GameObject", out reason);
            IntPtr objectClass = Require(CoreImage, CoreNamespace, "Object", out reason);
            IntPtr playerClass = Require(VideoImage, VideoNamespace, "VideoPlayer", out reason);
            IntPtr audioClass = Require(AudioImage, CoreNamespace, "AudioSource", out reason);
            if (goClass == IntPtr.Zero || objectClass == IntPtr.Zero || playerClass == IntPtr.Zero ||
                audioClass == IntPtr.Zero)
            {
                reason = "some Unity types are not loaded";
                return false;
            }

            IntPtr go = New(goClass);
            if (!Construct(go, ".ctor", NewString("CustomSong anomaly video"), out reason)) return false;
            Keep(go);
            if (!Invoke(objectClass, "DontDestroyOnLoad", 1, go, out reason)) return false;
            IntPtr player = Add(go, playerClass, out reason);
            if (player == IntPtr.Zero) return false;
            IntPtr audio = Add(go, audioClass, out reason);
            if (audio == IntPtr.Zero) return false;
            SetOn(audio, "set_playOnAwake", false, out reason);
            SetOn(audio, "set_volume", 1f, out reason);
            SetOn(audio, "set_ignoreListenerPause", true, out reason);
            IntPtr listenerClass = Require(AudioImage, CoreNamespace, "AudioListener", out reason);
            if (listenerClass != IntPtr.Zero)
            {
                IntPtr listener = Add(go, listenerClass, out reason);
            }

            _go = go;
            _player = player;
            _audio = audio;
            return true;
        }

        private static void HideTopBar()
        {
            try
            {
                IntPtr scene = Hooks.SongSelect;
                if (!Memory.LooksLikeObject(scene)) return;
                int offset = FieldResolver.Lookup("SongSelectScene", "topBar");
                if (offset < 0) return;
                IntPtr bar = Memory.Ptr(scene + offset);
                if (!Memory.LooksLikeObject(bar)) return;
                IntPtr go = Get(bar, "get_gameObject");
                if (!Memory.LooksLikeObject(go)) return;
                SetActive(go, false);
                _hiddenTopBar = go;
            }
            catch (Exception)
            {
            }
        }

        private static void SetActive(IntPtr go, bool active)
        {
            IntPtr method = Entry(go, "SetActive", 1);
            if (method == IntPtr.Zero) return;
            byte value = active ? (byte)1 : (byte)0;
            IntPtr* args = stackalloc IntPtr[1];
            args[0] = (IntPtr)(&value);
            IntPtr raised = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, go, (void**)args, ref raised);
        }

        private static bool EnableTrackOn(IntPtr player)
        {
            IntPtr method = Entry(player, "EnableAudioTrack", 2);
            if (method == IntPtr.Zero) return false;
            ushort index = 0;
            byte enabled = 1;
            IntPtr* args = stackalloc IntPtr[2];
            args[0] = (IntPtr)(&index);
            args[1] = (IntPtr)(&enabled);
            IntPtr raised = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, player, (void**)args, ref raised);
            return raised == IntPtr.Zero;
        }

        private static bool EnableTrack() => EnableTrackOn(_player);

        private static float ListenerVolume()
        {
            IntPtr klass = Require(AudioImage, CoreNamespace, "AudioListener", out _);
            IntPtr get = klass == IntPtr.Zero
                ? IntPtr.Zero
                : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, "get_volume", 0);
            if (get == IntPtr.Zero) return float.NaN;
            IntPtr raised = IntPtr.Zero;
            IntPtr boxed = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(get, IntPtr.Zero, null, ref raised);
            return raised == IntPtr.Zero && Memory.LooksLikeObject(boxed)
                ? Memory.F32(boxed + Offsets.Runtime.BoxedData)
                : float.NaN;
        }

        private static void MuteGame(bool mute)
        {
            try
            {
                IntPtr klass = Require(AudioImage, CoreNamespace, "AudioListener", out _);
                if (klass == IntPtr.Zero) return;

                IntPtr volume = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(
                    klass, "set_volume", 1);
                if (volume == IntPtr.Zero) return;
                float level = mute ? 0f : 1f;
                IntPtr* levelArgs = stackalloc IntPtr[1];
                levelArgs[0] = (IntPtr)(&level);
                IntPtr levelRaised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(volume, IntPtr.Zero, (void**)levelArgs, ref levelRaised);
            }
            catch (Exception)
            {
            }
        }

        private static IntPtr _masterBus;
        private static IntPtr _masterRoot;
        private static float _masterVolume = -1f;
        private static bool _busMissing;

        private static IntPtr MasterBus()
        {
            if (_masterBus != IntPtr.Zero) return _masterBus;
            if (_busMissing) return IntPtr.Zero;

            try
            {
                IntPtr klass = MethodResolver.ClassByFullName("FMODUnity", "RuntimeManager");
                if (klass == IntPtr.Zero)
                    klass = Il2CppInterop.Runtime.IL2CPP.GetIl2CppClass(
                        "FMODUnity.dll", "FMODUnity", "RuntimeManager");
                if (klass == IntPtr.Zero)
                    klass = Il2CppInterop.Runtime.IL2CPP.GetIl2CppClass(
                        "FMODUnity.dll", "", "RuntimeManager");
                if (klass == IntPtr.Zero)
                {
                    _busMissing = true;
                    ModLog.Warn("anomaly: FMODUnity.RuntimeManager is not loaded; the game's audio " +
                                "cannot be muted");
                    return IntPtr.Zero;
                }

                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_class_init(klass);

                IntPtr getBus = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(
                    klass, "GetBus", 1);
                if (getBus == IntPtr.Zero)
                {
                    _busMissing = true;
                    ModLog.Warn("anomaly: RuntimeManager.GetBus was not found");
                    return IntPtr.Zero;
                }

                IntPtr* args = stackalloc IntPtr[1];
                args[0] = NewString("bus:/");
                IntPtr raised = IntPtr.Zero;
                IntPtr boxed = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                    getBus, IntPtr.Zero, (void**)args, ref raised);
                if (raised != IntPtr.Zero || !Memory.LooksLikeObject(boxed))
                {
                    _busMissing = true;
                    ModLog.Warn("anomaly: the master bus could not be read");
                    return IntPtr.Zero;
                }

                _masterBus = boxed;
                _masterRoot = Il2CppInterop.Runtime.IL2CPP.il2cpp_gchandle_new(boxed, false);
                return _masterBus;
            }
            catch (Exception e)
            {
                _busMissing = true;
                ModLog.Warn("anomaly: the master bus could not be read: " + ModLog.Describe(e));
                return IntPtr.Zero;
            }
        }

        internal static void MuteMasterBus(bool mute)
        {
            IntPtr bus = MasterBus();
            if (bus == IntPtr.Zero) return;

            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(bus);
                IntPtr getVolume = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, "getVolume", 0);
                IntPtr setVolume = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, "setVolume", 1);
                if (setVolume == IntPtr.Zero) return;

                if (mute)
                {
                    if (getVolume != IntPtr.Zero)
                    {
                        IntPtr boxed = InvokeValue(getVolume, bus, out IntPtr raised);
                        if (raised == IntPtr.Zero && Memory.LooksLikeObject(boxed))
                            _masterVolume = Memory.F32(boxed + Offsets.Runtime.BoxedData);
                    }

                    SetVolume(setVolume, bus, 0f);
                }
                else
                {
                    SetVolume(setVolume, bus, _masterVolume >= 0f ? _masterVolume : 1f);
                }

                IntPtr muteMethod = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(
                    klass, "setMute", 1);
                if (muteMethod != IntPtr.Zero)
                {
                    byte value = mute ? (byte)1 : (byte)0;
                    IntPtr* muteArgs = stackalloc IntPtr[1];
                    muteArgs[0] = (IntPtr)(&value);
                    IntPtr muteRaised = IntPtr.Zero;
                    IntPtr firstMute = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                        muteMethod, bus, (void**)muteArgs, ref muteRaised);
                    if (muteRaised != IntPtr.Zero)
                    {
                        IntPtr data = bus + Offsets.Runtime.BoxedData;
                        IntPtr second = IntPtr.Zero;
                        Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                            muteMethod, data, (void**)muteArgs, ref second);
                    }
                }

                if (getVolume != IntPtr.Zero)
                {
                    IntPtr boxed = InvokeValue(getVolume, bus, out IntPtr raised);
                    float now = raised == IntPtr.Zero && Memory.LooksLikeObject(boxed)
                        ? Memory.F32(boxed + Offsets.Runtime.BoxedData)
                        : float.NaN;
                }
            }
            catch (Exception)
            {
            }
        }

        private static void SetVolume(IntPtr method, IntPtr bus, float volume)
        {
            float storage = volume;
            IntPtr* args = stackalloc IntPtr[1];
            args[0] = (IntPtr)(&storage);
            IntPtr raised = IntPtr.Zero;
            IntPtr first = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                method, bus, (void**)args, ref raised);
            if (raised == IntPtr.Zero) return;
            IntPtr data = bus + Offsets.Runtime.BoxedData;
            IntPtr second = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, data, (void**)args, ref second);
        }

        private static string FileUrl(string path) => "file:///" + path.Replace('\\', '/');

        private static IntPtr Require(string assembly, string namespaze, string name, out string reason)
        {
            reason = null;
            IntPtr klass = Il2CppInterop.Runtime.IL2CPP.GetIl2CppClass(assembly, namespaze, name);
            if (klass == IntPtr.Zero)
            {
                reason = $"{name} is not loaded";
                return IntPtr.Zero;
            }

            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_class_init(klass);
            return klass;
        }

        private static IntPtr New(IntPtr klass) => Il2CppInterop.Runtime.IL2CPP.il2cpp_object_new(klass);

        private static IntPtr NewString(string text) =>
            Il2CppInterop.Runtime.IL2CPP.ManagedStringToIl2Cpp(text);

        private static IntPtr Class(IntPtr instance) =>
            Memory.LooksLikeObject(instance)
                ? Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(instance)
                : IntPtr.Zero;

        private static IntPtr Entry(IntPtr instance, string name, int parameters)
        {
            IntPtr klass = Class(instance);
            return klass == IntPtr.Zero
                ? IntPtr.Zero
                : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, name, parameters);
        }

        private static IntPtr Get(IntPtr instance, string name)
        {
            IntPtr method = Entry(instance, name, 0);
            if (method == IntPtr.Zero) return IntPtr.Zero;
            IntPtr raised = IntPtr.Zero;
            return Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, instance, null, ref raised);
        }

        private static IntPtr Add(IntPtr go, IntPtr component, out string reason)
        {
            reason = null;
            IntPtr type = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_type(component);
            if (type == IntPtr.Zero)
            {
                reason = "the component's type could not be read";
                return IntPtr.Zero;
            }

            IntPtr add = Entry(go, "AddComponent", 1);
            if (add == IntPtr.Zero)
            {
                reason = "GameObject.AddComponent is not available";
                return IntPtr.Zero;
            }

            IntPtr* args = stackalloc IntPtr[1];
            args[0] = Il2CppInterop.Runtime.IL2CPP.il2cpp_type_get_object(type);
            IntPtr raised = IntPtr.Zero;
            IntPtr added = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(add, go, (void**)args, ref raised);
            if (raised != IntPtr.Zero || !Memory.LooksLikeObject(added))
            {
                reason = "AddComponent failed";
                return IntPtr.Zero;
            }

            return added;
        }

        private static bool Construct(IntPtr instance, string name, IntPtr text, out string reason)
        {
            reason = null;
            IntPtr method = Entry(instance, name, 1);
            if (method == IntPtr.Zero)
            {
                reason = $"{name}(string) is not available";
                return false;
            }

            IntPtr* args = stackalloc IntPtr[1];
            args[0] = text;
            IntPtr raised = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, instance, (void**)args, ref raised);
            if (raised == IntPtr.Zero) return true;
            reason = Raised.Text(raised);
            return false;
        }

        private static bool Invoke(IntPtr klass, string name, int parameters, IntPtr value, out string reason)
        {
            reason = null;
            if (klass == IntPtr.Zero)
            {
                reason = "the class is not available";
                return false;
            }

            IntPtr method = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, name, parameters);
            if (method == IntPtr.Zero)
            {
                reason = $"{name} is not available";
                return false;
            }

            IntPtr* args = stackalloc IntPtr[1];
            args[0] = value;
            IntPtr raised = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, IntPtr.Zero, (void**)args, ref raised);
            if (raised == IntPtr.Zero) return true;
            reason = Raised.Text(raised);
            return false;
        }

        private static bool Set(string name, int parameters, IntPtr value, out string reason) =>
            SetOn(_player, name, value, out reason);

        private static bool Set(string name, int parameters, int value, out string reason) =>
            SetOn(_player, name, value, out reason);

        private static bool Set(string name, int parameters, bool value, out string reason) =>
            SetOn(_player, name, value, out reason);

        private static bool Set(string name, int parameters, string value, out string reason)
        {
            reason = null;
            IntPtr method = Entry(_player, name, 1);
            if (method == IntPtr.Zero)
            {
                reason = $"{name} is not available";
                return false;
            }

            IntPtr* args = stackalloc IntPtr[1];
            args[0] = NewString(value);
            IntPtr raised = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, _player, (void**)args, ref raised);
            if (raised == IntPtr.Zero) return true;
            reason = Raised.Text(raised);
            return false;
        }

        private static bool SetOn(IntPtr instance, string name, bool value, out string reason)
        {
            reason = null;
            IntPtr method = Entry(instance, name, 1);
            if (method == IntPtr.Zero)
            {
                reason = $"{name} is not available";
                return false;
            }

            byte storage = value ? (byte)1 : (byte)0;
            IntPtr* args = stackalloc IntPtr[1];
            args[0] = (IntPtr)(&storage);
            IntPtr raised = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, instance, (void**)args, ref raised);
            if (raised == IntPtr.Zero) return true;
            reason = Raised.Text(raised);
            return false;
        }

        private static bool SetOn(IntPtr instance, string name, int value, out string reason)
        {
            reason = null;
            IntPtr method = Entry(instance, name, 1);
            if (method == IntPtr.Zero)
            {
                reason = $"{name} is not available";
                return false;
            }

            int storage = value;
            IntPtr* args = stackalloc IntPtr[1];
            args[0] = (IntPtr)(&storage);
            IntPtr raised = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, instance, (void**)args, ref raised);
            if (raised == IntPtr.Zero) return true;
            reason = Raised.Text(raised);
            return false;
        }

        private static bool SetOn(IntPtr instance, string name, double value, out string reason)
        {
            reason = null;
            IntPtr method = Entry(instance, name, 1);
            if (method == IntPtr.Zero)
            {
                reason = $"{name} is not available";
                return false;
            }

            double storage = value;
            IntPtr* args = stackalloc IntPtr[1];
            args[0] = (IntPtr)(&storage);
            IntPtr raised = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, instance, (void**)args, ref raised);
            if (raised == IntPtr.Zero) return true;
            reason = Raised.Text(raised);
            return false;
        }

        private static bool SetOn(IntPtr instance, string name, float value, out string reason)
        {
            reason = null;
            IntPtr method = Entry(instance, name, 1);
            if (method == IntPtr.Zero)
            {
                reason = $"{name} is not available";
                return false;
            }

            float storage = value;
            IntPtr* args = stackalloc IntPtr[1];
            args[0] = (IntPtr)(&storage);
            IntPtr raised = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, instance, (void**)args, ref raised);
            if (raised == IntPtr.Zero) return true;
            reason = Raised.Text(raised);
            return false;
        }

        private static bool SetOn(IntPtr instance, string name, IntPtr value, out string reason)
        {
            reason = null;
            IntPtr method = Entry(instance, name, 1);
            if (method == IntPtr.Zero)
            {
                reason = $"{name} is not available";
                return false;
            }

            IntPtr* args = stackalloc IntPtr[1];
            args[0] = value;
            IntPtr raised = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, instance, (void**)args, ref raised);
            if (raised == IntPtr.Zero) return true;
            reason = Raised.Text(raised);
            return false;
        }

        private static bool Call(string name, int parameters, IntPtr value, int number, out string reason)
        {
            reason = null;
            IntPtr method = Entry(_player, name, parameters);
            if (method == IntPtr.Zero)
            {
                reason = $"{name} is not available";
                return false;
            }

            int index = number;
            IntPtr* args = stackalloc IntPtr[2];
            args[0] = (IntPtr)(&index);
            args[1] = value;
            IntPtr raised = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, _player, (void**)args, ref raised);
            if (raised == IntPtr.Zero) return true;
            reason = Raised.Text(raised);
            return false;
        }

        private static bool Call(string name, int parameters, out string reason)
        {
            reason = null;
            IntPtr method = Entry(_player, name, parameters);
            if (method == IntPtr.Zero)
            {
                reason = $"{name} is not available";
                return false;
            }

            IntPtr raised = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, _player, null, ref raised);
            if (raised == IntPtr.Zero) return true;
            reason = Raised.Text(raised);
            return false;
        }

        private static void CallOn(IntPtr instance, string name, int parameters)
        {
            IntPtr method = Entry(instance, name, parameters);
            if (method == IntPtr.Zero) return;
            IntPtr raised = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, instance, null, ref raised);
        }

        private static bool Flag(string name)
        {
            IntPtr method = Entry(_player, name, 0);
            if (method == IntPtr.Zero) return false;
            IntPtr raised = IntPtr.Zero;
            IntPtr boxed = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, _player, null, ref raised);
            return raised == IntPtr.Zero && Memory.LooksLikeObject(boxed) &&
                   Memory.U8(boxed + Offsets.Runtime.BoxedData) != 0;
        }

        private static long ReadLong(IntPtr instance, string name)
        {
            IntPtr method = Entry(instance, name, 0);
            if (method == IntPtr.Zero) return -1;
            IntPtr raised = IntPtr.Zero;
            IntPtr boxed = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, instance, null, ref raised);
            if (raised != IntPtr.Zero || !Memory.LooksLikeObject(boxed)) return -1;
            return Memory.I64(boxed + Offsets.Runtime.BoxedData);
        }

        private static double ReadDouble(IntPtr instance, string name)
        {
            IntPtr method = Entry(instance, name, 0);
            if (method == IntPtr.Zero) return -1.0;
            IntPtr raised = IntPtr.Zero;
            IntPtr boxed = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, instance, null, ref raised);
            if (raised != IntPtr.Zero || !Memory.LooksLikeObject(boxed)) return -1.0;
            return Memory.F64(boxed + Offsets.Runtime.BoxedData);
        }

        private static int ReadInt(IntPtr instance, string name)
        {
            IntPtr method = Entry(instance, name, 0);
            if (method == IntPtr.Zero) return -1;
            IntPtr raised = IntPtr.Zero;
            IntPtr boxed = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, instance, null, ref raised);
            if (raised != IntPtr.Zero || !Memory.LooksLikeObject(boxed)) return -1;
            return Memory.I32(boxed + Offsets.Runtime.BoxedData);
        }

        private static float ReadFloat(IntPtr instance, string name)
        {
            IntPtr method = Entry(instance, name, 0);
            if (method == IntPtr.Zero) return float.NaN;
            IntPtr raised = IntPtr.Zero;
            IntPtr boxed = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, instance, null, ref raised);
            if (raised != IntPtr.Zero || !Memory.LooksLikeObject(boxed)) return float.NaN;
            return Memory.F32(boxed + Offsets.Runtime.BoxedData);
        }

        private static string ReadColor(IntPtr instance)
        {
            IntPtr method = Entry(instance, "get_backgroundColor", 0);
            if (method == IntPtr.Zero) return "?";
            IntPtr raised = IntPtr.Zero;
            IntPtr boxed = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, instance, null, ref raised);
            if (raised != IntPtr.Zero || !Memory.LooksLikeObject(boxed)) return "?";
            IntPtr data = boxed + Offsets.Runtime.BoxedData;
            return $"{Memory.F32(data):F2},{Memory.F32(data + 4):F2}," +
                   $"{Memory.F32(data + 8):F2},{Memory.F32(data + 12):F2}";
        }

        private static int IntCall(IntPtr klass, IntPtr instance, string name)
        {
            if (klass == IntPtr.Zero) return -2;
            IntPtr method = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, name, 0);
            if (method == IntPtr.Zero) return -2;
            IntPtr boxed = InvokeValue(method, instance, out IntPtr raised);
            if (raised != IntPtr.Zero || !Memory.LooksLikeObject(boxed)) return -1;
            return Memory.I32(boxed + Offsets.Runtime.BoxedData);
        }

        private static IntPtr IntCallObject(IntPtr klass, IntPtr instance, string name)
        {
            IntPtr method = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, name, 0);
            if (method == IntPtr.Zero) return IntPtr.Zero;
            return InvokeValue(method, instance, out _);
        }

        private static IntPtr InvokeValue(IntPtr method, IntPtr boxed, out IntPtr raised)
        {
            raised = IntPtr.Zero;
            IntPtr result = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, boxed, null, ref raised);
            if (raised == IntPtr.Zero) return result;
            IntPtr data = boxed + Offsets.Runtime.BoxedData;
            IntPtr second = IntPtr.Zero;
            IntPtr again = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, data, null, ref second);
            if (second == IntPtr.Zero)
            {
                raised = IntPtr.Zero;
                return again;
            }

            _lastRaised = Raised.Text(second);
            return IntPtr.Zero;
        }

        private static void Keep(IntPtr value)
        {
            if (value == IntPtr.Zero || _rootCount >= Roots.Length) return;
            Roots[_rootCount++] = Il2CppInterop.Runtime.IL2CPP.il2cpp_gchandle_new(value, false);
        }

        private static void Destroy(IntPtr go)
        {
            if (go == IntPtr.Zero) return;
            try
            {
                IntPtr klass = Require(CoreImage, CoreNamespace, "Object", out _);
                Invoke(klass, "Destroy", 1, go, out _);
            }
            catch (Exception)
            {
            }
        }
    }
}
