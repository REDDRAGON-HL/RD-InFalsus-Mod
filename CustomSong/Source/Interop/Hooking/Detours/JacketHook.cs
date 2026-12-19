extern alias UnityEngineCore;
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using UnityEngineCore::UnityEngine;

namespace CustomSong
{
    internal static unsafe partial class Hooks
    {
        private const string Image = "Game.Common.dll";
        private const string Namespace = "ifapp.Game.Common";

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr ApAFn(IntPtr songData, IntPtr songInfo, byte large, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr MiaFn(IntPtr owner, IntPtr releaser, IntPtr reference, byte forceReload,
                                      IntPtr methodInfo);
        private static NativeHook<ApAFn> _apa;
        private static ApAFn _apaTramp;
        private static NativeHook<MiaFn> _mia;
        private static MiaFn _miaTramp;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr ZoaFn(IntPtr songData, IntPtr chartInfo, byte large, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr LiaFn(IntPtr owner, IntPtr reference, IntPtr methodInfo);
        private static NativeHook<ZoaFn> _zoa;
        private static ZoaFn _zoaTramp;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr FcbFn(IntPtr songData, IntPtr songInfo, byte large, IntPtr methodInfo);
        private static NativeHook<FcbFn> _fcb;
        private static FcbFn _fcbTramp;
        private static NativeHook<ZoaFn> _ecb;
        private static ZoaFn _ecbTramp;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr GetAssetFn(IntPtr reference, IntPtr methodInfo);
        private static NativeHook<GetAssetFn> _getAsset;
        private static GetAssetFn _getAssetTramp;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte FlagFn(IntPtr reference, IntPtr methodInfo);
        private static NativeHook<FlagFn> _isValid;
        private static FlagFn _isValidTramp;
        private static NativeHook<FlagFn> _isDone;
        private static FlagFn _isDoneTramp;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr HandleResultFn(IntPtr handle, IntPtr methodInfo);
        private static HandleResultFn _handleResult;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void SetTextureRefFn(IntPtr sprite, IntPtr reference, IntPtr methodInfo);
        private static NativeHook<SetTextureRefFn> _setTextureRef;
        private static SetTextureRefFn _setTextureRefTramp;
        private static readonly Dictionary<string, IntPtr> SpriteRefs =
            new Dictionary<string, IntPtr>(StringComparer.Ordinal);
        private static int _setRefLogs;
        private static NativeHook<LiaFn> _lia;
        private static LiaFn _liaTramp;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr UmaFn(IntPtr backgrounds, int background, IntPtr methodInfo);
        private static NativeHook<UmaFn> _uma;
        private static UmaFn _umaTramp;

        private static bool InstallJacket()
        {
            IntPtr reference = MethodResolver.ByName("SongData", "_ecb");
            if (reference == IntPtr.Zero) return false;
            byte[] referencePrologue = Prologue(reference);
            _apa = new NativeHook<ApAFn>
            {
                Target = reference,
                Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte, IntPtr, IntPtr>)&ApADetour,
            };
            _apa.Attach();
            _apaTramp = _apa.Trampoline;
            bool ok = Landed(Hook.JacketReference, reference, referencePrologue);

            IntPtr load = MethodResolver.ByRuntime("AddressableHandleAutoReleaser", "_FvA",
                                                   Image, Namespace);
            if (load == IntPtr.Zero)
            {
                ModLog.Error("AddressableHandleAutoReleaser._MIA could not be found; custom " +
                                  "jackets will not be substituted onto the song list");
            }
            else
            {
                byte[] loadPrologue = Prologue(load);
                _mia = new NativeHook<MiaFn>
                {
                    Target = load,
                    Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, byte, IntPtr, IntPtr>)&MiaDetour,
                };
                _mia.Attach();
                _miaTramp = _mia.Trampoline;
                ok &= Landed(Hook.JacketMaterial, load, loadPrologue);
            }

            ok &= InstallChartReference();
            ok &= InstallChartLoader();
            ok &= InstallTexttureReferences();
            ok &= InstallAssetReference();
            ok &= InstallSpriteTextureRef();
            ok &= InstallBackground();
            return ok;
        }

        private static bool InstallTexttureReferences()
        {
            IntPtr song = MethodResolver.ByName("SongData", "_fcb");
            if (song != IntPtr.Zero)
            {
                _fcb = new NativeHook<FcbFn>
                {
                    Target = song,
                    Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte, IntPtr, IntPtr>)&FcbDetour,
                };
                _fcb.Attach();
                _fcbTramp = _fcb.Trampoline;
            }

            IntPtr chart = MethodResolver.ByName("SongData", "_Ecb");
            if (chart != IntPtr.Zero)
            {
                _ecb = new NativeHook<ZoaFn>
                {
                    Target = chart,
                    Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte, IntPtr, IntPtr>)&EcbDetour,
                };
                _ecb.Attach();
                _ecbTramp = _ecb.Trampoline;
            }

            return song != IntPtr.Zero && chart != IntPtr.Zero;
        }

        private static bool InstallAssetReference()
        {
            try
            {
                IntPtr module = GameAssembly.Base;
                IntPtr addr = module == IntPtr.Zero ? IntPtr.Zero : module + 0x1DC1430;
                if (addr != IntPtr.Zero)
                    _handleResult = System.Runtime.InteropServices.Marshal
                        .GetDelegateForFunctionPointer<HandleResultFn>(addr);
            }
            catch (Exception e)
            {
                ModLog.Warn("AssetReference handle-result helper could not be taken: " + ModLog.Describe(e));
            }

            IntPtr target = MethodResolver.ByRuntime("AssetReference", "get_Asset",
                                                     "Unity.Addressables.dll", "UnityEngine.AddressableAssets");
            if (target == IntPtr.Zero)
            {
                ModLog.Warn("AssetReference.get_Asset could not be found; the transition's custom " +
                            "jacket texture will stay its fallback");
                return false;
            }

            byte[] prologue = Prologue(target);
            _getAsset = new NativeHook<GetAssetFn>
            {
                Target = target,
                Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&GetAssetDetour,
            };
            _getAsset.Attach();
            _getAssetTramp = _getAsset.Trampoline;
            bool ok = Landed(Hook.JacketReference, target, prologue);

            IntPtr valid = MethodResolver.ByRuntime("AssetReference", "IsValid",
                                           "Unity.Addressables.dll", "UnityEngine.AddressableAssets");
            if (valid != IntPtr.Zero)
            {
                _isValid = new NativeHook<FlagFn>
                {
                    Target = valid,
                    Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)&IsValidDetour,
                };
                _isValid.Attach();
                _isValidTramp = _isValid.Trampoline;
            }

            IntPtr done = MethodResolver.ByRuntime("AssetReference", "get_IsDone",
                                          "Unity.Addressables.dll", "UnityEngine.AddressableAssets");
            if (done != IntPtr.Zero)
            {
                _isDone = new NativeHook<FlagFn>
                {
                    Target = done,
                    Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)&IsDoneDetour,
                };
                _isDone.Attach();
                _isDoneTramp = _isDone.Trampoline;
            }

            IntPtr keyValid = MethodResolver.ByRuntime("AssetReference", "RuntimeKeyIsValid",
                                            "Unity.Addressables.dll", "UnityEngine.AddressableAssets");
            if (keyValid != IntPtr.Zero)
            {
                _keyValid = new NativeHook<FlagFn>
                {
                    Target = keyValid,
                    Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)&KeyValidDetour,
                };
                _keyValid.Attach();
                _keyValidTramp = _keyValid.Trampoline;
            }

            return ok;
        }

        private static NativeHook<FlagFn> _keyValid;
        private static FlagFn _keyValidTramp;
        private static int _flagCalls;

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte KeyValidDetour(IntPtr reference, IntPtr methodInfo)
        {
            if (!Faulted)
            {
                try
                {
                    bool hit = JacketCatalog.Lookup(reference, out IntPtr ignored);
                    if (_flagCalls < 8)
                    {
                        _flagCalls++;
                    }
                    if (hit) return 1;
                }
                catch (Exception e)
                {
                    Fault(Hook.JacketReference, e);
                }
            }
            return _keyValidTramp(reference, methodInfo);
        }

        private static bool _saidGetAsset;
        private static int _getAssetCalls;

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static IntPtr GetAssetDetour(IntPtr reference, IntPtr methodInfo)
        {
            if (!Faulted)
            {
                try
                {
                    bool hit = JacketCatalog.Lookup(reference, out IntPtr textture);
                    if (_getAssetCalls < 6)
                    {
                        _getAssetCalls++;
                    }
                    if (hit && textture != IntPtr.Zero)
                    {
                        if (!_saidGetAsset)
                        {
                            _saidGetAsset = true;
                        }
                        return textture;
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.JacketReference, e);
                }
            }

            return _getAssetTramp(reference, methodInfo);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte IsValidDetour(IntPtr reference, IntPtr methodInfo)
        {
            if (!Faulted)
            {
                try
                {
                    bool hit = JacketCatalog.Lookup(reference, out IntPtr ignored);
                    if (_flagCalls < 8)
                    {
                        _flagCalls++;
                    }
                    if (hit) return 1;
                }
                catch (Exception e)
                {
                    Fault(Hook.JacketReference, e);
                }
            }
            return _isValidTramp(reference, methodInfo);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte IsDoneDetour(IntPtr reference, IntPtr methodInfo)
        {
            if (!Faulted)
            {
                try
                {
                    bool hit = JacketCatalog.Lookup(reference, out IntPtr ignored);
                    if (_flagCalls < 8)
                    {
                        _flagCalls++;
                    }
                    if (hit) return 1;
                }
                catch (Exception e)
                {
                    Fault(Hook.JacketReference, e);
                }
            }
            return _isDoneTramp(reference, methodInfo);
        }

        private static bool _saidTransitionApply;
        private static IntPtr _paintedTarget;
        private static string _paintedPath;
        private static IntPtr _transitionReference;

        private static bool InstallSpriteTextureRef()
        {
            IntPtr target = MethodResolver.ByRuntime("SpriteNode", "set_TextureRef",
                                                     "Lowiro.LayerCanvas.Runtime.dll", "Lowiro.LayerCanvas");
            if (target == IntPtr.Zero)
            {
                ModLog.Warn("SpriteNode.set_TextureRef could not be found; the transition jacket's " +
                            "sprite references cannot be watched");
                return false;
            }

            byte[] prologue = Prologue(target);
            _setTextureRef = new NativeHook<SetTextureRefFn>
            {
                Target = target,
                Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&SetTextureRefDetour,
            };
            _setTextureRef.Attach();
            _setTextureRefTramp = _setTextureRef.Trampoline;
            return Landed(Hook.JacketReference, target, prologue);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void SetTextureRefDetour(IntPtr sprite, IntPtr reference, IntPtr methodInfo)
        {
            if (!Faulted && Memory.LooksLikeObject(sprite) && Memory.LooksLikeObject(reference))
            {
                try
                {
                    SpriteRefs[$"{sprite.ToInt64()}"] = reference;
                    if (_setRefLogs < 6)
                    {
                        _setRefLogs++;
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.JacketReference, e);
                }
            }

            if (_setTextureRefTramp != null) _setTextureRefTramp(sprite, reference, methodInfo);
        }

        private static IntPtr RefOfSprite(IntPtr sprite)
        {
            if (SpriteRefs.TryGetValue($"{sprite.ToInt64()}", out IntPtr known) &&
                Memory.LooksLikeObject(known))
                return known;
            IntPtr field = Memory.Ptr(sprite + 0x58);
            return Memory.LooksLikeObject(field) ? field : IntPtr.Zero;
        }

        private static int _transitionPathLogs;

        private static void LogTransitionPath(string why)
        {
            if (_transitionPathLogs >= 8) return;
            _transitionPathLogs++;
        }

        private static bool _saidGlobalTexture;

        internal static void RegisterGlobalTextture(IntPtr reference, IntPtr texture)
        {
            if (!Memory.LooksLikeObject(reference) || texture == IntPtr.Zero) return;

            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(reference);
                IntPtr getter = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, "get_AssetGUID", 0);
                if (getter == IntPtr.Zero) return;
                IntPtr raised = IntPtr.Zero;
                IntPtr guidPtr = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                    getter, reference, null, ref raised);
                if (raised != IntPtr.Zero || guidPtr == IntPtr.Zero) return;
                JacketCatalog.ChartGuid = guidPtr;
                string guid = Memory.Text(guidPtr, 512);
                SetGlobalTexture(guid, texture);
                if (!_saidGlobalTexture)
                {
                    _saidGlobalTexture = true;
                }
            }
            catch (Exception e)
            {
                if (!_saidGlobalTexture)
                {
                    _saidGlobalTexture = true;
                    ModLog.Warn("transition jacket: global texture registration failed: " + ModLog.Describe(e));
                }
            }
        }

        private static void SetGlobalTexture(string guid, IntPtr texture)
        {
            try
            {
                var tex = new Texture2D(texture);
                Shader.SetGlobalTexture(guid, tex);
            }
            catch (Exception e)
            {
                ModLog.Warn("transition jacket: Shader.SetGlobalTexture failed: " + ModLog.Describe(e));
            }
        }

        private static int _standaloneId = 0x10000000;
        private static bool _saidStandalone;
        private static IntPtr _standaloneGuid;
        private static IntPtr _standaloneAtlas;
        private static IntPtr _standaloneTexture;

        private static bool RegisterStandalone(IntPtr layer, IntPtr texture)
        {
            if (texture == IntPtr.Zero || JacketCatalog.ChartGuid == IntPtr.Zero) return false;

            try
            {
                int jacketAt = FieldResolver.Lookup("LayerCanvasSongTransitionLayer", "jacket");
                if (jacketAt < 0) jacketAt = 0x250;
                IntPtr sprite = Memory.Ptr(layer + jacketAt);
                if (!Memory.LooksLikeObject(sprite)) return false;
                IntPtr canvas = Memory.Ptr(sprite + 0x100);
                if (!Memory.LooksLikeObject(canvas)) return false;
                IntPtr atlas = Memory.Ptr(canvas + 0x178);
                if (!Memory.LooksLikeObject(atlas))
                {
                    ModLog.Warn("transition jacket: there is no atlas manager on the canvas");
                    return false;
                }

                if (_standaloneGuid == JacketCatalog.ChartGuid && _standaloneAtlas == atlas &&
                    _standaloneTexture == texture)
                    return true;
                IntPtr rejected = Memory.Ptr(atlas + 0x98);
                if (Memory.LooksLikeObject(rejected))
                {
                    try { DictCall(rejected, "Remove", JacketCatalog.ChartGuid, false, 0, IntPtr.Zero); }
                    catch (Exception) { }
                }

                IntPtr entryClass = Il2CppInterop.Runtime.IL2CPP.GetIl2CppClass(
                    "Lowiro.LayerCanvas.Runtime.dll", "Lowiro.LayerCanvas.Internal",
                    "AtlasManager+StandaloneEntry");
                if (entryClass == IntPtr.Zero)
                    entryClass = FieldResolver.ClassPointer("StandaloneEntry");
                if (entryClass == IntPtr.Zero)
                {
                    ModLog.Warn("transition jacket: StandaloneEntry type was not found");
                    return false;
                }

                int id = _standaloneId++;
                IntPtr entry = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_new(entryClass);
                if (entry == IntPtr.Zero) return false;
                Memory.WritePtr(entry + 0x10, JacketCatalog.ChartGuid);
                Memory.WriteF64(entry + 0x18, 0.0);
                Memory.WriteI64(entry + 0x20, 0);
                Memory.WriteI32(entry + 0x28, 0);
                Memory.WriteI32(entry + 0x30, id);
                Memory.WritePtr(entry + 0x50, texture);
                IntPtr byGuid = Memory.Ptr(atlas + 0x28);
                IntPtr byId = Memory.Ptr(atlas + 0x30);
                bool a = Memory.LooksLikeObject(byGuid) &&
                         DictCall(byGuid, "set_Item", JacketCatalog.ChartGuid, false, 0, entry);
                bool b = Memory.LooksLikeObject(byId) &&
                         DictCall(byId, "set_Item", IntPtr.Zero, true, id, entry);

                if (!_saidStandalone)
                {
                    _saidStandalone = true;
                }

                if (a && b)
                {
                    _standaloneGuid = JacketCatalog.ChartGuid;
                    _standaloneAtlas = atlas;
                    _standaloneTexture = texture;
                }

                return a && b;
            }
            catch (Exception e)
            {
                if (!_saidStandalone)
                {
                    _saidStandalone = true;
                    ModLog.Warn("transition jacket: standalone registration failed: " + ModLog.Describe(e));
                }
                return false;
            }
        }

        private static bool DictCall(IntPtr dict, string name, IntPtr key, bool keyIsInt, int intKey,
                                     IntPtr value)
        {
            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(dict);
                if (klass == IntPtr.Zero) return false;
                int argc = value == IntPtr.Zero ? 1 : 2;
                IntPtr method = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(
                    klass, name, argc);
                if (method == IntPtr.Zero) return false;
                IntPtr* args = stackalloc IntPtr[2];
                args[0] = keyIsInt ? (IntPtr)(&intKey) : key;
                args[1] = value;
                IntPtr raised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, dict, (void**)args, ref raised);
                return raised == IntPtr.Zero;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static IntPtr _transitionLayer;
        private static int _transitionTicks;
        private static bool _saidOverlayRect;

        private static bool VectorOf(IntPtr sprite, string name, out float x, out float y)
        {
            x = 0f;
            y = 0f;
            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(sprite);
                IntPtr getter = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, name, 0);
                if (getter == IntPtr.Zero) return false;
                IntPtr raised = IntPtr.Zero;
                IntPtr boxed = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                    getter, sprite, null, ref raised);
                if (raised != IntPtr.Zero || !Memory.LooksLikeObject(boxed)) return false;
                x = Memory.F32(boxed + Offsets.Runtime.BoxedData);
                y = Memory.F32(boxed + Offsets.Runtime.BoxedData + 4);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool ShowTransitionOverlay(IntPtr layer)
        {
            IntPtr texture = JacketCatalog.ChartTextture;
            if (!Memory.LooksLikeObject(texture)) return false;
            int jacketAt = FieldResolver.Lookup("LayerCanvasSongTransitionLayer", "jacket");
            if (jacketAt < 0) jacketAt = 0x250;
            IntPtr sprite = Memory.Ptr(layer + jacketAt);
            if (!Memory.LooksLikeObject(sprite)) return false;
            bool gotPos = VectorOf(sprite, "get_GlobalPosition", out float gx, out float gy);
            bool gotSize = VectorOf(sprite, "get_Size", out float w, out float h);
            bool gotPivot = VectorOf(sprite, "get_Pivot", out float px, out float py);
            if (!gotPos || !gotSize || w <= 0f || h <= 0f)
            {
                gx = Memory.F32(sprite + 0x20);
                gy = Memory.F32(sprite + 0x24);
                w = Memory.F32(sprite + 0x38);
                h = Memory.F32(sprite + 0x3c);
                px = Memory.F32(sprite + 0x48);
                py = Memory.F32(sprite + 0x4c);
            }
            if (w <= 0f || h <= 0f) return false;

            if (!_saidOverlayRect)
            {
                _saidOverlayRect = true;
            }

            TransitionJacketOverlay.Show(texture, gx - w * 0.5f, gy - h * 0.5f, w, h);
            return true;
        }

        internal static void TickTransitionJacket()
        {
            if (_transitionLayer == IntPtr.Zero) return;
            if (_transitionTicks > 600)
            {
                TransitionJacketOverlay.Hide();
                return;
            }
            _transitionTicks++;

            try
            {
                if (!Memory.LooksLikeObject(_transitionLayer) ||
                    new Component(_transitionLayer).gameObject == null)
                {
                    _transitionLayer = IntPtr.Zero;
                    _transitionTicks = 0;
                    TransitionJacketOverlay.Hide();
                    return;
                }

                ApplyTransitionJacket(_transitionLayer);
            }
            catch (Exception)
            {
                _transitionLayer = IntPtr.Zero;
                _transitionTicks = 0;
                TransitionJacketOverlay.Hide();
            }
        }

        internal static void ApplyTransitionJacket(IntPtr layer)
        {
            if (!Memory.LooksLikeObject(layer))
            {
                LogTransitionPath("layer is not an object");
                return;
            }

            if (layer != _transitionLayer)
            {
                _transitionLayer = layer;
                _transitionTicks = 0;
            }

            if (RegisterStandalone(layer, JacketCatalog.ChartTextture)) return;
            string path = JacketCatalog.ChartImagePath;
            if (string.IsNullOrEmpty(path)) path = JacketCatalog.PathOfTextture(JacketCatalog.ChartTextture);
            if (string.IsNullOrEmpty(path))
            {
                LogTransitionPath($"no picture path (texture=0x{JacketCatalog.ChartTextture.ToInt64():X})");
                return;
            }

            int jacketAt = FieldResolver.Lookup("LayerCanvasSongTransitionLayer", "jacket");
            if (jacketAt < 0) jacketAt = 0x250;
            int backAt = FieldResolver.Lookup("LayerCanvasSongTransitionLayer", "backgroundJacket");
            if (backAt < 0) backAt = 0x270;
            IntPtr jacket = Memory.Ptr(layer + jacketAt);
            IntPtr background = Memory.Ptr(layer + backAt);
            string[] names = { "jacketBacking", "gridTexture", "songDiffLineTexture", "jacketFrame" };
            int[] offsets = { 0x258, 0x240, 0x248, 0x260 };
            IntPtr sourceSprite = IntPtr.Zero;
            IntPtr sourceRef = IntPtr.Zero;
            IntPtr sourceText = IntPtr.Zero;

            for (int i = 0; i < names.Length && sourceText == IntPtr.Zero; i++)
            {
                int at = FieldResolver.Lookup("LayerCanvasSongTransitionLayer", names[i]);
                if (at < 0) at = offsets[i];
                IntPtr sprite = Memory.Ptr(layer + at);
                if (!Memory.LooksLikeObject(sprite)) continue;
                IntPtr reference = RefOfSprite(sprite);
                if (!Memory.LooksLikeObject(reference)) continue;

                try
                {
                    byte done = _isDoneTramp != null ? _isDoneTramp(reference, IntPtr.Zero) : (byte)255;
                    IntPtr raw = _handleResult != null
                        ? _handleResult(reference + 0x28, IntPtr.Zero)
                        : IntPtr.Zero;
                    IntPtr text = GetAssetOf(reference, out string fail);
                    LogTransitionPath($"{names[i]} offset=0x{at:X} sprite=0x{sprite.ToInt64():X} " +
                                      $"ref=0x{reference.ToInt64():X} done={done} " +
                                      $"raw=0x{raw.ToInt64():X} rawClass={Memory.ClassName(raw)} " +
                                      $"tex=0x{text.ToInt64():X}" +
                                      (fail == null ? "" : " " + fail));
                    if (!Memory.LooksLikeObject(text) && Memory.LooksLikeObject(raw) &&
                        Memory.ClassName(raw) == "Texture2D")
                        text = raw;
                    if (Memory.LooksLikeObject(text))
                    {
                        sourceSprite = sprite;
                        sourceRef = reference;
                        sourceText = text;
                    }
                }
                catch (Exception e)
                {
                    LogTransitionPath($"{names[i]} failed: " + ModLog.Describe(e));
                }
            }

            if (!Memory.LooksLikeObject(sourceText))
            {
                LogTransitionPath("no source texture among the transition sprites");
                return;
            }

            if (sourceText != _paintedTarget || path != _paintedPath)
            {
                _paintedTarget = sourceText;
                _paintedPath = path;
                bool painted = JacketFactory.Overpaint(sourceText, path, out string why);
                if (!_saidTransitionApply)
                {
                    _saidTransitionApply = true;
                }
                if (!painted) return;
            }

            IntPtr copy = CopyReference(sourceRef);
            if (copy == IntPtr.Zero) return;
            _transitionReference = copy;
            bool a = SetSpriteTextureRef(jacket, copy);
            bool b = SetSpriteTextureRef(background, copy);
            if (a || b)
            {
                if (!_saidServedRef)
                {
                    _saidServedRef = true;
                }
            }
        }

        private static IntPtr GetAssetOf(IntPtr reference, out string fail)
        {
            fail = null;
            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(reference);
                IntPtr getter = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, "get_Asset", 0);
                if (getter == IntPtr.Zero)
                {
                    fail = "(no get_Asset)";
                    return IntPtr.Zero;
                }

                IntPtr raised = IntPtr.Zero;
                IntPtr result = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                    getter, reference, null, ref raised);
                if (raised != IntPtr.Zero)
                {
                    fail = "(raised " + Raised.Text(raised) + ")";
                    return IntPtr.Zero;
                }
                return result;
            }
            catch (Exception e)
            {
                fail = "(" + ModLog.Describe(e) + ")";
                return IntPtr.Zero;
            }
        }

        private static bool _saidServedRef;

        private static int ResolveSource(IntPtr layer, string name, int fallback)
        {
            int at = FieldResolver.Lookup("LayerCanvasSongTransitionLayer", name);
            if (at < 0) at = fallback;
            IntPtr sprite = Memory.Ptr(layer + at);
            if (!Memory.LooksLikeObject(sprite)) return -1;
            IntPtr reference = RefOfSprite(sprite);
            return Memory.LooksLikeObject(reference) ? at : -1;
        }

        private static IntPtr CopyReference(IntPtr source)
        {
            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(source);
                if (klass == IntPtr.Zero) return IntPtr.Zero;
                IntPtr copy = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_new(klass);
                if (copy == IntPtr.Zero) return IntPtr.Zero;

                for (int off = 0x10; off < 0x40; off += IntPtr.Size)
                    Memory.WritePtr(copy + off, Memory.Ptr(source + off));
                return copy;
            }
            catch (Exception e)
            {
                ModLog.Warn("transition jacket: reference copy failed: " + ModLog.Describe(e));
                return IntPtr.Zero;
            }
        }

        private static bool SetSpriteTextureRef(IntPtr sprite, IntPtr reference)
        {
            if (!Memory.LooksLikeObject(sprite)) return false;

            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(sprite);
                IntPtr setter = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, "set_TextureRef", 1);
                if (setter == IntPtr.Zero) return false;
                IntPtr* args = stackalloc IntPtr[1];
                args[0] = reference;
                IntPtr raised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(setter, sprite, (void**)args, ref raised);
                return raised == IntPtr.Zero;
            }
            catch (Exception e)
            {
                ModLog.Warn("transition jacket: set_TextureRef failed: " + ModLog.Describe(e));
                return false;
            }
        }

        private static bool _saidFcb;

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static IntPtr FcbDetour(IntPtr songData, IntPtr songInfo, byte large, IntPtr methodInfo)
        {
            if (!_saidFcb)
            {
                _saidFcb = true;
            }

            IntPtr fallback = _fcbTramp(songData, songInfo, large, methodInfo);

            if (!Faulted)
            {
                try
                {
                    if (JacketCatalog.FindTextture(songInfo, out IntPtr texture))
                        JacketCatalog.Arm(fallback, texture, false, true);
                    else JacketCatalog.Disarm(fallback);
                }
                catch (Exception e)
                {
                    JacketCatalog.Disarm(fallback);
                    Fault(Hook.JacketReference, e);
                }
            }

            return fallback;
        }

        private static bool _saidEcb;
        private static bool _saidEcbFound;

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static IntPtr EcbDetour(IntPtr songData, IntPtr chartInfo, byte large, IntPtr methodInfo)
        {
            if (!_saidEcb)
            {
                _saidEcb = true;
            }

            IntPtr fallback = _ecbTramp(songData, chartInfo, large, methodInfo);

            if (!Faulted)
            {
                try
                {
                    bool found = JacketCatalog.FindByChartTextture(chartInfo, out IntPtr texture);
                    if (!_saidEcbFound)
                    {
                        _saidEcbFound = true;
                        IntPtr vt = fallback == IntPtr.Zero ? IntPtr.Zero : Memory.Ptr(fallback);
                        string slots = vt == IntPtr.Zero
                            ? "vt=0"
                            : $"vt=0x{vt.ToInt64():X} s240=0x{Memory.Ptr(vt + 0x240).ToInt64():X} " +
                              $"s1a0=0x{Memory.Ptr(vt + 0x1a0).ToInt64():X}";
                    }

                    if (found)
                    {
                        JacketCatalog.ChartTextture = texture;
                        if (string.IsNullOrEmpty(JacketCatalog.ChartImagePath))
                            JacketCatalog.ChartImagePath = JacketCatalog.PathOfTextture(texture);
                        JacketCatalog.Arm(fallback, texture, false, true);
                        RegisterGlobalTextture(fallback, texture);

                        try
                        {
                            IntPtr fallbackText = _getAssetTramp == null
                                ? IntPtr.Zero
                                : _getAssetTramp(fallback, methodInfo);
                            if (fallbackText != IntPtr.Zero &&
                                (fallbackText != _paintedTarget || JacketCatalog.ChartImagePath != _paintedPath))
                            {
                                _paintedTarget = fallbackText;
                                _paintedPath = JacketCatalog.ChartImagePath;
                                bool painted = JacketFactory.Overpaint(fallbackText, _paintedPath, out string why);
                                if (!_saidTransitionApply)
                                {
                                    _saidTransitionApply = true;
                                }
                            }
                        }
                        catch (Exception e)
                        {
                            if (!_saidTransitionApply)
                            {
                                _saidTransitionApply = true;
                                ModLog.Warn("transition jacket: fallback texture could not be taken: " +
                                            ModLog.Describe(e));
                            }
                        }
                    }
                    else
                    {
                        JacketCatalog.ChartTextture = IntPtr.Zero;
                        JacketCatalog.ChartImagePath = null;
                        JacketCatalog.ChartGuid = IntPtr.Zero;
                        JacketCatalog.Disarm(fallback);
                    }
                }
                catch (Exception e)
                {
                    JacketCatalog.Disarm(fallback);
                    Fault(Hook.ChartReference, e);
                }
            }

            return fallback;
        }

        private static bool InstallBackground()
        {
            IntPtr target = MethodResolver.ByName("GameplayBackgrounds", "_xzA");
            if (target == IntPtr.Zero)
            {
                ModLog.Warn("GameplayBackgrounds._UmA could not be found; a custom song will play " +
                                 "over the game's own background");
                return false;
            }

            byte[] prologue = Prologue(target);
            _uma = new NativeHook<UmaFn>
            {
                Target = target,
                Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr, IntPtr>)&UmaDetour,
            };
            _uma.Attach();
            _umaTramp = _uma.Trampoline;
            return Landed(Hook.Background, target, prologue);
        }

        private static bool InstallChartReference()
        {
            IntPtr target = MethodResolver.ByName("SongData", "_Dcb");
            if (target == IntPtr.Zero)
            {
                ModLog.Warn("SongData._ZOA could not be found; the loading screen and the " +
                                 "results screen will keep the game's fallback jacket");
                return false;
            }

            byte[] prologue = Prologue(target);
            _zoa = new NativeHook<ZoaFn>
            {
                Target = target,
                Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte, IntPtr, IntPtr>)&ZoaDetour,
            };
            _zoa.Attach();
            _zoaTramp = _zoa.Trampoline;
            return Landed(Hook.ChartReference, target, prologue);
        }

        private static bool InstallChartLoader()
        {
            IntPtr target = MethodResolver.ByRuntime("AddressableHandleAutoReleaser", "_EvA",
                                                     Image, Namespace);
            if (target == IntPtr.Zero)
            {
                ModLog.Warn("AddressableHandleAutoReleaser._LIA could not be found; anything " +
                                 "that loads a jacket through it will draw the game's fallback");
                return false;
            }

            byte[] prologue = Prologue(target);
            _lia = new NativeHook<LiaFn>
            {
                Target = target,
                Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr>)&LiaDetour,
            };
            _lia.Attach();
            _liaTramp = _lia.Trampoline;
            return Landed(Hook.ChartMaterial, target, prologue);
        }

        private static void DetachJacket()
        {
            _uma?.Detach();
            _uma = null;
            _umaTramp = null;
            _lia?.Detach();
            _lia = null;
            _liaTramp = null;
            _zoa?.Detach();
            _zoa = null;
            _zoaTramp = null;
            _fcb?.Detach();
            _fcb = null;
            _fcbTramp = null;
            _ecb?.Detach();
            _ecb = null;
            _ecbTramp = null;
            _mia?.Detach();
            _mia = null;
            _miaTramp = null;
            _apa?.Detach();
            _apa = null;
            _apaTramp = null;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static IntPtr ApADetour(IntPtr songData, IntPtr songInfo, byte large, IntPtr methodInfo)
        {
            Alive(Hook.JacketReference);
            IntPtr fallback = _apaTramp(songData, songInfo, large, methodInfo);
            ApACalls++;

            if (!Faulted)
            {
                try
                {
                    if (JacketCatalog.Find(songInfo, out IntPtr material))
                    {
                        JacketCatalog.Arm(fallback, material, false);
                        ApAArmed++;
                    }
                    else JacketCatalog.Disarm(fallback);
                }
                catch (Exception e)
                {
                    JacketCatalog.Disarm(fallback);
                    Fault(Hook.JacketReference, e);
                }
            }

            return fallback;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static IntPtr MiaDetour(IntPtr owner, IntPtr releaser, IntPtr reference, byte forceReload,
                                        IntPtr methodInfo)
        {
            Alive(Hook.JacketMaterial);
            MiaCalls++;

            if (!Faulted)
            {
                try
                {
                    if (JacketCatalog.TryClaim(reference, out IntPtr material, out bool _))
                    {
                        MiaClaimed++;
                        return material;
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.JacketMaterial, e);
                }
            }

            return _miaTramp(owner, releaser, reference, forceReload, methodInfo);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static IntPtr ZoaDetour(IntPtr songData, IntPtr chartInfo, byte large, IntPtr methodInfo)
        {
            Alive(Hook.ChartReference);
            IntPtr fallback = _zoaTramp(songData, chartInfo, large, methodInfo);
            ZoaCalls++;

            if (!Faulted)
            {
                try
                {
                    if (JacketCatalog.FindByChart(chartInfo, out IntPtr material))
                    {
                        JacketCatalog.Arm(fallback, material, false);
                        ZoaArmed++;
                    }
                    else JacketCatalog.Disarm(fallback);
                }
                catch (Exception e)
                {
                    JacketCatalog.Disarm(fallback);
                    Fault(Hook.ChartReference, e);
                }
            }

            return fallback;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static IntPtr LiaDetour(IntPtr owner, IntPtr reference, IntPtr methodInfo)
        {
            Alive(Hook.ChartMaterial);
            LiaCalls++;

            if (!Faulted)
            {
                try
                {
                    if (JacketCatalog.TryClaim(reference, out IntPtr material, out bool background))
                    {
                        LiaClaimed++;
                        return background
                            ? CloneBackground(owner, reference, material, methodInfo)
                            : material;
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.ChartMaterial, e);
                }
            }

            return _liaTramp(owner, reference, methodInfo);
        }

        private static IntPtr CloneBackground(IntPtr owner, IntPtr reference, IntPtr ours, IntPtr methodInfo)
        {
            IntPtr game = _liaTramp(owner, reference, methodInfo);
            if (_backgroundCloneFailed) return game;
            string reason = null;
            if (!Memory.LooksLikeObject(game)) reason = "the game's own material did not load";
            IntPtr clone = reason == null ? BackgroundClone.Build(game, ours, out reason) : IntPtr.Zero;

            if (clone != IntPtr.Zero)
            {
                return clone;
            }

            _backgroundCloneFailed = true;
            ModLog.Error($"the background material could not be cloned from the game's own: " +
                              $"{reason}; this mod's background substitution is off for this session");
            return game;
        }

        private static bool _backgroundCloneFailed;

        private static bool BackgroundExists(IntPtr backgrounds, int index)
        {
            IntPtr array = Memory.Ptr(backgrounds + 0x18);
            if (!Memory.LooksLikeObject(array)) return false;
            return index >= 0 && index < Memory.I32(array + Offsets.Runtime.ArrayLength);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static IntPtr UmaDetour(IntPtr backgrounds, int background, IntPtr methodInfo)
        {
            Alive(Hook.Background);
            UmaCalls++;
            var entry = default(BackgroundCatalog.Entry);
            string why = null;
            bool armed = false;
            int chosen = background;

            if (!Faulted)
            {
                try
                {
                    armed = JacketCatalog.PlayingBase != null &&
                             BackgroundCatalog.Find(JacketCatalog.PlayingBase,
                                                    JacketCatalog.PlayingDifficulty,
                                                    out entry, out why);

                    if (!armed && CurrentSong.TryReadSong(out IntPtr song))
                        armed = BackgroundCatalog.Find(song, CurrentSong.Difficulty(),
                                                       out entry, out why);

                    if (armed && entry.GameBackground >= 0 && BackgroundExists(backgrounds, entry.GameBackground))
                        chosen = entry.GameBackground;
                }
                catch (Exception e)
                {
                    JacketCatalog.Disarm();
                    Fault(Hook.Background, e);
                }
            }

            IntPtr fallback = _umaTramp(backgrounds, chosen, methodInfo);

            if (!Faulted)
            {
                try
                {
                    if (armed && entry.GameBackground >= 0)
                    {
                        JacketCatalog.Disarm();
                        VideoBackground.Stop();
                    }
                    else if (armed)
                    {
                        JacketCatalog.Arm(fallback, entry.Material, true);
                        UmaArmed++;
                    }
                    else
                    {
                        JacketCatalog.Disarm();
                        VideoBackground.Stop();

                        if (why != null)
                        {
                            UmaUnset++;
                            ModLog.Warn($"the in-play background was not replaced: {why}");
                        }
                    }
                }
                catch (Exception e)
                {
                    JacketCatalog.Disarm();
                    Fault(Hook.Background, e);
                }
            }

            return fallback;
        }
    }
}
