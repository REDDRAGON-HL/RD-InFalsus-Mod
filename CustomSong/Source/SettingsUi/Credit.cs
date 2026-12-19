extern alias UnityEngineCore;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngineCore::UnityEngine;

namespace CustomSong
{
    internal static unsafe class Credit
    {
        private const int LayerIllustrator = 0x2B0;
        private const int C2dAnchor = 0xC8 + 0x10;
        private const int C2dOffset = 0xC8 + 0x18;
        private const int C2dType = 0xC8 + 0x24;
        private const int C2dRenderableScale = 0xC8 + 0x28;
        private const int C2dId = 0x178;
        private const int TextAlignment = 0x34;
        private const int SongCharts = 0x18;
        private const int ChartStride = 0x30;
        private const int ChartDesigner = 0x10;
        private const string CloneName = "ChartDesignerContainer";

        private static readonly string[] Captions =
        {
            "谱面设计",
            "譜面設計",
            "Chart Design",
            "譜面デザイン",
            "채보 디자인",
        };

        private static readonly string[] IllustratorCaptions =
        {
            "插画师",
            "插畫師",
            "Illustrator",
            "イラスト",
            "일러스트",
        };
        private const string None = "-";
        private static string Caption() => Captions[PackText.Language()];
        private static string IllustratorCaption() => IllustratorCaptions[PackText.Language()];
        private const float MirrorShift = 10f;
        private static bool _saidBlock;
        private static IntPtr _clone;
        private static IntPtr[] _texts;
        private static string _written;
        private static IntPtr _writtenSong;
        private static bool _mirrored;
        private static float _rowOffsetX;
        private static float _rowOffsetY;

        internal static bool Install()
        {
            if (LevelLabelHooks.WatchesTransition)
            {
                return true;
            }

            ModLog.Warn("chart credit: the transition screen could not be hooked; the " +
                               "designer's name has nowhere to go");
            return false;
        }

        internal static void FromTransition(IntPtr layer, IntPtr songInfo, byte difficulty)
        {
            try
            {
                if (!Memory.LooksLikeObject(layer) || !Memory.LooksLikeObject(songInfo))
                {
                    Report("the transition handed nothing usable");
                    return;
                }

                string layerClass = Memory.ClassName(layer);
                if (layerClass != "SongTransitionLayer" && layerClass != "LayerCanvasSongTransitionLayer")
                {
                    Report($"the layer is '{layerClass}'");
                    return;
                }

                int slotIndex = SongCatalog.DifficultyIndexOf(difficulty);
                if (slotIndex < 0)
                {
                    Report($"difficulty flag {difficulty} has no chart slot");
                    return;
                }

                if (layerClass == "LayerCanvasSongTransitionLayer")
                {
                    NewTransition(layer, songInfo, slotIndex);
                    return;
                }

                int illustrator = FieldResolver.Lookup("LayerCanvasSongTransitionLayer", "illustratorContainer");
                if (illustrator < 0) illustrator = FieldResolver.Lookup("SongTransitionLayer", "illustratorContainer");
                if (illustrator < 0) illustrator = LayerIllustrator;
                IntPtr block = Memory.Ptr(layer + illustrator);
                if (!Memory.LooksLikeObject(block))
                {
                    Report($"the credit block is not at +0x{illustrator:X}");
                    return;
                }

                if (!_saidBlock)
                {
                    _saidBlock = true;
                }

                int index = SongCatalog.DifficultyIndexOf(difficulty);
                if (index < 0)
                {
                    Report($"difficulty flag {difficulty} has no chart slot");
                    return;
                }

                Relabel(block);
                IntPtr copy = Clone(block);
                if (copy == IntPtr.Zero) return;

                if (_texts == null || _texts.Length < 2)
                {
                    var found = new List<IntPtr>();
                    Collect(new GameObject(copy).transform, found);
                    _texts = found.ToArray();
                    if (_texts.Length < 2)
                    {
                        Report($"the copied row has {_texts.Length} text node(s)");
                        return;
                    }
                }

                string designer = Field(songInfo, index, ChartDesigner);
                if (string.IsNullOrEmpty(designer))
                    Report($"the selected chart has no designer (slot {index})");

                Write(string.IsNullOrEmpty(designer) ? None : designer, songInfo);
            }
            catch (Exception e)
            {
                Guard("the credit row", e);
            }
        }

        private static bool _newPending, _newBuilt;
        private static IntPtr _newRoot, _newDonor;
        private static IntPtr _newWantedLayer, _newBuiltLayer;
        private static IntPtr _captionNode, _valueNode;
        private static ushort _newWantedSong;
        private static int _newWantedIndex = -1;
        private static string _newWantedCaption, _newWantedAuthor;
        private const int GroupPosition = 0x20;
        private const int GroupOpacity = 0x48;
        private const int NodePosition = 0x20;
        private const int NodeScale = 0x28;
        private const int TextAlignment1 = 0x82;

        private static void NewTransition(IntPtr layer, IntPtr songInfo, int index)
        {
            ushort songId = Memory.U16(songInfo + Offsets.Song.Id);
            string designer = Field(songInfo, index, ChartDesigner);
            if (string.IsNullOrEmpty(designer))
            {
                IntPtr live = SongCatalog.LiveSongOf(songInfo);
                IntPtr charts = Memory.Ptr(live + SongCharts);
                int count = Memory.LooksLikeObject(charts)
                    ? Memory.I32(charts + Offsets.Runtime.ArrayLength) : -1;
                IntPtr value = IntPtr.Zero;
                int items = -1;
                if (count > index && index >= 0)
                {
                    int stride = Offsets.Chart.Size > 0 ? Offsets.Chart.Size : ChartStride;
                    IntPtr element = charts + Offsets.Runtime.ArrayDataOffset + index * stride;
                    value = Memory.Ptr(element + ChartDesigner);
                    items = Memory.LooksLikeObject(value)
                        ? Memory.I32(value + Offsets.Runtime.ArrayLength) : -2;
                }
                string baseName = Memory.Text(Memory.Ptr(live + Offsets.Song.BaseName), 64);
                string raw = "";
                if (items > 0 && items < 64)
                {
                    for (int i = 0; i < items && i < 5; i++)
                    {
                        string item = Memory.Text(Memory.Ptr(value + Offsets.Runtime.ArrayDataOffset +
                                                             i * IntPtr.Size), 64);
                        raw += $"[{item ?? "null"}]";
                    }
                }
            }
            string author = string.IsNullOrEmpty(designer) ? None : designer;
            string caption = Caption();

            if (_newWantedLayer == layer && _newWantedSong == songId &&
                _newWantedIndex == index && _newWantedCaption == caption &&
                _newWantedAuthor == author && (_newBuilt || _newPending))
                return;
            _newWantedLayer = layer;
            _newWantedSong = songId;
            _newWantedIndex = index;
            _newWantedCaption = caption;
            _newWantedAuthor = author;
            _newPending = true;
        }

        private static void Drop()
        {
            if (_newRoot == IntPtr.Zero) return;
            try
            {
                var go = new GameObject(_newRoot);
                if (go != null)
                {
                    go.SetActive(false);
                    UnityEngineCore::UnityEngine.Object.Destroy(go);
                }
            }
            catch (Exception)
            {
            }
            _newRoot = IntPtr.Zero;
            _newDonor = IntPtr.Zero;
            _captionNode = _valueNode = IntPtr.Zero;
            _newBuiltLayer = IntPtr.Zero;
            _newBuilt = false;
        }

        private static bool _saidFamilies;

        internal static void PrepareTransitionFonts(IntPtr layer, IntPtr songInfo)
        {
            try
            {
                if (Memory.LooksLikeObject(layer)) SongFont.RestoreLayerFonts();
            }
            catch (Exception e)
            {
                Guard("the transition fonts", e);
            }
        }

        internal static void NoteGameplayStart()
        {
        }

        internal static void Tick()
        {
            try
            {
                if (_newPending)
                {
                    if (!Memory.LooksLikeObject(_newWantedLayer))
                    {
                        _newPending = false;
                        return;
                    }

                    if (!_newBuilt || _newBuiltLayer != _newWantedLayer || !Alive(_newRoot))
                    {
                        Drop();
                        if (!BuildRow()) return;
                        _newBuilt = true;
                        _newBuiltLayer = _newWantedLayer;
                    }
                    else
                    {
                        WriteTexts();
                    }

                    _newPending = false;
                }
            }
            catch (Exception e)
            {
                Guard("the credit row", e);
            }
        }

        private static void WriteTexts()
        {
            if (_captionNode != IntPtr.Zero)
            {
                LayerText.Set(_captionNode, _newWantedCaption);
                SongFont.EnsureNodeFont(_captionNode, _newWantedCaption);
            }
            if (_valueNode != IntPtr.Zero)
            {
                LayerText.Set(_valueNode, _newWantedAuthor);
                SongFont.EnsureNodeFont(_valueNode, _newWantedAuthor);
            }
        }

        private static bool BuildRow()
        {
            int containerAt = FieldResolver.Lookup("LayerCanvasSongTransitionLayer", "illustratorContainer");
            if (containerAt < 0) containerAt = 0x2C8;
            int nameAt = FieldResolver.Lookup("LayerCanvasSongTransitionLayer", "illustratorName");
            if (nameAt < 0) nameAt = 0x2D0;
            IntPtr donor = Memory.Ptr(_newWantedLayer + containerAt);
            IntPtr value = Memory.Ptr(_newWantedLayer + nameAt);
            if (!Memory.LooksLikeObject(donor) || !Memory.LooksLikeObject(value)) return false;
            GameObject donorGo, valueGo;
            try
            {
                donorGo = new Component(donor).gameObject;
                valueGo = new Component(value).gameObject;
            }
            catch (Exception)
            {
                return false;
            }

            if (donorGo == null || valueGo == null) return false;
            Transform parent = donorGo.transform;
            if (parent == null) return false;
            int valueIndex = valueGo.transform.GetSiblingIndex();

            UnityEngineCore::UnityEngine.Object spawned =
                UnityEngineCore::UnityEngine.Object.Instantiate(donorGo, parent, false);
            if (spawned == null) return false;
            GameObject copy = new GameObject(spawned.Pointer);
            copy.name = CloneName;
            copy.SetActive(true);

            bool parentOk = copy.transform.parent != null &&
                            copy.transform.parent.Pointer == parent.Pointer;
            if (!parentOk)
            {
                try
                {
                    copy.transform.SetParent(parent, false);
                    parentOk = copy.transform.parent != null &&
                               copy.transform.parent.Pointer == parent.Pointer;
                }
                catch (Exception)
                {
                }
            }

            IntPtr group = Component(copy.Pointer, "LayerGroup");
            if (group == IntPtr.Zero)
            {
                try { UnityEngineCore::UnityEngine.Object.Destroy(copy); } catch (Exception) { }
                return false;
            }

            _captionNode = _valueNode = IntPtr.Zero;
            MirrorGroup(donor, group);
            CopyChildren(copy.transform, valueIndex);
            _newRoot = copy.Pointer;
            _newDonor = donor;
            string parentName = "";
            try { parentName = parent.gameObject == null ? "" : parent.gameObject.name; } catch (Exception) { }
            ReadVector(donor, "get_Position", out float dx, out float dy, GroupPosition);
            ReadVector(group, "get_Position", out float cx, out float cy, GroupPosition);
            IntPtr donorParent = IntPtr.Zero;
            try { donorParent = parent.parent == null ? IntPtr.Zero : parent.parent.Pointer; } catch (Exception) { }
            return true;
        }

        private static void MirrorGroup(IntPtr donorGroup, IntPtr cloneGroup)
        {
            if (ReadVector(donorGroup, "get_Position", out float x, out float y, GroupPosition))
                PutVector(cloneGroup, "set_Position", -2f * x + MirrorShift, 0f);
            PutSingle(cloneGroup, "set_Opacity", 1f);
        }

        private static void CopyChildren(Transform root, int valueIndex)
        {
            int count = root.childCount;
            for (int i = 0; i < count; i++)
            {
                Transform child = root.GetChild(i);
                if (child == null) continue;
                GameObject childGo;
                try
                {
                    childGo = child.gameObject;
                }
                catch (Exception)
                {
                    continue;
                }
                if (childGo == null) continue;
                IntPtr text = Component(childGo.Pointer, "TextNode");
                if (text != IntPtr.Zero)
                {
                    if (ReadVector(text, "get_Position", out float x, out float y, NodePosition))
                        PutVector(text, "set_Position", -x, y);
                    PutInt(text, "set_HorizontalAlignment", 0);
                    if (i == valueIndex)
                    {
                        _valueNode = text;
                        LayerText.Set(text, _newWantedAuthor);
                        SongFont.EnsureNodeFont(text, _newWantedAuthor);
                    }
                    else
                    {
                        if (_captionNode == IntPtr.Zero) _captionNode = text;
                        LayerText.Set(text, _newWantedCaption);
                        SongFont.EnsureNodeFont(text, _newWantedCaption);
                    }
                }

                IntPtr sprite = Component(childGo.Pointer, "SpriteNode");
                if (sprite != IntPtr.Zero)
                {
                    if (ReadVector(sprite, "get_Position", out float x, out float y, NodePosition))
                        PutVector(sprite, "set_Position", -x, y);
                    if (ReadVector(sprite, "get_Scale", out float sx, out float sy, NodeScale))
                        PutVector(sprite, "set_Scale", -sx, sy);
                }
            }
        }

        private static void Follow()
        {
            if (_newRoot == IntPtr.Zero || _newDonor == IntPtr.Zero) return;
            try
            {
                IntPtr group = Component(_newRoot, "LayerGroup");
                if (group == IntPtr.Zero) return;
                if (ReadSingle(_newDonor, "get_Opacity", out float opacity, GroupOpacity))
                    PutSingle(group, "set_Opacity", opacity);
            }
            catch (Exception)
            {
            }
        }

        private static bool ReadVector(IntPtr node, string name, out float x, out float y, int fallback)
        {
            x = y = 0f;
            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(node);
                IntPtr getter = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, name, 0);
                if (getter != IntPtr.Zero)
                {
                    IntPtr raised = IntPtr.Zero;
                    IntPtr boxed = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                        getter, node, null, ref raised);
                    if (raised == IntPtr.Zero && Memory.LooksLikeObject(boxed))
                    {
                        x = Memory.F32(boxed + Offsets.Runtime.BoxedData);
                        y = Memory.F32(boxed + Offsets.Runtime.BoxedData + 4);
                        return true;
                    }
                }
            }
            catch (Exception)
            {
            }

            if (fallback <= 0) return false;
            x = Memory.F32(node + fallback);
            y = Memory.F32(node + fallback + 4);
            return true;
        }

        private static bool ReadSingle(IntPtr node, string name, out float value, int fallback)
        {
            value = 0f;
            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(node);
                IntPtr getter = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, name, 0);
                if (getter != IntPtr.Zero)
                {
                    IntPtr raised = IntPtr.Zero;
                    IntPtr boxed = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                        getter, node, null, ref raised);
                    if (raised == IntPtr.Zero && Memory.LooksLikeObject(boxed))
                    {
                        value = Memory.F32(boxed + Offsets.Runtime.BoxedData);
                        return true;
                    }
                }
            }
            catch (Exception)
            {
            }

            if (fallback <= 0) return false;
            value = Memory.F32(node + fallback);
            return true;
        }

        private static bool _saidPutError;

        private static void PutVector(IntPtr node, string name, float x, float y)
        {
            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(node);
                IntPtr method = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, name, 1);
                if (method == IntPtr.Zero)
                {
                    SayPutError(name);
                    return;
                }

                float* value = stackalloc float[2];
                value[0] = x;
                value[1] = y;
                IntPtr* args = stackalloc IntPtr[1];
                args[0] = (IntPtr)value;
                IntPtr raised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, node, (void**)args, ref raised);
                if (raised != IntPtr.Zero) SayPutError(name);
            }
            catch (Exception)
            {
                SayPutError(name);
            }
        }

        private static void PutSingle(IntPtr node, string name, float value)
        {
            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(node);
                IntPtr method = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, name, 1);
                if (method == IntPtr.Zero)
                {
                    SayPutError(name);
                    return;
                }

                float local = value;
                IntPtr* args = stackalloc IntPtr[1];
                args[0] = (IntPtr)(&local);
                IntPtr raised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, node, (void**)args, ref raised);
                if (raised != IntPtr.Zero) SayPutError(name);
            }
            catch (Exception)
            {
                SayPutError(name);
            }
        }

        private static void PutInt(IntPtr node, string name, int value)
        {
            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(node);
                IntPtr method = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, name, 1);
                if (method == IntPtr.Zero)
                {
                    SayPutError(name);
                    return;
                }

                int local = value;
                IntPtr* args = stackalloc IntPtr[1];
                args[0] = (IntPtr)(&local);
                IntPtr raised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, node, (void**)args, ref raised);
                if (raised != IntPtr.Zero) SayPutError(name);
            }
            catch (Exception)
            {
                SayPutError(name);
            }
        }

        private static void SayPutError(string name)
        {
            if (_saidPutError) return;
            _saidPutError = true;
            ModLog.Warn($"chart credit: the {name} property could not be invoked");
        }

        private static string _reported;
        private static long _reportedAt;

        private static void Report(string why)
        {
            long now = Environment.TickCount64;
            if (_reported == why && now - _reportedAt < 1500) return;
            _reported = why;
            _reportedAt = now;
            ModLog.WarnRelease($"chart credit: no designer row — {why}");
        }

        private static void Note(string why)
        {
            long now = Environment.TickCount64;
            if (_reported == why && now - _reportedAt < 1500) return;
            _reported = why;
            _reportedAt = now;
            ModLog.Load($"chart credit: {why}");
        }

        private static IntPtr Clone(IntPtr block)
        {
            var container = new Component(block);
            if (container == null) return IntPtr.Zero;
            GameObject row = container.gameObject;
            if (row == null) return IntPtr.Zero;
            Transform parent = row.transform;
            if (parent == null) return IntPtr.Zero;

            if (!row.activeInHierarchy)
                Note("the game's credit row is off with the chart's illustrator; both lines stay off");
            PurgeDuplicates(parent);

            if (_clone != IntPtr.Zero)
            {
                if (Alive(_clone) && ParentedUnder(_clone, parent)) return _clone;
                ForgetWrongCopy(parent);
            }

            UnityEngineCore::UnityEngine.Object spawned =
                UnityEngineCore::UnityEngine.Object.Instantiate(row, parent);
            if (spawned == null)
            {
                Report("the game's credit row could not be copied");
                return IntPtr.Zero;
            }

            GameObject copy = new GameObject(spawned.Pointer);
            copy.name = CloneName;
            _clone = copy.Pointer;
            _written = null;
            _writtenSong = IntPtr.Zero;
            _mirrored = false;
            CaptureRowOffset(row.transform);
            FreshSlots(copy.transform);

            if (!_mirrored)
            {
                Mirror(copy.transform);
                _mirrored = true;
            }

            if (!copy.activeSelf) copy.SetActive(true);
            Place(copy.transform);
            return _clone;
        }

        private static void PurgeDuplicates(Transform row)
        {
            int children = row.childCount;
            for (int i = children - 1; i >= 0; i--)
            {
                Transform child = row.GetChild(i);
                if (child == null) continue;
                GameObject go;
                try
                {
                    go = child.gameObject;
                }
                catch (Exception)
                {
                    continue;
                }

                if (go == null || go.name != CloneName) continue;
                if (go.Pointer == _clone) continue;

                ModLog.WarnRelease("chart credit: a copy from an earlier transition was still " +
                                   "under the row; it is removed");
                try
                {
                    UnityEngineCore::UnityEngine.Object.Destroy(go);
                }
                catch (Exception e)
                {
                    Guard("dropping an old credit copy", e);
                }
            }
        }

        private static bool ParentedUnder(IntPtr copy, Transform row)
        {
            try
            {
                var at = new GameObject(copy).transform;
                Transform parent = at != null ? at.parent : null;
                return parent != null && parent.Pointer == row.Pointer;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void ForgetWrongCopy(Transform row)
        {
            if (_clone != IntPtr.Zero)
            {
                try
                {
                    if (Alive(_clone) && !ParentedUnder(_clone, row))
                        UnityEngineCore::UnityEngine.Object.Destroy(new GameObject(_clone));
                }
                catch (Exception)
                {
                }
            }

            _clone = IntPtr.Zero;
            _texts = null;
            _written = null;
            _mirrored = false;
        }

        private static void CaptureRowOffset(Transform row)
        {
            IntPtr rowNode = Constrained(row);
            if (rowNode == IntPtr.Zero) return;
            _rowOffsetX = Memory.F32(rowNode + C2dOffset);
            _rowOffsetY = Memory.F32(rowNode + C2dOffset + 4);
        }

        private static void Place(Transform copy)
        {
            try
            {
                IntPtr node = Constrained(copy);
                if (node == IntPtr.Zero) return;
                float x = -2f * _rowOffsetX + MirrorShift;
                float y = 0f;
                Memory.WriteF32(node + C2dOffset, x);
                Memory.WriteF32(node + C2dOffset + 4, y);
                WidgetText.Relayout(node);
            }
            catch (Exception e)
            {
                Guard("the credit row's place", e);
            }
        }

        private static void Mirror(Transform node)
        {
            if (node == null) return;

            for (int i = 0; i < node.childCount; i++)
            {
                Transform child = node.GetChild(i);
                if (child == null) continue;

                try
                {
                    IntPtr c2d = Constrained(child);
                    if (c2d != IntPtr.Zero)
                    {
                        int type = Memory.I32(c2d + C2dType);

                        if (type == 1 || type == 3)
                        {
                            float scale = Memory.F32(c2d + C2dRenderableScale);
                            if (scale != 0f) Memory.WriteF32(c2d + C2dRenderableScale, -scale);
                        }
                        else
                        {
                            Memory.WriteF32(c2d + C2dAnchor, 1f - Memory.F32(c2d + C2dAnchor));
                        }

                        Memory.WriteF32(c2d + C2dOffset, -Memory.F32(c2d + C2dOffset));
                        WidgetText.Relayout(c2d);
                    }

                    IntPtr text = Component(child.gameObject.Pointer, "FastText");
                    if (text != IntPtr.Zero) FlipAlignment(text);
                }
                catch (Exception e)
                {
                    Guard("mirroring the credit row", e);
                }

                Mirror(child);
            }
        }

        private static void FlipAlignment(IntPtr text)
        {
            int alignment = Memory.U8(text + TextAlignment);
            int mirrored = alignment switch
            {
                0 => 2,
                2 => 0,
                3 => 5,
                5 => 3,
                6 => 8,
                8 => 6,
                _ => alignment,
            };
            if (mirrored != alignment) Memory.WriteU8(text + TextAlignment, (byte)mirrored);
        }

        private static void FreshSlots(Transform node)
        {
            if (node == null) return;
            IntPtr c2d = Constrained(node);
            if (c2d != IntPtr.Zero)
            {
                Memory.WriteI16(c2d + C2dId, -1);
                WidgetText.Relayout(c2d);
            }

            for (int i = 0; i < node.childCount; i++) FreshSlots(node.GetChild(i));
        }

        private static void Relabel(IntPtr block)
        {
            var container = new Component(block);
            if (container == null) return;
            Transform row = container.gameObject.transform;
            if (row == null) return;
            IntPtr text = FirstText(row);
            if (text == IntPtr.Zero)
            {
                Report("the game's credit row has no text node");
                return;
            }

            string caption = IllustratorCaption();
            if (WidgetText.Shows(text, caption)) return;
            LevelLabel.ReleaseFont(text);
            SetText(text, caption);
        }

        private static void Write(string designer, IntPtr songInfo)
        {
            if (_texts == null || _texts.Length < 2) return;
            string caption = Caption();
            string wanted = caption + "\n" + designer;
            if (_written == wanted) return;
            LevelLabel.ReleaseFont(_texts[0]);
            LevelLabel.ReleaseFont(_texts[1]);
            bool drawn = SetText(_texts[0], caption);
            bool named = SetText(_texts[1], designer);
            _written = wanted;
            _writtenSong = songInfo;

            ModLog.Load($"chart credit: '{caption}' / '{designer}' " +
                        $"({(drawn && named ? "ok" : "written, one was rebuilt")})");
        }

        internal static void Relanguage()
        {
            _written = null;
        }

        private static bool SetText(IntPtr text, string words)
        {
            if (!Memory.LooksLikeObject(text) || words == null) return false;
            IntPtr created = WidgetText.NewString(words);
            if (created == IntPtr.Zero) return false;
            WidgetText.WriteRaw(text, words);
            Toggle(text);
            return WidgetText.Holds(text, created);
        }

        private static void Toggle(IntPtr text)
        {
            try
            {
                GameObject host = new Component(text).gameObject;
                if (host == null || !host.activeSelf) return;
                host.SetActive(false);
                host.SetActive(true);
            }
            catch (Exception)
            {
            }
        }

        private static string Field(IntPtr songInfo, int index, int offset)
        {
            IntPtr live = SongCatalog.LiveSongOf(songInfo);
            string value = FieldOf(live, index, offset);
            if (!string.IsNullOrEmpty(value) || live == songInfo) return value;
            return FieldOf(songInfo, index, offset);
        }

        private static string FieldOf(IntPtr songInfo, int index, int offset)
        {
            if (!Memory.LooksLikeObject(songInfo)) return null;
            IntPtr charts = Memory.Ptr(songInfo + SongCharts);
            if (!Memory.LooksLikeObject(charts)) return null;
            int count = Memory.I32(charts + Offsets.Runtime.ArrayLength);
            if (index < 0 || index >= count || count > 8) return null;
            int stride = Offsets.Chart.Size > 0 ? Offsets.Chart.Size : ChartStride;
            IntPtr element = charts + Offsets.Runtime.ArrayDataOffset + index * stride;
            IntPtr value = Memory.Ptr(element + offset);
            if (Memory.LooksLikeObject(value))
            {
                int items = Memory.I32(value + Offsets.Runtime.ArrayLength);
                if (items > 0 && items < 64)
                {
                    string joined = null;
                    for (int i = 0; i < items; i++)
                    {
                        string name = Memory.Text(Memory.Ptr(value + Offsets.Runtime.ArrayDataOffset +
                                                            i * IntPtr.Size), 128);
                        if (string.IsNullOrEmpty(name)) continue;
                        name = name.Trim();
                        if (string.IsNullOrEmpty(name)) continue;
                        if (joined == null) joined = name;
                        else if (!string.Equals(joined, name, StringComparison.Ordinal)) joined += " / " + name;
                    }
                    if (joined != null) return joined;
                }
            }
            return Memory.Text(value, 128);
        }

        private static IntPtr Constrained(Transform node) =>
            node == null ? IntPtr.Zero : Component(node.gameObject.Pointer, "Constrained2D");

        private static IntPtr Component(IntPtr gameObject, string className)
        {
            if (!Memory.LooksLikeObject(gameObject)) return IntPtr.Zero;

            try
            {
                var go = new GameObject(gameObject);
                Component[] parts = go.GetComponents<Component>();
                if (parts == null) return IntPtr.Zero;

                foreach (Component part in parts)
                {
                    if (part == null) continue;
                    IntPtr pointer = part.Pointer;
                    if (pointer == IntPtr.Zero) continue;
                    if (Memory.ClassName(pointer) == className) return pointer;
                }
            }
            catch (Exception)
            {
            }

            return IntPtr.Zero;
        }

        private static IntPtr FirstText(Transform block)
        {
            var found = new List<IntPtr>();
            Collect(block, found);
            return found.Count == 0 ? IntPtr.Zero : found[0];
        }

        private static void Collect(Transform node, List<IntPtr> found)
        {
            if (node == null) return;
            IntPtr text = Component(node.gameObject.Pointer, "FastText");
            if (text != IntPtr.Zero) found.Add(text);
            int children = node.childCount;
            for (int i = 0; i < children; i++) Collect(node.GetChild(i), found);
        }

        private static bool Alive(IntPtr gameObject)
        {
            try
            {
                return new GameObject(gameObject) != null;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static int _errors;

        private static void Guard(string what, Exception e)
        {
            if (_errors++ > 4) return;
            ModLog.Warn($"chart credit: {what} threw {ModLog.Describe(e)}");
        }
    }
}
