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
        private const string ScoreCloneName = "SettingsWidgetScoreModeRow(Clone)";
        private static readonly string[] CallbackFields =
        {
            "_KuA", "_luA", "_LuA", "_muA", "_MuA", "_nuA"
        };

        private sealed class Selecter
        {
            internal IntPtr Row = IntPtr.Zero;
            internal IntPtr Group = IntPtr.Zero;
            internal IntPtr Seg = IntPtr.Zero;
            internal IntPtr RowButton = IntPtr.Zero;
            internal IntPtr Left = IntPtr.Zero;
            internal IntPtr Right = IntPtr.Zero;
            internal IntPtr[] Titles, LeftTexts, RightTexts, Values;
        }

        private static readonly Selecter AutoSelector = new Selecter();
        private static readonly Selecter ScoreSelector = new Selecter();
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
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, int, int, void> _explain;
        private const string ScoreDescription = "正计分使用游戏默认计分；倒计分显示无失误时的预计最终分数";
        private const string AutoDescription = "自动游玩：开启后自动击打音符";
        private const int HoverKey = 0x185;
        private const int HoverType = 6;
        private static bool _scoreOver, _autoOver;
        private static bool _tooltipResolved, _tooltipMissing;
        private static IntPtr _coreClass;
        private static int _coreInstanceAt = -1, _coreTooltipAt = -1, _tooltipContentAt = -1;
        private static int _hoverFaults;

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

            if (_built && (button == AutoSelector.Left || button == AutoSelector.Right ||
                           button == ScoreSelector.Left || button == ScoreSelector.Right))
            {
                try
                {
                    int state = Memory.I32(button + 0x74);
                    byte b71 = Memory.U8(button + 0x71);
                    byte b72 = Memory.U8(button + 0x72);
                    if (_clicks++ < 10)
                    {
                    }

                    bool pressed = state == 5 && b71 != 0 && b72 != 0;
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
                if (clicked == AutoSelector.Left || clicked == AutoSelector.Right)
                {
                    bool on = clicked == AutoSelector.Right;
                    if (AutoSwitch.On != on)
                    {
                        AutoSwitch.On = on;
                    }
                }
                else
                {
                    bool countdown = clicked == ScoreSelector.Right;
                    if (ScoreMode.Countdown != countdown)
                    {
                        ScoreMode.Countdown = countdown;
                        ScoreMode.Save();
                        ScoreMode.Reset();
                    }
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
            DropRow(AutoSelector);
            DropRow(ScoreSelector);
            _built = false;
            _wasDown = false;
            _scoreOver = false;
            _autoOver = false;
        }

        private static void DropRow(Selecter sel)
        {
            if (sel.Row != IntPtr.Zero)
            {
                try
                {
                    var go = new GameObject(sel.Row);
                    if (go != null) UnityEngineCore::UnityEngine.Object.Destroy(go);
                }
                catch (Exception)
                {
                }
            }
            sel.Row = IntPtr.Zero;
            sel.Group = IntPtr.Zero;
            sel.Seg = IntPtr.Zero;
            sel.RowButton = IntPtr.Zero;
            sel.Left = sel.Right = IntPtr.Zero;
            sel.Titles = sel.LeftTexts = sel.RightTexts = sel.Values = null;
        }

        private static bool Present(IntPtr panel)
        {
            if (!Memory.LooksLikeObject(AutoSelector.Row) || !Memory.LooksLikeObject(ScoreSelector.Row))
                return false;
            try
            {
                var page = new Component(panel);
                GameObject pageGo = page == null ? null : page.gameObject;
                Transform root = pageGo == null ? null : pageGo.transform;
                Transform content = ContentOf(panel, root);
                if (content == null) return false;
                return RowPresent(AutoSelector, content) && RowPresent(ScoreSelector, content);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool RowPresent(Selecter sel, Transform content)
        {
            var go = new GameObject(sel.Row);
            if (go == null || !go.activeSelf) return false;
            Transform parent = go.transform.parent;
            return parent != null && parent.Pointer == content.Pointer;
        }

        internal static void Poll()
        {
            if (!_built) return;
            try
            {
                bool anyDown = false;
                if (IsDown(AutoSelector.Left)) anyDown = true;
                if (IsDown(AutoSelector.Right)) anyDown = true;
                if (IsDown(ScoreSelector.Left)) anyDown = true;
                if (IsDown(ScoreSelector.Right)) anyDown = true;
                if (!anyDown) _wasDown = false;
                bool scoreOver = Hovered(ScoreSelector);
                bool autoOver = Hovered(AutoSelector);
                if (scoreOver != _scoreOver)
                {
                    _scoreOver = scoreOver;
                    if (scoreOver) ShowTooltip(ScoreSelector, ScoreDescription);
                    else HideTooltip(ScoreSelector);
                }
                if (autoOver != _autoOver)
                {
                    _autoOver = autoOver;
                    if (autoOver) ShowTooltip(AutoSelector, AutoDescription);
                    else HideTooltip(AutoSelector);
                }
            }
            catch (Exception)
            {
            }
        }

        private static bool IsDown(IntPtr button) =>
            button != IntPtr.Zero && Memory.I32(button + 0x74) == 5;

        private static bool Hovered(Selecter sel)
        {
            if (sel.RowButton != IntPtr.Zero && Memory.U8(sel.RowButton + 0x71) != 0) return true;
            if (sel.Left != IntPtr.Zero && Memory.U8(sel.Left + 0x71) != 0) return true;
            if (sel.Right != IntPtr.Zero && Memory.U8(sel.Right + 0x71) != 0) return true;
            return false;
        }

        private static bool ResolveTooltip()
        {
            if (_tooltipResolved) return true;
            if (_tooltipMissing) return false;
            _coreClass = FieldResolver.ClassPointer("CoreScene");
            _coreInstanceAt = FieldResolver.Lookup("CoreScene", "_ii");
            _coreTooltipAt = FieldResolver.Lookup("CoreScene", "LayerCanvasTextToolTip");
            _tooltipContentAt = FieldResolver.Lookup("LayerCanvasTextToolTip", "contentText");
            if (_coreClass == IntPtr.Zero || _coreInstanceAt < 0 || _coreTooltipAt < 0 ||
                _tooltipContentAt < 0)
            {
                _tooltipMissing = true;
                ModLog.Warn($"settings rows: the tooltip fields could not be read " +
                            $"(instance={_coreInstanceAt}, tooltip={_coreTooltipAt}, " +
                            $"text={_tooltipContentAt}); the rows stay without descriptions");
                return false;
            }
            IntPtr code = MethodResolver.ByRuntime("LayerCanvasSettingsGameplayPanel", "_ElA",
                                                   "Game.dll", "ifapp.Game.UI.LayerCanvas");
            if (code == IntPtr.Zero && GameAssembly.Base != IntPtr.Zero)
                code = GameAssembly.Base + 0x600A50;
            if (code == IntPtr.Zero)
            {
                _tooltipMissing = true;
                ModLog.Warn("settings rows: the hover handler could not be found");
                return false;
            }
            _explain = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, int, int, void>)code;
            _tooltipResolved = true;
            return true;
        }

        private static void ShowTooltip(Selecter sel, string words)
        {
            if (_panel == IntPtr.Zero || sel.Group == IntPtr.Zero) return;
            if (!ResolveTooltip()) return;

            try
            {
                _explain(_panel, sel.Group, 1, HoverType, HoverKey);
                IntPtr statics = FieldResolver.Statics(_coreClass);
                IntPtr core = Memory.Ptr(statics + _coreInstanceAt);
                IntPtr tooltip = Memory.LooksLikeObject(core)
                    ? Memory.Ptr(core + _coreTooltipAt)
                    : IntPtr.Zero;
                if (!Memory.LooksLikeObject(tooltip)) return;
                IntPtr content = Memory.Ptr(tooltip + _tooltipContentAt);
                if (!LayerText.Set(content, words)) return;
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(tooltip);
                IntPtr reflow = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(
                        klass, "_iMA", 0);
                if (reflow != IntPtr.Zero)
                {
                    IntPtr raised = IntPtr.Zero;
                    Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                        reflow, tooltip, null, ref raised);
                }
            }
            catch (Exception e)
            {
                if (_hoverFaults++ < 2)
                    ModLog.Warn("settings rows: hover text failed: " + ModLog.Describe(e));
            }
        }

        private static void HideTooltip(Selecter sel)
        {
            if (_panel == IntPtr.Zero || sel.Group == IntPtr.Zero || !_tooltipResolved) return;
            try
            {
                _explain(_panel, sel.Group, 0, HoverType, HoverKey);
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
                GameObject segTemplate = null;
                IntPtr templateSeg = IntPtr.Zero;
                FindSelector(root, ref segTemplate, ref templateSeg,
                             "LayerCanvasSettingsSegmentedSelector");
                GameObject arrowTemplate = null;
                IntPtr arrowSeg = IntPtr.Zero;
                FindSelector(root, ref arrowTemplate, ref arrowSeg,
                             "LayerCanvasSettingsArrowSelector");
                if (segTemplate == null || templateSeg == IntPtr.Zero) return;
                if (arrowTemplate == null || arrowSeg == IntPtr.Zero)
                {
                    ModLog.Warn("settings rows: no arrow selector row was found in the settings page; " +
                                "the score mode row will not be added");
                    return;
                }

                Transform content = ContentOf(panel, root);
                if (content == null) return;
                IntPtr arrowGroup = ComponentOf(arrowTemplate.Pointer, "LayerGroup");
                IntPtr segGroup = ComponentOf(segTemplate.Pointer, "LayerGroup");
                Selecter score = BuildArrowRow(arrowTemplate, content, panel, arrowGroup, ScoreCloneName);
                Selecter auto = BuildRow(segTemplate, content, panel, segGroup, CloneName);
                if (score == null || auto == null)
                {
                    if (score != null) DropRow(score);
                    if (auto != null) DropRow(auto);
                    return;
                }

                Copy(ScoreSelector, score);
                Copy(AutoSelector, auto);
                _built = true;
                UpdateLabel();
                if (!_said)
                {
                    _said = true;
                }
            }
            catch (Exception e)
            {
                ModLog.Warn("settings rows: the rows could not be built: " + ModLog.Describe(e));
            }
        }

        private static void Copy(Selecter to, Selecter from)
        {
            to.Row = from.Row;
            to.Group = from.Group;
            to.Seg = from.Seg;
            to.RowButton = from.RowButton;
            to.Left = from.Left;
            to.Right = from.Right;
            to.Titles = from.Titles;
            to.LeftTexts = from.LeftTexts;
            to.RightTexts = from.RightTexts;
            to.Values = from.Values;
        }

        private static Selecter BuildRow(GameObject template, Transform content, IntPtr panel,
                                         IntPtr templateGroup, string cloneName)
        {
            UnityEngineCore::UnityEngine.Object spawned =
                UnityEngineCore::UnityEngine.Object.Instantiate(template, content, false);
            if (spawned == null)
            {
                ModLog.Warn("settings rows: the settings row could not be cloned");
                return null;
            }

            GameObject row = new GameObject(spawned.Pointer);
            row.name = cloneName;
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
                return null;
            }

            IntPtr rowGroup = ComponentOf(row.Pointer, "LayerGroup");
            int slots = AppendSlot(panel, templateGroup, rowGroup);
            int leftAt = FieldResolver.Lookup("LayerCanvasSettingsSegmentedSelector", "leftButton");
            int rightAt = FieldResolver.Lookup("LayerCanvasSettingsSegmentedSelector", "rightButton");
            if (leftAt < 0 || rightAt < 0)
            {
                try { UnityEngineCore::UnityEngine.Object.Destroy(row); } catch (Exception) { }
                return null;
            }

            IntPtr left = Memory.Ptr(seg + leftAt);
            IntPtr right = Memory.Ptr(seg + rightAt);
            if (!Memory.LooksLikeObject(left) || !Memory.LooksLikeObject(right))
            {
                try { UnityEngineCore::UnityEngine.Object.Destroy(row); } catch (Exception) { }
                return null;
            }

            int onLeft = FieldResolver.Lookup("LayerCanvasSettingsSegmentedSelector", "OnLeftPressed");
            int onRight = FieldResolver.Lookup("LayerCanvasSettingsSegmentedSelector", "OnRightPressed");
            int onHover = FieldResolver.Lookup("LayerCanvasSettingsSegmentedSelector", "OnHovered");
            if (onLeft >= 0) Memory.WritePtr(seg + onLeft, IntPtr.Zero);
            if (onRight >= 0) Memory.WritePtr(seg + onRight, IntPtr.Zero);
            if (onHover >= 0) Memory.WritePtr(seg + onHover, IntPtr.Zero);
            int rowButtonAt = FieldResolver.Lookup("LayerCanvasSettingsSegmentedSelector", "rowButton");
            IntPtr rowButton = rowButtonAt >= 0 ? Memory.Ptr(seg + rowButtonAt) : IntPtr.Zero;
            for (int i = 0; i < CallbackFields.Length; i++)
            {
                int at = FieldResolver.Lookup("LayerCanvasButton", CallbackFields[i]);
                if (at < 0) at = 0x40 + i * IntPtr.Size;
                Memory.WritePtr(left + at, IntPtr.Zero);
                Memory.WritePtr(right + at, IntPtr.Zero);
                if (Memory.LooksLikeObject(rowButton))
                    Memory.WritePtr(rowButton + at, IntPtr.Zero);
            }

            int titleAt = FieldResolver.Lookup("LayerCanvasSettingsSegmentedSelector", "titleText");
            var titles = Nodes(seg, titleAt);
            if (titles.Count == 0) Collect(row.transform, titles);
            if (titles.Count == 0)
            {
                try { UnityEngineCore::UnityEngine.Object.Destroy(row); } catch (Exception) { }
                return null;
            }

            int leftTextAt = FieldResolver.Lookup("LayerCanvasSettingsSegmentedSelector", "leftButtonText");
            int rightTextAt = FieldResolver.Lookup("LayerCanvasSettingsSegmentedSelector", "rightButtonText");
            var built = new Selecter
            {
                Row = row.Pointer,
                Group = rowGroup,
                Seg = seg,
                RowButton = rowButton,
                Left = left,
                Right = right,
                Titles = titles.ToArray(),
                LeftTexts = Nodes(seg, leftTextAt).ToArray(),
                RightTexts = Nodes(seg, rightTextAt).ToArray(),
            };
            return built;
        }

        private static Selecter BuildArrowRow(GameObject template, Transform content, IntPtr panel,
                                              IntPtr templateGroup, string cloneName)
        {
            UnityEngineCore::UnityEngine.Object spawned =
                UnityEngineCore::UnityEngine.Object.Instantiate(template, content, false);
            if (spawned == null)
            {
                ModLog.Warn("settings rows: the arrow row could not be cloned");
                return null;
            }

            GameObject row = new GameObject(spawned.Pointer);
            row.name = cloneName;
            row.SetActive(true);
            try
            {
                int children = content.childCount;
                if (children > 0) row.transform.SetSiblingIndex(children - 1);
            }
            catch (Exception)
            {
            }

            IntPtr seg = ComponentOf(row.Pointer, "LayerCanvasSettingsArrowSelector");
            if (seg == IntPtr.Zero)
            {
                Report("the cloned arrow row has no selector component");
                try { UnityEngineCore::UnityEngine.Object.Destroy(row); } catch (Exception) { }
                return null;
            }

            IntPtr rowGroup = ComponentOf(row.Pointer, "LayerGroup");
            int slots = AppendSlot(panel, templateGroup, rowGroup);
            int leftAt = FieldResolver.Lookup("LayerCanvasSettingsArrowSelector", "leftButton");
            int rightAt = FieldResolver.Lookup("LayerCanvasSettingsArrowSelector", "rightButton");
            if (leftAt < 0 || rightAt < 0)
            {
                try { UnityEngineCore::UnityEngine.Object.Destroy(row); } catch (Exception) { }
                return null;
            }

            IntPtr left = Memory.Ptr(seg + leftAt);
            IntPtr right = Memory.Ptr(seg + rightAt);
            if (!Memory.LooksLikeObject(left) || !Memory.LooksLikeObject(right))
            {
                try { UnityEngineCore::UnityEngine.Object.Destroy(row); } catch (Exception) { }
                return null;
            }

            int onValue = FieldResolver.Lookup("LayerCanvasSettingsArrowSelector", "OnValueChanged");
            int onHover = FieldResolver.Lookup("LayerCanvasSettingsArrowSelector", "OnHovered");
            if (onValue >= 0) Memory.WritePtr(seg + onValue, IntPtr.Zero);
            if (onHover >= 0) Memory.WritePtr(seg + onHover, IntPtr.Zero);
            int rowButtonAt = FieldResolver.Lookup("LayerCanvasSettingsArrowSelector", "rowButton");
            IntPtr rowButton = rowButtonAt >= 0 ? Memory.Ptr(seg + rowButtonAt) : IntPtr.Zero;
            for (int i = 0; i < CallbackFields.Length; i++)
            {
                int at = FieldResolver.Lookup("LayerCanvasButton", CallbackFields[i]);
                if (at < 0) at = 0x40 + i * IntPtr.Size;
                Memory.WritePtr(left + at, IntPtr.Zero);
                Memory.WritePtr(right + at, IntPtr.Zero);
                if (Memory.LooksLikeObject(rowButton))
                    Memory.WritePtr(rowButton + at, IntPtr.Zero);
            }

            int titleAt = FieldResolver.Lookup("LayerCanvasSettingsArrowSelector", "titleText");
            var titles = Nodes(seg, titleAt);
            if (titles.Count == 0) Collect(row.transform, titles);
            if (titles.Count == 0)
            {
                try { UnityEngineCore::UnityEngine.Object.Destroy(row); } catch (Exception) { }
                return null;
            }

            int valueAt = FieldResolver.Lookup("LayerCanvasSettingsArrowSelector", "valueText");
            var values = Nodes(seg, valueAt);
            var built = new Selecter
            {
                Row = row.Pointer,
                Group = rowGroup,
                Seg = seg,
                RowButton = rowButton,
                Left = left,
                Right = right,
                Titles = titles.ToArray(),
                Values = values.ToArray(),
            };
            return built;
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
                        IntPtr fya = Memory.LooksLikeObject(tf) ? Memory.Ptr(tf + 0x58) : IntPtr.Zero;
                        if (Memory.LooksLikeObject(fya))
                        {
                            int length = Memory.I32(fya + Offsets.Runtime.ArrayLength);
                            if (newCount > 0 && length > insertAt)
                            {
                                placeNote = PlaceRow(rowGroup, tf, fya, insertAt);

                                for (int i = 0; i < newCount && i < length; i++)
                                {
                                    if (i == insertAt) continue;
                                    IntPtr group = Memory.Ptr(data + i * strid);
                                    if (!Memory.LooksLikeObject(group)) continue;
                                    PlaceRow(group, tf, fya, i);
                                }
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

        private static string PlaceRow(IntPtr rowGroup, IntPtr tf, IntPtr fya, int index)
        {
            try
            {
                int length = Memory.I32(fya + Offsets.Runtime.ArrayLength);
                if (index < 0 || index >= length) return " no offset";
                float major = Memory.F32(fya + Offsets.Runtime.ArrayDataOffset + index * 4);
                float minor = 0f;
                if (Memory.U8(tf + 0x20) != 0)
                {
                    int cols = Memory.I32(tf + 0x90);
                    if (cols > 0)
                    {
                        int rem = index % cols;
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
                    return $" moved ({oldX:F1},{oldY:F1})->({wantX:F1},{wantY:F1})";
                }
                return $" at ({wantX:F1},{wantY:F1})";
            }
            catch (Exception e)
            {
                return " place failed " + ModLog.Describe(e);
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

        private static void FindSelector(Transform at, ref GameObject found, ref IntPtr component,
                                         string className)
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
                                if (Memory.ClassName(part.Pointer) == className)
                                {
                                    found = go;
                                    component = part.Pointer;
                                }
                            }
                    }
                }

                int children = at.childCount;
                for (int i = 0; i < children; i++)
                    FindSelector(at.GetChild(i), ref found, ref component, className);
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
            if (AutoSelector.Titles != null)
            {
                Write(AutoSelector.Titles, "AUTOPLAY");
                Write(AutoSelector.LeftTexts, "OFF");
                Write(AutoSelector.RightTexts, "ON");
            }
            if (ScoreSelector.Titles != null)
            {
                Write(ScoreSelector.Titles, "计分方式");
                Write(ScoreSelector.Values, ScoreMode.Countdown ? "倒计分" : "正计分");
            }
            ApplySelection();
        }

        private static void ApplySelection()
        {
            if (!_built || AutoSelector.Left == IntPtr.Zero || ScoreSelector.Left == IntPtr.Zero) return;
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
                Select(AutoSelector, AutoSwitch.On);
                if (ScoreMode.Countdown)
                {
                    _buttonState(ScoreSelector.Left, 1);
                    _buttonState(ScoreSelector.Right, 0);
                }
                else
                {
                    _buttonState(ScoreSelector.Left, 0);
                    _buttonState(ScoreSelector.Right, 1);
                }
            }
            catch (Exception)
            {
            }
        }

        private static void Select(Selecter sel, bool right)
        {
            if (sel.Left == IntPtr.Zero || sel.Right == IntPtr.Zero) return;
            IntPtr on = right ? sel.Right : sel.Left;
            IntPtr off = right ? sel.Left : sel.Right;
            _buttonState(off, 1);
            _buttonState(on, 2);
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
