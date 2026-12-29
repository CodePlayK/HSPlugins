using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UILib;

namespace Timeline
{
    // Loop Group UI (v2): lighter dark-workstation palette, reworked layout,
    // standalone keyframe group picker window, XUnity translation immunity via \u180E prefix.
    public partial class Timeline
    {
        #region UI Palette & Style Helpers

        private const char XuaChar = '\u180E';

        private static string XuaSafe(string s)
        {
            if (string.IsNullOrEmpty(s))
                return s;
            return s[0] == XuaChar ? s : XuaChar + s;
        }

        // User's dark workstation palette (gentle blue-gray, accent teal)
        private static readonly Color UiWindowBg = new Color(0.106f, 0.133f, 0.184f, 0.985f);  // #1b222f
        private static readonly Color UiBarBg = new Color(0.145f, 0.180f, 0.235f, 1f);         // #252e3c
        private static readonly Color UiPanelBg = new Color(0.145f, 0.180f, 0.235f, 1f);       // #252e3c
        private static readonly Color UiWellBg = new Color(0.078f, 0.102f, 0.133f, 1f);        // #141a22
        private static readonly Color UiControlBg = new Color(0.196f, 0.235f, 0.290f, 1f);     // #323c4a
        private static readonly Color UiControlHi = new Color(0.251f, 0.298f, 0.365f, 1f);     // #404c5d
        private static readonly Color UiControlLo = new Color(0.145f, 0.180f, 0.235f, 1f);
        private static readonly Color UiBorder = new Color(0.204f, 0.251f, 0.302f, 1f);        // #34404d
        private static readonly Color UiControlBorder = new Color(0.310f, 0.373f, 0.443f, 1f); // #4f5f71
        private static readonly Color UiAccent = new Color(0.373f, 0.796f, 0.722f, 1f);        // #5fcbb8
        private static readonly Color UiAccentHi = new Color(0.447f, 0.847f, 0.776f, 1f);      // #72d8c6
        private static readonly Color UiAccentLo = new Color(0.290f, 0.631f, 0.588f, 1f);
        private static readonly Color UiTextMain = new Color(0.910f, 0.922f, 0.941f, 1f);      // #e8ecf2
        private static readonly Color UiTextSub = new Color(0.576f, 0.631f, 0.694f, 1f);       // #93a1b1
        private static readonly Color UiOnAccent = new Color(0.043f, 0.122f, 0.106f, 1f);      // #0b1f1b
        private static readonly Color UiRowSel = new Color(0.184f, 0.353f, 0.329f, 1f);
        private static readonly Color UiErrorText = new Color(0.95f, 0.45f, 0.42f, 1f);
        private static readonly Color UiToggleBg = new Color(0.196f, 0.235f, 0.290f, 1f);      // #323c4a
        private static readonly Color UiToggleOn = new Color(0.184f, 0.353f, 0.329f, 1f);
        // 烘焙帧在时间线上的异色显示 (区别于普通红 / 选中绿)
        private static readonly Color BakedKeyframeColor = new Color(0.38f, 0.78f, 1f, 1f);
        private static readonly Color UiWarnBg = new Color(0.36f, 0.30f, 0.14f, 1f);
        private static readonly Color UiWarnHi = new Color(0.45f, 0.38f, 0.18f, 1f);
        private static readonly Color UiWarnLo = new Color(0.28f, 0.23f, 0.11f, 1f);
        private static readonly Color UiWarnText = new Color(1f, 0.86f, 0.55f, 1f);

        private enum GrpEdBtnKind
        {
            Normal,
            Primary,
            Danger,
            Warn
        }

        private static void GrpEdAddBorder(GameObject go, Color color)
        {
            Outline o = go.GetComponent<Outline>();
            if (o == null)
                o = go.AddComponent<Outline>();
            o.effectColor = color;
            o.effectDistance = new Vector2(1f, -1f);
        }

        private static void GrpEdPlace(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void GrpEdPlaceTopRight(RectTransform rt, float rightOffset, float topOffset, float w, float h)
        {
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-rightOffset, -topOffset);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void GrpEdPlaceRowRight(RectTransform rt, float rightOffset, float w, float h)
        {
            rt.anchorMin = new Vector2(1f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(-rightOffset, 0f);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void GrpEdStyleText(Text t, int size, Color c, TextAnchor align = TextAnchor.MiddleLeft)
        {
            t.text = XuaSafe(t.text);
            t.fontSize = size;
            t.resizeTextForBestFit = false;
            t.color = c;
            t.raycastTarget = false;
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
        }

        private static void GrpEdStyleButton(Button b, GrpEdBtnKind kind, int fontSize)
        {
            if (b == null)
                return;
            Image img = b.targetGraphic as Image;
            Color bg, hi, pr, txt;
            if (kind == GrpEdBtnKind.Primary)
            {
                bg = UiAccent; hi = UiAccentHi; pr = UiAccentLo; txt = UiOnAccent;
            }
            else if (kind == GrpEdBtnKind.Danger)
            {
                bg = new Color(0.42f, 0.235f, 0.235f, 1f);
                hi = new Color(0.50f, 0.28f, 0.28f, 1f);
                pr = new Color(0.34f, 0.19f, 0.19f, 1f);
                txt = new Color(1f, 0.90f, 0.90f, 1f);
            }
            else if (kind == GrpEdBtnKind.Warn)
            {
                bg = UiWarnBg; hi = UiWarnHi; pr = UiWarnLo; txt = UiWarnText;
            }
            else
            {
                bg = UiControlBg; hi = UiControlHi; pr = UiControlLo; txt = UiTextMain;
            }
            if (img != null)
            {
                img.color = Color.white;
                if (kind != GrpEdBtnKind.Primary)
                    GrpEdAddBorder(img.gameObject, UiControlBorder);
            }
            ColorBlock cb = b.colors;
            cb.normalColor = bg;
            cb.highlightedColor = hi;
            cb.pressedColor = pr;
            cb.selectedColor = bg;
            cb.disabledColor = new Color(0.16f, 0.20f, 0.24f, 0.7f);
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.08f;
            b.colors = cb;
            b.transition = Selectable.Transition.ColorTint;
            Text lbl = b.GetComponentInChildren<Text>(true);
            if (lbl != null)
            {
                lbl.text = XuaSafe(lbl.text);
                lbl.color = txt;
                lbl.fontSize = fontSize;
                lbl.resizeTextForBestFit = false;
            }
        }

        private static void GrpEdStyleToggle(Toggle t)
        {
            Image bg = t.targetGraphic as Image;
            if (bg != null)
            {
                bg.color = UiToggleBg;
                GrpEdAddBorder(bg.gameObject, UiControlBorder);
                bg.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 22f);
                bg.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 22f);
            }
            Image checkImage = t.graphic as Image;
            if (checkImage != null)
            {
                checkImage.color = UiAccentHi;
                checkImage.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 16f);
                checkImage.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 16f);
            }
            Text label = t.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                label.text = XuaSafe(label.text);
                label.fontSize = 13;
                label.resizeTextForBestFit = false;
                label.color = UiTextMain;
                label.rectTransform.offsetMin = new Vector2(26f, 1f);
                label.rectTransform.offsetMax = new Vector2(-4f, -2f);
            }
            GrpEdUpdateToggleVisual(t);
        }

        private static void GrpEdUpdateToggleVisual(Toggle t)
        {
            if (t == null)
                return;
            Image bg = t.targetGraphic as Image;
            if (bg != null)
                bg.color = t.isOn ? UiToggleOn : UiToggleBg;
        }

        private static void GrpEdStyleInput(InputField f)
        {
            if (f == null)
                return;
            f.transition = Selectable.Transition.ColorTint;
            ColorBlock cb = f.colors;
            cb.normalColor = UiWellBg;
            cb.highlightedColor = new Color(0.118f, 0.153f, 0.196f, 1f);
            cb.pressedColor = UiWellBg;
            cb.selectedColor = UiWellBg;
            cb.disabledColor = new Color(0.12f, 0.15f, 0.17f, 0.8f);
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.08f;
            f.colors = cb;
            Image img = f.targetGraphic as Image;
            if (img != null)
                img.color = Color.white;
            if (f.textComponent != null)
            {
                f.textComponent.color = UiTextMain;
                f.textComponent.fontSize = 13;
            }
            if (f.placeholder != null)
            {
                Text ph = f.placeholder.GetComponent<Text>();
                if (ph != null)
                {
                    ph.text = XuaSafe(ph.text);
                    ph.color = UiTextSub;
                    ph.fontSize = 12;
                }
            }
        }

        private static void GrpEdStyleScroll(ScrollRect scroll)
        {
            if (scroll == null)
                return;
            Image bgImg = scroll.GetComponent<Image>();
            if (bgImg != null)
                bgImg.color = UiWellBg;
            Scrollbar sb = scroll.verticalScrollbar;
            if (sb != null)
            {
                RectTransform srt = (RectTransform)sb.transform;
                srt.sizeDelta = new Vector2(8f, srt.sizeDelta.y);
                sb.transition = Selectable.Transition.ColorTint;
                ColorBlock cb = sb.colors;
                cb.normalColor = new Color(0.80f, 0.86f, 0.92f, 0.34f);
                cb.highlightedColor = new Color(0.80f, 0.86f, 0.92f, 0.60f);
                cb.pressedColor = new Color(0.373f, 0.796f, 0.722f, 0.85f);
                cb.selectedColor = cb.normalColor;
                cb.colorMultiplier = 1f;
                cb.fadeDuration = 0.1f;
                sb.colors = cb;
                if (sb.targetGraphic != null)
                    sb.targetGraphic.color = Color.white;
            }
        }

        private static Color GrpEdBrighten(Color c)
        {
            float h, s, v;
            Color.RGBToHSV(c, out h, out s, out v);
            if (v < 0.85f)
                v = 0.85f;
            if (s > 0.55f)
                s = 0.55f;
            return Color.HSVToRGB(h, s, v);
        }

        /// <summary>Prefix every Text under root with U+180E so XUnity.AutoTranslator (IgnoreTextStartingWith) skips it.</summary>
        private static void GrpEdMarkNoTranslate(Transform root)
        {
            if (root == null)
                return;
            var inputTexts = new HashSet<Text>();
            foreach (InputField f in root.GetComponentsInChildren<InputField>(true))
            {
                if (f.textComponent != null)
                    inputTexts.Add(f.textComponent);
            }
            foreach (Text t in root.GetComponentsInChildren<Text>(true))
            {
                if (inputTexts.Contains(t))
                    continue;
                string s = t.text;
                if (s.Length > 0 && s[0] != XuaChar)
                    t.text = XuaChar + s;
            }
        }

        private static RectTransform GrpEdMakeRow(Transform parent, float height)
        {
            GameObject go = new GameObject("Row", typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, height);
            LayoutElement le = go.GetComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
            le.flexibleWidth = 1f;
            return rt;
        }

        private static GrpHoverBorder GrpEdAddHover(GameObject rowGo, Image bg)
        {
            Outline o = rowGo.GetComponent<Outline>();
            if (o == null)
                o = rowGo.AddComponent<Outline>();
            o.effectColor = Color.clear;
            o.effectDistance = new Vector2(1f, -1f);
            o.useGraphicAlpha = false;
            GrpHoverBorder hb = rowGo.AddComponent<GrpHoverBorder>();
            hb.bg = bg;
            hb.outline = o;
            return hb;
        }

        private sealed class GrpHoverBorder : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
        {
            public Image bg;
            public Outline outline;
            public Color normalColor = new Color(0f, 0f, 0f, 0f);
            public Color normalBorder = new Color(0f, 0f, 0f, 0f);
            private bool _hovered;

            public void SetNormal(Color c)
            {
                normalColor = c;
                Apply();
            }

            public void OnPointerEnter(PointerEventData eventData) { _hovered = true; Apply(); }
            public void OnPointerExit(PointerEventData eventData) { _hovered = false; Apply(); }

            private void Apply()
            {
                if (outline != null)
                    outline.effectColor = _hovered ? UiAccent : normalBorder;
                if (bg != null)
                    bg.color = _hovered ? Color.Lerp(normalColor, UiAccent, normalColor.a > 0.01f ? 0.18f : 0.12f) : normalColor;
            }
        }

        // hover 高亮: 保留控件自带边框色, 仅悬停时改为强调色
        private static void GrpEdAddToggleHover(Toggle t)
        {
            if (t == null)
                return;
            Image bg = t.targetGraphic as Image;
            if (bg == null)
                return;
            Outline o = bg.gameObject.GetComponent<Outline>();
            if (o == null)
            {
                o = bg.gameObject.AddComponent<Outline>();
                o.effectDistance = new Vector2(1f, -1f);
            }
            o.effectColor = UiControlBorder;
            GrpHoverBorder hb = t.gameObject.AddComponent<GrpHoverBorder>();
            hb.bg = null;
            hb.outline = o;
            hb.normalBorder = UiControlBorder;
        }

        private static ScrollRect GrpEdMakeScroll(Transform parent, string name, float x, float y, float w, float h)
        {
            ScrollRect scroll = UIUtility.CreateScrollView(name, parent);
            RectTransform srt = scroll.GetComponent<RectTransform>();
            GrpEdPlace(srt, x, y, w, h);
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.scrollSensitivity = 20f;

            RectTransform content = scroll.content;
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, 0f);

            VerticalLayoutGroup vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.spacing = 2f;
            vlg.padding = new RectOffset(2, 2, 2, 2);

            ContentSizeFitter csf = content.gameObject.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            GrpEdStyleScroll(scroll);
            return scroll;
        }

        private void StartGrpEdRename()
        {
            LoopGroupDefinition g = GetLoopGroup(_grpEdSelectedId);
            if (g == null)
                return;
            _grpEdRenameField.gameObject.SetActive(true);
            _grpEdRenameField.text = g.name;
            _grpEdRenameField.ActivateInputField();
            _grpEdRenameField.Select();
        }

        private void CycleGrpEdColor(LoopGroupDefinition g)
        {
            if (g == null)
                return;
            string cur = (g.colorHex ?? "").ToLowerInvariant();
            int idx = Array.IndexOf(GrpEdPalette, cur);
            int next = (idx + 1) % (GrpEdPalette.Length + 1);
            g.colorHex = next == GrpEdPalette.Length ? "" : GrpEdPalette[next];
            LoopGroupEditorRefresh();
        }

        internal void GrpEdPlaceMarker(string kind)
        {
            LoopGroupDefinition g = GetLoopGroup(_grpEdSelectedId);
            if (g == null)
                return;
            float t = _playbackTime % _duration;
            if (PlaceLoopMarker(kind, g, t))
                ShowToast(MarkerKindLabel(kind) + " 标记已放在 " + t.ToString("0.###") + "s (" + g.name + ")");
        }

        #endregion

        #region Loop Group Editor Window

        private static readonly string[] GrpEdPalette =
        {
            "#e05a5a", "#e08a3c", "#d8c04a", "#7ec25a", "#4ab08a", "#4aa8c2",
            "#5a7ec8", "#8a6ac8", "#c86ab8", "#c25a7a", "#9aa5b5", "#b58a5a"
        };

        private sealed class GrpEdGroupRow
        {
            public GameObject go;
            public Image bg;
            public Button btn;
            public Image color;
            public Text name;
            public Text err;
            public int gid;
            public GrpHoverBorder hover;
        }

        private sealed class GrpEdMarkerRow
        {
            public GameObject go;
            public Image color;
            public Text kind;
            public Text time;
            public Button jump;
            public Button select;
            public Button del;
            public Button bakeBtn;
            public Button clearBtn;
        }

        private sealed class GrpEdMemberRow
        {
            public GameObject go;
            public Toggle bind;
            public Text name;
            public Button selectBtn;
            public Button removeBtn;
        }

        private GameObject _grpEdWindow;
        private RectTransform _grpEdWindowRt;
        internal int _grpEdSelectedId;
        private bool _grpEdAddMode;
        private string _grpEdSearch = "";
        private bool _grpEdSuppressEnableEvent;

        private RectTransform _grpEdGroupContent;
        private Text _grpEdGroupEmpty;
        private readonly List<GrpEdGroupRow> _grpEdGroupRows = new List<GrpEdGroupRow>();

        private RectTransform _grpEdMarkerContent;
        private readonly List<GrpEdMarkerRow> _grpEdMarkerRows = new List<GrpEdMarkerRow>();
        private Text _grpEdMarkerEmpty;

        private RectTransform _grpEdMemberContent;
        private readonly List<GrpEdMemberRow> _grpEdMemberRows = new List<GrpEdMemberRow>();
        private Text _grpEdMemberEmpty;

        private Button _grpEdNameBtn;
        private Text _grpEdNameText;
        private Image _grpEdSwatch;
        private Toggle _grpEdEnableToggle;
        private Button _grpEdColorBtn;
        private Button _grpEdMembersBtn;
        private Button _grpEdJumpBtn;
        private Button _grpEdBakeBtn;
        private Button _grpEdDeleteBtn;
        private Text _grpEdInfoText;
        private Button _grpEdMkFrom;
        private Button _grpEdMkTo;
        private Button _grpEdMkStat;
        private Button _grpEdMkEnd;
        private Text _grpEdMembersHeader;
        private Button _grpEdMemberAddBtn;
        private Button _grpEdMemberBackBtn;
        private InputField _grpEdSearchField;
        private InputField _grpEdRenameField;
        private GameObject _grpEdDetailRoot;
        private RectTransform _grpEdMarkerScrollRt;
        private RectTransform _grpEdMembersPanelRt;
        private RectTransform _grpEdMemberScrollRt;
        private float _grpEdMarkerBottom = 104f;
        private GameObject _loopTipGo;
        private RectTransform _loopTipRt;
        private Text _loopTipText;

        private const float GrpEdWinW = 780f;
        private const float GrpEdWinH = 470f;
        private const float GrpEdStatusBarH = 40f;
        private const float GrpEdLeftW = 180f;
        private const float GrpEdBodyW = GrpEdWinW - 12f;
        private const float GrpEdBodyH = GrpEdWinH - 42f;
        private const float GrpEdRightX = GrpEdLeftW + 12f;
        private const float GrpEdRightW = GrpEdBodyW - GrpEdRightX; // 576

        private void BuildLoopGroupEditorWindow()
        {
            GameObject windowGo = new GameObject("Loop Group Window(XUAIGNORETREE)", typeof(RectTransform), typeof(Image));
            _grpEdWindow = windowGo;
            RectTransform rt = (RectTransform)windowGo.transform;
            rt.SetParent(_ui.transform, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(GrpEdWinW, GrpEdWinH);
            Image bg = windowGo.GetComponent<Image>();
            bg.color = UiWindowBg;
            bg.raycastTarget = true;
            GrpEdAddBorder(windowGo, UiBorder);
            _grpEdWindowRt = rt;

            float px, py;
            if (ConfigLoopGroupWindowX != null && ConfigLoopGroupWindowX.Value > -900f && ConfigLoopGroupWindowY != null && ConfigLoopGroupWindowY.Value > -900f)
            {
                px = ConfigLoopGroupWindowX.Value;
                py = ConfigLoopGroupWindowY.Value;
            }
            else
            {
                px = 0f;
                py = 30f;
            }
            rt.anchoredPosition = new Vector2(px, py);

            // --- Top bar ---
            GameObject topGo = new GameObject("Top", typeof(RectTransform), typeof(Image));
            topGo.transform.SetParent(rt, false);
            RectTransform topRt = (RectTransform)topGo.transform;
            topRt.anchorMin = new Vector2(0f, 1f);
            topRt.anchorMax = new Vector2(1f, 1f);
            topRt.pivot = new Vector2(0.5f, 1f);
            topRt.anchoredPosition = Vector2.zero;
            topRt.sizeDelta = new Vector2(0f, 30f);
            topGo.GetComponent<Image>().color = UiBarBg;

            Text title = UIUtility.CreateText("Title", topGo.transform, XuaSafe("循环组管理"));
            GrpEdPlace(title.rectTransform, 12f, 3f, 320f, 24f);
            GrpEdStyleText(title, 15, UiTextMain);
            title.fontStyle = FontStyle.Bold;
            title.text = XuaSafe(title.text);

            Button closeBtn = UIUtility.CreateButton("Close", topGo.transform, XuaSafe("关闭"));
            GrpEdPlaceTopRight((RectTransform)closeBtn.transform, 6f, 3f, 56f, 24f);
            GrpEdStyleButton(closeBtn, GrpEdBtnKind.Normal, 12);
            closeBtn.onClick.AddListener(() => ToggleLoopGroupEditor());

            UIUtility.MakeObjectDraggable(topRt, rt, (RectTransform)_ui.transform);

            // --- Body ---
            GameObject bodyGo = new GameObject("Body", typeof(RectTransform));
            bodyGo.transform.SetParent(rt, false);
            RectTransform bodyRt = (RectTransform)bodyGo.transform;
            bodyRt.anchorMin = new Vector2(0f, 0f);
            bodyRt.anchorMax = new Vector2(1f, 1f);
            bodyRt.pivot = new Vector2(0.5f, 0.5f);
            bodyRt.offsetMin = new Vector2(6f, 6f + GrpEdStatusBarH + 4f);
            bodyRt.offsetMax = new Vector2(-6f, -36f);

            // --- Bottom status bar: 占满窗口底部长边, 专用于提示/警告 (自动换行, 最多两行) ---
            GameObject statusGo = new GameObject("StatusBar", typeof(RectTransform), typeof(Image));
            statusGo.transform.SetParent(rt, false);
            RectTransform statusRt = (RectTransform)statusGo.transform;
            statusRt.anchorMin = new Vector2(0f, 0f);
            statusRt.anchorMax = new Vector2(1f, 0f);
            statusRt.pivot = new Vector2(0.5f, 0f);
            statusRt.anchoredPosition = Vector2.zero;
            statusRt.sizeDelta = new Vector2(0f, GrpEdStatusBarH);
            statusGo.GetComponent<Image>().color = UiBarBg;

            _grpEdInfoText = UIUtility.CreateText("Info", statusGo.transform, "");
            RectTransform infoRt = _grpEdInfoText.rectTransform;
            infoRt.anchorMin = Vector2.zero;
            infoRt.anchorMax = Vector2.one;
            infoRt.offsetMin = new Vector2(10f, 3f);
            infoRt.offsetMax = new Vector2(-10f, -3f);
            GrpEdStyleText(_grpEdInfoText, 12, UiTextSub, TextAnchor.MiddleLeft);
            _grpEdInfoText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _grpEdInfoText.verticalOverflow = VerticalWrapMode.Truncate;
            _grpEdInfoText.resizeTextForBestFit = true;
            _grpEdInfoText.resizeTextMinSize = 8;
            _grpEdInfoText.resizeTextMaxSize = 12;
            _grpEdInfoText.lineSpacing = 0.95f;

            // --- Left panel: group list ---
            GameObject leftGo = new GameObject("Left", typeof(RectTransform), typeof(Image));
            leftGo.transform.SetParent(bodyGo.transform, false);
            RectTransform leftRt = (RectTransform)leftGo.transform;
            leftRt.anchorMin = new Vector2(0f, 0f);
            leftRt.anchorMax = new Vector2(0f, 1f);
            leftRt.pivot = new Vector2(0f, 0.5f);
            leftRt.anchoredPosition = Vector2.zero;
            leftRt.sizeDelta = new Vector2(GrpEdLeftW, 0f);
            leftGo.GetComponent<Image>().color = UiPanelBg;

            Text leftTitle = UIUtility.CreateText("LeftTitle", leftGo.transform, XuaSafe("循环组"));
            GrpEdPlace(leftTitle.rectTransform, 10f, 8f, 100f, 18f);
            GrpEdStyleText(leftTitle, 12, UiTextSub);
            leftTitle.text = XuaSafe(leftTitle.text);

            Button newBtn = UIUtility.CreateButton("NewGroup", leftGo.transform, XuaSafe("＋ 新建"));
            GrpEdPlaceTopRight((RectTransform)newBtn.transform, 6f, 5f, 72f, 24f);
            GrpEdStyleButton(newBtn, GrpEdBtnKind.Primary, 12);
            newBtn.onClick.AddListener(() =>
            {
                LoopGroupDefinition g = CreateLoopGroup("", 1f);
                _grpEdSelectedId = g.id;
                LoopGroupEditorRefresh();
            });

            var groupScroll = GrpEdMakeScroll(leftGo.transform, "GroupScroll", 4f, 36f, GrpEdLeftW - 8f, GrpEdBodyH - 40f);
            RectTransform groupScrollRt = (RectTransform)groupScroll.transform;
            groupScrollRt.anchorMin = new Vector2(0f, 0f);
            groupScrollRt.anchorMax = new Vector2(1f, 1f);
            groupScrollRt.pivot = new Vector2(0.5f, 0.5f);
            groupScrollRt.offsetMin = new Vector2(4f, 4f);
            groupScrollRt.offsetMax = new Vector2(-4f, -36f);
            _grpEdGroupContent = groupScroll.content;

            _grpEdGroupEmpty = UIUtility.CreateText("Empty", _grpEdGroupContent, XuaSafe("还没有循环组\n点右上「＋ 新建」创建"));
            GrpEdStyleText(_grpEdGroupEmpty, 12, UiTextSub, TextAnchor.MiddleCenter);
            LayoutElement emptyLe = _grpEdGroupEmpty.gameObject.AddComponent<LayoutElement>();
            emptyLe.minHeight = 56f;
            emptyLe.preferredHeight = 56f;

            // --- Right panel: detail ---
            GameObject rightGo = new GameObject("Right", typeof(RectTransform));
            rightGo.transform.SetParent(bodyGo.transform, false);
            RectTransform rightRt = (RectTransform)rightGo.transform;
            _grpEdDetailRoot = rightGo;
            rightRt.anchorMin = new Vector2(0f, 0f);
            rightRt.anchorMax = new Vector2(1f, 1f);
            rightRt.offsetMin = new Vector2(GrpEdRightX, 0f);
            rightRt.offsetMax = new Vector2(0f, 0f);
            float rw = GrpEdRightW;

            // Header row
            _grpEdSwatch = UIUtility.CreateImage("Swatch", rightGo.transform);
            GrpEdPlace(_grpEdSwatch.rectTransform, 2f, 6f, 22f, 22f);
            GrpEdAddBorder(_grpEdSwatch.gameObject, UiControlBorder);

            _grpEdNameBtn = UIUtility.CreateButton("Name", rightGo.transform, XuaSafe("(未选择)"));
            GrpEdPlace((RectTransform)_grpEdNameBtn.transform, 30f, 2f, 160f, 28f);
            GrpEdStyleButton(_grpEdNameBtn, GrpEdBtnKind.Normal, 14);
            _grpEdNameText = _grpEdNameBtn.GetComponentInChildren<Text>();

            _grpEdDeleteBtn = UIUtility.CreateButton("Delete", rightGo.transform, XuaSafe("删除"));
            GrpEdPlaceTopRight((RectTransform)_grpEdDeleteBtn.transform, 4f, 3f, 50f, 26f);
            GrpEdStyleButton(_grpEdDeleteBtn, GrpEdBtnKind.Danger, 12);

            _grpEdBakeBtn = UIUtility.CreateButton("Bake", rightGo.transform, XuaSafe("烘焙"));
            GrpEdPlaceTopRight((RectTransform)_grpEdBakeBtn.transform, 58f, 3f, 50f, 26f);
            GrpEdStyleButton(_grpEdBakeBtn, GrpEdBtnKind.Normal, 12);

            _grpEdJumpBtn = UIUtility.CreateButton("Jump", rightGo.transform, XuaSafe("跳转"));
            GrpEdPlaceTopRight((RectTransform)_grpEdJumpBtn.transform, 112f, 3f, 50f, 26f);
            GrpEdStyleButton(_grpEdJumpBtn, GrpEdBtnKind.Normal, 12);

            _grpEdMembersBtn = UIUtility.CreateButton("Members", rightGo.transform, XuaSafe("成员"));
            GrpEdPlaceTopRight((RectTransform)_grpEdMembersBtn.transform, 166f, 3f, 50f, 26f);
            GrpEdStyleButton(_grpEdMembersBtn, GrpEdBtnKind.Normal, 12);

            _grpEdColorBtn = UIUtility.CreateButton("Color", rightGo.transform, XuaSafe("配色"));
            GrpEdPlaceTopRight((RectTransform)_grpEdColorBtn.transform, 220f, 3f, 50f, 26f);
            GrpEdStyleButton(_grpEdColorBtn, GrpEdBtnKind.Normal, 12);

            _grpEdEnableToggle = UIUtility.CreateToggle("Enable", rightGo.transform, XuaSafe("启用"));
            GrpEdPlaceTopRight((RectTransform)_grpEdEnableToggle.transform, 278f, 4f, 90f, 24f);
            GrpEdStyleToggle(_grpEdEnableToggle);

            // 提示/警告已移至窗口底部状态栏(_grpEdInfoText)

            // Marker placement row
            _grpEdMkFrom = UIUtility.CreateButton("MkFrom", rightGo.transform, XuaSafe("起点"));
            GrpEdPlace((RectTransform)_grpEdMkFrom.transform, 4f, 32f, 50f, 24f);
            GrpEdStyleButton(_grpEdMkFrom, GrpEdBtnKind.Normal, 12);

            _grpEdMkTo = UIUtility.CreateButton("MkTo", rightGo.transform, XuaSafe("终点"));
            GrpEdPlace((RectTransform)_grpEdMkTo.transform, 58f, 32f, 50f, 24f);
            GrpEdStyleButton(_grpEdMkTo, GrpEdBtnKind.Normal, 12);

            _grpEdMkStat = UIUtility.CreateButton("MkStat", rightGo.transform, XuaSafe("激活"));
            GrpEdPlace((RectTransform)_grpEdMkStat.transform, 112f, 32f, 50f, 24f);
            GrpEdStyleButton(_grpEdMkStat, GrpEdBtnKind.Normal, 12);

            _grpEdMkEnd = UIUtility.CreateButton("MkEnd", rightGo.transform, XuaSafe("结束"));
            GrpEdPlace((RectTransform)_grpEdMkEnd.transform, 166f, 32f, 50f, 24f);
            GrpEdStyleButton(_grpEdMkEnd, GrpEdBtnKind.Normal, 12);

            Text mkHint = UIUtility.CreateText("MkHint", rightGo.transform, XuaSafe("在播放头处放置/移动标记 (对应 From/To/Stat/End 轨)"));
            GrpEdPlace(mkHint.rectTransform, 226f, 32f, rw - 230f, 24f);
            GrpEdStyleText(mkHint, 11, UiTextSub);
            mkHint.text = XuaSafe(mkHint.text);

            // Markers list
            var markerScroll = GrpEdMakeScroll(rightGo.transform, "MarkerScroll", 4f, 60f, rw - 8f, 52f);
            _grpEdMarkerScrollRt = (RectTransform)markerScroll.transform;
            _grpEdMarkerContent = markerScroll.content;
            _grpEdMarkerEmpty = UIUtility.CreateText("Empty", _grpEdMarkerContent, XuaSafe("该组暂无标记 — 用上方按钮在播放头处添加"));
            GrpEdStyleText(_grpEdMarkerEmpty, 12, UiTextSub, TextAnchor.MiddleCenter);
            LayoutElement mEmptyLe = _grpEdMarkerEmpty.gameObject.AddComponent<LayoutElement>();
            mEmptyLe.minHeight = 40f;
            mEmptyLe.preferredHeight = 40f;
            _grpEdMarkerEmpty.text = XuaSafe(_grpEdMarkerEmpty.text);

            // Members section
            GameObject membersGo = new GameObject("Members", typeof(RectTransform), typeof(Image));
            membersGo.transform.SetParent(rightGo.transform, false);
            RectTransform membersRt = (RectTransform)membersGo.transform;
            membersRt.anchorMin = new Vector2(0f, 1f);
            membersRt.anchorMax = new Vector2(1f, 1f);
            membersRt.pivot = new Vector2(0.5f, 1f);
            membersRt.anchoredPosition = new Vector2(0f, -170f);
            membersRt.sizeDelta = new Vector2(0f, 88f);
            _grpEdMembersPanelRt = membersRt;
            membersGo.GetComponent<Image>().color = UiPanelBg;

            _grpEdMembersHeader = UIUtility.CreateText("Header", membersGo.transform, XuaSafe("成员轨道"));
            GrpEdPlace(_grpEdMembersHeader.rectTransform, 10f, 7f, 300f, 18f);
            GrpEdStyleText(_grpEdMembersHeader, 12, UiTextSub);

            _grpEdMemberBackBtn = UIUtility.CreateButton("Back", membersGo.transform, XuaSafe("✕ 完成"));
            GrpEdPlaceTopRight((RectTransform)_grpEdMemberBackBtn.transform, 6f, 4f, 62f, 24f);
            GrpEdStyleButton(_grpEdMemberBackBtn, GrpEdBtnKind.Normal, 12);
            _grpEdMemberBackBtn.onClick.AddListener(() => { _grpEdAddMode = false; LoopGroupEditorRefresh(); });

            _grpEdMemberAddBtn = UIUtility.CreateButton("Add", membersGo.transform, XuaSafe("＋ 添加成员"));
            GrpEdPlaceTopRight((RectTransform)_grpEdMemberAddBtn.transform, 6f, 4f, 90f, 24f);
            GrpEdStyleButton(_grpEdMemberAddBtn, GrpEdBtnKind.Normal, 12);
            _grpEdMemberAddBtn.onClick.AddListener(() => { _grpEdAddMode = true; LoopGroupEditorRefresh(); });

            _grpEdSearchField = UIUtility.CreateInputField("Search", membersGo.transform, XuaSafe("搜索轨道名..."));
            GrpEdPlaceTopRight((RectTransform)_grpEdSearchField.transform, 74f, 4f, 160f, 24f);
            GrpEdStyleInput(_grpEdSearchField);
            _grpEdSearchField.onValueChanged.AddListener(s => { _grpEdSearch = s; LoopGroupEditorRefresh(); });

            var memberScroll = GrpEdMakeScroll(membersGo.transform, "MemberScroll", 4f, 32f, rw - 8f, 52f);
            _grpEdMemberScrollRt = (RectTransform)memberScroll.transform;
            _grpEdMemberContent = memberScroll.content;
            _grpEdMemberEmpty = UIUtility.CreateText("Empty", _grpEdMemberContent, XuaSafe("无成员"));
            GrpEdStyleText(_grpEdMemberEmpty, 12, UiTextSub, TextAnchor.MiddleCenter);
            LayoutElement memEmptyLe = _grpEdMemberEmpty.gameObject.AddComponent<LayoutElement>();
            memEmptyLe.minHeight = 40f;
            memEmptyLe.preferredHeight = 40f;

            // Shared rename field (hidden until used)
            _grpEdRenameField = UIUtility.CreateInputField("Rename", rightGo.transform, XuaSafe("组名"));
            GrpEdPlace((RectTransform)_grpEdRenameField.transform, 30f, 2f, 160f, 28f);
            GrpEdStyleInput(_grpEdRenameField);
            _grpEdRenameField.gameObject.SetActive(false);
            _grpEdRenameField.onEndEdit.AddListener(s =>
            {
                _grpEdRenameField.gameObject.SetActive(false);
                LoopGroupDefinition g = GetLoopGroup(_grpEdSelectedId);
                if (g == null)
                    return;
                RenameLoopGroup(g, s);
                LoopGroupEditorRefresh();
            });

            // Wire header actions (resolved at click time)
            _grpEdNameBtn.onClick.AddListener(StartGrpEdRename);
            _grpEdEnableToggle.onValueChanged.AddListener(v =>
            {
                if (_grpEdSuppressEnableEvent)
                    return;
                LoopGroupDefinition g = GetLoopGroup(_grpEdSelectedId);
                if (g == null)
                    return;
                g.enabled = v;
                GrpEdUpdateToggleVisual(_grpEdEnableToggle);
                LoopGroupEditorRefresh();
            });
            _grpEdColorBtn.onClick.AddListener(() => CycleGrpEdColor(GetLoopGroup(_grpEdSelectedId)));
            _grpEdMembersBtn.onClick.AddListener(() =>
            {
                LoopGroupDefinition g = GetLoopGroup(_grpEdSelectedId);
                if (g == null)
                    return;
                SelectInterpolable(GetGroupMembers(g.id).ToArray());
                ShowToast("已选中组成员轨: " + g.name);
            });
            _grpEdJumpBtn.onClick.AddListener(() =>
            {
                LoopGroupDefinition g = GetLoopGroup(_grpEdSelectedId);
                if (g == null)
                    return;
                List<LoopMarkerRef> markers = CollectGroupMarkers(g.id);
                LoopMarkerRef from = markers.FirstOrDefault(m => m.kind == "from");
                if (from == null)
                    from = markers.FirstOrDefault(m => m.kind == "stat");
                if (from != null)
                {
                    SeekPlaybackTimeCentered(from.time);
                    ShowToast("跳转到 " + g.name + " @" + from.time.ToString("0.###") + "s");
                }
                else
                    ShowToast("该组还没有可跳转的标记");
            });
            _grpEdBakeBtn.onClick.AddListener(() =>
            {
                LoopGroupDefinition g = GetLoopGroup(_grpEdSelectedId);
                if (g == null)
                    return;
                BakeLoopTag(GroupAlias(g));
            });
            _grpEdDeleteBtn.onClick.AddListener(() =>
            {
                LoopGroupDefinition g = GetLoopGroup(_grpEdSelectedId);
                if (g == null)
                    return;
                UIUtility.DisplayConfirmationDialog(result =>
                {
                    if (result == false)
                        return;
                    DeleteLoopGroup(g);
                    LoopGroupEditorRefresh();
                }, "删除循环组 \"" + g.name + "\"? (成员与标记同步移除)");
            });
            _grpEdMkFrom.onClick.AddListener(() => GrpEdPlaceMarker("from"));
            _grpEdMkTo.onClick.AddListener(() => GrpEdPlaceMarker("to"));
            _grpEdMkStat.onClick.AddListener(() => GrpEdPlaceMarker("stat"));
            _grpEdMkEnd.onClick.AddListener(() => GrpEdPlaceMarker("end"));

            GrpEdMarkNoTranslate(rt);
        }

        private void SelectGrpEdGroup(int gid)
        {
            if (_grpEdSelectedId == gid)
                return;
            _grpEdSelectedId = gid;
            _grpEdAddMode = false;
            LoopGroupEditorRefresh();
        }

        internal void LoopGroupEditorRefresh()
        {
            if (_grpEdWindow == null || _grpEdWindow.activeSelf == false)
                return;
            LoopGroupEditorRefreshGroupList();
            LoopGroupEditorRefreshDetail();
            GrpEdMarkNoTranslate(_grpEdWindowRt);
        }

        private GrpEdGroupRow CreateGrpEdGroupRow()
        {
            var r = new GrpEdGroupRow();
            RectTransform rowRt = GrpEdMakeRow(_grpEdGroupContent, 28f);
            r.go = rowRt.gameObject;
            r.bg = rowRt.gameObject.AddComponent<Image>();
            r.bg.color = Color.clear;
            r.bg.raycastTarget = true;
            r.hover = GrpEdAddHover(rowRt.gameObject, r.bg);
            r.btn = rowRt.gameObject.AddComponent<Button>();
            r.btn.targetGraphic = r.bg;
            r.btn.transition = Selectable.Transition.None;
            GrpEdGroupRow rowCopy = r;
            r.btn.onClick.AddListener(() => SelectGrpEdGroup(rowCopy.gid));

            GameObject cgo = new GameObject("Color", typeof(RectTransform), typeof(Image));
            cgo.transform.SetParent(rowRt, false);
            r.color = cgo.GetComponent<Image>();
            GrpEdPlace(r.color.rectTransform, 8f, 7f, 14f, 14f);

            r.name = UIUtility.CreateText("Name", rowRt, "");
            GrpEdPlace(r.name.rectTransform, 30f, 4f, 132f, 20f);
            GrpEdStyleText(r.name, 13, UiTextMain);

            r.err = UIUtility.CreateText("Err", rowRt, "");
            GrpEdPlaceRowRight(r.err.rectTransform, 8f, 26f, 20f);
            GrpEdStyleText(r.err, 13, UiErrorText, TextAnchor.MiddleCenter);
            return r;
        }

        private void LoopGroupEditorRefreshGroupList()
        {
            if (_grpEdSelectedId != 0 && GetLoopGroup(_grpEdSelectedId) == null)
                _grpEdSelectedId = _loopGroups.Count > 0 ? _loopGroups[0].id : 0;
            if (_grpEdSelectedId == 0 && _loopGroups.Count > 0)
                _grpEdSelectedId = _loopGroups[0].id;

            bool hasGroups = _loopGroups.Count > 0;
            _grpEdGroupEmpty.gameObject.SetActive(hasGroups == false);

            int i = 0;
            foreach (LoopGroupDefinition g in _loopGroups.OrderBy(x => x.id))
            {
                GrpEdGroupRow r;
                if (i < _grpEdGroupRows.Count)
                    r = _grpEdGroupRows[i];
                else
                {
                    r = CreateGrpEdGroupRow();
                    _grpEdGroupRows.Add(r);
                }
                r.go.SetActive(true);
                r.gid = g.id;
                r.color.color = GetLoopGroupColor(g);
                r.name.text = XuaSafe(g.name + (g.enabled ? "" : " (停用)"));
                List<string> errs;
                List<string> warns;
                DiagnoseQuick(g, out errs, out warns);
                r.err.text = XuaSafe(errs.Count > 0 ? "!" : "");
                r.hover.SetNormal(g.id == _grpEdSelectedId ? UiRowSel : Color.clear);
                i++;
            }
            for (; i < _grpEdGroupRows.Count; i++)
                _grpEdGroupRows[i].go.SetActive(false);
        }

        private void DiagnoseQuick(LoopGroupDefinition g, out List<string> errors, out List<string> warnings)
        {
            errors = new List<string>();
            warnings = new List<string>();
            try
            {
                DiagnoseLoopGroup(g, errors, warnings);
            }
            catch (Exception e)
            {
                errors.Add("诊断异常: " + e.Message);
            }
        }

        private GrpEdMarkerRow CreateGrpEdMarkerRow()
        {
            var r = new GrpEdMarkerRow();
            RectTransform rowRt = GrpEdMakeRow(_grpEdMarkerContent, 28f);
            r.go = rowRt.gameObject;
            Image bg = rowRt.gameObject.AddComponent<Image>();
            bg.color = Color.clear;
            GrpEdAddHover(rowRt.gameObject, bg);

            GameObject cgo = new GameObject("Color", typeof(RectTransform), typeof(Image));
            cgo.transform.SetParent(rowRt, false);
            r.color = cgo.GetComponent<Image>();
            GrpEdPlace(r.color.rectTransform, 8f, 9f, 10f, 10f);

            r.kind = UIUtility.CreateText("Kind", rowRt, "");
            GrpEdPlace(r.kind.rectTransform, 24f, 4f, 46f, 20f);
            GrpEdStyleText(r.kind, 13, UiTextMain);

            r.time = UIUtility.CreateText("Time", rowRt, "");
            GrpEdPlace(r.time.rectTransform, 72f, 4f, 78f, 20f);
            GrpEdStyleText(r.time, 13, UiTextSub);

            // 仅「激活(Start)」标记行显示: 烘焙该激活区 / 清除该激活区的烘焙帧
            r.bakeBtn = UIUtility.CreateButton("BakeWin", rowRt, XuaSafe("烘焙"));
            GrpEdPlace((RectTransform)r.bakeBtn.transform, 156f, 3f, 50f, 22f);
            GrpEdStyleButton(r.bakeBtn, GrpEdBtnKind.Warn, 12);

            r.clearBtn = UIUtility.CreateButton("ClearBaked", rowRt, XuaSafe("清除烘焙"));
            GrpEdPlace((RectTransform)r.clearBtn.transform, 210f, 3f, 62f, 22f);
            GrpEdStyleButton(r.clearBtn, GrpEdBtnKind.Warn, 12);

            r.del = UIUtility.CreateButton("Del", rowRt, XuaSafe("删除"));
            GrpEdPlaceRowRight((RectTransform)r.del.transform, 4f, 46f, 22f);
            GrpEdStyleButton(r.del, GrpEdBtnKind.Danger, 12);

            r.select = UIUtility.CreateButton("Select", rowRt, XuaSafe("选中"));
            GrpEdPlaceRowRight((RectTransform)r.select.transform, 54f, 46f, 22f);
            GrpEdStyleButton(r.select, GrpEdBtnKind.Normal, 12);

            r.jump = UIUtility.CreateButton("Jump", rowRt, XuaSafe("跳转"));
            GrpEdPlaceRowRight((RectTransform)r.jump.transform, 104f, 46f, 22f);
            GrpEdStyleButton(r.jump, GrpEdBtnKind.Normal, 12);
            return r;
        }

        private static readonly Dictionary<string, Color> MarkerKindColor = new Dictionary<string, Color>
        {
            { "from", new Color(0.36f, 0.76f, 0.42f, 1f) },
            { "to", new Color(0.85f, 0.65f, 0.30f, 1f) },
            { "stat", new Color(0.40f, 0.64f, 0.88f, 1f) },
            { "end", new Color(0.82f, 0.42f, 0.42f, 1f) }
        };

        private GrpEdMemberRow CreateGrpEdMemberRow()
        {
            var r = new GrpEdMemberRow();
            RectTransform rowRt = GrpEdMakeRow(_grpEdMemberContent, 28f);
            r.go = rowRt.gameObject;
            Image bg = rowRt.gameObject.AddComponent<Image>();
            bg.color = Color.clear;
            GrpEdAddHover(rowRt.gameObject, bg);

            r.bind = UIUtility.CreateToggle("Bind", rowRt, "");
            GrpEdPlace((RectTransform)r.bind.transform, 2f, 3f, 24f, 22f);
            GrpEdStyleToggle(r.bind);

            r.name = UIUtility.CreateText("Name", rowRt, "");
            r.name.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            r.name.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            r.name.rectTransform.pivot = new Vector2(0f, 0.5f);
            r.name.rectTransform.anchoredPosition = new Vector2(32f, 0f);
            r.name.rectTransform.sizeDelta = new Vector2(-(32f + 122f), 20f);
            GrpEdStyleText(r.name, 12, UiTextMain);

            r.selectBtn = UIUtility.CreateButton("Select", rowRt, XuaSafe("选中轨"));
            GrpEdPlaceRowRight((RectTransform)r.selectBtn.transform, 58f, 52f, 22f);
            GrpEdStyleButton(r.selectBtn, GrpEdBtnKind.Normal, 12);

            r.removeBtn = UIUtility.CreateButton("Remove", rowRt, XuaSafe("移除"));
            GrpEdPlaceRowRight((RectTransform)r.removeBtn.transform, 4f, 50f, 22f);
            GrpEdStyleButton(r.removeBtn, GrpEdBtnKind.Danger, 12);
            return r;
        }

        private void LoopGroupEditorRefreshDetail()
        {
            bool has = _grpEdSelectedId != 0 && GetLoopGroup(_grpEdSelectedId) != null;
            LoopGroupDefinition g = has ? GetLoopGroup(_grpEdSelectedId) : null;
            _grpEdDetailRoot.SetActive(true);
            _grpEdNameBtn.interactable = has;
            _grpEdEnableToggle.interactable = has;
            _grpEdColorBtn.interactable = has;
            _grpEdMembersBtn.interactable = has;
            _grpEdJumpBtn.interactable = has;
            _grpEdBakeBtn.interactable = has;
            _grpEdDeleteBtn.interactable = has;
            _grpEdMkFrom.interactable = has;
            _grpEdMkTo.interactable = has;
            _grpEdMkStat.interactable = has;
            _grpEdMkEnd.interactable = has;

            List<LoopMarkerRef> markers = has ? CollectGroupMarkers(g.id) : new List<LoopMarkerRef>();
            if (_grpEdMarkerScrollRt != null)
            {
                float mh = Mathf.Clamp(markers.Count * 30f + 8f, 44f, 120f);
                _grpEdMarkerBottom = 60f + mh;
                GrpEdPlace(_grpEdMarkerScrollRt, 4f, 60f, GrpEdRightW - 8f, mh);
            }
            List<string> errs = new List<string>();
            List<string> warns = new List<string>();
            if (has)
                DiagnoseQuick(g, out errs, out warns);

            if (has == false)
            {
                _grpEdNameText.text = XuaSafe("(未选择)");
                _grpEdInfoText.text = XuaSafe("左侧选择或新建一个循环组");
                _grpEdInfoText.color = UiTextSub;
                _grpEdSwatch.color = new Color(0.3f, 0.3f, 0.3f, 1f);
                _grpEdSuppressEnableEvent = true;
                _grpEdEnableToggle.isOn = false;
                _grpEdSuppressEnableEvent = false;
                GrpEdUpdateToggleVisual(_grpEdEnableToggle);
            }
            else
            {
                _grpEdNameText.text = XuaSafe(g.name + (g.enabled ? "" : "  (已停用)"));
                _grpEdSwatch.color = GetLoopGroupColor(g);
                _grpEdSuppressEnableEvent = true;
                _grpEdEnableToggle.isOn = g.enabled;
                _grpEdSuppressEnableEvent = false;
                GrpEdUpdateToggleVisual(_grpEdEnableToggle);

                var parts = new List<string>();
                if (errs.Count > 0)
                {
                    foreach (string e in errs)
                        parts.Add("✕ " + e);
                    _grpEdInfoText.color = UiErrorText;
                }
                else
                {
                    float f = markers.First(m => m.kind == "from").time;
                    float t = markers.First(m => m.kind == "to").time;
                    parts.Add("✓ 区间 " + f.ToString("0.###") + " ~ " + t.ToString("0.###") + "s | 成员 " + CountGroupMembersAll(g.id) + " 轨 | 激活 " + markers.Count(m => m.kind == "stat") + " / 结束 " + markers.Count(m => m.kind == "end"));
                    _grpEdInfoText.color = UiTextSub;
                }
                foreach (string w in warns)
                    parts.Add("! " + w);
                _grpEdInfoText.text = XuaSafe(string.Join(" · ", parts.ToArray()));
            }

            // markers
            _grpEdMarkerEmpty.gameObject.SetActive(has == false || markers.Count == 0);
            int i = 0;
            if (has)
            {
                string grpAlias = GroupAlias(g);
                foreach (LoopMarkerRef m in markers)
                {
                    GrpEdMarkerRow r;
                    if (i < _grpEdMarkerRows.Count)
                        r = _grpEdMarkerRows[i];
                    else
                    {
                        r = CreateGrpEdMarkerRow();
                        _grpEdMarkerRows.Add(r);
                    }
                    r.go.SetActive(true);
                    Color kc;
                    r.color.color = MarkerKindColor.TryGetValue(m.kind, out kc) ? kc : Color.white;
                    r.kind.text = XuaSafe(MarkerKindLabel(m.kind));
                    r.time.text = XuaSafe(m.time.ToString("0.###") + "s");

                    // 仅「激活(Start)」标记: 烘焙本激活区 / 清除本激活区的烘焙帧
                    bool isStat = m.kind == "stat";
                    r.bakeBtn.gameObject.SetActive(isStat);
                    r.clearBtn.gameObject.SetActive(isStat);
                    if (isStat)
                    {
                        float winStart = m.time;
                        float winEnd = GetStatWindowEndForBake(g, winStart);
                        int bakedCount = CountBakedKeyframes(grpAlias, winStart, winEnd);

                        r.bakeBtn.onClick.RemoveAllListeners();
                        r.bakeBtn.onClick.AddListener(() => BakeLoopTag(grpAlias, winStart));

                        r.clearBtn.onClick.RemoveAllListeners();
                        r.clearBtn.onClick.AddListener(() =>
                        {
                            UIUtility.DisplayConfirmationDialog(result =>
                            {
                                if (result == false)
                                    return;
                                int removed = DeleteBakedKeyframes(grpAlias, winStart, winEnd);
                                ShowToast("已清除 " + removed + " 个烘焙帧");
                                LoopGroupEditorRefresh();
                            }, "删除激活区 [" + winStart.ToString("0.###") + " ~ " + winEnd.ToString("0.###") + "s] 内的 " + bakedCount + " 个烘焙帧 ?");
                        });
                        r.clearBtn.interactable = bakedCount > 0;
                    }

                    r.jump.onClick.RemoveAllListeners();
                    r.jump.onClick.AddListener(() => SeekPlaybackTimeCentered(m.time));
                    r.select.onClick.RemoveAllListeners();
                    r.select.onClick.AddListener(() => SelectKeyframes(new KeyValuePair<float, Keyframe>(m.time, m.kf)));
                    r.del.onClick.RemoveAllListeners();
                    r.del.onClick.AddListener(() =>
                    {
                        UIUtility.DisplayConfirmationDialog(result =>
                        {
                            if (result == false)
                                return;
                            DeleteLoopMarker(m);
                            LoopGroupEditorRefresh();
                        }, "删除「" + MarkerKindLabel(m.kind) + "」标记 @ " + m.time.ToString("0.###") + "s ?");
                    });
                    i++;
                }
            }
            for (; i < _grpEdMarkerRows.Count; i++)
                _grpEdMarkerRows[i].go.SetActive(false);

            RefreshGrpEdMemberSection(has ? g : null);
        }

        // 激活标记对应的烘焙区间终点 (与该 stat 配对的第一个 end > stat; 没有则到时间轴末尾)
        private float GetStatWindowEndForBake(LoopGroupDefinition g, float stat)
        {
            if (g == null)
                return _duration;
            List<KeyValuePair<float, float>> windows = GetActivationWindows(CollectGroupMarkers(g.id));
            foreach (KeyValuePair<float, float> w in windows)
            {
                if (Mathf.Abs(w.Key - stat) <= 1e-4f)
                    return w.Value >= float.MaxValue * 0.5f ? _duration : w.Value;
            }
            return _duration;
        }

        private void RefreshGrpEdMemberSection(LoopGroupDefinition g)
        {
            bool addMode = _grpEdAddMode && g != null;
            _grpEdMemberBackBtn.gameObject.SetActive(addMode);
            _grpEdSearchField.gameObject.SetActive(addMode);
            _grpEdMemberAddBtn.gameObject.SetActive(!addMode);

            List<Interpolable> list;
            if (addMode)
            {
                string q = (_grpEdSearch ?? "").Trim().ToLowerInvariant();
                list = _interpolables.Values
                    .Where(interp => interp.IsLoopConfigTrack() == false)
                    .Where(interp => q.Length == 0
                        || (string.IsNullOrEmpty(interp.alias) ? interp.name : interp.alias).ToLowerInvariant().Contains(q))
                    .OrderBy(interp => string.IsNullOrEmpty(interp.alias) ? interp.name : interp.alias)
                    .Take(400)
                    .ToList();
                _grpEdMembersHeader.text = XuaSafe("添加成员 (勾选加入, 显示 " + list.Count + " 条, 可搜索)");
            }
            else
            {
                list = _interpolables.Values
                    .Where(interp => interp.IsLoopConfigTrack() == false && interp.HasTag(GroupAlias(g)))
                    .ToList();
                _grpEdMembersHeader.text = XuaSafe("成员轨道 (" + list.Count + ")");
            }
            _grpEdMemberEmpty.gameObject.SetActive(list.Count == 0);
            _grpEdMemberEmpty.text = XuaSafe(addMode ? "没有匹配的轨道" : "无成员 — 点右上「＋ 添加成员」");

            if (_grpEdMembersPanelRt != null)
            {
                float ph = Mathf.Clamp(list.Count * 30f + 42f, 72f, 190f);
                float yTop = _grpEdMarkerBottom + 6f;
                _grpEdMembersPanelRt.anchoredPosition = new Vector2(0f, -yTop);
                _grpEdMembersPanelRt.sizeDelta = new Vector2(0f, ph);
                if (_grpEdMemberScrollRt != null)
                    GrpEdPlace(_grpEdMemberScrollRt, 4f, 32f, GrpEdRightW - 8f, ph - 36f);
                if (_grpEdWindowRt != null)
                    _grpEdWindowRt.sizeDelta = new Vector2(GrpEdWinW, Mathf.Clamp(yTop + ph + 36f + 6f + GrpEdStatusBarH + 4f, 300f, GrpEdWinH));
            }

            int i = 0;
            foreach (Interpolable interp in list)
            {
                GrpEdMemberRow r;
                if (i < _grpEdMemberRows.Count)
                    r = _grpEdMemberRows[i];
                else
                {
                    r = CreateGrpEdMemberRow();
                    _grpEdMemberRows.Add(r);
                }
                r.go.SetActive(true);
                bool member = interp.HasTag(GroupAlias(g));
                r.name.text = XuaSafe((string.IsNullOrEmpty(interp.alias) ? interp.name : interp.alias) + (interp.enabled ? "" : " (轨停用)"));

                // 勾选框只在「添加成员」模式需要; 普通成员列表直接用行尾的「移除」按钮
                r.bind.gameObject.SetActive(addMode);
                RectTransform nameRt = r.name.rectTransform;
                float nameLeft = addMode ? 32f : 8f;
                nameRt.anchoredPosition = new Vector2(nameLeft, 0f);
                nameRt.sizeDelta = new Vector2(-(nameLeft + 122f), 20f);

                r.bind.onValueChanged.RemoveAllListeners();
                r.bind.isOn = member;
                GrpEdUpdateToggleVisual(r.bind);
                Interpolable interpCopy = interp;
                GrpEdMemberRow rowCopy = r;
                LoopGroupDefinition gCopy = g;
                r.bind.onValueChanged.AddListener(v =>
                {
                    SetTrackGroup(interpCopy, gCopy, v);
                    GrpEdUpdateToggleVisual(rowCopy.bind);
                    LoopGroupEditorRefreshGroupList();
                    LoopGroupEditorRefreshDetail();
                });

                r.selectBtn.gameObject.SetActive(!addMode);
                r.selectBtn.onClick.RemoveAllListeners();
                r.selectBtn.onClick.AddListener(() => SelectInterpolable(interpCopy));

                r.removeBtn.gameObject.SetActive(!addMode);
                r.removeBtn.onClick.RemoveAllListeners();
                r.removeBtn.onClick.AddListener(() =>
                {
                    UIUtility.DisplayConfirmationDialog(result =>
                    {
                        if (result == false)
                            return;
                        SetTrackGroup(interpCopy, gCopy, false);
                        LoopGroupEditorRefresh();
                    }, "将轨道「" + (string.IsNullOrEmpty(interpCopy.alias) ? interpCopy.name : interpCopy.alias) + "」从循环组「" + gCopy.name + "」移出 ?");
                });
                i++;
            }
            for (; i < _grpEdMemberRows.Count; i++)
                _grpEdMemberRows[i].go.SetActive(false);
        }

        /// <summary>Lightweight state signature so the auto-refresh only rebuilds when data changed.</summary>
        internal string LoopGroupEditorSignature()
        {
            var sb = new StringBuilder(512);
            foreach (LoopGroupDefinition g in _loopGroups)
                sb.Append(g.id).Append(':').Append(g.name).Append(':').Append(g.enabled ? 1 : 0).Append(':').Append(g.colorHex).Append(';');
            sb.Append('|');
            foreach (Interpolable interp in _interpolables.Values)
            {
                if (interp.IsLoopConfigTrack())
                {
                    foreach (KeyValuePair<float, Keyframe> kv in interp.keyframes)
                        sb.Append(kv.Key.ToString("0.###")).Append('=').Append(kv.Value.value as string ?? "").Append(';');
                }
                else
                {
                    foreach (string t in interp.tags)
                        sb.Append(t).Append(';');
                    sb.Append(interp.enabled ? 'e' : 'd');
                    sb.Append(interp.keyframes.Count).Append('k');
                }
                sb.Append('#');
            }
            sb.Append(_grpEdSelectedId);
            return sb.ToString();
        }

        private sealed class LoopGroupEditorUpdater : MonoBehaviour
        {
            private int _lastSig;
            private bool _hasSig;

            private void Update()
            {
                if (_self == null)
                    return;
                _self.TickKfPickerVisibility();
                _self.TickWindowOutsideClicks();
                _self.TickLoopMarkerHover();
                if ((Time.frameCount % 12) != 0)
                    return;
                if (_self._grpEdWindow == null || _self._grpEdWindow.activeInHierarchy == false)
                {
                    _hasSig = false;
                    return;
                }
                GameObject sel = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
                if (sel != null && sel.GetComponentInParent<InputField>() != null)
                    return; // user is typing; do not rebuild under them
                int sig = _self.LoopGroupEditorSignature().GetHashCode();
                if (_hasSig && sig == _lastSig)
                    return;
                _lastSig = sig;
                _hasSig = true;
                _self.LoopGroupEditorRefresh();
            }
        }

        #endregion

        #region Loop Marker Hover Tooltip

        private void EnsureLoopMarkerTooltip()
        {
            if (_loopTipGo != null)
                return;
            _loopTipGo = new GameObject("LoopMarkerTip", typeof(RectTransform), typeof(Image));
            _loopTipRt = (RectTransform)_loopTipGo.transform;
            _loopTipRt.SetParent(_ui.transform, false);
            _loopTipRt.anchorMin = _loopTipRt.anchorMax = new Vector2(0.5f, 0.5f);
            _loopTipRt.pivot = new Vector2(0f, 1f);
            _loopTipRt.sizeDelta = new Vector2(380f, 24f);
            Image bg = _loopTipGo.GetComponent<Image>();
            bg.color = UiPanelBg;
            bg.raycastTarget = false;
            GrpEdAddBorder(_loopTipGo, UiControlBorder);

            _loopTipText = UIUtility.CreateText("Text", _loopTipGo.transform, "");
            RectTransform trt = _loopTipText.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(8f, 5f);
            trt.offsetMax = new Vector2(-8f, -5f);
            GrpEdStyleText(_loopTipText, 12, UiTextMain, TextAnchor.UpperLeft);
            _loopTipText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _loopTipText.verticalOverflow = VerticalWrapMode.Overflow;
            _loopTipText.lineSpacing = 1.05f;
            _loopTipGo.SetActive(false);
        }

        private void ShowLoopMarkerTooltip(string text, Vector2 screenPos)
        {
            EnsureLoopMarkerTooltip();
            if (_loopTipGo.activeSelf == false)
                _loopTipGo.SetActive(true);
            string safe = XuaSafe(text);
            if (_loopTipText.text != safe)
            {
                _loopTipText.text = safe;
                float h = Mathf.Max(24f, _loopTipText.preferredHeight + 12f);
                _loopTipRt.sizeDelta = new Vector2(380f, h);
            }
            Vector2 local;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)_ui.transform, screenPos, _ui.worldCamera, out local))
                _loopTipRt.position = _ui.transform.TransformPoint(local + new Vector2(14f, -14f));
        }

        private void HideLoopMarkerTooltip()
        {
            if (_loopTipGo != null && _loopTipGo.activeSelf)
                _loopTipGo.SetActive(false);
        }

        // 悬停在循环标记点上时: 列出该标记所属循环组内的全部标记点 (而不是只显示组名)
        private string BuildLoopMarkerTipText(Interpolable track, Keyframe kf)
        {
            if (kf == null || track == null)
                return null;
            float time = 0f;
            foreach (KeyValuePair<float, Keyframe> kv in track.keyframes)
            {
                if (kv.Value == kf)
                {
                    time = kv.Key;
                    break;
                }
            }
            string kind = MarkerKindOf(track.id);
            var sb = new StringBuilder();
            sb.Append(kind != null ? MarkerKindLabel(kind) : "标记").Append(" @ ").Append(time.ToString("0.###")).Append("s");
            List<LoopGroupDefinition> groups = ResolveMarkerGroups(kf.value);
            if (groups.Count == 0)
            {
                sb.Append('\n').Append("未加入循环组");
                return sb.ToString();
            }
            string[] order = { "from", "to", "stat", "end" };
            foreach (LoopGroupDefinition g in groups)
            {
                List<LoopMarkerRef> ms = CollectGroupMarkers(g.id);
                ms.Sort((a, b) =>
                {
                    int ia = Array.IndexOf(order, a.kind);
                    if (ia < 0) ia = 99;
                    int ib = Array.IndexOf(order, b.kind);
                    if (ib < 0) ib = 99;
                    if (ia != ib)
                        return ia.CompareTo(ib);
                    return a.time.CompareTo(b.time);
                });
                var items = new List<string>();
                foreach (LoopMarkerRef m in ms)
                    items.Add(MarkerKindLabel(m.kind) + " " + m.time.ToString("0.###") + "s");
                sb.Append('\n');
                if (groups.Count > 1)
                    sb.Append(g.name).Append(": ");
                sb.Append(items.Count > 0 ? string.Join(" · ", items.ToArray()) : "(无标记)");
            }
            return sb.ToString();
        }

        private void TickLoopMarkerHover()
        {
            if (_ui == null || _ui.gameObject.activeInHierarchy == false)
            {
                HideLoopMarkerTooltip();
                return;
            }
            if (_displayedKeyframes == null || _displayedKeyframes.Count == 0)
            {
                HideLoopMarkerTooltip();
                return;
            }
            bool mouseDown = Input.GetMouseButton(0) || Input.GetMouseButton(1);
            Vector2 mouse = Input.mousePosition;
            Camera cam = _ui.worldCamera;
            for (int i = 0; i < _displayedKeyframes.Count; i++)
            {
                KeyframeDisplay d = _displayedKeyframes[i];
                if (d == null || d.gameObject == null || d.gameObject.activeInHierarchy == false || d.keyframe == null)
                    continue;
                Interpolable parent = d.keyframe.parent;
                if (parent == null || parent.IsLoopConfigTrack() == false)
                    continue;
                RectTransform drt = d.gameObject.transform as RectTransform;
                if (drt == null)
                    continue;
                if (RectTransformUtility.RectangleContainsScreenPoint(drt, mouse, cam) == false)
                    continue;
                if (mouseDown)
                    break;
                string tip = BuildLoopMarkerTipText(parent, d.keyframe);
                if (string.IsNullOrEmpty(tip))
                    continue;
                ShowLoopMarkerTooltip(tip, mouse);
                return;
            }
            HideLoopMarkerTooltip();
        }

        #endregion

        #region Curve Random Jitter

        private GameObject _jitterWin;
        private InputField _jitterAmpField;
        private InputField _jitterCountField;
        private Toggle _jitterSteppedToggle;
        private float _jitterAmpPct = 12f;
        private int _jitterCount = 16;
        private bool _jitterStepped;

        private void ToggleCurveJitterPanel()
        {
            if (_jitterWin == null)
                BuildCurveJitterPanel();
            bool show = _jitterWin.activeSelf == false;
            _jitterWin.SetActive(show);
            if (show)
                _jitterWin.transform.SetAsLastSibling();
        }

        private void BuildCurveJitterPanel()
        {
            GameObject windowGo = new GameObject("Curve Jitter Window(XUAIGNORETREE)", typeof(RectTransform), typeof(Image));
            _jitterWin = windowGo;
            RectTransform rt = (RectTransform)windowGo.transform;
            rt.SetParent(_ui.transform, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(300f, 146f);
            rt.anchoredPosition = new Vector2(300f, 120f);
            Image bg = windowGo.GetComponent<Image>();
            bg.color = UiWindowBg;
            bg.raycastTarget = true;
            GrpEdAddBorder(windowGo, UiBorder);

            // top bar
            GameObject topGo = new GameObject("Top", typeof(RectTransform), typeof(Image));
            topGo.transform.SetParent(rt, false);
            RectTransform topRt = (RectTransform)topGo.transform;
            topRt.anchorMin = new Vector2(0f, 1f);
            topRt.anchorMax = new Vector2(1f, 1f);
            topRt.pivot = new Vector2(0.5f, 1f);
            topRt.anchoredPosition = Vector2.zero;
            topRt.sizeDelta = new Vector2(0f, 28f);
            topGo.GetComponent<Image>().color = UiBarBg;

            Text title = UIUtility.CreateText("Title", topGo.transform, XuaSafe("随机抖动"));
            GrpEdPlace(title.rectTransform, 10f, 3f, 200f, 22f);
            GrpEdStyleText(title, 13, UiTextMain);

            Button closeBtn = UIUtility.CreateButton("Close", topGo.transform, XuaSafe("关闭"));
            GrpEdPlaceTopRight((RectTransform)closeBtn.transform, 6f, 3f, 48f, 22f);
            GrpEdStyleButton(closeBtn, GrpEdBtnKind.Normal, 12);
            closeBtn.onClick.AddListener(() => { if (_jitterWin != null) _jitterWin.SetActive(false); });

            UIUtility.MakeObjectDraggable(topRt, rt, (RectTransform)_ui.transform);

            Text ampLbl = UIUtility.CreateText("AmpLabel", rt, XuaSafe("幅度 %"));
            GrpEdPlace(ampLbl.rectTransform, 12f, 42f, 60f, 22f);
            GrpEdStyleText(ampLbl, 12, UiTextSub);

            _jitterAmpField = UIUtility.CreateInputField("AmpField", rt, "12");
            GrpEdPlace((RectTransform)_jitterAmpField.transform, 76f, 40f, 56f, 24f);
            _jitterAmpField.text = _jitterAmpPct.ToString("0.#");

            Text cntLbl = UIUtility.CreateText("CntLabel", rt, XuaSafe("点数"));
            GrpEdPlace(cntLbl.rectTransform, 148f, 42f, 40f, 22f);
            GrpEdStyleText(cntLbl, 12, UiTextSub);

            _jitterCountField = UIUtility.CreateInputField("CountField", rt, "16");
            GrpEdPlace((RectTransform)_jitterCountField.transform, 190f, 40f, 56f, 24f);
            _jitterCountField.text = _jitterCount.ToString();

            _jitterSteppedToggle = UIUtility.CreateToggle("Stepped", rt, XuaSafe("阶梯(抽搐)"));
            GrpEdPlace((RectTransform)_jitterSteppedToggle.transform, 10f, 74f, 124f, 24f);
            GrpEdStyleToggle(_jitterSteppedToggle);
            _jitterSteppedToggle.isOn = _jitterStepped;

            Text hint = UIUtility.CreateText("Hint", rt, XuaSafe("关=平滑(颤抖) 开=阶梯(抽搐)"));
            GrpEdPlace(hint.rectTransform, 138f, 76f, 158f, 20f);
            GrpEdStyleText(hint, 11, UiTextSub);

            Button applyBtn = UIUtility.CreateButton("Apply", rt, XuaSafe("随机应用"));
            GrpEdPlace((RectTransform)applyBtn.transform, 12f, 108f, 140f, 28f);
            GrpEdStyleButton(applyBtn, GrpEdBtnKind.Primary, 13);
            applyBtn.onClick.AddListener(ApplyCurveJitterFromPanel);

            Button close2 = UIUtility.CreateButton("Close2", rt, XuaSafe("关闭"));
            GrpEdPlace((RectTransform)close2.transform, 170f, 108f, 80f, 28f);
            GrpEdStyleButton(close2, GrpEdBtnKind.Normal, 12);
            close2.onClick.AddListener(() => { if (_jitterWin != null) _jitterWin.SetActive(false); });

            GrpEdMarkNoTranslate(rt);
            windowGo.SetActive(false);
        }

        private void ApplyCurveJitterFromPanel()
        {
            if (_selectedKeyframes.Count == 0)
            {
                ShowToast("请先选中至少 1 个关键帧");
                return;
            }
            float pct;
            if (float.TryParse((_jitterAmpField.text ?? "").Trim(), out pct) == false)
                pct = _jitterAmpPct;
            int cnt;
            if (int.TryParse((_jitterCountField.text ?? "").Trim(), out cnt) == false)
                cnt = _jitterCount;
            _jitterAmpPct = Mathf.Clamp(pct, 1f, 60f);
            _jitterCount = Mathf.Clamp(cnt, 4, 60);
            _jitterStepped = _jitterSteppedToggle != null && _jitterSteppedToggle.isOn;
            _jitterAmpField.text = _jitterAmpPct.ToString("0.#");
            _jitterCountField.text = _jitterCount.ToString();
            ApplyCurveJitter(_jitterAmpPct / 100f, _jitterCount, _jitterStepped);
            ShowToast("已应用随机抖动: 幅度 " + _jitterAmpPct.ToString("0.#") + "% , 点数 " + _jitterCount + (_jitterStepped ? " , 阶梯" : " , 平滑"));
        }

        // 给当前选中关键帧的过渡曲线添加随机抖动: 保留当前曲线整体形状, 在其上叠加随机噪声控制点
        private void ApplyCurveJitter(float amplitude, int points, bool stepped)
        {
            if (_selectedKeyframes.Count == 0)
                return;
            float amp = Mathf.Clamp(amplitude, 0.005f, 0.9f);
            int count = Mathf.Clamp(points, 4, 60);
            AnimationCurve baseCurve = _selectedKeyframes[0].Value.curve;
            float v0 = Mathf.Clamp01(baseCurve.Evaluate(0f));
            float v1 = Mathf.Clamp01(baseCurve.Evaluate(1f));

            var keys = new List<UnityEngine.Keyframe>();
            keys.Add(new UnityEngine.Keyframe(0f, v0, 0f, 0f));
            float step = 1f / (count + 1);
            for (int i = 1; i <= count; i++)
            {
                float t = i * step;
                // 轻微打散时间, 避免机械等距
                float tj = Mathf.Clamp(t + (UnityEngine.Random.value - 0.5f) * step * 0.5f, 0.001f, 0.999f);
                float baseV = baseCurve.Evaluate(tj);
                // 两端渐弱, 避免与首尾键点衔接处突变
                float env = Mathf.Min(1f, Mathf.Min(tj, 1f - tj) / 0.06f);
                float v = Mathf.Clamp01(baseV + (UnityEngine.Random.value * 2f - 1f) * amp * env);
                keys.Add(new UnityEngine.Keyframe(tj, v, 0f, 0f));
            }
            keys.Add(new UnityEngine.Keyframe(1f, v1, 0f, 0f));
            keys.Sort((a, b) => a.time.CompareTo(b.time));
            for (int i = keys.Count - 1; i > 0; i--)
            {
                if (keys[i].time - keys[i - 1].time < 0.0005f)
                    keys.RemoveAt(i);
            }

            if (stepped)
            {
                // 阶梯(抽搐): 每段保持当前值然后跳变
                for (int i = 0; i < keys.Count; i++)
                {
                    UnityEngine.Keyframe k = keys[i];
                    k.inTangent = 0f;
                    k.outTangent = i < keys.Count - 1 ? float.PositiveInfinity : 0f;
                    keys[i] = k;
                }
            }
            else
            {
                // 平滑(颤抖): 相邻差分切线
                for (int i = 0; i < keys.Count; i++)
                {
                    UnityEngine.Keyframe k = keys[i];
                    float slope = 0f;
                    if (i > 0 && i < keys.Count - 1)
                    {
                        float dt = keys[i + 1].time - keys[i - 1].time;
                        if (dt > 1e-5f)
                            slope = (keys[i + 1].value - keys[i - 1].value) / dt;
                    }
                    k.inTangent = slope;
                    k.outTangent = slope;
                    keys[i] = k;
                }
            }

            _selectedKeyframeCurvePointIndex = -1;
            _selectedKeyframes[0].Value.curve = new AnimationCurve(keys.ToArray());
            SaveKeyframeCurve();
            UpdateCurve();
        }

        #endregion

        #region Standalone Keyframe Group Picker

        private GameObject _kfPickerWindow;
        private RectTransform _kfPickerRt;
        private RectTransform _kfPickerScrollRt;
        private RectTransform _kfPickerContent;
        private Text _kfPickerInfo;
        private Text _kfPickerBlockText;
        private Button _kfPickerApply;
        private Button _kfPickerClear;
        private readonly List<Toggle> _kfPickerToggles = new List<Toggle>();
        private readonly Dictionary<int, bool> _pendingKfGroups = new Dictionary<int, bool>();
        private string _pendingKfSeedKey;
        private bool _kfGroupsApplyBlocked;
        private string _kfGroupsBlockMsg;
        private int _kfPickerOpenFrame = -1;
        private int _kfWindowOpenFrame = -1;

        private void EnsureKfPickerWindow()
        {
            if (_kfPickerWindow != null)
                return;
            GameObject windowGo = new GameObject("Loop Group Picker(XUAIGNORETREE)", typeof(RectTransform), typeof(Image));
            _kfPickerWindow = windowGo;
            RectTransform rt = (RectTransform)windowGo.transform;
            rt.SetParent(_ui.transform, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(336f, 140f);
            Image bg = windowGo.GetComponent<Image>();
            bg.color = UiWindowBg;
            bg.raycastTarget = true;
            GrpEdAddBorder(windowGo, UiBorder);
            _kfPickerRt = rt;
            rt.anchoredPosition = new Vector2(330f, -10f);

            // top bar
            GameObject topGo = new GameObject("Top", typeof(RectTransform), typeof(Image));
            topGo.transform.SetParent(rt, false);
            RectTransform topRt = (RectTransform)topGo.transform;
            topRt.anchorMin = new Vector2(0f, 1f);
            topRt.anchorMax = new Vector2(1f, 1f);
            topRt.pivot = new Vector2(0.5f, 1f);
            topRt.anchoredPosition = Vector2.zero;
            topRt.sizeDelta = new Vector2(0f, 30f);
            topGo.GetComponent<Image>().color = UiBarBg;

            Text title = UIUtility.CreateText("Title", topGo.transform, XuaSafe("标记分组"));
            GrpEdPlace(title.rectTransform, 10f, 3f, 220f, 24f);
            GrpEdStyleText(title, 14, UiTextMain);
            title.fontStyle = FontStyle.Bold;
            title.text = XuaSafe(title.text);

            Button closeBtn = UIUtility.CreateButton("Close", topGo.transform, XuaSafe("关闭"));
            GrpEdPlaceTopRight((RectTransform)closeBtn.transform, 6f, 3f, 50f, 24f);
            GrpEdStyleButton(closeBtn, GrpEdBtnKind.Normal, 12);
            closeBtn.onClick.AddListener(() => { if (_kfPickerWindow != null) _kfPickerWindow.SetActive(false); });

            UIUtility.MakeObjectDraggable(topRt, rt, (RectTransform)_ui.transform);

            // info line
            _kfPickerInfo = UIUtility.CreateText("Info", rt, "");
            GrpEdPlace(_kfPickerInfo.rectTransform, 10f, 34f, 316f, 18f);
            GrpEdStyleText(_kfPickerInfo, 12, UiTextSub);

            // group list
            var scroll = GrpEdMakeScroll(rt, "GroupScroll", 6f, 54f, 324f, 40f);
            _kfPickerScrollRt = (RectTransform)scroll.transform;
            _kfPickerContent = scroll.content;

            // status / conflict line
            _kfPickerBlockText = UIUtility.CreateText("Block", rt, "");
            GrpEdPlace(_kfPickerBlockText.rectTransform, 10f, 96f, 316f, 30f);
            GrpEdStyleText(_kfPickerBlockText, 12, UiTextSub, TextAnchor.UpperLeft);
            _kfPickerBlockText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _kfPickerBlockText.lineSpacing = 1.05f;

            // buttons
            _kfPickerApply = UIUtility.CreateButton("Apply", rt, XuaSafe("应用组"));
            GrpEdPlace((RectTransform)_kfPickerApply.transform, 10f, 116f, 208f, 28f);
            GrpEdStyleButton(_kfPickerApply, GrpEdBtnKind.Primary, 14);
            _kfPickerApply.onClick.AddListener(ApplyKeyframeGroups);

            _kfPickerClear = UIUtility.CreateButton("Clear", rt, XuaSafe("清空"));
            GrpEdPlace((RectTransform)_kfPickerClear.transform, 226f, 116f, 100f, 28f);
            GrpEdStyleButton(_kfPickerClear, GrpEdBtnKind.Normal, 13);
            _kfPickerClear.onClick.AddListener(ClearKeyframeGroupSelection);

            LayoutKfPicker(0);
            GrpEdMarkNoTranslate(rt);
        }

        // 按循环组数量紧贴内容重新排版/缩放「标记分组」窗口
        private void LayoutKfPicker(int groupCount)
        {
            if (_kfPickerRt == null)
                return;
            float listH = Mathf.Clamp(groupCount * 30f + 6f, 34f, 240f);
            float y = 54f;
            if (_kfPickerScrollRt != null)
                GrpEdPlace(_kfPickerScrollRt, 6f, y, 324f, listH);
            y += listH + 4f;
            if (_kfPickerBlockText != null)
                GrpEdPlace(_kfPickerBlockText.rectTransform, 10f, y, 316f, 30f);
            y += 34f;
            if (_kfPickerApply != null)
                GrpEdPlace((RectTransform)_kfPickerApply.transform, 10f, y, 208f, 28f);
            if (_kfPickerClear != null)
                GrpEdPlace((RectTransform)_kfPickerClear.transform, 226f, y, 100f, 28f);
            _kfPickerRt.sizeDelta = new Vector2(336f, y + 28f + 8f);
        }

        private void TickKfPickerVisibility()
        {
            if (_kfPickerWindow == null || _kfPickerWindow.activeSelf == false)
                return;
            bool allCfg = _selectedKeyframes.Count > 0 && _selectedKeyframes.All(k => k.Value.parent.IsLoopConfigTrack());
            if (allCfg == false)
                _kfPickerWindow.SetActive(false);
        }

        /// <summary>Called from UpdateKeyframeValueText whenever the keyframe selection changes.</summary>
        private void RebuildKeyframeTagSelectUI()
        {
            bool allLoopCfg = _selectedKeyframes.Count > 0 && _selectedKeyframes.All(k => k.Value.parent.IsLoopConfigTrack());
            if (allLoopCfg == false)
            {
                if (_kfPickerWindow != null && _kfPickerWindow.activeSelf)
                    _kfPickerWindow.SetActive(false);
                return;
            }
            EnsureKfPickerWindow();
            if (_kfPickerWindow.activeSelf == false)
            {
                _kfPickerWindow.SetActive(true);
                _kfPickerOpenFrame = Time.frameCount;
            }
            RefreshKfPicker();
        }

        private static bool GrpEdPointerInWindow(RectTransform rt)
        {
            if (rt == null)
                return false;
            Canvas canvas = rt.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            return RectTransformUtility.RectangleContainsScreenPoint(rt, Input.mousePosition, cam);
        }

        // 点击 Timeline 主窗口区域(而非其它插件窗口)时, 自动关闭 Timeline 原生帧弹窗(Keyframe Window);
        // 点击 ShalltyUtils 等其它插件的 UI 或场景空白处时不关闭
        private bool PointerOverOtherPluginUI()
        {
            if (EventSystem.current == null)
                return false;
            PointerEventData ped = new PointerEventData(EventSystem.current);
            ped.position = Input.mousePosition;
            var results = new List<RaycastResult>();
            EventSystem.current.RaycastAll(ped, results);
            for (int i = 0; i < results.Count; i++)
            {
                GameObject go = results[i].gameObject;
                if (go == null)
                    continue;
                if (go.transform.IsChildOf(_ui.transform) == false)
                    return true; // 命中了别的插件/系统的 uGUI
            }
            return false;
        }

        // E 键: 切换帧详情面板 (Keyframe Window) 的显示状态
        private void ToggleKeyframeWindowHotkey()
        {
            if (_keyframeWindow == null)
                return;
            if (_keyframeWindow.activeInHierarchy)
            {
                CloseKeyframeWindow();
                return;
            }
            if (_selectedKeyframes.Count == 0)
            {
                ShowToast("先选中一个关键帧再按 E 显示详情面板");
                return;
            }
            OpenKeyframeWindow();
            UpdateKeyframeWindow(false);
        }

        // 点击窗口外部即关闭「标记分组」弹窗; Timeline 原生帧弹窗仅在点击 Timeline 主窗口内且未点到其它插件 UI 时关闭
        private void TickWindowOutsideClicks()
        {
            bool down = Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1);
            if (down == false)
                return;
            bool inPicker = _kfPickerWindow != null && _kfPickerWindow.activeInHierarchy && GrpEdPointerInWindow(_kfPickerRt);
            if (inPicker == false && _kfPickerWindow != null && _kfPickerWindow.activeInHierarchy && Time.frameCount > _kfPickerOpenFrame)
                _kfPickerWindow.SetActive(false);
            if (_keyframeWindow != null && _keyframeWindow.activeInHierarchy && Time.frameCount > _kfWindowOpenFrame)
            {
                if (inPicker)
                    return;
                if (GrpEdPointerInWindow((RectTransform)_keyframeWindow.transform))
                    return;
                if (GrpEdPointerInWindow(_timelineWindow) == false)
                    return; // 点击不在 Timeline 主窗口内 (其它插件窗口 / 场景) → 不关闭
                if (PointerOverOtherPluginUI())
                    return; // 命中了别的插件的 UI (如 ShalltyUtils) → 不关闭
                CloseKeyframeWindow();
            }
        }

        private void RefreshKfPicker()
        {
            if (_kfPickerWindow == null || _kfPickerWindow.activeSelf == false)
                return;
            List<LoopGroupDefinition> groups = _loopGroups.OrderBy(g => g.id).ToList();

            string seedKey = string.Join(",", _selectedKeyframes.Select(k => k.Key.ToString("0.###") + "@" + k.Value.parent.GetHashCode()).ToArray());
            if (_pendingKfSeedKey != seedKey)
            {
                _pendingKfSeedKey = seedKey;
                _pendingKfGroups.Clear();
                if (_selectedKeyframes.Count > 0)
                {
                    foreach (LoopGroupDefinition g in ResolveMarkerGroups(_selectedKeyframes[0].Value.value))
                        _pendingKfGroups[g.id] = true;
                }
            }

            // info line: kinds and times
            var kindCounts = new Dictionary<string, int>();
            foreach (KeyValuePair<float, Keyframe> kf in _selectedKeyframes)
            {
                string kind = MarkerKindOf(kf.Value.parent.id) ?? "?";
                int c;
                kindCounts.TryGetValue(kind, out c);
                kindCounts[kind] = c + 1;
            }
            var parts = new List<string>();
            foreach (KeyValuePair<string, int> kv in kindCounts)
                parts.Add(MarkerKindLabel(kv.Key) + " ×" + kv.Value);
            string times = string.Join(", ", _selectedKeyframes.Select(k => k.Key.ToString("0.###")).Take(4).ToArray());
            if (_selectedKeyframes.Count > 4)
                times += "…";
            _kfPickerInfo.text = XuaSafe("已选 " + _selectedKeyframes.Count + " 个标记: " + string.Join(" ", parts.ToArray()) + " @ " + times + "s");

            if (groups.Count == 0)
            {
                LayoutKfPicker(0);
                _kfPickerInfo.text = XuaSafe("还没有循环组 — 先在 Timeline 顶部「循环组」窗口新建");
                for (int i = 0; i < _kfPickerToggles.Count; i++)
                    _kfPickerToggles[i].gameObject.SetActive(false);
                _kfGroupsApplyBlocked = true;
                _kfGroupsBlockMsg = null;
                _kfPickerApply.interactable = false;
                _kfPickerBlockText.text = XuaSafe("");
                return;
            }

            LayoutKfPicker(groups.Count);

            while (_kfPickerToggles.Count < groups.Count)
            {
                Toggle t = UIUtility.CreateToggle("GrpToggle" + _kfPickerToggles.Count, _kfPickerContent, "");
                RectTransform trt = (RectTransform)t.transform;
                trt.anchorMin = new Vector2(0f, 1f);
                trt.anchorMax = new Vector2(1f, 1f);
                trt.pivot = new Vector2(0.5f, 1f);
                trt.sizeDelta = new Vector2(0f, 28f);
                LayoutElement le = t.gameObject.AddComponent<LayoutElement>();
                le.minHeight = 28f;
                le.preferredHeight = 28f;
                le.flexibleWidth = 1f;
                GrpEdStyleToggle(t);
                GrpEdAddToggleHover(t);
                _kfPickerToggles.Add(t);
            }

            for (int i = 0; i < _kfPickerToggles.Count; i++)
            {
                Toggle t = _kfPickerToggles[i];
                if (i >= groups.Count)
                {
                    t.gameObject.SetActive(false);
                    continue;
                }
                t.gameObject.SetActive(true);
                LoopGroupDefinition g = groups[i];
                bool pending;
                _pendingKfGroups.TryGetValue(g.id, out pending);

                Text label = t.GetComponentInChildren<Text>(true);
                if (label != null)
                {
                    label.text = XuaSafe(g.name);
                    label.color = g.enabled ? UiTextMain : UiTextSub;
                }
                Image check = t.graphic as Image;
                if (check != null)
                    check.color = GrpEdBrighten(GetLoopGroupColor(g));

                t.onValueChanged.RemoveAllListeners();
                t.isOn = pending;
                GrpEdUpdateToggleVisual(t);
                Toggle toggleCopy = t;
                LoopGroupDefinition gCopy = g;
                t.onValueChanged.AddListener(v =>
                {
                    _pendingKfGroups[gCopy.id] = v;
                    GrpEdUpdateToggleVisual(toggleCopy);
                    EvaluateKfPicker();
                });
            }

            _kfPickerApply.interactable = true;
            EvaluateKfPicker();
            GrpEdMarkNoTranslate(_kfPickerRt);
        }

        private void EvaluateKfPicker()
        {
            _kfGroupsApplyBlocked = false;
            _kfGroupsBlockMsg = null;
            if (_kfPickerApply == null)
                return;

            List<int> ids = _pendingKfGroups.Where(p => p.Value).Select(p => p.Key).ToList();
            if (ids.Count > 1)
            {
                List<LoopGroupDefinition> sel = ids.Select(GetLoopGroup).Where(g => g != null).ToList();
                for (int i = 0; i < sel.Count && _kfGroupsApplyBlocked == false; i++)
                {
                    for (int j = i + 1; j < sel.Count; j++)
                    {
                        if (GroupsConflict(sel[i], CollectGroupMarkers(sel[i].id), sel[j], CollectGroupMarkers(sel[j].id)))
                        {
                            _kfGroupsApplyBlocked = true;
                            _kfGroupsBlockMsg = "「" + sel[i].name + "」与「" + sel[j].name + "」激活区间重叠且共用成员轨 (同一轨道不能同时循环)";
                            break;
                        }
                    }
                }
            }

            _kfPickerApply.interactable = _kfGroupsApplyBlocked == false;
            if (_kfPickerBlockText != null)
            {
                if (_kfGroupsApplyBlocked)
                {
                    _kfPickerBlockText.text = XuaSafe("✕ " + _kfGroupsBlockMsg);
                    _kfPickerBlockText.color = UiErrorText;
                }
                else
                {
                    _kfPickerBlockText.text = XuaSafe("勾选归属的循环组 (可多选) → 点「应用组」");
                    _kfPickerBlockText.color = UiTextSub;
                }
            }
        }

        private void ApplyKeyframeGroups()
        {
            if (_kfGroupsApplyBlocked)
            {
                ShowToast("已阻止: " + _kfGroupsBlockMsg);
                LoopLog("Blocked marker group selection: " + _kfGroupsBlockMsg);
                return;
            }
            List<int> ids = _pendingKfGroups.Where(p => p.Value).Select(p => p.Key).OrderBy(i => i).ToList();
            string v = MarkerValueForGroupIds(ids);
            int changed = 0;
            foreach (KeyValuePair<float, Keyframe> sel in _selectedKeyframes)
            {
                if (sel.Value.parent.IsLoopConfigTrack() == false)
                    continue;
                sel.Value.value = v;
                changed++;
            }
            _pendingKfSeedKey = null; // reseed from the new values on next rebuild
            LoopLog("Marker group set to [" + (ids.Count == 0 ? "无" : DescribeMarkerValueText(v)) + "] on " + changed + " keyframe(s)");
            ShowToast("标记分组: " + (ids.Count == 0 ? "(已清空)" : DescribeMarkerValueText(v)));
            UpdateKeyframeValueText();
            UpdateGrid();
            LoopGroupEditorRefresh();
        }

        private void ClearKeyframeGroupSelection()
        {
            foreach (int k in _pendingKfGroups.Keys.ToList())
                _pendingKfGroups[k] = false;
            RefreshKfPicker();
        }

        // 跳转到指定时间, 并把时间线水平滚动到游标位于视图中央
        private void SeekPlaybackTimeCentered(float time)
        {
            if (_duration <= 0f)
                return;
            time = Mathf.Clamp(time, 0f, _duration);
            SeekPlaybackTime(time);
            if (_horizontalScrollView == null)
                return;
            float contentWidth = _baseGridWidth * _zoomLevel * _duration / 10f;
            RectTransform viewport = _horizontalScrollView.viewport;
            float viewWidth = viewport != null ? viewport.rect.width : 0f;
            float scrollRange = contentWidth - viewWidth;
            if (scrollRange <= 1f)
            {
                _horizontalScrollView.horizontalNormalizedPosition = 0f;
                return;
            }
            float cursorX = time * _baseGridWidth * _zoomLevel / 10f;
            _horizontalScrollView.horizontalNormalizedPosition = Mathf.Clamp01((cursorX - viewWidth * 0.5f) / scrollRange);
        }

        #endregion
    }
}
