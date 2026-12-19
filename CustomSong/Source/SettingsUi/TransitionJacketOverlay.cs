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
    internal static unsafe class TransitionJacketOverlay
    {
        private static IntPtr _root;
        private static RawImage _image;
        private static RectTransform _rect;
        private static IntPtr _texture;
        private static bool _built, _failed, _active, _said;

        internal static void Show(IntPtr texture, float left, float bottom, float width, float height)
        {
            if (texture == IntPtr.Zero || _failed) return;

            if (!_built)
            {
                if (!Build()) return;
            }

            if (_texture != texture) SetImageTexture(_image, texture);
            _texture = texture;

            if (_rect != null)
            {
                _rect.anchoredPosition = new Vector2(left, bottom);
                _rect.sizeDelta = new Vector2(width, height);
            }

            SetActive(true);
        }

        internal static void Hide() => SetActive(false);

        private static void SetActive(bool on)
        {
            if (_active == on || _root == IntPtr.Zero) return;
            _active = on;
            try
            {
                GameObject go = new GameObject(_root);
                if (go != null) go.SetActive(on);
            }
            catch (Exception)
            {
            }
        }

        private static bool Build()
        {
            try
            {
                var root = new GameObject("CustomSongTransitionJacket");
                Canvas canvas = root.AddComponent<Canvas>();
                try { canvas.renderMode = RenderMode.ScreenSpaceOverlay; }
                catch (Exception) { }
                canvas.sortingOrder = short.MaxValue - 2;
                CanvasScaler scaler = root.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;
                RectTransform rootRect = EnsureRect(root);
                rootRect.sizeDelta = new Vector2(Math.Max(1, Screen.width), Math.Max(1, Screen.height));
                rootRect.localScale = Vector3.one;
                CanvasGroup group = root.AddComponent<CanvasGroup>();
                group.alpha = 1f;
                group.blocksRaycasts = false;
                group.interactable = false;
                _root = root.Pointer;
                var go = new GameObject("Image");
                _image = go.AddComponent<RawImage>();
                if (_image == null) { _failed = true; return false; }
                _rect = EnsureRect(go);
                if (_rect == null) { _failed = true; return false; }

                _rect.SetParent(root.transform, false);
                _rect.anchorMin = Vector2.zero;
                _rect.anchorMax = Vector2.zero;
                _rect.pivot = Vector2.zero;
                _rect.sizeDelta = new Vector2(100, 100);
                _rect.anchoredPosition = Vector2.zero;
                _image.color = new Color(1f, 1f, 1f, 1f);
                _image.raycastTarget = false;
                _built = true;
                _active = true;
                if (!_said)
                {
                    _said = true;
                }
                return true;
            }
            catch (Exception e)
            {
                _failed = true;
                ModLog.Warn("transition overaly: build failed: " + ModLog.Describe(e));
                return false;
            }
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

        private static RectTransform EnsureRect(GameObject go) =>
            go.GetComponent<RectTransform>() ?? go.AddComponent<RectTransform>();
    }
}
