extern alias UnityEngineCore;
extern alias UnityEngineUI;
extern alias UnityEngineUiModule;
extern alias UnityEngineText;
using System;
using System.Collections.Generic;
using UnityEngineCore::UnityEngine;
using UnityEngineUI::UnityEngine.UI;
using UnityEngineUiModule::UnityEngine;
using UnityEngineText::UnityEngine;

namespace CustomSong
{
    internal static unsafe class AutoSwitchOverlay
    {
        private const float Width = 280f;
        private const float Height = 74f;
        private const float Margin = 32f;
        private static IntPtr _root;
        private static Transform _rootTransform;
        private static RectTransform _buttonRect;
        private static RawImage _buttonImage;
        private static Text _label;
        private static IntPtr _textureButton, _textureHover;
        private static bool _built, _failed, _active;
        private static bool _wasDown;
        private static bool _hover;
        private static bool _said;
        private static readonly Dictionary<int, Font> Fonts = new Dictionary<int, Font>();

        internal static void Tick()
        {
            bool open = AutoSwitch.PageIsOpen;
            if (!open)
            {
                if (_root != IntPtr.Zero && _active) SetActive(false);
                _wasDown = false;
                return;
            }

            if (!_built)
            {
                if (_failed) return;
                Build();
                if (!_built) return;
            }

            if (!_active) SetActive(true);

            try
            {
                bool down = LatencyCalibration.ReadPointer(out float mouseX, out float mouseY);
                bool pressed = down && !_wasDown;
                _wasDown = down;
                Hover(mouseX, mouseY);
                Sync();

                if (pressed && Contains(_buttonRect, new Vector2(mouseX, mouseY)))
                {
                    AutoSwitch.Toggle();
                    Sync();
                }
            }
            catch (Exception e)
            {
                if (!_said)
                {
                    _said = true;
                    ModLog.Warn("AUTO overlay: tick failed: " + ModLog.Describe(e));
                }
            }
        }

        private static void SetActive(bool on)
        {
            _active = on;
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

        private static void Build()
        {
            try
            {
                if (!LoadTextures()) { _failed = true; return; }

                var root = new GameObject("CustomSongAutoSwitch");
                Canvas canvas = root.AddComponent<Canvas>();
                try { canvas.renderMode = RenderMode.ScreenSpaceOverlay; }
                catch (Exception) { }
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

                RectTransform rect = AddImage(_rootTransform, _textureButton,
                    new Vector2(Width, Height), new Vector2(-Margin, Margin),
                    new Vector2(1f, 0f), new Vector2(1f, 0f), out RawImage image);
                if (rect == null) { _failed = true; return; }

                _buttonRect = rect;
                _buttonImage = image;

                _label = AddText(rect.gameObject.transform, "AUTO: OFF", 22,
                    new Vector2(Width, Height), Vector2.zero, TextAnchor.MiddleCenter);
                if (_label == null) { _failed = true; return; }

                RectTransform textRect = EnsureRect(_label.gameObject);
                if (textRect != null)
                {
                    textRect.anchorMin = Vector2.zero;
                    textRect.anchorMax = Vector2.one;
                    textRect.pivot = new Vector2(0.5f, 0.5f);
                    textRect.sizeDelta = Vector2.zero;
                    textRect.anchoredPosition = Vector2.zero;
                }

                _built = true;
                _active = true;
                Sync();
            }
            catch (Exception e)
            {
                _failed = true;
                ModLog.Warn("AUTO overlay: build failed: " + ModLog.Describe(e));
            }
        }

        private static void Sync()
        {
            if (_label == null) return;
            string text = AutoSwitch.On ? "AUTO: ON" : "AUTO: OFF";
            if (_label.text != text) _label.text = text;
        }

        private static void Hover(float x, float y)
        {
            bool hover = Contains(_buttonRect, new Vector2(x, y));
            if (hover == _hover) return;
            _hover = hover;
            SetImageTexture(_buttonImage, hover ? _textureHover : _textureButton);
        }

        private static bool Contains(RectTransform rect, Vector2 point)
        {
            if (rect == null) return false;
            try { return RectTransformUtility.RectangleContainsScreenPoint(rect, point, null); }
            catch (Exception) { return false; }
        }

        private static bool LoadTextures()
        {
            if (_textureButton == IntPtr.Zero)
                _textureButton = LoadTextture("CustomSong.LatencyButton.png");
            if (_textureHover == IntPtr.Zero)
                _textureHover = LoadTextture("CustomSong.LatencyButtonHover.png");
            return _textureButton != IntPtr.Zero && _textureHover != IntPtr.Zero;
        }

        private static IntPtr LoadTextture(string resourceName)
        {
            try
            {
                using var raw = typeof(AutoSwitchOverlay).Assembly.GetManifestResourceStream(resourceName);
                if (raw == null) return IntPtr.Zero;
                using var copy = new MemoryStream();
                raw.CopyTo(copy);
                byte[] bytes = copy.ToArray();
                Png.Image image = JacketFactory.DecodeImage(bytes, out string reason);
                if (image == null) return IntPtr.Zero;
                return JacketFactory.BuildTextture(image, out reason);
            }
            catch (Exception e)
            {
                ModLog.Warn($"AUTO overlay: texture '{resourceName}' failed: " + ModLog.Describe(e));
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
                    : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, "set_texture", 1);
                if (method == IntPtr.Zero) return;
                IntPtr* args = stackalloc IntPtr[1];
                args[0] = texture;
                IntPtr raised = IntPtr.Zero;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(method, instance, (void**)args, ref raised);
            }
            catch (Exception)
            {
            }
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

        private static Font LoadFont(int size)
        {
            if (Fonts.TryGetValue(size, out Font known) && known != null) return known;
            Font font = null;
            foreach (string name in new[] { "Microsoft YaHei", "Microsoft YaHei UI", "Arial" })
            {
                try { font = Font.CreateDynamicFontFromOSFont(name, size); }
                catch (Exception) { }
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
            if (font != null) Fonts[size] = font;
            return font;
        }

        private static RectTransform EnsureRect(GameObject go) =>
            go.GetComponent<RectTransform>() ?? go.AddComponent<RectTransform>();
    }
}
