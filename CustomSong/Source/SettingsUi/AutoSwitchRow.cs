extern alias UnityEngineCore;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using UnityEngineCore::UnityEngine;

namespace CustomSong
{
    internal static unsafe class AutoSwitchRow
    {
        private const string CloneName = "SettingsWidgetAutoSwitchRow(Clone)";
        private static readonly string[] CallbackFields =
        {
            "_KuA", "_luA", "_LuA", "_muA", "_MuA", "_nuA"
        };
        private static IntPtr _row;
        private static IntPtr _left, _right, _seg;
        private static IntPtr[] _titles, _leftTexts, _rightTexts;
        private static IntPtr _panel;
        private static bool _built, _said;
        private static bool _wasDown;
        private static int _clicks;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void ClickFn(IntPtr button, IntPtr methodInfo);
        private static NativeHook<ClickFn> _click;
        private static ClickFn _clickTramp;
        private static delegate* unmanaged[Cdecl]<IntPtr, int, void> _mpa;
        private static delegate* unmanaged[Cdecl]<IntPtr, byte, void> _buttonState;

        internal static void Install()
        {
            IntPtr target = MethodResolver.ByRuntime("LayerCanvasButton", "_NIA",
                                                     "Game.dll", "ifapp.Game.UI.LayerCanvas");
            if (target == IntPtr.Zero)
            {
                ModLog.Warn("AUTO row: LayerCanvasButton._NIA could not be found; the switch will not click");
                return;
            }

            _click = new NativeHook<ClickFn>
            {
                Target = target,
                Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&ClickDetour,
            };
            _click.Attach();
            _clickTramp = _click.Trampoline;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void ClickDetour(IntPtr button, IntPtr methodInfo)
        {
            bool toggle = false;
            IntPtr clicked = IntPtr.Zero;
            if (!_built && _panel != IntPtr.Zero) TryBuild(_panel);

            if (_built && (button == _left || button == _right))
            {
                try
                {
                    int state = Memory.I32(button + 0x74);
                    byte b71 = Memory.U8(button + 0x71);
                    byte b72 = Memory.U8(button + 0x72);
                    if (_clicks++ < 10)
                    {
                    }

                    bool pressed = state == 5 && b71 != 0;
                    if (pressed && !_wasDown)
                    {
                        toggle = true;
                        clicked = button;
                    }
                    _wasDown = pressed;
                }
                catch (Exception)
                {
                }
            }

            if (_clickTramp != null) _clickTramp(button, methodInfo);

            if (toggle)
            {
                bool on = clicked == _right;
                if (AutoSwitch.On != on)
                {
                    AutoSwitch.On = on;
                }
                UpdateLabel();
            }
        }

        internal static void Attach(IntPtr panel)
        {
            if (!Memory.LooksLikeObject(panel)) return;
            if (panel != _panel)
            {
                Drop();
                _panel = panel;
            }
            else if (_built && !Present(panel))
            {
                Drop();
            }
            if (_built)
            {
                ApplySelection();
                return;
            }
            TryBuild(panel);
        }

        private static void Drop()
        {
            if (_row != IntPtr.Zero)
            {
                try
                {
                    var go = new GameObject(_row);
                    if (go != null) UnityEngineCore::UnityEngine.Object.Destroy(go);
                }
                catch (Exception)
                {
                }
            }
            _built = false;
            _row = IntPtr.Zero;
            _seg = IntPtr.Zero;
            _left = _right = IntPtr.Zero;
            _titles = _leftTexts = _rightTexts = null;
            _wasDown = false;
        }

        private static bool Present(IntPtr panel)
        {
            if (!Memory.LooksLikeObject(_row)) return false;
            try
            {
                var go = new GameObject(_row);
                if (go == null || !go.activeSelf) return false;
                var page = new Component(panel);
                GameObject pageGo = page == null ? null : page.gameObject;
                Transform root = pageGo == null ? null : pageGo.transform;
                Transform content = ContentOf(panel, root);
                if (content == null) return false;
                Transform parent = go.transform.parent;
                return parent != null && parent.Pointer == content.Pointer;
            }
            catch (Exception)
            {
                return false;
            }
        }

        internal static void Poll()
        {
            if (!_built) return;
            try
            {
                bool anyDown = false;
                if (_left != IntPtr.Zero && Memory.I32(_left + 0x74) == 5) anyDown = true;
                if (_right != IntPtr.Zero && Memory.I32(_right + 0x74) == 5) anyDown = true;
                if (!anyDown) _wasDown = false;
            }
            catch (Exception)
            {
            }
        }

        private static void TryBuild(IntPtr panel)
        {
            if (_built) return;

            try
            {
                var component = new Component(panel);
                if (component == null) return;
                GameObject panelGo = component.gameObject;
                if (panelGo == null) return;
                Transform root = panelGo.transform;
                if (root == null) return;
                GameObject template = null;
                IntPtr templateSeg = IntPtr.Zero;
                FindSelector(root, ref template, ref templateSeg);
                if (template == null || templateSeg == IntPtr.Zero) return;
                Transform content = ContentOf(panel, root);
                if (content == null) return;

                UnityEngineCore::UnityEngine.Object spawned =
                    UnityEngineCore::UnityEngine.Object.Instantiate(template, content, false);
                if (spawned == null)
                {
                    ModLog.Warn("AUTO row: the settings row could not be cloned");
                    return;
                }

                GameObject row = new GameObject(spawned.Pointer);
                row.name = CloneName;
                row.SetActive(true);
                try
                {
                    int children = content.childCount;
                    if (children > 0) row.transform.SetSiblingIndex(children - 1);
                }
                catch (Exception)
                {
                }

                IntPtr seg = ComponentOf(row.Pointer, "LayerCanvasSettingsSegmentedSelector");
                if (seg == IntPtr.Zero)
                {
                    Report("the cloned row has no selector component");
                    try { UnityEngineCore::UnityEngine.Object.Destroy(row); } catch (Exception) { }
                    return;
                }

                IntPtr rowGroup = ComponentOf(row.Pointer, "LayerGroup");
                IntPtr templateGroup = ComponentOf(template.Pointer, "LayerGroup");
                int slots = AppendSlot(panel, templateGroup, rowGroup);
                int leftAt = FieldResolver.Lookup("LayerCanvasSettingsSegmentedSelector", "leftButton");
                int rightAt = FieldResolver.Lookup("LayerCanvasSettingsSegmentedSelector", "rightButton");
                if (leftAt < 0 || rightAt < 0) return;
                _row = row.Pointer;
                _seg = seg;
                _left = Memory.Ptr(seg + leftAt);
                _right = Memory.Ptr(seg + rightAt);
                if (!Memory.LooksLikeObject(_left) || !Memory.LooksLikeObject(_right)) return;
                int onLeft = FieldResolver.Lookup("LayerCanvasSettingsSegmentedSelector", "OnLeftPressed");
                int onRight = FieldResolver.Lookup("LayerCanvasSettingsSegmentedSelector", "OnRightPressed");
                int onHover = FieldResolver.Lookup("LayerCanvasSettingsSegmentedSelector", "OnHovered");
                if (onLeft >= 0) Memory.WritePtr(seg + onLeft, IntPtr.Zero);
                if (onRight >= 0) Memory.WritePtr(seg + onRight, IntPtr.Zero);
                if (onHover >= 0) Memory.WritePtr(seg + onHover, IntPtr.Zero);
                int rowButtonAt = FieldResolver.Lookup("LayerCanvasSettingsSegmentedSelector", "rowButton");
                for (int i = 0; i < CallbackFields.Length; i++)
                {
                    int at = FieldResolver.Lookup("LayerCanvasButton", CallbackFields[i]);
                    if (at < 0) at = 0x40 + i * IntPtr.Size;
                    Memory.WritePtr(_left + at, IntPtr.Zero);
                    Memory.WritePtr(_right + at, IntPtr.Zero);
                    if (rowButtonAt >= 0)
                    {
                        IntPtr rowButton = Memory.Ptr(seg + rowButtonAt);
                        if (Memory.LooksLikeObject(rowButton))
                            Memory.WritePtr(rowButton + at, IntPtr.Zero);
                    }
                }

                int titleAt = FieldResolver.Lookup("LayerCanvasSettingsSegmentedSelector", "titleText");
                var titles = Nodes(seg, titleAt);
                if (titles.Count == 0) Collect(row.transform, titles);
                if (titles.Count == 0) return;
                _titles = titles.ToArray();
                int leftTextAt = FieldResolver.Lookup("LayerCanvasSettingsSegmentedSelector", "leftButtonText");
                int rightTextAt = FieldResolver.Lookup("LayerCanvasSettingsSegmentedSelector", "rightButtonText");
                _leftTexts = Nodes(seg, leftTextAt).ToArray();
                _rightTexts = Nodes(seg, rightTextAt).ToArray();
                _built = true;
                UpdateLabel();
                if (!_said)
                {
                    _said = true;
                }
            }
            catch (Exception e)
            {
                ModLog.Warn("AUTO row: the row could not be built: " + ModLog.Describe(e));
            }
        }

        private static void Report(string why)
        {
            if (_saidReport) return;
            _saidReport = true;
            ModLog.WarnRelease("AUTO row: " + why);
        }

        private static bool _saidReport;

        private static Transform ContentOf(IntPtr panel, Transform root)
        {
            try
            {
                int listAt = FieldResolver.Lookup("LayerCanvasSettingsGameplayPanel", "listView");
                if (listAt >= 0)
                {
                    IntPtr list = Memory.Ptr(panel + listAt);
                    if (Memory.LooksLikeObject(list))
                    {
                        int contentAt = FieldResolver.Lookup("LayerCanvasVerticalListViewV2", "content");
                        if (contentAt >= 0)
                        {
                            IntPtr content = Memory.Ptr(list + contentAt);
                            if (Memory.LooksLikeObject(content))
                            {
                                var group = new Component(content);
                                if (group != null && group.gameObject != null)
                                    return group.gameObject.transform;
                            }
                        }
                    }
                }
            }
            catch (Exception)
            {
            }

            return FindNamed(root, "Content", 0);
        }

        private static Transform FindNamed(Transform at, string name, int depth)
        {
            if (at == null || depth > 6) return null;
            try
            {
                GameObject go = at.gameObject;
                if (go != null && go.name == name) return at;
                int children = at.childCount;
                for (int i = 0; i < children; i++)
                {
                    Transform found = FindNamed(at.GetChild(i), name, depth + 1);
                    if (found != null) return found;
                }
            }
            catch (Exception)
            {
            }
            return null;
        }

        private static IntPtr ComponentOf(IntPtr gameObject, string className)
        {
            if (!Memory.LooksLikeObject(gameObject)) return IntPtr.Zero;
            try
            {
                var go = new GameObject(gameObject);
                Component[] parts = go.GetComponents<Component>();
                if (parts == null) return IntPtr.Zero;
                foreach (Component part in parts)
                {
                    if (part == null || part.Pointer == IntPtr.Zero) continue;
                    if (Memory.ClassName(part.Pointer) == className) return part.Pointer;
                }
            }
            catch (Exception)
            {
            }
            return IntPtr.Zero;
        }

        private static int AppendSlot(IntPtr panel, IntPtr templateGroup, IntPtr rowGroup)
        {
            try
            {
                int listAt = FieldResolver.Lookup("LayerCanvasSettingsGameplayPanel", "_XwA");
                if (listAt < 0) listAt = 0x98;
                IntPtr list = Memory.Ptr(panel + listAt);
                if (!Memory.LooksLikeObject(list)) return -1;
                IntPtr array = Memory.Ptr(list + Offsets.Runtime.ListItems);
                int count = Memory.I32(list + Offsets.Runtime.ListSize);
                if (!Memory.LooksLikeObject(array) || count <= 0) return -1;
                uint capacity = Il2CppInterop.Runtime.IL2CPP.il2cpp_array_length(array);
                uint bytes = Il2CppInterop.Runtime.IL2CPP.il2cpp_array_get_byte_length(array);
                if (capacity == 0 || capacity > 4096 || bytes == 0 || bytes % capacity != 0) return -1;
                int strid = (int)(bytes / capacity);
                IntPtr data = array + Offsets.Runtime.ArrayDataOffset;
                IntPtr templateAt = IntPtr.Zero;
                for (int i = 0; i < count && i < capacity; i++)
                {
                    IntPtr entry = data + i * strid;
                    if (Memory.Ptr(entry) == templateGroup) { templateAt = entry; break; }
                }
                if (templateAt == IntPtr.Zero) templateAt = data + (count - 1) * strid;
                int insertAt = count;
                int titles = 0;
                for (int i = 0; i < count && i < capacity; i++)
                {
                    IntPtr group = Memory.Ptr(data + i * strid);
                    if (!IsSectionTitle(group)) continue;
                    titles++;
                    if (titles == 2)
                    {
                        insertAt = i;

                        while (insertAt > 0 && IsBlankRow(Memory.Ptr(data + (insertAt - 1) * strid)))
                            insertAt--;
                        break;
                    }
                }
                if (insertAt >= count && count > 12) insertAt = 12;

                if (count >= (int)capacity)
                {
                    int grown = (int)capacity < 8 ? 8 : (int)capacity * 2;
                    while (grown <= count) grown *= 2;
                    IntPtr grownArray = SongCatalog.NewArray(array, grown);
                    if (grownArray == IntPtr.Zero)
                    {
                        ModLog.Warn("AUTO row: the settings list could not grow");
                        return -1;
                    }
                    if (count > 0)
                        Buffer.MemoryCopy((void*)(array + Offsets.Runtime.ArrayDataOffset),
                                          (void*)(grownArray + Offsets.Runtime.ArrayDataOffset),
                                          count * strid, count * strid);
                    Memory.WritePtr(list + Offsets.Runtime.ListItems, grownArray);
                    array = grownArray;
                    capacity = (uint)grown;
                    data = array + Offsets.Runtime.ArrayDataOffset;
                }

                byte* keep = stackalloc byte[64];
                byte* from = (byte*)templateAt;
                for (int i = 0; i < strid && i < 64; i++) keep[i] = from[i];
                byte* dataPtr = (byte*)data;
                for (int i = count; i > insertAt; i--)
                {
                    byte* dst = dataPtr + i * strid;
                    byte* src = dataPtr + (i - 1) * strid;
                    for (int j = 0; j < strid; j++) dst[j] = src[j];
                }

                byte* slot = dataPtr + insertAt * strid;
                for (int i = 0; i < strid; i++) slot[i] = keep[i];
                *(IntPtr*)slot = rowGroup;
                if (strid >= 0x18) *(IntPtr*)(slot + 0x10) = IntPtr.Zero;
                Memory.WriteI32(list + Offsets.Runtime.ListSize, count + 1);
                Memory.WriteI32(list + Offsets.Runtime.ListSize + 4,
                                Memory.I32(list + Offsets.Runtime.ListSize + 4) + 1);
                int newCount = count + 1;
                IntPtr view = IntPtr.Zero;
                int viewAt = FieldResolver.Lookup("LayerCanvasSettingsGameplayPanel", "listView");
                string layoutNote = "no list view";
                if (viewAt >= 0)
                {
                    view = Memory.Ptr(panel + viewAt);
                    if (Memory.LooksLikeObject(view))
                    {
                        ClearItemCache(view);
                        if (_mpa == null)
                        {
                            IntPtr code = MethodResolver.ByRuntime("LayerCanvasVerticalListViewV2", "_mpA",
                                                                   "Game.dll", "ifapp.Game.UI.LayerCanvas");
                            if (code != IntPtr.Zero)
                                _mpa = (delegate* unmanaged[Cdecl]<IntPtr, int, void>)code;
                        }
                        if (_mpa != null)
                        {
                            try
                            {
                                _mpa(view, newCount);
                                layoutNote = "layout called";
                            }
                            catch (Exception e)
                            {
                                layoutNote = "layout raised " + ModLog.Describe(e);
                            }
                        }
                        else layoutNote = "layout method missing";
                    }
                }

                string placeNote = "";
                if (Memory.LooksLikeObject(view))
                {
                    try
                    {
                        IntPtr tf = Memory.Ptr(view + 0x70);
                        IntPtr fya = Memory.Ptr(tf + 0x58);
                        if (Memory.LooksLikeObject(fya))
                        {
                            int length = Memory.I32(fya + Offsets.Runtime.ArrayLength);
                            if (newCount > 0 && length > insertAt)
                            {
                                float major = Memory.F32(fya + Offsets.Runtime.ArrayDataOffset + insertAt * 4);
                                float minor = 0f;
                                if (Memory.U8(tf + 0x20) != 0)
                                {
                                    int cols = Memory.I32(tf + 0x90);
                                    if (cols > 0)
                                    {
                                        int rem = insertAt % cols;
                                        if (Memory.I32(tf + 0x18) == 1)
                                            minor = (Memory.F32(tf + 0x2c) + Memory.F32(tf + 0x24)) * rem;
                                        else
                                            minor = (Memory.F32(tf + 0x30) + Memory.F32(tf + 0x28)) * rem;
                                    }
                                }
                                bool vertical = Memory.I32(tf + 0x18) == 1;
                                float wantX = vertical ? minor : major;
                                float wantY = vertical ? -major : -minor;
                                ReadVector(rowGroup, "get_Position", out float oldX, out float oldY);
                                if (oldX != wantX || oldY != wantY)
                                {
                                    PutVector(rowGroup, "set_Position", wantX, wantY);
                                    placeNote = $" moved ({oldX:F1},{oldY:F1})->({wantX:F1},{wantY:F1})";
                                }
                                else placeNote = $" at ({wantX:F1},{wantY:F1})";
                            }
                            else placeNote = $" no offset (len={length}, index={insertAt})";
                        }
                        else placeNote = " no offsets";
                    }
                    catch (Exception e)
                    {
                        placeNote = " place failed " + ModLog.Describe(e);
                    }
                }

                return newCount;
            }
            catch (Exception e)
            {
                ModLog.Warn("AUTO row: the list slot could not be added: " + ModLog.Describe(e));
                return -1;
            }
        }

        private static bool IsSectionTitle(IntPtr layerGroup)
        {
            if (!Memory.LooksLikeObject(layerGroup)) return false;
            try
            {
                var component = new Component(layerGroup);
                GameObject go = component == null ? null : component.gameObject;
                if (go == null) return false;
                return ComponentOf(go.Pointer, "LayerCanvasSettingsSectionTitle") != IntPtr.Zero;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool IsBlankRow(IntPtr layerGroup)
        {
            if (!Memory.LooksLikeObject(layerGroup)) return false;
            try
            {
                var component = new Component(layerGroup);
                GameObject go = component == null ? null : component.gameObject;
                if (go == null) return false;
                string name = go.name ?? "";
                return name.StartsWith("Blank", StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void ClearItemCache(IntPtr view)
        {
            try
            {
                IntPtr tf = Memory.Ptr(view + 0x70);
                if (!Memory.LooksLikeObject(tf)) return;
                IntPtr dict = Memory.Ptr(tf + 0x40);
                if (!Memory.LooksLikeObject(dict)) return;
                IntPtr buckets = Memory.Ptr(dict + 0x10);
                if (Memory.LooksLikeObject(buckets))
                {
                    uint slots = Il2CppInterop.Runtime.IL2CPP.il2cpp_array_length(buckets);
                    if (slots > 0 && slots < 4096)
                    {
                        IntPtr values = buckets + Offsets.Runtime.ArrayDataOffset;
                        for (int i = 0; i < (int)slots; i++) Memory.WriteI32(values + i * 4, 0);
                    }
                }

                Memory.WriteI32(dict + 0x20, 0);
                Memory.WriteI32(dict + 0x24, -1);
                Memory.WriteI32(dict + 0x28, 0);
                Memory.WriteI32(dict + 0x2c, Memory.I32(dict + 0x2c) + 1);
            }
            catch (Exception)
            {
            }
        }

        private static List<IntPtr> Nodes(IntPtr selector, int at)
        {
            var nodes = new List<IntPtr>();
            if (at < 0) return nodes;
            IntPtr array = Memory.Ptr(selector + at);
            if (!Memory.LooksLikeObject(array)) return nodes;
            int count = Memory.I32(array + Offsets.Runtime.ArrayLength);
            if (count <= 0 || count >= 16) return nodes;
            for (int i = 0; i < count; i++)
            {
                IntPtr node = Memory.Ptr(array + Offsets.Runtime.ArrayDataOffset + i * IntPtr.Size);
                if (Memory.LooksLikeObject(node)) nodes.Add(node);
            }
            return nodes;
        }

        private static void FindSelector(Transform at, ref GameObject found, ref IntPtr component)
        {
            if (at == null) return;
            try
            {
                if (found == null)
                {
                    GameObject go = at.gameObject;
                    if (go != null)
                    {
                        Component[] parts = go.GetComponents<Component>();
                        if (parts != null)
                            foreach (Component part in parts)
                            {
                                if (part == null || part.Pointer == IntPtr.Zero) continue;
                                if (Memory.ClassName(part.Pointer) == "LayerCanvasSettingsSegmentedSelector")
                                {
                                    found = go;
                                    component = part.Pointer;
                                }
                            }
                    }
                }

                int children = at.childCount;
                for (int i = 0; i < children; i++) FindSelector(at.GetChild(i), ref found, ref component);
            }
            catch (Exception)
            {
            }
        }

        private static void Collect(Transform at, List<IntPtr> texts)
        {
            if (at == null) return;
            try
            {
                GameObject go = at.gameObject;
                if (go != null)
                {
                    Component[] parts = go.GetComponents<Component>();
                    if (parts != null)
                        foreach (Component part in parts)
                        {
                            if (part == null || part.Pointer == IntPtr.Zero) continue;
                            if (Memory.ClassName(part.Pointer) == "TextNode") texts.Add(part.Pointer);
                        }
                }
                int children = at.childCount;
                for (int i = 0; i < children; i++) Collect(at.GetChild(i), texts);
            }
            catch (Exception)
            {
            }
        }

        private static void UpdateLabel()
        {
            if (_titles == null) return;
            string title = "AUTOPLAY";
            Write(_titles, title);
            Write(_leftTexts, "OFF");
            Write(_rightTexts, "ON");
            ApplySelection();
        }

        private static void ApplySelection()
        {
            if (!_built || _left == IntPtr.Zero || _right == IntPtr.Zero) return;
            if (_buttonState == null)
            {
                IntPtr code = MethodResolver.ByRuntime("LayerCanvasButton", "_gIA",
                                                       "Game.dll", "ifapp.Game.UI.LayerCanvas");
                if (code != IntPtr.Zero)
                    _buttonState = (delegate* unmanaged[Cdecl]<IntPtr, byte, void>)code;
            }
            if (_buttonState == null) return;

            try
            {
                IntPtr on = AutoSwitch.On ? _right : _left;
                IntPtr off = AutoSwitch.On ? _left : _right;
                _buttonState(off, 1);
                _buttonState(on, 2);
            }
            catch (Exception)
            {
            }
        }

        private static void Write(IntPtr[] nodes, string words)
        {
            if (nodes == null) return;
            for (int i = 0; i < nodes.Length; i++) LayerText.Set(nodes[i], words);
        }

        private static bool ReadVector(IntPtr node, string name, out float x, out float y)
        {
            x = y = 0f;
            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(node);
                IntPtr getter = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, name, 0);
                if (getter == IntPtr.Zero) return false;
                IntPtr raised = IntPtr.Zero;
                IntPtr boxed = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                    getter, node, null, ref raised);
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

        private static void PutVector(IntPtr node, string name, float x, float y)
        {
            try
            {
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(node);
                IntPtr setter = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, name, 1);
                if (setter == IntPtr.Zero) return;
                float* value = stackalloc float[2];
                value[0] = x;
                value[1] = y;
                IntPtr* args = stackalloc IntPtr[1];
                args[0] = (IntPtr)value;
                IntPtr raised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(setter, node, (void**)args, ref raised);
            }
            catch (Exception)
            {
            }
        }
    }
}
