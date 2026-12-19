extern alias UnityEngineCore;
extern alias UnityEngineUI;
extern alias UnityEngineUiModule;
extern alias UnityEngineText;
using System;
using UnityEngineCore::UnityEngine;
using UnityEngineUI::UnityEngine.UI;
using UnityEngineUiModule::UnityEngine;
using UnityEngineText::UnityEngine;

namespace CustomSong
{
    internal static unsafe class LatencyOverlay
    {
        private const float PanelW = 520f;
        private const float PanelH = 260f;
        private const float Margin = 40f;
        private const float RowH = 56f;
        private static readonly string[] StepLabels = { "-50", "-5", "-1", "+1", "+5", "+50" };
        private static readonly int[] StepDeltas = { -50, -5, -1, 1, 5, 50 };

        private sealed class Button
        {
            internal RectTransform Rect;
            internal RawImage Image;
            internal string Label;
            internal bool Hover;
        }

        private static IntPtr _root;
        private static Transform _rootTransform;
        private static Button[] _steps;
        private static Button _reset, _save, _cancel;
        private static Text _valueText;
        private static IntPtr _texturePanel, _textureButton, _textureHover;
        private static bool _built;
        private static bool _failed;
        private static bool _reported;
        private static int _drawnValue = -1;

        internal static void Tick(float mouseX, float mouseY, bool pressed, bool paused)
        {
            if (!LatencyCalibration.InGame) return;

            if (!_built)
            {
                if (_failed) return;
                Build();
                if (!_built) return;
            }

            SetActive(!paused);
            if (paused) return;
            SyncValue();
            Hover(mouseX, mouseY);

            if (pressed)
            {
                var point = new Vector2(mouseX, mouseY);
                Click(point);
            }
        }

        private static void SetActive(bool on)
        {
            if (_root == IntPtr.Zero) return;

            try
            {
                var go = new GameObject(_root);
                if (go != null && go.activeSelf != on) go.SetActive(on);
            }
            catch (Exception)
            {
            }
        }

        internal static void Hide()
        {
            if (_root != IntPtr.Zero)
            {
                try
                {
                    var go = new GameObject(_root);
                    if (go != null)
                    {
                        go.SetActive(false);
                        UnityEngineCore::UnityEngine.Object.Destroy(go);
                    }
                }
                catch (Exception)
                {
                }
            }

            _root = IntPtr.Zero;
            _rootTransform = null;
            _steps = null;
            _reset = _save = _cancel = null;
            _valueText = null;
            _drawnValue = -1;
            _built = false;
            _failed = false;
            _reported = false;
        }

        private static void Build()
        {
            try
            {
                if (!LoadTextures()) { _failed = true; return; }

                var root = new GameObject("CustomSongLatencyPanel");
                Canvas canvas = root.AddComponent<Canvas>();
                try
                {
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                }
                catch (Exception e)
                {
                    ModLog.Warn("latency overlay: the canvas render mode could not be set: " +
                                ModLog.Describe(e));
                }
                canvas.sortingOrder = short.MaxValue - 1;
                CanvasScaler scaler = root.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;
                RectTransform rootRect = EnsureRect(root);
                rootRect.sizeDelta = new Vector2(Math.Max(1, Screen.width), Math.Max(1, Screen.height));
                rootRect.localScale = Vector3.one;
                CanvasGroup group = root.AddComponent<CanvasGroup>();
                group.alpha = 1f;
                group.blocksRaycasts = true;
                group.interactable = false;
                _root = root.Pointer;
                _rootTransform = root.transform;

                RectTransform panel = AddImage(_rootTransform, _texturePanel,
                    new Vector2(PanelW, PanelH), new Vector2(-Margin, Margin),
                    new Vector2(1f, 0f), new Vector2(1f, 0f), out RawImage panelImage);
                if (panel == null) { _failed = true; return; }

                Transform content = panel.gameObject.transform;

                Text title = AddText(content, "延迟调整", 24, new Vector2(PanelW - 36f, 34f),
                    new Vector2(18f, -10f), TextAnchor.MiddleCenter);
                if (title == null) { _failed = true; return; }

                _valueText = AddText(content, "0 ms", 26, new Vector2(PanelW - 36f, 38f),
                    new Vector2(18f, -46f), TextAnchor.MiddleCenter);
                if (_valueText == null) { _failed = true; return; }

                float innerW = PanelW - 36f;
                float gap = 6f;
                float stepW = (innerW - gap * (StepLabels.Length - 1)) / StepLabels.Length;
                _steps = new Button[StepLabels.Length];
                for (int i = 0; i < StepLabels.Length; i++)
                {
                    float x = 18f + i * (stepW + gap);
                    _steps[i] = AddButton(content, StepLabels[i], stepW, RowH, x, -94f);
                    if (_steps[i] == null) { _failed = true; return; }
                }

                float bottomW = (innerW - 20f) / 3f;
                _reset = AddButton(content, "重置", bottomW, RowH, 18f, -170f);
                _save = AddButton(content, "保存", bottomW, RowH, 18f + bottomW + 10f, -170f);
                _cancel = AddButton(content, "取消", bottomW, RowH, 18f + (bottomW + 10f) * 2f, -170f);
                if (_reset == null || _save == null || _cancel == null) { _failed = true; return; }

                _built = true;

                if (!_reported)
                {
                    _reported = true;
                }
            }
            catch (Exception e)
            {
                _failed = true;
                ModLog.Warn("latency overlay: the panel could not be built: " + ModLog.Describe(e));
            }
        }

        private static bool LoadTextures()
        {
            if (_texturePanel == IntPtr.Zero) _texturePanel = Solid(24, 24, 24, 210);
            if (_textureButton == IntPtr.Zero) _textureButton = Solid(72, 72, 72, 235);
            if (_textureHover == IntPtr.Zero) _textureHover = Solid(104, 104, 104, 245);

            return _texturePanel != IntPtr.Zero && _textureButton != IntPtr.Zero &&
                   _textureHover != IntPtr.Zero;
        }

        private static IntPtr Solid(byte r, byte g, byte b, byte a)
        {
            try
            {
                byte[] px = new byte[16];
                for (int i = 0; i < px.Length; i += 4)
                {
                    px[i] = r;
                    px[i + 1] = g;
                    px[i + 2] = b;
                    px[i + 3] = a;
                }

                var image = new Png.Image { Width = 2, Height = 2, Rgba = px };
                IntPtr texture = JacketFactory.BuildTextture(image, out string reason);
                if (texture == IntPtr.Zero)
                    ModLog.Warn("latency overlay: a flat colour could not be made a texture: " + reason);
                return texture;
            }
            catch (Exception e)
            {
                ModLog.Warn("latency overlay: a flat colour failed: " + ModLog.Describe(e));
                return IntPtr.Zero;
            }
        }

        private static RectTransform AddImage(Transform parent, IntPtr texture, Vector2 size,
                                              Vector2 position, Vector2 anchor, Vector2 pivot,
                                              out RawImage image)
        {
            image = null;
            var go = new GameObject("Image");
            image = go.AddComponent<RawImage>();
            if (image == null) return null;
            RectTransform rect = EnsureRect(go);
            if (rect == null) return null;
            rect.SetParent(parent, false);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            SetImageTexture(image, texture);
            image.color = new Color(1f, 1f, 1f, 1f);
            image.raycastTarget = false;
            return rect;
        }

        private static void SetImageTexture(RawImage image, IntPtr texture)
        {
            if (image == null || texture == IntPtr.Zero) return;

            try
            {
                IntPtr instance = image.Pointer;
                IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(instance);
                IntPtr method = klass == IntPtr.Zero
                    ? IntPtr.Zero
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(
                        klass, "set_texture", 1);
                if (method == IntPtr.Zero)
                {
                    if (!_setterWarned)
                    {
                        _setterWarned = true;
                        ModLog.Warn("latency overlay: RawImage.set_texture was not found");
                    }
                    return;
                }

                IntPtr* args = stackalloc IntPtr[1];
                args[0] = texture;
                IntPtr raised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                    method, instance, (void**)args, ref raised);
            }
            catch (Exception e)
            {
                if (!_setterWarned)
                {
                    _setterWarned = true;
                    ModLog.Warn("latency overlay: set_texture failed: " + ModLog.Describe(e));
                }
            }
        }

        private static bool _setterWarned;

        private static Button AddButton(Transform parent, string label, float width, float height,
                                        float x, float y)
        {
            RectTransform rect = AddImage(parent, _textureButton, new Vector2(width, height),
                new Vector2(x, y), new Vector2(0f, 1f), new Vector2(0f, 1f), out RawImage image);
            if (rect == null) return null;
            Transform go = rect.gameObject.transform;
            Text text = AddText(go, label, 22, Vector2.zero, Vector2.zero, TextAnchor.MiddleCenter);
            if (text == null) return null;
            RectTransform textRect = EnsureRect(text.gameObject);
            if (textRect != null)
            {
                textRect.anchorMin = Vector2.zero;
                textRect.anchorMax = Vector2.one;
                textRect.pivot = new Vector2(0.5f, 0.5f);
                textRect.sizeDelta = Vector2.zero;
                textRect.anchoredPosition = Vector2.zero;
            }

            return new Button
            {
                Rect = rect,
                Image = image,
                Label = label,
            };
        }

        private static Text AddText(Transform parent, string value, int fontSize, Vector2 size,
                                    Vector2 position, TextAnchor alignment)
        {
            var go = new GameObject("Text");
            Text text = go.AddComponent<Text>();
            if (text == null) return null;
            RectTransform rect = EnsureRect(go);
            if (rect == null) return null;
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            text.font = LoadFont(fontSize);
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = new Color(1f, 1f, 1f, 1f);
            text.text = value ?? string.Empty;
            text.raycastTarget = false;
            return text;
        }

        private static readonly Dictionary<int, Font> Fonts = new Dictionary<int, Font>();

        private static Font LoadFont(int size)
        {
            if (Fonts.TryGetValue(size, out Font known) && known != null) return known;
            Font font = null;

            foreach (string name in new[] { "Microsoft YaHei", "Microsoft YaHei UI", "Arial" })
            {
                try
                {
                    font = Font.CreateDynamicFontFromOSFont(name, size);
                }
                catch (Exception)
                {
                }
                if (font != null) break;
            }

            if (font == null)
            {
                try { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); }
                catch (Exception) { }
            }

            if (font == null)
            {
                try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
                catch (Exception) { }
            }

            if (font != null)
            {
                Fonts[size] = font;
            }
            else ModLog.Warn($"latency overlay: no font could be made for {size} px; the text will not draw");
            return font;
        }

        private static RectTransform EnsureRect(GameObject go) =>
            go.GetComponent<RectTransform>() ?? go.AddComponent<RectTransform>();

        private static void SyncValue()
        {
            int value = LatencyCalibration.Value;
            if (value != _drawnValue && _valueText != null)
            {
                _drawnValue = value;
                _valueText.text = (value > 0 ? "+" : "") + value + " ms";
            }
        }

        private static void Hover(float mouseX, float mouseY)
        {
            var point = new Vector2(mouseX, mouseY);
            for (int i = 0; i < _steps.Length; i++) HoverButton(_steps[i], point);
            HoverButton(_reset, point);
            HoverButton(_save, point);
            HoverButton(_cancel, point);
        }

        private static void HoverButton(Button button, Vector2 point)
        {
            if (button == null || button.Rect == null || button.Image == null) return;
            bool hover = Conterns(button.Rect, point);
            if (hover == button.Hover) return;
            button.Hover = hover;
            IntPtr texture = hover ? _textureHover : _textureButton;
            SetImageTexture(button.Image, texture);
        }

        private static void Click(Vector2 point)
        {
            for (int i = 0; i < _steps.Length; i++)
            {
                if (Conterns(_steps[i], point))
                {
                    LatencyCalibration.Nodge(StepDeltas[i]);
                    return;
                }
            }

            if (Conterns(_reset, point)) { LatencyCalibration.Reset(); return; }
            if (Conterns(_save, point)) { LatencyCalibration.Save(); return; }
            if (Conterns(_cancel, point)) { LatencyCalibration.Cancel(); return; }
        }

        private static bool Conterns(Button button, Vector2 point) =>
            button != null && button.Rect != null && Conterns(button.Rect, point);

        private static bool Conterns(RectTransform rect, Vector2 point)
        {
            try
            {
                return RectTransformUtility.RectangleContainsScreenPoint(rect, point, null);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
