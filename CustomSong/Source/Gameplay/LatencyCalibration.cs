using System;
using System.Reflection;
using Il2CppInterop.Runtime.InteropTypes;
using CustomSong.Auto;

namespace CustomSong
{
    internal static unsafe class LatencyCalibration
    {
        private const string Caption = "延迟校准";
        private const string Question = "进入延迟校准？（auto 播放当前曲目）";
        private const int FallbackLow = -500;
        private const int FallbackHigh = 500;
        private const int CoreSettingsLayer = 0x50;
        private const int LayerGameplayPanel = 0x70;
        private const int PanelAudioOffsetSlider = 0x30;
        private const int WidgetSlider = 0x40;
        private const int SliderLowest = 0x20;
        private const int SliderHigest = 0x24;
        private const int ModalTypeOffset = 0x68;
        private const int SongSelectModal = 1;
        private static int SongList => FieldResolver.Lookup("SongSelectScene", "_gq");
        private static int SelectedId => FieldResolver.Lookup("SongSelectScene", "_Hq");
        private static int SelectedDifficulty => FieldResolver.Lookup("SongSelectScene", "_iq");
        private const int PauseLayer = 0x140;
        private const int EngineOffset = 0xC0;
        private const int CursorLockModeOffset = 0;
        private const int SettingsInstance = 0x198;
        private const int SettingsKey = 0xD0;
        private static readonly string[] FlagNames = { "4-KEY", "NO-SPEED", "6-KEY", "FBD" };
        private const long StartTimeoutMs = 20000;
        internal static bool ForcedAuto;
        internal static bool Active;
        internal static bool InGame;
        internal static bool Paused;
        internal static int Value;

        private sealed class Target
        {
            internal ushort SongId;
            internal byte Flag;
            internal int Index;
            internal string BaseName;
            internal byte PlayFlag;
        }

        private static IntPtr _bodyText;
        private static IntPtr _bodyHandle;
        private static IntPtr _menu;
        private static bool _pressed;
        private static bool _said;
        private static Target _target;
        private static int _startValue;
        private static long _startedAt;
        private static bool _enteredLogged;
        private static bool _installed;

        internal static bool Install()
        {
            if (_installed) return true;
            _installed = true;
            MethodInfo built = HarmonyHooks.Target("TutorialReplayContainer", "_SH", "ifapp.Game.Scenes");
            MethodInfo press = HarmonyHooks.Target("TutorialReplayContainer._vb", "_ci", "ifapp.Game.Scenes");
            MethodInfo confirm = HarmonyHooks.Target("TutorialReplayContainer._vb", "_Ci", "ifapp.Game.Scenes");

            if (built == null || press == null || confirm == null)
            {
                ModLog.Warn("latency: the help menu's entry points were not all found; the row " +
                            "cannot be added");
                _installed = false;
                return false;
            }

            bool patched = HarmonyHooks.Patch(built, null,
                HarmonyHooks.Handler(typeof(LatencyCalibration), nameof(AfterMenuBuilt)));
            patched &= HarmonyHooks.Patch(press, null,
                HarmonyHooks.Handler(typeof(LatencyCalibration), nameof(AfterPress)));
            patched &= HarmonyHooks.Patch(confirm, null,
                HarmonyHooks.Handler(typeof(LatencyCalibration), nameof(AfterConfirm)));

            if (patched)
            {
            }
            else _installed = false;
            return patched;
        }

        private static void AfterMenuBuilt(Il2CppObjectBase __instance)
        {
            try
            {
                IntPtr container = HarmonyHooks.Pointer(__instance);
                if (!Memory.LooksLikeObject(container)) return;
                if (Memory.I32(container + ModalTypeOffset) != SongSelectModal) return;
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
                ModLog.Warn("latency: the row could not be added: " + ModLog.Describe(e));
            }
        }

        private static string Slot()
        {
            try
            {
                Target target = Resolve(false);
                if (target == null) return "";

                string flag = target.Index >= 0 && target.Index < FlagNames.Length
                    ? FlagNames[target.Index] : "?";
                bool read = TryReadOffset(out int current);
                string tail = read ? $"当前延迟 {Signed(current)} ms" : "当前延迟 ?";
                return $"{target.BaseName}  [{flag}]  ·  {tail}";
            }
            catch (Exception)
            {
                return "";
            }
        }

        private static Target Resolve(bool loud)
        {
            try
            {
                IntPtr scene = Hooks.SongSelect;
                if (!Memory.LooksLikeObject(scene))
                {
                    if (loud) ModLog.Warn("latency: the song-select page is not up");
                    return null;
                }

                ushort id = Memory.U16(scene + SelectedId);
                byte flag = Memory.U8(scene + SelectedDifficulty);
                int index = SongCatalog.DifficultyIndexOf(flag);
                if (id == 0 || index < 0)
                {
                    if (loud) ModLog.Warn("latency: the page has no song or no valid difficulty");
                    return null;
                }

                IntPtr record = Record(scene, id);
                if (record == IntPtr.Zero)
                {
                    if (loud) ModLog.Warn($"latency: song {id} is not in the page's list");
                    return null;
                }

                string baseName = Memory.Text(Memory.Ptr(record + Offsets.Song.BaseName), 128);
                if (string.IsNullOrEmpty(baseName))
                {
                    if (loud) ModLog.Warn($"latency: song {id} has no base name");
                    return null;
                }

                byte playFlag = flag;
                if (SongCatalog.ById.TryGetValue(id, out ChartInfo info))
                    playFlag = Playable(info, index);

                return new Target
                {
                    SongId = id,
                    Flag = flag,
                    Index = index,
                    BaseName = baseName,
                    PlayFlag = playFlag,
                };
            }
            catch (Exception e)
            {
                if (loud) ModLog.Warn("latency: the selection could not be read: " + ModLog.Describe(e));
                return null;
            }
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
            IntPtr list = Memory.Ptr(scene + SongList);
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

                if (TryReadOffset(out int start)) _startValue = start;
                else _startValue = 0;
                Value = _startValue;

                HelpRow.Reword(Question);
            }
            catch (Exception e)
            {
                ModLog.Warn("latency: the box could not be reworded: " + ModLog.Describe(e));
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
                _pressed = false;
                if (target == null) return;
                ModLog.Load("latency: the box was confirmed");
                Begin(target);
            }
            catch (Exception e)
            {
                ModLog.Warn("latency: the box's answer failed: " + ModLog.Describe(e));
            }
        }

        private static void Begin(Target target)
        {
            HelpRow.Hide(_menu);
            IntPtr scene = Hooks.SongSelect;
            if (!Memory.LooksLikeObject(scene))
            {
                ModLog.Warn("latency: the song-select page went away; nothing was started");
                return;
            }

            Active = true;
            InGame = false;
            Paused = false;
            _enteredLogged = false;
            _wasDown = false;
            _startedAt = Environment.TickCount64;
            ForcedAuto = true;
            AutoMark.Ran = true;

            AnomalyStart.Play(scene, target.SongId, target.PlayFlag);
        }

        internal static void Tick(IntPtr engine)
        {
            if (!Active) return;

            try
            {
                if (!Memory.LooksLikeObject(engine)) return;

                if (!InGame)
                {
                    InGame = true;

                    if (!_enteredLogged)
                    {
                        _enteredLogged = true;
                    }
                }

                int offset = EngineVea();
                Memory.WriteI32(engine + offset, -Value);
                AutoMark.Ran = true;
                KeepCursorFree();
            }
            catch (Exception e)
            {
                NoteWarn("tick", e);
            }
        }

        private static int _vea = -1;

        private static int EngineVea()
        {
            if (_vea < 0)
            {
                _vea = FieldResolver.Lookup("_lD", "_zeA");
                if (_vea < 0) _vea = EngineOffset;
            }
            return _vea;
        }

        internal static void Poll()
        {
            if (!Active) return;

            try
            {
                long now = Environment.TickCount64;

                if (!InGame)
                {
                    if (now - _startedAt > StartTimeoutMs)
                    {
                        ModLog.Warn("latency: the play never came up; the calibration is called off");
                        End();
                    }
                    return;
                }

                IntPtr scene = CurrentScene();
                if (scene == IntPtr.Zero)
                {
                    Paused = false;

                    if (++_goneFrames > SceneGoneFrames)
                    {
                        ModLog.Warn("latency: the gameplay scene went away; the calibration is ended");
                        End();
                    }
                    return;
                }

                _goneFrames = 0;
                Paused = ReadPaused(scene);
                bool down = ReadMouse(out float mouseX, out float mouseY);
                bool pressed = down && !_wasDown;
                if (pressed)
                {
                }
                _wasDown = down;
                LatencyOverlay.Tick(mouseX, mouseY, pressed && !Paused, Paused);
            }
            catch (Exception e)
            {
                NoteWarn("poll", e);
            }
        }

        private static bool _wasDown;
        internal static bool ReadPointer(out float x, out float y) => ReadMouse(out x, out y);

        private static bool ReadMouse(out float x, out float y)
        {
            x = 0f;
            y = 0f;
            if (!ResolveInput()) return false;

            try
            {
                IntPtr statics = FieldResolver.Statics(_inputClass);
                if (statics == IntPtr.Zero) return false;
                IntPtr instance = Memory.Ptr(statics + _instanceOffset);
                if (!Memory.LooksLikeObject(instance)) return false;
                IntPtr state = instance + _mouseStateOffset;
                x = Memory.F32(state + 4);
                y = Memory.F32(state + 8);
                return Memory.U8(state) != 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static int _gameSceneOffset = -2;
        private static int _goneFrames;
        private const int SceneGoneFrames = 60;

        private static IntPtr CurrentScene()
        {
            try
            {
                IntPtr klass = FieldResolver.ClassPointer("GameScene");
                IntPtr statics = klass == IntPtr.Zero ? IntPtr.Zero : FieldResolver.Statics(klass);
                if (statics == IntPtr.Zero) return IntPtr.Zero;

                if (_gameSceneOffset == -2)
                {
                    _gameSceneOffset = FieldResolver.Lookup("GameScene", "_QL");
                    if (_gameSceneOffset < 0) _gameSceneOffset = 0;
                }

                IntPtr scene = Memory.Ptr(statics + _gameSceneOffset);
                return Memory.LooksLikeObject(scene) ? scene : IntPtr.Zero;
            }
            catch (Exception)
            {
                return IntPtr.Zero;
            }
        }

        private static bool ReadPaused(IntPtr scene)
        {
            if (!Memory.LooksLikeObject(scene)) return false;
            IntPtr pause = Memory.Ptr(scene + PauseLayer);
            if (!Memory.LooksLikeObject(pause)) return false;
            IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(pause);
            IntPtr method = Find(klass, "_Dz", 0);
            if (method == IntPtr.Zero) return false;
            IntPtr raised = IntPtr.Zero;
            IntPtr boxed = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, pause, null, ref raised);
            if (raised != IntPtr.Zero || !Memory.LooksLikeObject(boxed)) return false;
            return Memory.U8(boxed + Offsets.Runtime.BoxedData) != 0;
        }

        private static void KeepCursorFree()
        {
            if (!ResolveInput()) return;
            if (_setCursor == IntPtr.Zero) return;
            IntPtr statics = FieldResolver.Statics(_inputClass);
            int mode = statics == IntPtr.Zero ? -1 : Memory.I32(statics + CursorLockModeOffset);
            if (mode != _lastCursorMode)
            {
                _lastCursorMode = mode;
            }

            int none = 0;
            IntPtr* args = stackalloc IntPtr[1];
            args[0] = (IntPtr)(&none);
            IntPtr raised = IntPtr.Zero;
            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(_setCursor, IntPtr.Zero, (void**)args,
                                                                ref raised);
            if (raised != IntPtr.Zero)
            {
                if (_cursorWarns++ < 3)
                    ModLog.Warn("latency: the cursor lock mode could not be cleared: " + Raised.Text(raised));
                return;
            }

            if (!_cursorSaid)
            {
                _cursorSaid = true;
                int after = statics == IntPtr.Zero ? -1 : Memory.I32(statics + CursorLockModeOffset);
            }
        }

        private static int _lastCursorMode = int.MinValue;
        private static IntPtr _inputClass;
        private static IntPtr _setCursor;
        private static bool _inputTried;
        private static bool _cursorSaid;
        private static int _cursorWarns;
        private static int _instanceOffset = -1;
        private static int _mouseStateOffset = -1;

        private static bool ResolveInput()
        {
            if (_inputTried) return _inputClass != IntPtr.Zero;
            _inputTried = true;
            _inputClass = MethodResolver.ClassByFullName("ifapp.Game.Input", "InputManager");
            if (_inputClass == IntPtr.Zero)
                _inputClass = Il2CppInterop.Runtime.IL2CPP.GetIl2CppClass(
                    "Game.Input.dll", "ifapp.Game.Input", "InputManager");

            if (_inputClass == IntPtr.Zero)
            {
                ModLog.Warn("latency: the game's InputManager was not found; the cursor stays " +
                            "locked and the panel cannot be clicked");
                return false;
            }

            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_class_init(_inputClass);
            _instanceOffset = FieldOffset(_inputClass, "Instance", 0x10);
            _mouseStateOffset = FieldOffset(_inputClass, "currentMouseState", 0x90);
            _setCursor = Find(_inputClass, "set_CursorLockMode", 1);
            if (_setCursor == IntPtr.Zero)
                ModLog.Warn("latency: InputManager.set_CursorLockMode was not found; the mouse " +
                            "stays locked");

            return true;
        }

        private static int FieldOffset(IntPtr klass, string name, int fallback)
        {
            try
            {
                IntPtr field = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_field_from_name(klass, name);
                if (field == IntPtr.Zero) return fallback;
                return (int)Il2CppInterop.Runtime.IL2CPP.il2cpp_field_get_offset(field);
            }
            catch (Exception)
            {
                return fallback;
            }
        }

        internal static void Nodge(int delta) => SetValue(Value + delta);
        internal static void Reset() => SetValue(0);

        private static void SetValue(int value)
        {
            TryReadLimits();
            if (value > _highest) value = _highest;
            if (value < _lowest) value = _lowest;
            if (value == Value) return;
            Value = value;
        }

        private static int _lowest = FallbackLow;
        private static int _highest = FallbackHigh;
        private static bool _limitsTried;

        internal static string RangeText()
        {
            TryReadLimits();
            return $"范围 {Signed(_lowest)} ~ {Signed(_highest)}";
        }

        private static void TryReadLimits()
        {
            if (_limitsTried) return;
            _limitsTried = true;

            try
            {
                IntPtr sceneClass = Il2CppInterop.Runtime.IL2CPP.GetIl2CppClass(
                    "Game.dll", "ifapp.Game.Scenes", "CoreScene");
                IntPtr statics = sceneClass == IntPtr.Zero
                    ? IntPtr.Zero : FieldResolver.Statics(sceneClass);
                IntPtr scene = statics == IntPtr.Zero ? IntPtr.Zero : Memory.Ptr(statics);
                if (!Memory.LooksLikeObject(scene))
                {
                    NoteLimits("the core scene is not up");
                    return;
                }

                IntPtr layer = Memory.Ptr(scene + CoreSettingsLayer);
                if (!Memory.LooksLikeObject(layer))
                {
                    NoteLimits("the settings layer is not on the core scene");
                    return;
                }

                IntPtr panel = Memory.Ptr(layer + LayerGameplayPanel);
                if (!Memory.LooksLikeObject(panel))
                {
                    NoteLimits("the settings layer has no gameplay panel");
                    return;
                }

                IntPtr widget = Memory.Ptr(panel + PanelAudioOffsetSlider);
                if (!Memory.LooksLikeObject(widget))
                {
                    NoteLimits("the gameplay panel has no audio offset slider widget");
                    return;
                }

                IntPtr slider = Memory.Ptr(widget + WidgetSlider);
                if (!Memory.LooksLikeObject(slider))
                {
                    NoteLimits("the slider widget has no slider");
                    return;
                }

                int low = Memory.I32(slider + SliderLowest);
                int high = Memory.I32(slider + SliderHigest);
                if (low >= high || low > 0 || high < 0)
                {
                    NoteLimits($"the slider's bounds are odd ({low}..{high})");
                    return;
                }

                _lowest = low;
                _highest = high;
            }
            catch (Exception e)
            {
                NoteLimits("reading the slider's bounds threw: " + ModLog.Describe(e));
            }
        }

        private static void NoteLimits(string why)
        {
            ModLog.Warn($"latency: the game's slider bounds could not be read ({why}); " +
                        $"the panel uses {FallbackLow}..{FallbackHigh} ms");
        }

        internal static void Save()
        {
            bool wrote = WriteOffset(Value);
            if (wrote)
            {
            }
            else ModLog.Warn("latency: the offset could not be saved; the game's setting is as it was");
            Quit();
        }

        internal static void Cancel() => Quit();

        private static void Quit()
        {
            try
            {
                IntPtr scene = Hooks.ChartScene;
                if (!Memory.LooksLikeObject(scene))
                {
                    ModLog.Warn("latency: there is no gameplay scene to leave; called off");
                    End();
                    return;
                }

                if (_sk == IntPtr.Zero)
                    _sk = MethodResolver.MethodInfoByRuntime("GameScene", "_vi", "Game.dll",
                                                             "ifapp.Game.Scenes", 0);

                if (_sk == IntPtr.Zero)
                {
                    ModLog.Warn("latency: GameScene._Sk was not found in this build; the play is left " +
                                "as it is and the calibration is called off");
                    End();
                    return;
                }

                ResultsSkip.LeaveGameplay();
                IntPtr raised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(_sk, scene, null, ref raised);
                if (raised != IntPtr.Zero)
                    ModLog.Warn("latency: the mid-song exit raised " + Raised.Text(raised));
            }
            catch (Exception e)
            {
                ModLog.Warn("latency: the play could not be left: " + ModLog.Describe(e));
            }
        }

        private static IntPtr _sk;

        internal static void End()
        {
            bool was = Active || ForcedAuto;
            LatencyOverlay.Hide();
            Active = false;
            InGame = false;
            Paused = false;
            ForcedAuto = false;
            _target = null;
            _pressed = false;
            _goneFrames = 0;
            _wasDown = false;
            if (!was) return;
            AutoMark.Ran = false;
            AutoResults.BlockParticles(false);
        }

        private static IntPtr _settingsClass;
        private static IntPtr _readMethod;
        private static IntPtr _writeMethod;
        private static IntPtr _keyText;
        private static IntPtr _keyHandle;
        private static bool _settingsTried;
        private static bool _warned;
        private const int KeySlots = 4;
        private static readonly string[] KeyNames = new string[KeySlots];
        private static readonly IntPtr[] KeyTexts = new IntPtr[KeySlots];
        private static readonly IntPtr[] KeyHandles = new IntPtr[KeySlots];

        private static bool ResolveSettings()
        {
            if (_settingsTried) return _settingsClass != IntPtr.Zero;
            _settingsTried = true;
            _settingsClass = Il2CppInterop.Runtime.IL2CPP.GetIl2CppClass("Game.Common.dll", "_K", "_mH");
            if (_settingsClass == IntPtr.Zero)
                _settingsClass = MethodResolver.ClassByFullName("_K", "_mH");

            if (_settingsClass == IntPtr.Zero)
            {
                if (!_warned)
                {
                    _warned = true;
                    ModLog.Warn("latency: the game's setting table (_k._kG) was not found");
                }
                return false;
            }

            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_class_init(_settingsClass);
            _readMethod = Find(_settingsClass, "_uWA", 2);
            _writeMethod = Find(_settingsClass, "_xWA", 3);

            if (_readMethod == IntPtr.Zero || _writeMethod == IntPtr.Zero)
            {
                if (!_warned)
                {
                    _warned = true;
                    ModLog.Warn($"latency: the setting's accessors were not both found " +
                                $"(read={(int)_readMethod.ToInt64() != 0}, " +
                                $"write={(int)_writeMethod.ToInt64() != 0})");
                }
            }

            return true;
        }

        private static bool SettingsFor(string keyName, out IntPtr instance, out IntPtr key)
        {
            instance = IntPtr.Zero;
            key = IntPtr.Zero;
            if (!ResolveSettings()) return false;
            IntPtr statics = FieldResolver.Statics(_settingsClass);
            if (statics == IntPtr.Zero) return false;
            instance = Memory.Ptr(statics + SettingsInstance);
            if (!Memory.LooksLikeObject(instance)) return false;
            if (keyName != null) key = CustomKey(keyName);
            else
            {
                key = Memory.Ptr(statics + SettingsKey);
                if (!Memory.LooksLikeObject(key))
                {
                    if (_keyText == IntPtr.Zero)
                    {
                        _keyText = Il2CppInterop.Runtime.IL2CPP.ManagedStringToIl2Cpp("user_audio_offset_ms");
                        if (_keyText != IntPtr.Zero)
                            _keyHandle = Il2CppInterop.Runtime.IL2CPP.il2cpp_gchandle_new(_keyText, false);
                    }
                    key = _keyText;
                }
            }

            return Memory.LooksLikeObject(key);
        }

        private static IntPtr CustomKey(string name)
        {
            for (int i = 0; i < KeySlots; i++)
                if (KeyNames[i] == name) return KeyTexts[i];

            for (int i = 0; i < KeySlots; i++)
            {
                if (KeyNames[i] != null) continue;
                IntPtr text = Il2CppInterop.Runtime.IL2CPP.ManagedStringToIl2Cpp(name);
                if (text != IntPtr.Zero)
                    KeyHandles[i] = Il2CppInterop.Runtime.IL2CPP.il2cpp_gchandle_new(text, false);
                KeyNames[i] = name;
                KeyTexts[i] = text;
                return text;
            }
            return IntPtr.Zero;
        }

        internal static bool TryReadInt(string keyName, int fallback, out int value)
        {
            value = 0;

            try
            {
                if (!SettingsFor(keyName, out IntPtr instance, out IntPtr key)) return false;
                if (_readMethod == IntPtr.Zero) return false;
                int def = fallback;
                IntPtr* args = stackalloc IntPtr[2];
                args[0] = key;
                args[1] = (IntPtr)(&def);
                IntPtr raised = IntPtr.Zero;
                IntPtr boxed = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                    _readMethod, instance, (void**)args, ref raised);

                if (raised != IntPtr.Zero)
                {
                    if (!_warned)
                    {
                        _warned = true;
                        ModLog.Warn("latency: reading the setting raised " + Raised.Text(raised));
                    }
                    return false;
                }

                if (!Memory.LooksLikeObject(boxed)) return false;
                value = Memory.I32(boxed + Offsets.Runtime.BoxedData);
                return true;
            }
            catch (Exception e)
            {
                if (!_warned)
                {
                    _warned = true;
                    ModLog.Warn("latency: the setting could not be read: " + ModLog.Describe(e));
                }
                return false;
            }
        }

        internal static bool WriteInt(string keyName, int value, bool save)
        {
            try
            {
                if (!SettingsFor(keyName, out IntPtr instance, out IntPtr key)) return false;
                if (_writeMethod == IntPtr.Zero) return false;
                int stored = value;
                bool storedSave = save;
                IntPtr* args = stackalloc IntPtr[3];
                args[0] = key;
                args[1] = (IntPtr)(&stored);
                args[2] = (IntPtr)(&storedSave);
                IntPtr raised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                    _writeMethod, instance, (void**)args, ref raised);

                if (raised != IntPtr.Zero)
                {
                    ModLog.Warn("latency: writing the setting raised " + Raised.Text(raised));
                    return false;
                }

                return true;
            }
            catch (Exception e)
            {
                ModLog.Warn("latency: the setting could not be written: " + ModLog.Describe(e));
                return false;
            }
        }

        private static bool TryReadOffset(out int value) => TryReadInt(null, 0, out value);
        private static bool WriteOffset(int value) => WriteInt(null, value, true);

        private static string Signed(int value) =>
            value > 0 ? "+" + value : value.ToString();

        private static IntPtr Find(IntPtr klass, string name, int parameters)
        {
            if (klass == IntPtr.Zero) return IntPtr.Zero;
            IntPtr method = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, name, parameters);
            if (method != IntPtr.Zero) return method;

            try
            {
                IntPtr iter = IntPtr.Zero;
                IntPtr current;
                IntPtr byName = IntPtr.Zero;
                while ((current = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_methods(klass, ref iter)) != IntPtr.Zero)
                {
                    if (Il2CppInterop.Runtime.IL2CPP.il2cpp_method_get_name_(current) != name) continue;
                    if ((int)Il2CppInterop.Runtime.IL2CPP.il2cpp_method_get_param_count(current) == parameters)
                        return current;
                    if (byName == IntPtr.Zero) byName = current;
                }

                if (byName != IntPtr.Zero) return byName;
            }
            catch (Exception e)
            {
                ModLog.Warn($"latency: walking a class for {name} failed: " + ModLog.Describe(e));
            }

            return IntPtr.Zero;
        }

        private static void NoteWarn(string where, Exception e)
        {
            if (_failures++ < 3)
            {
                ModLog.Warn($"latency: {where} failed: " + ModLog.Describe(e));
            }
        }

        private static int _failures;

        internal static void Uninstall()
        {
            End();
            _installed = false;
        }
    }
}
