extern alias UnityEngineCore;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngineCore::UnityEngine;
#if BEPINEX
using Lowiro.LayerCanvas;
using FastFallAsset = FastText.Data.FastTextAsset;
using FastFallFamily = FastText.Data.FastTextFontFamily;
#else
using Il2CppLowiro.LayerCanvas;
using FastFallAsset = Il2CppFastText.Data.FastTextAsset;
using FastFallFamily = Il2CppFastText.Data.FastTextFontFamily;
#endif

namespace CustomSong
{
    internal static unsafe class SongFont
    {
        private static HashSet<int> _needed;
        private static int _familyAssets = Offsets.Unresolved;
        private static int _familySets = Offsets.Unresolved;
        private static int _setAssets = Offsets.Unresolved;
        private static int _assetIdentifier = Offsets.Unresolved;
        private static int _assetBytes = Offsets.Unresolved;
        private static int _assetMultiplier = Offsets.Unresolved;
        private static int _familySettings = Offsets.Unresolved;
        private static int _familyBehaviours = Offsets.Unresolved;
        private static int _familySupports = Offsets.Unresolved;
        private static bool _resolved;
        private static bool _missing;
        private static readonly HashSet<IntPtr> _seenFamilies = new HashSet<IntPtr>();
        private static readonly HashSet<IntPtr> _seenAssets = new HashSet<IntPtr>();
        private static readonly HashSet<IntPtr> _patchedLayerAssets = new HashSet<IntPtr>();

        private sealed class LayerSaved
        {
            internal IntPtr Identity;
            internal IntPtr Sha;
            internal IntPtr OriginalBytes;
            internal IntPtr Runtime;
            internal IntPtr Scalars;
            internal int Revision;
            internal int UnitesPerEm;
            internal int Ascender;
            internal int Descender;
            internal int LineGap;
            internal int Glyphs;
            internal byte FullFace;
            internal int MissingGlyph;
            internal int ReplacementGlyph;
        }

        private static readonly Dictionary<IntPtr, LayerSaved> _savedLayerAssets =
            new Dictionary<IntPtr, LayerSaved>();
        private static byte[] _regularBytes, _boldBytes;
        private static IntPtr _regularArray, _boldArray;
        private static bool _noFont;
        private static byte[] _vivoRegular, _vivoBold;
        private static bool _gameFontsTried;
        private static byte[] _mergedRegular, _mergedBold;
        private static byte[] _gap;
        private static bool _gapTried;

        private static bool Resolve()
        {
            if (_resolved) return true;
            if (_missing) return false;
            _familyAssets = Field("FastTextFontFamily", "fontAssets");
            _familySets = Field("FastTextFontFamily", "nonEnglishLocalizationToFontSet");
            _setAssets = NestedField("FastTextFontFamily", "LocalizationFontSet", "FontAssets");
            _assetIdentifier = Field("FastTextAsset", "Identifier");
            _assetBytes = Field("FastTextAsset", "rawByteCache");
            _assetMultiplier = Field("FastTextAsset", "PointSizeMultiplier");
            _familySettings = Field("FastTextFontFamily", "settings");
            _familyBehaviours = Field("FastTextFontFamily", "behaviours");
            _familySupports = Field("FastTextFontFamily", "supportsLocalization");

            if (_familyAssets < 0 || _assetIdentifier < 0 || _assetBytes < 0)
            {
                _missing = true;
                ModLog.Warn("the font fields could not be read by name in this build; a song title " +
                            "with characters the game's fonts lack will stay blank");
                return false;
            }

            _resolved = true;
            return true;
        }

        private const string FontImage = "FastText.dll";
        private const string FontNamespace = "FastText.Data";

        private static int Field(string type, string field) =>
            Offset(Class(type), field);

        private static int NestedField(string outer, string nested, string field)
        {
            IntPtr klass = Class(outer);
            if (klass == IntPtr.Zero) return Offsets.Unresolved;
            IntPtr iter = IntPtr.Zero;
            IntPtr inner;
            while ((inner = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_nested_types(klass, ref iter)) !=
                   IntPtr.Zero)
            {
                if (Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_name_(inner) != nested) continue;
                int offset = Offset(inner, field);
                return offset < 0 ? offset : offset - Offsets.Runtime.ObjectHeader;
            }

            return Offsets.Unresolved;
        }

        private static IntPtr Class(string type) =>
            Il2CppInterop.Runtime.IL2CPP.GetIl2CppClass(FontImage, FontNamespace, type);

        private static int Offset(IntPtr klass, string field)
        {
            if (klass == IntPtr.Zero) return Offsets.Unresolved;
            IntPtr info = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_field_from_name(klass, field);
            if (info == IntPtr.Zero) return Offsets.Unresolved;
            return (int)Il2CppInterop.Runtime.IL2CPP.il2cpp_field_get_offset(info);
        }

        internal static bool Detect(List<ChartPack> packs)
        {
            var needed = new HashSet<int>();

            foreach (ChartPack pack in packs)
            {
                Collect(needed, pack.Name);
                Collect(needed, pack.Names);

                foreach (ChartInfo info in pack.Charts)
                {
                    Collect(needed, info.Name);
                    Collect(needed, info.Composer);
                    Collect(needed, info.Titles);
                    Collect(needed, info.ComposerLanguages);
                    Collect(needed, info.IllustratorLanguages);
                    Collect(needed, info.Charters);
                    Collect(needed, info.Special);
                    foreach (string[] set in info.TitleSets ?? Array.Empty<string[]>()) Collect(needed, set);
                    foreach (string[] set in info.ComposerSets ?? Array.Empty<string[]>()) Collect(needed, set);
                    foreach (string[] set in info.IllustratorSets ?? Array.Empty<string[]>()) Collect(needed, set);
                }
            }

            _needed = needed;
            return needed.Count > 0;
        }

        internal static HashSet<int> NeedOf(ChartInfo info, string[] extra)
        {
            var needed = new HashSet<int>();
            if (info != null)
            {
                Collect(needed, info.Name);
                Collect(needed, info.Composer);
                Collect(needed, info.Titles);
                Collect(needed, info.ComposerLanguages);
                Collect(needed, info.IllustratorLanguages);
                Collect(needed, info.Charters);
                Collect(needed, info.Special);
                foreach (string[] set in info.TitleSets ?? Array.Empty<string[]>()) Collect(needed, set);
                foreach (string[] set in info.ComposerSets ?? Array.Empty<string[]>()) Collect(needed, set);
                foreach (string[] set in info.IllustratorSets ?? Array.Empty<string[]>()) Collect(needed, set);
            }
            Collect(needed, extra);
            return needed;
        }

        private static void Collect(HashSet<int> needed, string[] values)
        {
            if (values == null) return;
            foreach (string value in values) Collect(needed, value);
        }

        private static void Collect(HashSet<int> needed, string text)
        {
            if (string.IsNullOrEmpty(text)) return;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c < 0x80) continue;

                if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    int pair = char.ConvertToUtf32(c, text[i + 1]);
                    i++;
                    if (!IsHangul(pair)) needed.Add(pair);
                }
                else if (!IsHangul(c))
                {
                    needed.Add(c);
                }
            }
        }

        private static bool IsHangul(int codepoint) =>
            (codepoint >= 0x1100 && codepoint <= 0x11FF) ||
            (codepoint >= 0x3130 && codepoint <= 0x318F) ||
            (codepoint >= 0xAC00 && codepoint <= 0xD7A3);

        private static void CollectAll(HashSet<int> needed, string text)
        {
            if (string.IsNullOrEmpty(text)) return;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c < 0x80) continue;

                if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    needed.Add(char.ConvertToUtf32(c, text[i + 1]));
                    i++;
                }
                else
                {
                    needed.Add(c);
                }
            }
        }

        internal static void Prepare(IntPtr family)
        {
        }

        internal static void PrepareLayerFamily(IntPtr family, HashSet<int> needed)
        {
            if (needed == null || needed.Count == 0) return;
            if (!Memory.LooksLikeObject(family)) return;

            for (int slot = 0; slot < 6; slot++)
                PrepareLayerAsset(Memory.Ptr(family + 0x18 + slot * IntPtr.Size), slot == 1 || slot == 5, needed);

            for (int i = 0; i < 3; i++)
            {
                IntPtr over = Memory.Ptr(family + 0x48 + i * IntPtr.Size);
                if (!Memory.LooksLikeObject(over) || Memory.U8(over + 0x10) == 0) continue;

                for (int slot = 0; slot < 6; slot++)
                    PrepareLayerAsset(Memory.Ptr(over + 0x18 + slot * IntPtr.Size),
                                       slot == 1 || slot == 5, needed);
            }
        }

        private static void PrepareLayerAsset(IntPtr asset, bool bold, HashSet<int> needed)
        {
            if (!Memory.LooksLikeObject(asset) || _patchedLayerAssets.Contains(asset)) return;
            IntPtr original = LayerFontBytes(asset);
            if (!Memory.LooksLikeObject(original) || Memory.ArrayBytes(original) < 12) return;
            if (Covers(original, needed)) return;
            Remember(asset);
            byte[] baseFont = CopyFontArray(original);
            byte[] gap = Gap();
            byte[] bytes = baseFont != null && gap != null ? FontMerge.Append(baseFont, gap) : null;
            if (bytes == null || !Covers(bytes, needed))
            {
                byte[] patch = bold ? MergedBytes(true) : MergedBytes(false);
                if (baseFont != null && patch != null)
                {
                    byte[] more = FontMerge.Append(baseFont, patch);
                    if (more != null && Covers(more, needed)) bytes = more;
                }
            }

            if (bytes != null && Covers(bytes, needed))
            {
                IntPtr array = SongCatalog.NewArray(original, bytes.Length);
                if (array == IntPtr.Zero) return;

                fixed (byte* source = bytes)
                    Buffer.MemoryCopy(source, (void*)(array + Offsets.Runtime.ArrayDataOffset),
                                      bytes.Length, bytes.Length);
                Memory.WritePtr(asset + 0x50, array);
                Memory.WriteI32(asset + 0x64, Memory.I32(asset + 0x64) + 1);
                _patchedLayerAssets.Add(asset);
                return;
            }

            byte[] merged = bold ? MergedBytes(true) : MergedBytes(false);
            if (merged != null && Covers(merged, needed))
            {
                if (ApplyFace(asset, original, merged, bold))
                {
                    _patchedLayerAssets.Add(asset);
                    return;
                }
                ModLog.Warn("song text: the game's merged face could not be applied to a layer font");
            }

            byte[] full = FallbackFace(bold);
            if (full != null && Covers(full, needed))
            {
                if (ApplyFace(asset, original, full, bold))
                {
                    _patchedLayerAssets.Add(asset);
                    return;
                }
                ModLog.Warn("song text: the complete fallback face could not be applied to a layer font");
            }

            ModLog.Warn($"song text: a layer font face still lacks characters " +
                        $"(magic=0x{MagicOf(original):X}, len={(int)Memory.ArrayBytes(original)}, " +
                        $"missing={MissingOf(bytes ?? baseFont)})");
        }

        private static byte[] _fallbackRegular, _fallbackBold;

        private static byte[] FallbackFace(bool bold)
        {
            byte[] cached = bold ? _fallbackBold : _fallbackRegular;
            if (cached != null) return cached;

            string[] names = bold
                ? new[] { "Dengb.ttf", "simhei.ttf", "msyhbd.ttc" }
                : new[] { "Deng.ttf", "simhei.ttf", "msyh.ttc" };
            string folder = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            byte[] gap = Gap();
            foreach (string name in names)
            {
                try
                {
                    string path = Path.Combine(folder, name);
                    if (!File.Exists(path)) continue;
                    byte[] face = File.ReadAllBytes(path);
                    if (!LooksLikeFont(face)) continue;
                    bool patched = false;
                    if (!Covers(face, _needed) && gap != null)
                    {
                        byte[] merged = FontMerge.Append(face, gap);
                        if (merged != null)
                        {
                            face = merged;
                            patched = true;
                        }
                    }
                    if (!Covers(face, _needed))
                    {
                        ModLog.Warn($"song text: the fallback face {name} still lacks " +
                                    $"{MissingOf(face)}; trying the next one");
                        continue;
                    }

                    if (bold) _fallbackBold = face;
                    else _fallbackRegular = face;
                    return face;
                }
                catch (Exception e)
                {
                    ModLog.Warn($"{name} could not be read as a layer fallback: {ModLog.Describe(e)}");
                }
            }

            return null;
        }

        private static void Remember(IntPtr asset)
        {
            if (_savedLayerAssets.ContainsKey(asset)) return;

            var saved = new LayerSaved
            {
                Identity = Memory.Ptr(asset + 0x20),
                Sha = Memory.Ptr(asset + 0x28),
                OriginalBytes = Memory.Ptr(asset + 0x50),
                Runtime = Memory.Ptr(asset + 0x58),
                Revision = Memory.I32(asset + 0x64),
            };
            IntPtr runtime = saved.Runtime;
            if (Memory.LooksLikeObject(runtime))
            {
                saved.UnitesPerEm = Memory.I32(runtime + 0x10);
                saved.Ascender = Memory.I32(runtime + 0x14);
                saved.Descender = Memory.I32(runtime + 0x18);
                saved.LineGap = Memory.I32(runtime + 0x1C);
                saved.Glyphs = Memory.I32(runtime + 0x48);
                saved.FullFace = Memory.U8(runtime + 0x30);
                saved.MissingGlyph = Memory.I32(runtime + 0x34);
                saved.ReplacementGlyph = Memory.I32(runtime + 0x38);
                saved.Scalars = Memory.Ptr(runtime + 0x40);
            }
            _savedLayerAssets.Add(asset, saved);
        }

        internal static void RestoreLayerFaces()
        {
            foreach (KeyValuePair<IntPtr, LayerSaved> entry in _savedLayerAssets)
            {
                IntPtr asset = entry.Key;
                LayerSaved saved = entry.Value;
                if (!Memory.LooksLikeObject(asset)) continue;
                Memory.WritePtr(asset + 0x20, saved.Identity);
                Memory.WritePtr(asset + 0x28, saved.Sha);
                Memory.WritePtr(asset + 0x50, saved.OriginalBytes);
                Memory.WriteI32(asset + 0x64, Memory.I32(asset + 0x64) + 1);
                IntPtr runtime = saved.Runtime;
                if (Memory.LooksLikeObject(runtime))
                {
                    Memory.WriteI32(runtime + 0x10, saved.UnitesPerEm);
                    Memory.WriteI32(runtime + 0x14, saved.Ascender);
                    Memory.WriteI32(runtime + 0x18, saved.Descender);
                    Memory.WriteI32(runtime + 0x1C, saved.LineGap);
                    Memory.WriteI32(runtime + 0x48, saved.Glyphs);
                    Memory.WriteU8(runtime + 0x30, saved.FullFace);
                    Memory.WriteI32(runtime + 0x34, saved.MissingGlyph);
                    Memory.WriteI32(runtime + 0x38, saved.ReplacementGlyph);
                    Memory.WritePtr(runtime + 0x40, saved.Scalars);
                }
            }

            _savedLayerAssets.Clear();
            _patchedLayerAssets.Clear();
        }

        private static IntPtr _fallbackFamily;
        private static IntPtr _fallbackRegularAsset, _fallbackBoldAsset;
        private static readonly Dictionary<IntPtr, IntPtr> _nodeOriginalFamilies =
            new Dictionary<IntPtr, IntPtr>();
        private static bool _saidNodeTexts;

        private static IntPtr LayerClass(string type)
        {
            IntPtr klass = FieldResolver.ClassPointer(type);
            if (klass == IntPtr.Zero)
                klass = Il2CppInterop.Runtime.IL2CPP.GetIl2CppClass(
                    "Lowiro.LayerCanvas.Runtime.dll", "Lowiro.LayerCanvas", type);
            if (klass == IntPtr.Zero)
                klass = Il2CppInterop.Runtime.IL2CPP.GetIl2CppClass(
                    "Lowiro.LayerCanvas.Common.Runtime.dll", "Lowiro.LayerCanvas", type);
            return klass;
        }

        private static Type LayerType(string type)
        {
            try
            {
                if (InteropTypeIndex.ByName().TryGetValue(type, out List<Type> types))
                    foreach (Type t in types)
                        if (t != null) return t;
            }
            catch (Exception)
            {
            }

            try
            {
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    string name = asm.GetName().Name;
                    if (name == null || name.IndexOf("LayerCanvas", StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    Type[] types;
                    try
                    {
                        types = asm.GetTypes();
                    }
                    catch (ReflectionTypeLoadException e)
                    {
                        types = e.Types;
                    }
                    catch (Exception)
                    {
                        continue;
                    }

                    foreach (Type t in types)
                        if (t != null && t.Name == type) return t;
                }
            }
            catch (Exception)
            {
            }

            return null;
        }

        private static IntPtr NewScriptable(string type)
        {
            try
            {
                if (type == "LayerFontAsset")
                {
                    LayerFontAsset created = ScriptableObject.CreateInstance<LayerFontAsset>();
                    return created == null ? IntPtr.Zero : created.Pointer;
                }
                if (type == "FontFamilySet")
                {
                    FontFamilySet created = ScriptableObject.CreateInstance<FontFamilySet>();
                    return created == null ? IntPtr.Zero : created.Pointer;
                }
            }
            catch (Exception e)
            {
                ModLog.Warn($"layer fonts: {type} could not be instantiated: " + ModLog.Describe(e));
            }

            return IntPtr.Zero;
        }

        private static IntPtr BuildLayerFontAsset(IntPtr templateBytes, byte[] font, IntPtr originalAsset, bool bold)
        {
            IntPtr runtimeClass = LayerClass("LayerFontRuntimeData");
            if (runtimeClass == IntPtr.Zero) return IntPtr.Zero;
            IntPtr runtime = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_new(runtimeClass);
            if (runtime == IntPtr.Zero) return IntPtr.Zero;
            int units = 0, ascender = 0, descender = 0, lineGap = 0, glyphs = 0;
            fixed (byte* p = font)
            {
                int head = Table(p, font.Length, 0x68656164);
                int hhea = Table(p, font.Length, 0x68686561);
                int maxp = Table(p, font.Length, 0x6D617870);
                if (head < 0 || hhea < 0 || maxp < 0) return IntPtr.Zero;
                units = U16(p, head + 18);
                ascender = (short)U16(p, hhea + 4);
                descender = (short)U16(p, hhea + 6);
                lineGap = (short)U16(p, hhea + 8);
                glyphs = U16(p, maxp + 4);
            }

            Memory.WriteI32(runtime + 0x10, units);
            Memory.WriteI32(runtime + 0x14, ascender);
            Memory.WriteI32(runtime + 0x18, descender);
            Memory.WriteI32(runtime + 0x1C, lineGap);
            Memory.WriteI32(runtime + 0x48, glyphs);
            IntPtr templateRuntime = Memory.Ptr(originalAsset + 0x58);
            int[] points = FontMerge.Codepoints(font);
            IntPtr oldScalars = Memory.LooksLikeObject(templateRuntime)
                ? Memory.Ptr(templateRuntime + 0x40) : IntPtr.Zero;
            if (points == null || !Memory.LooksLikeObject(oldScalars)) return IntPtr.Zero;
            IntPtr scalars = SongCatalog.NewArray(oldScalars, points.Length);
            if (scalars == IntPtr.Zero) return IntPtr.Zero;
            for (int i = 0; i < points.Length; i++)
                Memory.WriteI32(scalars + Offsets.Runtime.ArrayDataOffset + i * 4, points[i]);
            Memory.WritePtr(runtime + 0x40, scalars);
            Memory.WriteU8(runtime + 0x30, 1);
            Memory.WriteI32(runtime + 0x34, 0);
            Memory.WriteI32(runtime + 0x38, 0);
            IntPtr asset = NewScriptable("LayerFontAsset");
            if (asset == IntPtr.Zero) return IntPtr.Zero;
            IntPtr array = SongCatalog.NewArray(templateBytes, font.Length);
            if (array == IntPtr.Zero) return IntPtr.Zero;
            fixed (byte* source = font)
                Buffer.MemoryCopy(source, (void*)(array + Offsets.Runtime.ArrayDataOffset),
                                  font.Length, font.Length);
            string identity = $"CustomSong.LayerFamily.{(bold ? "Bold" : "Reg")}.{font.Length}";
            IntPtr ident = Il2CppInterop.Runtime.IL2CPP.ManagedStringToIl2Cpp(identity);
            Memory.WriteI32(asset + 0x18, Memory.I32(originalAsset + 0x18));
            if (ident != IntPtr.Zero)
            {
                Memory.WritePtr(asset + 0x20, ident);
                Memory.WritePtr(asset + 0x28, ident);
            }
            Memory.WritePtr(asset + 0x30, Memory.Ptr(originalAsset + 0x30));
            Memory.WriteI32(asset + 0x38, 0);
            Memory.WritePtr(asset + 0x40, IntPtr.Zero);
            Memory.WritePtr(asset + 0x48, IntPtr.Zero);
            Memory.WritePtr(asset + 0x50, array);
            Memory.WritePtr(asset + 0x58, runtime);
            Memory.WriteI32(asset + 0x60, Memory.I32(originalAsset + 0x60));
            Memory.WriteI32(asset + 0x64, Memory.I32(originalAsset + 0x64) + 1);
            return asset;
        }

        private static IntPtr FallbackFamily(IntPtr templateBytes, IntPtr originalAsset)
        {
            if (_fallbackFamily != IntPtr.Zero) return _fallbackFamily;
            byte[] regular = FallbackFont(false);
            if (regular == null) return IntPtr.Zero;
            byte[] boldBytes = FallbackFont(true);
            if (boldBytes == null) boldBytes = regular;
            IntPtr regularAsset = BuildLayerFontAsset(templateBytes, regular, originalAsset, false);
            if (regularAsset == IntPtr.Zero) return IntPtr.Zero;
            IntPtr boldAsset = boldBytes == regular
                ? regularAsset
                : BuildLayerFontAsset(templateBytes, boldBytes, originalAsset, true);
            if (boldAsset == IntPtr.Zero) boldAsset = regularAsset;
            IntPtr family = NewScriptable("FontFamilySet");
            if (family == IntPtr.Zero) return IntPtr.Zero;
            Memory.WritePtr(family + 0x18, regularAsset);
            Memory.WritePtr(family + 0x20, boldAsset);
            Memory.WritePtr(family + 0x28, regularAsset);
            Memory.WritePtr(family + 0x30, regularAsset);
            Memory.WritePtr(family + 0x38, regularAsset);
            Memory.WritePtr(family + 0x40, boldAsset);
            _fallbackRegularAsset = regularAsset;
            _fallbackBoldAsset = boldAsset;
            _fallbackFamily = family;
            return family;
        }

        private static string NodeText(IntPtr node)
        {
            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(node);
                IntPtr getter = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, "GetAuthoringText", 0);
                if (getter != IntPtr.Zero)
                {
                    IntPtr raised = IntPtr.Zero;
                    IntPtr result = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                        getter, node, null, ref raised);
                    if (raised == IntPtr.Zero && Memory.LooksLikeObject(result))
                    {
                        string text = Memory.Text(result, 512);
                        if (!string.IsNullOrEmpty(text)) return text;
                    }
                }
            }
            catch (Exception)
            {
            }

            try
            {
                IntPtr text = Memory.Ptr(node + 0x40);
                if (Memory.LooksLikeObject(text)) return Memory.Text(text, 512);
            }
            catch (Exception)
            {
            }

            return null;
        }

        private static IntPtr NodeFace(IntPtr node, IntPtr family)
        {
            int weight = Memory.U8(node + 0x58);
            if (weight < 0 || weight > 5) weight = 0;
            int language = PackText.Language();
            int over = language == 3 ? 0 : language == 0 ? 1 : language == 1 ? 2 : -1;
            if (over >= 0)
            {
                IntPtr value = Memory.Ptr(family + 0x48 + over * IntPtr.Size);
                if (Memory.LooksLikeObject(value) && Memory.U8(value + 0x10) != 0)
                {
                    IntPtr chosen = Memory.Ptr(value + 0x18 + weight * IntPtr.Size);
                    if (Memory.LooksLikeObject(chosen)) return chosen;
                }
            }

            IntPtr asset = Memory.Ptr(family + 0x18 + weight * IntPtr.Size);
            return Memory.LooksLikeObject(asset) ? asset : IntPtr.Zero;
        }

        private static bool SetNodeFont(IntPtr node, IntPtr family)
        {
            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(node);
                IntPtr setter = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, "set_Font", 1);
                if (setter == IntPtr.Zero)
                {
                    Warn("set_Font was not found on the node class");
                    return false;
                }

                IntPtr* args = stackalloc IntPtr[1];
                args[0] = family;
                IntPtr raised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(setter, node, (void**)args, ref raised);
                if (raised != IntPtr.Zero)
                {
                    Warn("set_Font raised " + Raised.Text(raised));
                    return false;
                }
                return true;
            }
            catch (Exception e)
            {
                Warn("set_Font threw " + ModLog.Describe(e));
                return false;
            }
        }

        private static bool _saidFontWarn;

        private static void Warn(string text)
        {
            if (_saidFontWarn) return;
            _saidFontWarn = true;
            ModLog.Warn("layer fonts: " + text);
        }

        private static void RestoreNodeFonts()
        {
            foreach (KeyValuePair<IntPtr, IntPtr> entry in _nodeOriginalFamilies)
            {
                IntPtr node = entry.Key;
                try
                {
                    if (!Memory.LooksLikeObject(node)) continue;
                    if (Memory.Ptr(node + 0x50) != _fallbackFamily) continue;
                    SetNodeFont(node, entry.Value);
                }
                catch (Exception)
                {
                }
            }
            _nodeOriginalFamilies.Clear();
        }

        internal static void RestoreLayerFonts()
        {
            RestoreNodeFonts();
        }

        internal static bool EnsureNodeFont(IntPtr node, string text)
        {
            try
            {
                if (!Memory.LooksLikeObject(node) || string.IsNullOrEmpty(text)) return false;
                IntPtr family = Memory.Ptr(node + 0x50);
                if (!Memory.LooksLikeObject(family)) return false;
                var needed = new HashSet<int>();
                Collect(needed, text);
                if (needed.Count == 0)
                {
                    MaybeRestoreNode(node);
                    return false;
                }

                IntPtr asset = NodeFace(node, family);
                if (asset == IntPtr.Zero) return false;
                IntPtr bytes = LayerFontBytes(asset);
                if (!Memory.LooksLikeObject(bytes)) return false;

                if (Covers(bytes, needed))
                {
                    MaybeRestoreNode(node);
                    return false;
                }

                IntPtr fallback = FallbackFamily(bytes, asset);
                if (fallback == IntPtr.Zero) return false;

                if (!_nodeOriginalFamilies.ContainsKey(node))
                    _nodeOriginalFamilies.Add(node, family);
                return SetNodeFont(node, fallback);
            }
            catch (Exception e)
            {
                ModLog.Warn("layer fonts: the node font could not be checked: " + ModLog.Describe(e));
                return false;
            }
        }

        private static void MaybeRestoreNode(IntPtr node)
        {
            if (!_nodeOriginalFamilies.TryGetValue(node, out IntPtr original)) return;
            if (_fallbackFamily == IntPtr.Zero) return;
            if (Memory.Ptr(node + 0x50) == _fallbackFamily) SetNodeFont(node, original);
        }

        private static readonly Dictionary<string, IntPtr> _fastFallbackFamilies =
            new Dictionary<string, IntPtr>();
        private static bool _saidFastFit;

        internal static void TextsOf(string baseName, int index, out string title, out string artist)
        {
            title = null;
            artist = null;
            if (string.IsNullOrEmpty(baseName)) return;
            if (!SongCatalog.TryByName(baseName, out ChartInfo info)) return;
            int language = PackText.Language();
            title = Pick(info.Titles, info.TitleSets, index, language, info.Name);
            artist = Pick(info.ComposerLanguages, info.ComposerSets, index, language, info.Composer);
        }

        private static IntPtr PrimaryAsset(IntPtr family, int style)
        {
            IntPtr assets = Memory.Ptr(family + _familyAssets);
            if (!Memory.LooksLikeObject(assets)) return IntPtr.Zero;
            int count = Memory.I32(assets + Offsets.Runtime.ArrayLength);
            if (count <= 0 || count > 16) return IntPtr.Zero;

            if (style >= 0 && style < count)
            {
                IntPtr chosen = Memory.Ptr(assets + Offsets.Runtime.ArrayDataOffset + style * IntPtr.Size);
                if (Memory.LooksLikeObject(chosen)) return chosen;
            }

            for (int i = 0; i < count; i++)
            {
                IntPtr asset = Memory.Ptr(assets + Offsets.Runtime.ArrayDataOffset + i * IntPtr.Size);
                if (Memory.LooksLikeObject(asset)) return asset;
            }

            return IntPtr.Zero;
        }

        private static bool FaceCovers(IntPtr asset, HashSet<int> needed)
        {
            if (asset == IntPtr.Zero || needed == null || needed.Count == 0) return true;
            IntPtr raw = RawBytesOf(asset);
            if (!Memory.LooksLikeObject(raw)) return false;
            return Covers(raw, needed);
        }

        private static bool WeightIsBold(string identifier) =>
            identifier != null && identifier.IndexOf("Bold", StringComparison.OrdinalIgnoreCase) >= 0;

        internal static bool FitFastText(IntPtr fastText, string text)
        {
            try
            {
                if (!Memory.LooksLikeObject(fastText)) return false;
                if (!Resolve()) return false;
                string shown = WidgetText.Read(fastText);
                var needed = new HashSet<int>();
                CollectAll(needed, !string.IsNullOrEmpty(shown) ? shown : text);
                if (needed.Count == 0) return false;
                IntPtr family = Memory.Ptr(fastText + 0x20);
                if (!Memory.LooksLikeObject(family)) return false;
                int style = Memory.U8(fastText + 0x28);
                IntPtr primary = PrimaryAsset(family, style >= 0 && style < 8 ? style : 0);
                if (primary == IntPtr.Zero || FaceCovers(primary, needed)) return false;
                bool bold = WeightIsBold(Memory.Text(Memory.Ptr(primary + _assetIdentifier), 64));
                IntPtr fallback = FastTextFallbackFamily(family, bold);
                if (fallback == IntPtr.Zero || fallback == family) return false;
                if (!WidgetText.SetFamily(fastText, fallback)) return false;
                if (!_saidFastFit)
                {
                    _saidFastFit = true;
                }
                return true;
            }
            catch (Exception e)
            {
                ModLog.Warn("song text: the per-text fallback threw " + ModLog.Describe(e));
                return false;
            }
        }

        internal static IntPtr LabelFamily(IntPtr donor, string label)
        {
            if (!Memory.LooksLikeObject(donor) || string.IsNullOrEmpty(label)) return donor;
            var needed = new HashSet<int>();
            CollectAll(needed, label);
            if (needed.Count == 0) return donor;
            IntPtr primary = PrimaryAsset(donor, 0);
            if (primary != IntPtr.Zero && FaceCovers(primary, needed)) return donor;
            IntPtr fallback = FastTextFallbackFamily(donor, false);
            return fallback == IntPtr.Zero ? donor : fallback;
        }

        private static byte[] _fallbackFontRegular, _fallbackFontBold;

        private static byte[] FallbackFont(bool bold)
        {
            byte[] cached = bold ? _fallbackFontBold : _fallbackFontRegular;
            if (cached != null) return cached;
            byte[] bytes = bold ? BoldBytes() : RegularBytes();
            if (bytes == null) return null;
            byte[] patch = MshyGap();
            if (patch != null)
            {
                byte[] merged = FontMerge.Append(bytes, patch);
                if (merged != null) bytes = merged;
                else ModLog.Warn("song text: the fallback font could not be merged with MshyGap");
            }
            if (_needed != null && _needed.Count > 0 && !Covers(bytes, _needed))
                ModLog.Warn("song text: the fallback font still lacks " + MissingOf(bytes));
            if (bold) _fallbackFontBold = bytes;
            else _fallbackFontRegular = bytes;
            return bytes;
        }

        private static IntPtr FastTextFallbackFamily(IntPtr originalFamily, bool bold)
        {
            if (!Resolve() || !Memory.LooksLikeObject(originalFamily)) return IntPtr.Zero;
            IntPtr template = PrimaryAsset(originalFamily, 0);
            if (template == IntPtr.Zero) return IntPtr.Zero;
            int multiplier = _assetMultiplier >= 0 ? Memory.I32(template + _assetMultiplier) : 0;
            string key = $"{(bold ? "b" : "r")}:{originalFamily.ToInt64():X}:{multiplier}";
            if (_fastFallbackFamilies.TryGetValue(key, out IntPtr cached)) return cached;
            if (_fastFallbackFamilies.Count >= 32) return IntPtr.Zero;
            byte[] bytes = FallbackFont(bold);
            if (bytes == null) return IntPtr.Zero;
            IntPtr like = Memory.Ptr(template + _assetBytes);
            if (!Memory.LooksLikeObject(like)) return IntPtr.Zero;
            IntPtr array = SongCatalog.NewArray(like, bytes.Length);
            if (array == IntPtr.Zero) return IntPtr.Zero;

            fixed (byte* source = bytes)
                Buffer.MemoryCopy(source, (void*)(array + Offsets.Runtime.ArrayDataOffset),
                                  bytes.Length, bytes.Length);
            IntPtr asset = NewFastAsset("CustomSong.FastFallback", array, template);
            if (asset == IntPtr.Zero) return IntPtr.Zero;
            CheckFontBytes(bytes, bold ? "bold" : "regular");
            IntPtr family = NewFastFamily(originalFamily, asset);
            if (family == IntPtr.Zero) return IntPtr.Zero;
            _fastFallbackFamilies.Add(key, family);
            return family;
        }

        private static void CheckFontBytes(byte[] bytes, string tag)
        {
        }

        private static IntPtr NewFastAsset(string name, IntPtr bytes, IntPtr template)
        {
            try
            {
                FastFallAsset created = ScriptableObject.CreateInstance<FastFallAsset>();
                if (created == null) return IntPtr.Zero;
                IntPtr asset = created.Pointer;
                IntPtr ident = Il2CppInterop.Runtime.IL2CPP.ManagedStringToIl2Cpp(name);
                if (ident != IntPtr.Zero) Memory.WritePtr(asset + _assetIdentifier, ident);
                Memory.WritePtr(asset + _assetBytes, bytes);
                if (_assetMultiplier >= 0)
                    Memory.WriteI32(asset + _assetMultiplier, Memory.I32(template + _assetMultiplier));
                return asset;
            }
            catch (Exception e)
            {
                ModLog.Warn("song text: the fallback FastTextAsset could not be made: " + ModLog.Describe(e));
                return IntPtr.Zero;
            }
        }

        private static IntPtr NewFastFamily(IntPtr original, IntPtr face)
        {
            try
            {
                FastFallFamily created = ScriptableObject.CreateInstance<FastFallFamily>();
                if (created == null) return IntPtr.Zero;
                IntPtr family = created.Pointer;
                IntPtr oldAssets = Memory.Ptr(original + _familyAssets);
                if (!Memory.LooksLikeObject(oldAssets)) return IntPtr.Zero;
                int count = Memory.I32(oldAssets + Offsets.Runtime.ArrayLength);
                if (count <= 0 || count > 16) count = 6;
                if (count < 3) count = 3;
                IntPtr assets = SongCatalog.NewArray(oldAssets, count);
                if (assets == IntPtr.Zero) return IntPtr.Zero;
                for (int i = 0; i < count; i++)
                    Memory.WritePtr(assets + Offsets.Runtime.ArrayDataOffset + i * IntPtr.Size, face);

                if (_familySettings >= 0)
                    Memory.WritePtr(family + _familySettings, Memory.Ptr(original + _familySettings));
                if (_familyBehaviours >= 0)
                    Memory.WriteI32(family + _familyBehaviours, Memory.I32(original + _familyBehaviours));
                if (_familySupports >= 0)
                    Memory.WriteU8(family + _familySupports, 0);
                Memory.WritePtr(family + _familyAssets, assets);
                if (_familySets >= 0) Memory.WritePtr(family + _familySets, IntPtr.Zero);

                IntPtr ensure = MethodResolver.MethodInfoByRuntime(
                    "FastTextFontFamily", "EnsureLookups", "FastText.dll", "FastText.Data", 0);
                if (ensure != IntPtr.Zero)
                {
                    IntPtr raised = IntPtr.Zero;
                    Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(ensure, family, null, ref raised);
                }

                return family;
            }
            catch (Exception e)
            {
                ModLog.Warn("song text: the fallback FastTextFontFamily could not be made: " +
                            ModLog.Describe(e));
                return IntPtr.Zero;
            }
        }

        private static string Pick(string[] slots, string[][] sets, int index, int language, string fallback)
        {
            if (sets != null && index >= 0 && index < sets.Length)
            {
                string[] set = sets[index];
                if (set != null && language >= 0 && language < set.Length &&
                    !string.IsNullOrEmpty(set[language]))
                    return set[language];
            }
            if (slots != null && language >= 0 && language < slots.Length &&
                !string.IsNullOrEmpty(slots[language]))
                return slots[language];
            return fallback ?? "";
        }

        internal static void ApplyTransitionFonts(IntPtr layer, IntPtr songInfo, byte difficulty)
        {
            try
            {
                if (!Memory.LooksLikeObject(layer) || !Memory.LooksLikeObject(songInfo)) return;
                ushort songId = Memory.U16(songInfo + Offsets.Song.Id);
                bool custom = SongCatalog.ById.TryGetValue(songId, out ChartInfo info);
                int index = SongCatalog.DifficultyIndexOf(difficulty);
                int language = PackText.Language();
                string title = "";
                string artist = "";
                string illustrator = "";
                int replaced = 0;

                if (custom)
                {
                    title = Pick(info.Titles, info.TitleSets, index, language, info.Name);
                    artist = Pick(info.ComposerLanguages, info.ComposerSets, index, language, info.Composer);
                    illustrator = Pick(info.IllustratorLanguages, info.IllustratorSets, index, language, "");
                    if (EnsureNodeFont(Memory.Ptr(layer + 0x280), title)) replaced++;
                    if (EnsureNodeFont(Memory.Ptr(layer + 0x298), artist)) replaced++;
                    if (EnsureNodeFont(Memory.Ptr(layer + 0x2D0), illustrator)) replaced++;
                }

                int[] nodes =
                {
                    0x280, 0x298, 0x2D0, 0x228, 0x230, 0x80, 0x88,
                    0xE0 + 0x58, 0xE0 + 0x60, 0xE0 + 0x68, 0xE0 + 0x70,
                    0xE0 + 0xB0, 0xE0 + 0xB8, 0xE0 + 0xD0,
                };
                for (int i = 0; i < nodes.Length; i++)
                {
                    IntPtr node = Memory.Ptr(layer + nodes[i]);
                    if (!Memory.LooksLikeObject(node)) continue;
                    string text = NodeText(node);
                    if (string.IsNullOrEmpty(text)) continue;
                    if (EnsureNodeFont(node, text)) replaced++;
                }

                if (!_saidNodeTexts)
                {
                    _saidNodeTexts = true;
                }
            }
            catch (Exception e)
            {
                ModLog.Warn("layer fonts: applying the transition nodes threw " + ModLog.Describe(e));
            }
        }

        private static bool ApplyFace(IntPtr asset, IntPtr like, byte[] font, bool bold)
        {
            try
            {
                Remember(asset);
                IntPtr array = SongCatalog.NewArray(like, font.Length);
                if (array == IntPtr.Zero) return false;

                fixed (byte* source = font)
                    Buffer.MemoryCopy(source, (void*)(array + Offsets.Runtime.ArrayDataOffset),
                                      font.Length, font.Length);
                int units = 0, ascender = 0, descender = 0, lineGap = 0, glyphs = 0;
                fixed (byte* p = font)
                {
                    int head = Table(p, font.Length, 0x68656164);
                    int hhea = Table(p, font.Length, 0x68686561);
                    int maxp = Table(p, font.Length, 0x6D617870);
                    if (head < 0 || hhea < 0 || maxp < 0) return false;
                    units = U16(p, head + 18);
                    ascender = (short)U16(p, hhea + 4);
                    descender = (short)U16(p, hhea + 6);
                    lineGap = (short)U16(p, hhea + 8);
                    glyphs = U16(p, maxp + 4);
                }

                IntPtr runtime = Memory.Ptr(asset + 0x58);
                if (!Memory.LooksLikeObject(runtime)) return false;
                Memory.WriteI32(runtime + 0x10, units);
                Memory.WriteI32(runtime + 0x14, ascender);
                Memory.WriteI32(runtime + 0x18, descender);
                Memory.WriteI32(runtime + 0x1C, lineGap);
                Memory.WriteI32(runtime + 0x48, glyphs);
                int[] points = FontMerge.Codepoints(font);
                IntPtr oldScalars = Memory.Ptr(runtime + 0x40);
                if (points != null && Memory.LooksLikeObject(oldScalars))
                {
                    IntPtr scalars = SongCatalog.NewArray(oldScalars, points.Length);
                    if (scalars != IntPtr.Zero)
                    {
                        for (int i = 0; i < points.Length; i++)
                            Memory.WriteI32(scalars + Offsets.Runtime.ArrayDataOffset + i * 4, points[i]);
                        Memory.WritePtr(runtime + 0x40, scalars);
                    }
                }

                Memory.WriteU8(runtime + 0x30, 1);
                Memory.WriteI32(runtime + 0x34, 0);
                Memory.WriteI32(runtime + 0x38, 0);
                string identity = $"CustomSong.LayerGap.{(bold ? "Bold" : "Reg")}.{font.Length}";
                IntPtr ident = Il2CppInterop.Runtime.IL2CPP.ManagedStringToIl2Cpp(identity);
                if (ident != IntPtr.Zero)
                {
                    Memory.WritePtr(asset + 0x20, ident);
                    Memory.WritePtr(asset + 0x28, ident);
                }

                Memory.WritePtr(asset + 0x50, array);
                Memory.WriteI32(asset + 0x64, Memory.I32(asset + 0x64) + 1);

                return true;
            }
            catch (Exception e)
            {
                ModLog.Warn("song text: the complete fallback face failed: " + ModLog.Describe(e));
                return false;
            }
        }

        private static uint MagicOf(IntPtr array)
        {
            if (!Memory.LooksLikeObject(array)) return 0;
            byte* p = (byte*)(array + Offsets.Runtime.ArrayDataOffset);
            return (uint)(p[0] << 24 | p[1] << 16 | p[2] << 8 | p[3]);
        }

        private static string MissingOf(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 12) return "none";
            var missing = new List<string>();
            fixed (byte* font = bytes)
            {
                int cmap = Table(font, bytes.Length, 0x636D6170);
                int table = cmap >= 0 ? Subtable(font, bytes.Length, cmap) : -1;
                if (table < 0) return "no-cmap";

                foreach (int cp in _needed)
                    if (!HasCharacter(font, bytes.Length, table, cp))
                    {
                        missing.Add($"0x{cp:X}");
                        if (missing.Count >= 16) break;
                    }
            }
            return missing.Count == 0 ? "none" : string.Join(" ", missing.ToArray());
        }

        private static byte[] CopyFontArray(IntPtr bytes)
        {
            if (!Memory.LooksLikeObject(bytes)) return null;
            int length = (int)Memory.ArrayBytes(bytes);
            if (length < 12) return null;
            var copy = new byte[length];
            fixed (byte* target = copy)
                Buffer.MemoryCopy((void*)(bytes + Offsets.Runtime.ArrayDataOffset),
                                  target, length, length);
            return copy;
        }

        private static IntPtr LayerFontBytes(IntPtr asset)
        {
            IntPtr bytes = Memory.Ptr(asset + 0x50);
            if (Memory.LooksLikeObject(bytes) && Memory.ArrayBytes(bytes) >= 12) return bytes;
            bytes = Memory.Ptr(asset + 0x48);
            if (Memory.LooksLikeObject(bytes) && Memory.ArrayBytes(bytes) >= 12) return bytes;

            try
            {
                IntPtr get = MethodResolver.MethodInfoByRuntime(
                    "LayerFontAsset", "get_SourceFontByteBacking",
                    "Lowiro.LayerCanvas.Runtime.dll", "Lowiro.LayerCanvas", 0);
                if (get == IntPtr.Zero) return IntPtr.Zero;
                IntPtr raised = IntPtr.Zero;
                IntPtr result = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                    get, asset, null, ref raised);
                if (raised == IntPtr.Zero && Memory.LooksLikeObject(result) &&
                    Memory.ArrayBytes(result) >= 12)
                    return result;
            }
            catch (Exception)
            {
            }

            return IntPtr.Zero;
        }

        private static readonly HashSet<string> _dumpedFaces =
            new HashSet<string>(StringComparer.Ordinal);

        private static void DumpFace(string identifier, IntPtr original)
        {
        }

        private static readonly HashSet<string> _saidFamilyFases =
            new HashSet<string>(StringComparer.Ordinal);

        private static string FamilyFaces(IntPtr family)
        {
            string line = "[";
            IntPtr assets = Memory.Ptr(family + _familyAssets);
            if (Memory.LooksLikeObject(assets))
            {
                int count = Memory.I32(assets + Offsets.Runtime.ArrayLength);
                if (count > 0 && count < 16)
                {
                    for (int i = 0; i < count; i++)
                    {
                        IntPtr asset = Memory.Ptr(assets + Offsets.Runtime.ArrayDataOffset + i * IntPtr.Size);
                        if (i > 0) line += ", ";
                        line += Memory.LooksLikeObject(asset)
                            ? (Memory.Text(Memory.Ptr(asset + _assetIdentifier), 64) ?? "?")
                            : "null";
                    }
                }
            }
            return line + "]";
        }

        internal static void LogFamily(IntPtr family, string tag)
        {
            try
            {
                if (!Memory.LooksLikeObject(family)) return;
            }
            catch (Exception)
            {
            }
        }

        private static void ReportFamily(IntPtr family)
        {
            if (_saidFamilyFases.Count >= 24) return;
            try
            {
                string line = "song font: family faces " + FamilyFaces(family);
            }
            catch (Exception)
            {
            }
        }

        private static void ReplaceIn(IntPtr assets)
        {
            if (!Memory.LooksLikeObject(assets)) return;
            int count = Memory.I32(assets + Offsets.Runtime.ArrayLength);
            if (count <= 0 || count > 8) return;

            for (int i = 0; i < count; i++)
            {
                IntPtr asset = Memory.Ptr(assets + Offsets.Runtime.ArrayDataOffset + i * IntPtr.Size);
                if (!Memory.LooksLikeObject(asset) || !_seenAssets.Add(asset)) continue;
                string identifier = Memory.Text(Memory.Ptr(asset + _assetIdentifier), 64);
                if (identifier == null) continue;
                if (identifier.IndexOf("ShinGo", StringComparison.OrdinalIgnoreCase) < 0) continue;
                IntPtr original = RawBytesOf(asset);
                if (!Memory.LooksLikeObject(original) || Memory.ArrayBytes(original) < 12) continue;
                bool light = identifier.IndexOf("Light", StringComparison.OrdinalIgnoreCase) >= 0;
                bool bold = identifier.IndexOf("Bold", StringComparison.OrdinalIgnoreCase) >= 0;
                byte[] bytes = ShingoMerged(bold, light);
                if (bytes == null) continue;
                IntPtr like = Memory.Ptr(asset + _assetBytes);
                if (!Memory.LooksLikeObject(like)) continue;
                IntPtr array = SongCatalog.NewArray(like, bytes.Length);
                if (array == IntPtr.Zero) continue;
                fixed (byte* source = bytes)
                    Buffer.MemoryCopy(source, (void*)(array + Offsets.Runtime.ArrayDataOffset),
                                      bytes.Length, bytes.Length);
                Memory.WritePtr(asset + _assetBytes, array);
            }
        }

        private static IntPtr RawBytesOf(IntPtr asset)
        {
            if (!Memory.LooksLikeObject(asset)) return IntPtr.Zero;
            IntPtr bytes = Memory.Ptr(asset + _assetBytes);
            if (Memory.LooksLikeObject(bytes) && Memory.ArrayBytes(bytes) >= 12) return bytes;

            try
            {
                IntPtr get = MethodResolver.MethodInfoByRuntime(
                    "FastTextAsset", "get_RawBytes", "FastText.dll", "FastText.Data", 0);
                if (get == IntPtr.Zero) return bytes;
                IntPtr raised = IntPtr.Zero;
                IntPtr result = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                    get, asset, null, ref raised);
                if (raised == IntPtr.Zero && Memory.LooksLikeObject(result)) return result;
            }
            catch (Exception)
            {
            }

            return bytes;
        }

        private static IntPtr Replacement(IntPtr asset, bool bold)
        {
            if (bold && _boldArray != IntPtr.Zero) return _boldArray;
            if (!bold && _regularArray != IntPtr.Zero) return _regularArray;
            byte[] bytes = bold ? MergedBytes(true) : MergedBytes(false);
            if (bytes == null) bytes = bold ? BoldBytes() : RegularBytes();
            if (bytes == null) return IntPtr.Zero;
            IntPtr like = Memory.Ptr(asset + _assetBytes);
            if (!Memory.LooksLikeObject(like)) return IntPtr.Zero;
            IntPtr array = SongCatalog.NewArray(like, bytes.Length);
            if (array == IntPtr.Zero) return IntPtr.Zero;

            fixed (byte* source = bytes)
                Buffer.MemoryCopy(source, (void*)(array + Offsets.Runtime.ArrayDataOffset),
                                  bytes.Length, bytes.Length);
            if (bold) _boldArray = array;
            else _regularArray = array;
            if (bold) _boldBytes = null;
            else _regularBytes = null;
            return array;
        }

        private static byte[] MergedBytes(bool bold)
        {
            byte[] cached = bold ? _mergedBold : _mergedRegular;
            if (cached != null) return cached;
            byte[] baseFont = OldVivoSans(bold);
            if (baseFont == null)
            {
                FindGameFonts();
                baseFont = bold ? _vivoBold : _vivoRegular;
            }
            if (baseFont == null) return null;
            CheckFontBytes(baseFont, bold ? "bold base" : "regular base");
            byte[] gap = Gap();
            if (gap == null) return null;
            CheckFontBytes(gap, "gap");
            byte[] merged = FontMerge.Append(baseFont, gap);
            if (merged == null || !Covers(merged, _needed))
            {
                ModLog.Warn("the pre-1.5 vivosans could not be merged with the gap glyphs; " +
                            "the title falls back to a system font");
                return null;
            }
            CheckFontBytes(merged, bold ? "bold merged" : "regular merged");
            if (bold) _mergedBold = merged;
            else _mergedRegular = merged;
            return merged;
        }

        private static byte[] _oldVivoRegular, _oldVivoBold;

        private static byte[] OldVivoSans(bool bold)
        {
            byte[] cached = bold ? _oldVivoBold : _oldVivoRegular;
            if (cached != null) return cached;

            try
            {
                string name = bold
                    ? "CustomSong.OldVivoSans-DemiBold.ttf"
                    : "CustomSong.OldVivoSans-Regular.ttf";
                using Stream raw = typeof(SongFont).Assembly.GetManifestResourceStream(name);
                if (raw == null)
                {
                    ModLog.Warn("the embedded pre-1.5 vivosans face is missing: " + name);
                    return null;
                }

                using var copy = new MemoryStream();
                raw.CopyTo(copy);
                byte[] bytes = copy.ToArray();
                if (bold) _oldVivoBold = bytes;
                else _oldVivoRegular = bytes;
                return bytes;
            }
            catch (Exception e)
            {
                ModLog.Warn("the embedded pre-1.5 vivosans face could not be read: " + ModLog.Describe(e));
                return null;
            }
        }

        private static byte[] NewFont(bool bold) => MergedBytes(bold);
        private static byte[] _shingoRegular, _shingoBold, _shingoLight;

        private static byte[] ShingoMerged(bool bold, bool light)
        {
            byte[] cached = light ? _shingoLight : bold ? _shingoBold : _shingoRegular;
            if (cached != null) return cached;

            try
            {
                string name = light
                    ? "CustomSong.ShingoMerged-Light.ttf"
                    : bold ? "CustomSong.ShingoMerged-Bold.ttf"
                           : "CustomSong.ShingoMerged-Regular.ttf";
                using Stream raw = typeof(SongFont).Assembly.GetManifestResourceStream(name);
                if (raw == null)
                {
                    ModLog.Warn("the embedded merged Shingo face is missing from the assembly: " + name);
                    return null;
                }

                using var copy = new MemoryStream();
                raw.CopyTo(copy);
                byte[] bytes = copy.ToArray();
                if (light) _shingoLight = bytes;
                else if (bold) _shingoBold = bytes;
                else _shingoRegular = bytes;
                return bytes;
            }
            catch (Exception e)
            {
                ModLog.Warn("the embedded merged Shingo face could not be read: " + ModLog.Describe(e));
                return null;
            }
        }

        private static byte[] _mshyGap;
        private static bool _mshyGapTried;

        private static byte[] MshyGap()
        {
            if (_mshyGapTried) return _mshyGap;
            _mshyGapTried = true;

            try
            {
                using Stream raw = typeof(SongFont).Assembly
                    .GetManifestResourceStream("CustomSong.MshyGap.ttf");
                if (raw == null)
                {
                    ModLog.Warn("the embedded MshyGap font is missing from the assembly");
                    return null;
                }

                using var copy = new MemoryStream();
                raw.CopyTo(copy);
                _mshyGap = copy.ToArray();
                return _mshyGap;
            }
            catch (Exception e)
            {
                ModLog.Warn("the embedded MshyGap font could not be read: " + ModLog.Describe(e));
                return null;
            }
        }

        private static byte[] Gap()
        {
            if (_gapTried) return _gap;
            _gapTried = true;

            try
            {
                using Stream raw = typeof(SongFont).Assembly
                    .GetManifestResourceStream("CustomSong.TitleGap.ttf");
                if (raw == null)
                {
                    ModLog.Warn("the embedded title gap font is missing from the assembly");
                    return null;
                }

                using var copy = new MemoryStream();
                raw.CopyTo(copy);
                _gap = copy.ToArray();
                return _gap;
            }
            catch (Exception e)
            {
                ModLog.Warn("the embedded title gap font could not be read: " + ModLog.Describe(e));
                return null;
            }
        }

        private static void FindGameFonts()
        {
            if (_gameFontsTried) return;
            _gameFontsTried = true;

            try
            {
                IntPtr klass = Class("FastTextAsset");
                if (klass == IntPtr.Zero) return;

                IntPtr type = Il2CppInterop.Runtime.IL2CPP.il2cpp_type_get_object(
                    Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_type(klass));
                if (type == IntPtr.Zero) return;

                IntPtr all = MethodResolver.MethodInfoByRuntime(
                    "Resources", "FindObjectsOfTypeAll", "UnityEngine.CoreModule.dll", "UnityEngine", 1);
                Scan(Invoke(all, IntPtr.Zero, type), "loaded assets", true);
                if (!HasExact()) ScanBundles(type);
                Choose();
            }
            catch (Exception e)
            {
                ModLog.Warn("the game's title fonts could not be found: " + ModLog.Describe(e));
            }
        }

        private static readonly List<IntPtr> _candidates = new List<IntPtr>();

        private static bool HasExact()
        {
            bool regular = false, bold = false;

            foreach (IntPtr asset in _candidates)
            {
                string identifier = Identifier(asset);
                if (identifier == "vivoSans-Regular") regular = true;
                else if (identifier == "vivoSans-DemiBold") bold = true;
            }

            return regular && bold;
        }

        private static void Choose()
        {
            foreach (IntPtr asset in _candidates)
                if (Identifier(asset) == "vivoSans-Regular")
                {
                    _vivoRegular = CopyFont(asset);
                    _regularName = "vivoSans-Regular";
                    break;
                }

            foreach (IntPtr asset in _candidates)
                if (Identifier(asset) == "vivoSans-DemiBold")
                {
                    _vivoBold = CopyFont(asset);
                    _boldName = "vivoSans-DemiBold";
                    break;
                }

            if (_vivoRegular == null)
                foreach (IntPtr asset in _candidates)
                    if (IsRegularWeight(Identifier(asset)))
                    {
                        _vivoRegular = CopyFont(asset);
                        _regularName = Identifier(asset);
                        break;
                    }

            if (_vivoBold == null)
                foreach (IntPtr asset in _candidates)
                    if (IsBoldWeight(Identifier(asset)))
                    {
                        _vivoBold = CopyFont(asset);
                        _boldName = Identifier(asset);
                        break;
                    }
        }

        private static string _regularName, _boldName;

        private static string Identifier(IntPtr asset) =>
            Memory.LooksLikeObject(asset) ? Memory.Text(Memory.Ptr(asset + _assetIdentifier), 64) : null;

        private static void ScanBundles(IntPtr type)
        {
            const string image = "UnityEngine.AssetBundleModule.dll";
            const string name = "UnityEngine";
            IntPtr all = MethodResolver.MethodInfoByRuntime("AssetBundle", "GetAllLoadedAssetBundles_Native", image, name, 0);
            if (all == IntPtr.Zero)
                all = MethodResolver.MethodInfoByRuntime("AssetBundle", "GetAllLoadedAssetBundles", image, name, 0);
            IntPtr load = MethodResolver.MethodInfoByRuntime("AssetBundle", "LoadAllAssetsAsync", image, name, 1);
            if (load == IntPtr.Zero)
                load = MethodResolver.MethodInfoByRuntime("AssetBundle", "LoadAllAssets", image, name, 1);
            if (all == IntPtr.Zero || load == IntPtr.Zero) return;
            IntPtr bundles = Invoke(all, IntPtr.Zero, IntPtr.Zero);
            if (!Memory.LooksLikeObject(bundles)) return;
            int count = Memory.I32(bundles + Offsets.Runtime.ArrayLength);
            if (count <= 0 || count > 256) return;

            for (int i = 0; i < count; i++)
            {
                IntPtr bundle = Memory.Ptr(bundles + Offsets.Runtime.ArrayDataOffset + i * IntPtr.Size);
                if (!Memory.LooksLikeObject(bundle)) continue;
                Scan(Invoke(load, bundle, type), "bundle", false);
                if (HasExact()) return;
            }
        }

        private static IntPtr Invoke(IntPtr method, IntPtr instance, IntPtr argument)
        {
            if (method == IntPtr.Zero) return IntPtr.Zero;
            IntPtr* args = stackalloc IntPtr[1];
            args[0] = argument;
            IntPtr raised = IntPtr.Zero;
            IntPtr result = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                method, instance, (void**)args, ref raised);
            if (raised != IntPtr.Zero)
            {
                ModLog.Warn("a font asset lookup raised: " + Raised.Text(raised));
                return IntPtr.Zero;
            }

            return result;
        }

        private static void Scan(IntPtr array, string source, bool report)
        {
            if (!Memory.LooksLikeObject(array)) return;
            int count = Memory.I32(array + Offsets.Runtime.ArrayLength);
            if (count <= 0 || count > 4096) return;
            var names = report ? new List<string>(count) : null;

            for (int i = 0; i < count; i++)
            {
                IntPtr asset = Memory.Ptr(array + Offsets.Runtime.ArrayDataOffset + i * IntPtr.Size);
                if (!Memory.LooksLikeObject(asset)) continue;
                string identifier = Memory.Text(Memory.Ptr(asset + _assetIdentifier), 64);
                if (identifier == null) continue;
                names?.Add(identifier);

                if (identifier.IndexOf("vivoSans", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    !_candidates.Contains(asset))
                    _candidates.Add(asset);
            }

            if (report)
            {
                names.RemoveAll(n => n.IndexOf("vivoSans", StringComparison.OrdinalIgnoreCase) < 0);
            }
        }

        private static bool IsRegularWeight(string identifier)
        {
            if (identifier.IndexOf("vivoSans", StringComparison.OrdinalIgnoreCase) < 0) return false;

            return identifier.IndexOf("Regular", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   identifier.IndexOf("partial400", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsBoldWeight(string identifier)
        {
            if (identifier.IndexOf("vivoSans", StringComparison.OrdinalIgnoreCase) < 0) return false;

            return identifier.IndexOf("DemiBold", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   identifier.IndexOf("partial600", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   identifier.IndexOf("Bold", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static byte[] CopyFont(IntPtr asset)
        {
            IntPtr bytes = RawBytesOf(asset);
            if (!Memory.LooksLikeObject(bytes)) return null;
            int length = (int)Memory.ArrayBytes(bytes);
            if (length < 12) return null;
            var copy = new byte[length];
            fixed (byte* target = copy)
                Buffer.MemoryCopy((void*)(bytes + Offsets.Runtime.ArrayDataOffset),
                                  target, length, length);
            return copy;
        }

        private static bool Covers(byte[] bytes, HashSet<int> needed)
        {
            if (bytes == null || bytes.Length < 12) return false;

            fixed (byte* font = bytes)
                return Covers(font, bytes.Length, needed);
        }

        private static bool Covers(byte* font, int length, HashSet<int> needed)
        {
            int cmap = Table(font, length, 0x636D6170);
            if (cmap < 0) return false;
            int table = Subtable(font, length, cmap);
            if (table < 0) return false;

            foreach (int codepoint in needed)
                if (!HasCharacter(font, length, table, codepoint)) return false;
            return true;
        }

        private static byte[] RegularBytes() => _regularBytes ??= Load("msyh.ttc", "Deng.ttf", "simhei.ttf");
        private static byte[] BoldBytes() => _boldBytes ??= Load("msyhbd.ttc", "Dengb.ttf", "simhei.ttf");

        private static byte[] Load(params string[] names)
        {
            if (_noFont) return null;
            string folder = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);

            foreach (string name in names)
            {
                try
                {
                    string path = Path.Combine(folder, name);
                    if (!File.Exists(path)) continue;
                    byte[] bytes = File.ReadAllBytes(path);
                    if (!LooksLikeFont(bytes))
                    {
                        ModLog.Warn($"{path} is not a font file");
                        continue;
                    }

                    return bytes;
                }
                catch (Exception e)
                {
                    ModLog.Warn($"{name} could not be read: {ModLog.Describe(e)}");
                }
            }

            _noFont = true;
            ModLog.Warn("no system CJK font was found; a song title with characters the game's " +
                        "fonts lack will stay blank");
            return null;
        }

        private static bool LooksLikeFont(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 12) return false;
            uint tag = (uint)(bytes[0] << 24 | bytes[1] << 16 | bytes[2] << 8 | bytes[3]);
            return tag == 0x00010000 || tag == 0x4F54544F || tag == 0x74727565 || tag == 0x74746366;
        }

        private static bool Covers(IntPtr bytes, HashSet<int> needed)
        {
            if (!Memory.LooksLikeObject(bytes)) return false;
            int length = (int)Memory.ArrayBytes(bytes);
            if (length < 12) return false;
            return Covers((byte*)(bytes + Offsets.Runtime.ArrayDataOffset), length, needed);
        }

        private static int Table(byte* font, int length, uint tag)
        {
            if (length < 12) return -1;
            int baseAt = 0;
            uint version = U32(font, 0);
            if (version == 0x74746366)
            {
                if (length < 16 || U32(font, 8) == 0) return -1;
                uint first = U32(font, 12);
                if (first >= length || first + 12 > length) return -1;
                baseAt = (int)first;
                version = U32(font, baseAt);
            }

            if (version != 0x00010000 && version != 0x4F54544F && version != 0x74727565) return -1;
            int count = U16(font, baseAt + 4);
            for (int i = 0; i < count; i++)
            {
                int record = baseAt + 12 + i * 16;
                if (record + 16 > length) return -1;
                if (U32(font, record) == tag) return (int)U32(font, record + 8);
            }

            return -1;
        }

        private static int Subtable(byte* font, int length, int cmap)
        {
            int count = U16(font, cmap + 2);
            int best = -1;

            for (int i = 0; i < count; i++)
            {
                int record = cmap + 4 + i * 8;
                if (record + 8 > length) break;
                int platform = U16(font, record);
                int encoding = U16(font, record + 2);
                int offset = cmap + (int)U32(font, record + 4);
                if (offset + 2 > length) continue;
                int format = U16(font, offset);
                if (format != 4 && format != 12 && format != 6) continue;

                if ((format != 12 && platform == 3 && encoding == 1) ||
                    (format == 12 && platform == 3 && encoding == 10))
                    return offset;
                if (best < 0) best = offset;
            }

            return best;
        }

        private static bool HasCharacter(byte* font, int length, int table, int codepoint)
        {
            if (table + 2 > length) return false;
            int format = U16(font, table);
            if (format == 12)
            {
                if (table + 16 > length) return false;
                long groups = U32(font, table + 12);
                if (groups <= 0 || groups > 4096 || table + 16 + groups * 12 > length) return false;

                for (int i = 0; i < groups; i++)
                {
                    int at = table + 16 + i * 12;
                    uint start = U32(font, at);
                    uint end = U32(font, at + 4);
                    uint gid = U32(font, at + 8);
                    if (codepoint < start || codepoint > end) continue;
                    return gid + (codepoint - start) != 0;
                }
                return false;
            }

            if (format == 6)
            {
                if (table + 10 > length) return false;
                int first = U16(font, table + 6);
                int count = U16(font, table + 8);
                if (codepoint < first || codepoint >= first + count) return false;
                int at = table + 10 + (codepoint - first) * 2;
                return at + 2 <= length && U16(font, at) != 0;
            }

            if (codepoint > 0xFFFF || table + 16 > length) return false;
            int segments = U16(font, table + 6) / 2;
            int ends = table + 14;
            int starts = ends + segments * 2 + 2;
            int deltas = starts + segments * 2;
            int ranges = deltas + segments * 2;
            if (segments <= 0 || ranges + segments * 2 > length) return false;

            for (int i = 0; i < segments; i++)
            {
                if (codepoint > U16(font, ends + i * 2)) continue;
                int start = U16(font, starts + i * 2);
                if (codepoint < start) return false;
                int delta = (short)U16(font, deltas + i * 2);
                int range = U16(font, ranges + i * 2);
                if (range == 0) return ((codepoint + delta) & 0xFFFF) != 0;
                int glyphAt = ranges + i * 2 + range + (codepoint - start) * 2;
                if (glyphAt + 2 > length) return false;
                return U16(font, glyphAt) != 0;
            }

            return false;
        }

        private static int U16(byte* p, int offset) => p[offset] << 8 | p[offset + 1];

        private static uint U32(byte* p, int offset) =>
            (uint)(p[offset] << 24 | p[offset + 1] << 16 | p[offset + 2] << 8 | p[offset + 3]);
    }
}
