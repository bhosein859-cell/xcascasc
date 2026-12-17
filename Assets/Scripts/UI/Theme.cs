using System;
using UnityEngine;
using UnityEngine.UI;
using WarehouseTycoon.Audio;
using WarehouseTycoon.Education;
using WarehouseTycoon.Inputs;

namespace WarehouseTycoon.UI
{
    /// <summary>Minimal localization switch: Persian (default) ↔ English.</summary>
    public static class Loc
    {
        public static bool Persian = true;
        public static string T(string fa, string en) => Persian ? fa : en;
    }

    /// <summary>Premium Industrial / Modern Tycoon palette.</summary>
    public static class Theme
    {
        public static readonly Color Navy = Hex("0B1F33");
        public static readonly Color Navy2 = Hex("122B45");
        public static readonly Color Panel = new Color(0.055f, 0.145f, 0.24f, 0.96f);
        public static readonly Color Glass = new Color(0.07f, 0.18f, 0.29f, 0.88f);
        public static readonly Color Teal = Hex("19B5A5");
        public static readonly Color TealBright = Hex("2DD4BF");
        public static readonly Color Amber = Hex("F5A623");
        public static readonly Color Text = Hex("E8F1F8");
        public static readonly Color TextDim = Hex("9FB6C9");
        public static readonly Color Danger = Hex("E4572E");
        public static readonly Color Success = Hex("3DDC84");
        public static readonly Color Line = new Color(0.25f, 0.45f, 0.6f, 0.35f);

        public static Color Hex(string h)
        {
            Color c = Color.clear;
            ColorUtility.TryParseHtmlString("#" + h, out c);
            return c;
        }

        static Sprite _rounded;
        static Sprite _circle;

        /// <summary>9-sliced rounded-rect sprite generated at runtime (no binary assets).</summary>
        public static Sprite Rounded(int radius = 12, int size = 64)
        {
            if (_rounded != null) return _rounded;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float r = radius;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float cx = Mathf.Clamp(x, r, size - 1 - r);
                    float cy = Mathf.Clamp(y, r, size - 1 - r);
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(cx, cy));
                    float a = Mathf.Clamp01(r - d + 0.5f);
                    tex.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            tex.Apply();
            var border = new Vector4(radius, radius, radius, radius);
            _rounded = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f),
                100f, 0, SpriteMeshType.FullRect, border);
            return _rounded;
        }

        public static Sprite Circle(int size = 32)
        {
            if (_circle != null) return _circle;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float half = size / 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(half, half));
                    tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(half - d)));
                }
            tex.Apply();
            _circle = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            return _circle;
        }
    }

    /// <summary>Button descriptor used by modals and reports.</summary>
    public class UIButtonSpec
    {
        public string Fa;
        public string En;
        public Action Click;
        public bool Primary;
        public UIButtonSpec(string fa, string en, Action click, bool primary = true)
        {
            Fa = fa; En = en; Click = click; Primary = primary;
        }
    }

    /// <summary>Marks a UI surface so world input is not triggered underneath it.</summary>
    public class UIBlocker : MonoBehaviour,
        UnityEngine.EventSystems.IPointerEnterHandler,
        UnityEngine.EventSystems.IPointerExitHandler
    {
        bool _hovered;

        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (_hovered) return;
            _hovered = true;
            PlatformInputManager.PushUIHover();
        }

        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData eventData) => Release();
        void OnDisable() => Release();
        void OnDestroy() => Release();

        void Release()
        {
            if (!_hovered) return;
            _hovered = false;
            PlatformInputManager.PopUIHover();
        }
    }

    /// <summary>Runtime font provider: Vazirmatn (OFL) with graceful fallbacks + shaping detection.</summary>
    public static class UiFont
    {
        static Font _regular, _bold;
        static bool _detected;

        public static Font Regular
        {
            get
            {
                if (_regular == null)
                {
                    _regular = Resources.Load<Font>("Fonts/Vazirmatn-Regular");
                    if (_regular == null) _regular = Resources.Load<Font>("Fonts/Vazirmatn");
                    if (_regular == null)
                    {
                        try { _regular = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
                        catch { _regular = Font.CreateDynamicFontFromOSFont(new[] { "Vazirmatn", "Segoe UI", "Arial" }, 16); }
                    }
                }
                return _regular;
            }
        }

        public static Font Bold
        {
            get
            {
                if (_bold == null)
                {
                    _bold = Resources.Load<Font>("Fonts/Vazirmatn-Bold");
                    if (_bold == null) _bold = Regular;
                }
                return _bold;
            }
        }

        public static void DetectShaping()
        {
            if (_detected) return;
            _detected = true;
            PersianText.DetectMode(Regular);
        }
    }

    /// <summary>Helpers that build UGUI widgets from code (no prefabs needed).</summary>
    public static class UIFactory
    {
        public static RectTransform Panel(Transform parent, string name, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax, Color bg, bool blocker = true)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.offsetMin = oMin;
            rt.offsetMax = oMax;
            var img = go.AddComponent<Image>();
            img.sprite = Theme.Rounded();
            img.type = Image.Type.Sliced;
            img.color = bg;
            img.raycastTarget = blocker;   // only explicit blockers swallow pointer raycasts
            if (blocker) go.AddComponent<UIBlocker>();
            return rt;
        }

        public static Text Label(Transform parent, string text, int size, Color color, TextAnchor align,
            Font font = null, bool bold = false, bool raycast = false)
        {
            var go = new GameObject("label", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var t = go.AddComponent<Text>();
            t.font = font != null ? font : (bold ? UiFont.Bold : UiFont.Regular);
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = raycast;
            return t;
        }

        public static Text Paragraph(Transform parent, string text, int size, Color color, TextAnchor align, Font font = null)
        {
            var t = Label(parent, "", size, color, align, font);
            t.text = Wrap(text);
            return t;
        }

        /// <summary>Apply Persian shaping/digits to a UI string according to current locale.</summary>
        public static string Wrap(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            if (!Loc.Persian) return s;
            return PersianText.T(s);
        }

        public static Button MakeButton(Transform parent, string name, string fa, string en, Action onClick,
            Color bg, Color fg, int fontSize = 16, Font font = null)
        {
            var rt = Panel(parent, name, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, bg, blocker: false);
            var img = rt.GetComponent<Image>();
            img.raycastTarget = true;      // buttons must receive the pointer
            rt.gameObject.AddComponent<UIBlocker>();
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            var colors = btn.colors;
            colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            colors.fadeDuration = 0.08f;
            btn.colors = colors;
            string caption = string.IsNullOrEmpty(en) ? fa : Loc.T(fa, en);
            var label = Label(rt, Wrap(caption), fontSize, fg, TextAnchor.MiddleCenter, font ?? UiFont.Bold);
            label.rectTransform.offsetMin = new Vector2(6, 2);
            label.rectTransform.offsetMax = new Vector2(-6, -2);
            btn.onClick.AddListener(() =>
            {
                AudioManager.I?.Play("click");
                onClick?.Invoke();
            });
            // accessible name for debugging
            rt.name = name;
            return btn;
        }

        public static Image Chip(Transform parent, string name, Color bg)
        {
            var rt = Panel(parent, name, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, bg, blocker: false);
            return rt.GetComponent<Image>();
        }

        public static RectTransform Row(Transform parent, string name, float height)
        {
            var rt = Panel(parent, name, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0), blocker: false);
            var le = rt.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            return rt;
        }

        /// <summary>Vertical stack with padding — used inside scroll views / modals.</summary>
        public static RectTransform VStack(Transform parent, string name, int spacing = 6, int pad = 10)
        {
            var rt = Panel(parent, name, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0), blocker: false);
            var lg = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            lg.spacing = spacing;
            lg.padding = new RectOffset(pad, pad, pad, pad);
            lg.childControlWidth = true;
            lg.childControlHeight = true;
            lg.childForceExpandWidth = true;
            lg.childForceExpandHeight = false;
            lg.childAlignment = TextAnchor.UpperRight;
            return rt;
        }

        public static ScrollRect Scroll(Transform parent, string name)
        {
            var root = Panel(parent, name, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0), blocker: false);
            var viewport = Panel(root, "viewport", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0), blocker: false);
            viewport.GetComponent<Image>().raycastTarget = true;   // scroll must catch drags
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<UIBlocker>();
            var content = VStack(viewport, "content", 6, 8);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1f);
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;
            var sr = root.gameObject.AddComponent<ScrollRect>();
            sr.content = content;
            sr.viewport = viewport;
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 30f;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            return sr;
        }
    }
}
