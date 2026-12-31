using System.Collections.Generic;
using UILib.ContextMenu;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Timeline
{
    // Timeline / Keyframe 窗口的主题层：
    // 只负责外观（配色、边框、hover 描边、字体层级），不改动任何功能逻辑。
    // 配色与 Loop 组管理窗口（LoopGroupUI.cs）共用同一套 Ui* 常量。
    public partial class Timeline
    {
        #region 主题常量

        // 关键帧颜色（亮色，深色背景下要一眼能看到）
        private static readonly Color ThmKfNormal = new Color(1f, 0.44f, 0.42f, 1f);   // #ff706b
        private static readonly Color ThmKfSelected = new Color(1f, 0.84f, 0.36f, 1f); // #ffd65c

        // 派生色
        private static readonly Color ThmButtonHover = new Color(0.217f, 0.302f, 0.341f, 1f);   // 控件底向强调色混 12%
        private static readonly Color ThmInputHover = new Color(0.118f, 0.153f, 0.196f, 1f);
        private static readonly Color ThmHeaderBg = new Color(0.129f, 0.169f, 0.224f, 1f);     // #212b39
        private static readonly Color ThmDangerBg = new Color(0.42f, 0.235f, 0.235f, 1f);
        private static readonly Color ThmDangerHi = new Color(0.50f, 0.28f, 0.28f, 1f);
        private static readonly Color ThmDangerPr = new Color(0.34f, 0.19f, 0.19f, 1f);
        private static readonly Color ThmDangerBorder = new Color(0.56f, 0.34f, 0.34f, 1f);
        private static readonly Color ThmDangerText = new Color(1f, 0.90f, 0.90f, 1f);
        private static readonly Color ThmRowSelected = new Color(0.373f, 0.796f, 0.722f, 0.20f);
        private static readonly Color ThmGridLine = new Color(0.60f, 0.62f, 0.66f, 0.50f);   // 灰色网格线
        private static readonly Color ThmTickColor = new Color(0.82f, 0.85f, 0.90f, 0.95f);  // 时间刻度线（浅灰）
        private static readonly Color ThmGridTickColor = new Color(0.80f, 0.84f, 0.90f, 0.42f); // 轨道区里的亮色时间刻度竖线（比标尺刻度淡一些）
        private static readonly Color ThmCheckbox = new Color(0.078f, 0.102f, 0.133f, 0.85f);
        private static readonly Color ThmSeparator = new Color(0.05f, 0.07f, 0.09f, 0.8f);
        private static readonly Color ThmSelectionFill = new Color(0.373f, 0.796f, 0.722f, 0.22f);
        // 「可用插值模型」区块（还没加到时间轴的轨道/分组）：比真实轨道更暗、更灰
        private static readonly Color ThmModelHeaderBg = new Color(0.094f, 0.118f, 0.153f, 1f); // #181e27
        private static readonly Color ThmModelRowBg = new Color(0.078f, 0.102f, 0.133f, 1f);    // #141a22

        private static Sprite _thmWhiteSprite;
        private static Sprite _thmSolidSprite;

        #endregion

        #region 基础工具

        /// <summary>统一使用的白色圆角九宫格，用于替换原灰底贴图，从而可以任意上色。</summary>
        private static Sprite ThmWhiteSprite()
        {
            if (_thmWhiteSprite != null)
                return _thmWhiteSprite;
            const int size = 24;
            const float radius = 4f;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "ThmWhiteSprite";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float fx = x + 0.5f;
                    float fy = y + 0.5f;
                    float cx = Mathf.Clamp(fx, radius, size - radius);
                    float cy = Mathf.Clamp(fy, radius, size - radius);
                    float d = Mathf.Sqrt((fx - cx) * (fx - cx) + (fy - cy) * (fy - cy));
                    float a = Mathf.Clamp01(radius - d + 0.5f);
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            _thmWhiteSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(radius + 1f, radius + 1f, radius + 1f, radius + 1f));
            _thmWhiteSprite.name = "ThmWhite";
            return _thmWhiteSprite;
        }

        /// <summary>纯白实心贴图（无圆角）：细线、色条这类 1~3px 的装饰用它，避免九宫格圆角被压扁。</summary>
        private static Sprite ThmSolidSprite()
        {
            if (_thmSolidSprite != null)
                return _thmSolidSprite;
            Texture2D tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            tex.name = "ThmSolid";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Point;
            Color[] px = new Color[16];
            for (int i = 0; i < 16; i++)
                px[i] = Color.white;
            tex.SetPixels(px);
            tex.Apply();
            _thmSolidSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            _thmSolidSprite.name = "ThmSolid";
            return _thmSolidSprite;
        }

        /// <summary>把原 prefab 的灰底贴图换成白色九宫格（保留节点自身颜色由后续调用者设定）。</summary>
        private static void ThmSwapSprite(Image img)
        {
            if (img == null || img.sprite == null)
                return;
            if (img.gameObject.name == "SelectedOutline")
                return;
            string n = img.sprite.name;
            if (n == "Background" || n == "InputFieldBackground" || n == "UISprite")
            {
                img.sprite = ThmWhiteSprite();
                img.type = Image.Type.Sliced;
            }
        }

        private static void ThmDisableOutline(GameObject go)
        {
            if (go == null)
                return;
            Outline ol = go.GetComponent<Outline>();
            if (ol != null)
                ol.enabled = false;
            Shadow sh = go.GetComponent<Shadow>();
            if (sh != null)
                sh.enabled = false;
        }

        private static Text ThmText(Text t, int size, Color c, FontStyle style = FontStyle.Normal, bool bestFit = false)
        {
            if (t == null)
                return null;
            t.color = c;
            t.fontSize = size;
            t.fontStyle = style;
            t.resizeTextForBestFit = bestFit;
            return t;
        }

        private static Outline ThmEnsureBorder(GameObject go, Color border)
        {
            Outline o = go.GetComponent<Outline>();
            if (o == null)
                o = go.AddComponent<Outline>();
            o.effectColor = border;
            o.effectDistance = new Vector2(1f, -1f);
            o.useGraphicAlpha = false;
            o.enabled = true;
            return o;
        }

        private static void ThmApplyPalette(Image img)
        {
            if (img == null)
                return;
            img.sprite = ThmWhiteSprite();
            img.type = Image.Type.Sliced;
        }

        #endregion

        #region 轨道行配色（保留 interpolable.color 的自定义能力）

        // 默认（未自定义）轨道行：左侧列表与时间轴带共用同一底色，整条轨道连成一条
        private static readonly Color ThmTrackBgA = new Color(0.122f, 0.157f, 0.212f, 1f);   // #1f2836
        private static readonly Color ThmTrackBgB = new Color(0.133f, 0.173f, 0.227f, 1f);   // #222c3a
        private static readonly Color ThmRowSelFill = new Color(0.184f, 0.353f, 0.329f, 1f); // #2f5a54 选中行底

        private static bool ThmIsDefaultTrackColor(Color c)
        {
            return c.r > 0.93f && c.g > 0.93f && c.b > 0.93f;
        }

        /// <summary>把轨道色（默认白 = 未自定义）映射为深色主题下的行底 / 文字 / 网格底。</summary>
        private static void ThmTrackColors(Color c, bool odd, out Color bg, out Color text, out Color grid, bool selected = false)
        {
            Color baseBg = odd ? ThmTrackBgB : ThmTrackBgA;
            if (ThmIsDefaultTrackColor(c))
            {
                bg = baseBg;
                text = UiTextMain;
            }
            else
            {
                // 自定义色：压暗混入行底，文字提亮，保留辨认度又不刺眼
                bg = Color.Lerp(baseBg, c, 0.34f);
                text = Color.Lerp(c, Color.white, 0.62f);
            }
            bg.a = 1f;
            text.a = 1f;
            if (selected)
            {
                // 选中：整条轨道（列表头部 + 时间轴带）一起换成选中底色
                float t = ThmIsDefaultTrackColor(c) ? 1f : 0.6f;
                bg = Color.Lerp(bg, ThmRowSelFill, t);
                bg.a = 1f;
                text = Color.Lerp(text, Color.white, 0.5f);
                text.a = 1f;
            }
            // 时间轴带与列表行同色：整条轨道在左右两侧连成一条，不再一分为二
            grid = bg;
        }

        private bool ThmIsTrackSelected(InterpolableDisplay display)
        {
            return display != null && display.interpolable != null && _selectedInterpolables != null
                && _selectedInterpolables.Contains(display.interpolable.obj);
        }

        private void ThmApplyTrackColor(InterpolableDisplay display, Color c)
        {
            bool odd = (display.gameObject.transform.GetSiblingIndex() & 1) == 1;
            ThmTrackColors(c, odd, out Color bg, out Color text, out Color grid, ThmIsTrackSelected(display));
            display.background.color = bg;
            display.name.color = text;
            display.gridBackground.color = grid;
        }

        /// <summary>定位某轨道时的强调色脉冲（0 = 常态，1 = 强调色峰值）。</summary>
        private void ThmTrackFlash(InterpolableDisplay display, Color c, float t)
        {
            bool odd = (display.gameObject.transform.GetSiblingIndex() & 1) == 1;
            ThmTrackColors(c, odd, out Color bg, out Color text, out Color grid, ThmIsTrackSelected(display));
            if (t > 0f)
            {
                bg = Color.Lerp(bg, Color.Lerp(bg, UiAccent, 0.42f), t);
                grid = Color.Lerp(grid, Color.Lerp(grid, UiAccent, 0.24f), t);
                text = Color.Lerp(text, UiAccent, t);
                bg.a = 1f; grid.a = 1f; text.a = 1f;
            }
            display.background.color = bg;
            display.name.color = text;
            display.gridBackground.color = grid;
        }

        #endregion

        #region Hover 描边组件

        private static PointerEventData _thmHoverRayData;
        private static readonly List<RaycastResult> _thmHoverResults = new List<RaycastResult>();
        private static GameObject _thmHoverTop;
        private static int _thmHoverFrame = -1;

        /// <summary>当前鼠标下最上层的界面元素。每帧只做一次射线检测，所有 hover 组件共用。</summary>
        private static GameObject ThmHoverTop()
        {
            if (_thmHoverFrame == Time.frameCount)
                return _thmHoverTop;
            _thmHoverFrame = Time.frameCount;
            _thmHoverTop = null;
            EventSystem es = EventSystem.current;
            if (es == null || !es.IsPointerOverGameObject())
                return null;
            if (_thmHoverRayData == null)
                _thmHoverRayData = new PointerEventData(es);
            _thmHoverRayData.position = Input.mousePosition;
            _thmHoverResults.Clear();
            es.RaycastAll(_thmHoverRayData, _thmHoverResults);
            if (_thmHoverResults.Count > 0)
                _thmHoverTop = _thmHoverResults[0].gameObject;
            return _thmHoverTop;
        }

        private static bool ThmIsHovered(Transform t)
        {
            if (t == null)
                return false;
            GameObject top = ThmHoverTop();
            if (top == null)
                return false;
            return top == t.gameObject || top.transform.IsChildOf(t);
        }

        // 悬停时把边框描边换成强调色（不改底色）。
        // 用“鼠标下最上层元素”轮询来判断 hover：按钮挂在 ScrollRect / 嵌套窗口下时 IPointerEnter 并不总能收到。
        private sealed class ThmBorderHover : MonoBehaviour
        {
            public Outline outline;
            public Image ring;
            public Color normalBorder = new Color(0f, 0f, 0f, 0f);
            public Color hoverBorder = new Color(0.373f, 0.796f, 0.722f, 1f);
            private bool _on;

            private void Update()
            {
                if (outline == null && ring == null)
                    return;
                bool on = ThmIsHovered(transform);
                if (on != _on)
                {
                    _on = on;
                    if (outline != null)
                        outline.effectColor = on ? hoverBorder : normalBorder;
                    if (ring != null)
                        ring.enabled = on;
                }
            }

            public void Reset()
            {
                _on = false;
                if (outline != null)
                    outline.effectColor = normalBorder;
                if (ring != null)
                    ring.enabled = false;
            }
        }

        private static void ThmSetBorderHover(Outline ol, Color normal, Color hover, Image ring = null)
        {
            if (ol == null && ring == null)
                return;
            if (ol != null)
            {
                ol.enabled = true;
                ol.effectColor = normal;
            }
            GameObject host = ol != null ? ol.gameObject : ring.gameObject;
            ThmBorderHover h = host.GetComponent<ThmBorderHover>();
            if (h == null)
                h = host.AddComponent<ThmBorderHover>();
            h.outline = ol;
            h.ring = ring;
            h.normalBorder = normal;
            h.hoverBorder = hover;
            h.Reset();
        }

        // 圆角描边（内部透明）：贴在按钮内部当 hover 边框，不会被相邻控件盖掉。粗细 1px，与常规边框一致
        private static Sprite _thmRoundRing;

        private static Sprite ThmRoundRingSprite()
        {
            if (_thmRoundRing != null)
                return _thmRoundRing;
            const int size = 32;
            const float radius = 5f;
            const float thick = 1f;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "ThmRoundRing";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color[] px = new Color[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float fx = Mathf.Abs(x + 0.5f - half) - (half - 1f - radius);
                    float fy = Mathf.Abs(y + 0.5f - half) - (half - 1f - radius);
                    float outside = Mathf.Sqrt(Mathf.Max(fx, 0f) * Mathf.Max(fx, 0f) + Mathf.Max(fy, 0f) * Mathf.Max(fy, 0f));
                    float d = outside + Mathf.Min(Mathf.Max(fx, fy), 0f) - radius;
                    float a = Mathf.Clamp01(-d + 0.5f) * Mathf.Clamp01(d + thick + 0.5f);
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            _thmRoundRing = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(radius + thick + 2f, radius + thick + 2f, radius + thick + 2f, radius + thick + 2f));
            _thmRoundRing.name = "ThmRoundRing";
            return _thmRoundRing;
        }

        /// <summary>在控件内部铺一圈 2px 圆角描边（默认隐藏，hover 时由 ThmBorderHover 打开）。</summary>
        private static Image ThmAddInnerHoverRing(Transform host, Color color)
        {
            Transform old = host.Find("ThmHoverRingIn");
            Image img;
            if (old != null)
                img = old.GetComponent<Image>();
            else
            {
                GameObject go = new GameObject("ThmHoverRingIn", typeof(RectTransform));
                go.transform.SetParent(host, false);
                img = go.AddComponent<Image>();
                img.sprite = ThmRoundRingSprite();
                img.type = Image.Type.Sliced;
                img.raycastTarget = false;
                LayoutElement le = go.AddComponent<LayoutElement>();
                le.ignoreLayout = true;
            }
            RectTransform rt = (RectTransform)img.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            img.color = color;
            img.enabled = false;
            img.transform.SetAsLastSibling();
            return img;
        }

        #endregion

        #region 静态界面换肤

        private const int BtnNormal = 0;
        private const int BtnPrimary = 1;
        private const int BtnDanger = 2;

        private static void ThmStyleButton(Button b, int kind = BtnNormal, int fontSize = 13)
        {
            if (b == null)
                return;
            Image img = b.targetGraphic as Image;
            if (img == null)
                img = b.GetComponent<Image>();
            if (img == null)
                return;

            Color bg, pr, txt, border;
            if (kind == BtnPrimary)
            {
                bg = UiAccent; pr = UiAccentLo; txt = UiOnAccent; border = UiAccent;
            }
            else if (kind == BtnDanger)
            {
                bg = ThmDangerBg; pr = ThmDangerPr; txt = ThmDangerText; border = ThmDangerBorder;
            }
            else
            {
                bg = UiControlBg; pr = UiToggleOn; txt = UiTextMain; border = UiControlBorder;
            }

            ThmApplyPalette(img);
            img.color = Color.white;

            // hover 不改底色(不整体变亮)，只靠边框描边变强调色来提示
            ColorBlock cb = b.colors;
            cb.normalColor = bg;
            cb.highlightedColor = bg;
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
                lbl.color = txt;
                lbl.fontSize = fontSize;
                lbl.resizeTextForBestFit = false;
                ThmDisableOutline(lbl.gameObject);
            }

            Outline ol = ThmEnsureBorder(img.gameObject, border);
            ol.enabled = true;
            Image ring = ThmAddInnerHoverRing(img.transform, kind == BtnPrimary ? UiAccentHi : UiAccent);
            ThmSetBorderHover(ol, border, kind == BtnPrimary ? UiAccentHi : UiAccent, ring);
        }

        // 只有图标的按钮（播放/暂停/停止/上一帧/下一帧）：目标图形是图标 RawImage 本身
        private static void ThmStyleIconButton(Button b)
        {
            if (b == null)
                return;
            ColorBlock cb = b.colors;
            cb.normalColor = UiTextMain;
            cb.highlightedColor = UiAccentHi;
            cb.pressedColor = UiAccentLo;
            cb.selectedColor = UiTextMain;
            cb.disabledColor = new Color(0.35f, 0.40f, 0.46f, 0.7f);
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.10f;
            b.colors = cb;
            b.transition = Selectable.Transition.ColorTint;
            Graphic g = b.targetGraphic;
            if (g != null)
            {
                g.color = Color.white;
                ThmDisableOutline(g.gameObject);
            }
        }

        private static void ThmStyleInputField(InputField f)
        {
            if (f == null)
                return;
            GrpEdStyleInput(f);
            if (f.placeholder != null)
            {
                Text ph = f.placeholder.GetComponent<Text>();
                if (ph != null)
                    ph.color = UiTextSub;
            }
        }

        private static void ThmStyleScrollbar(Scrollbar sb)
        {
            if (sb == null)
                return;
            Image bgImg = sb.GetComponent<Image>();
            if (bgImg != null)
            {
                ThmSwapSprite(bgImg);
                bgImg.color = new Color(0.078f, 0.102f, 0.133f, 0.9f);
            }
            sb.transition = Selectable.Transition.ColorTint;
            ColorBlock cb = sb.colors;
            cb.normalColor = new Color(0.46f, 0.52f, 0.60f, 0.30f);
            cb.highlightedColor = new Color(0.62f, 0.68f, 0.75f, 0.52f);
            cb.pressedColor = new Color(0.373f, 0.796f, 0.722f, 0.80f);
            cb.selectedColor = cb.normalColor;
            cb.disabledColor = new Color(0.5f, 0.55f, 0.6f, 0.2f);
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.10f;
            sb.colors = cb;
            if (sb.targetGraphic != null)
                sb.targetGraphic.color = Color.white;
        }

        // 勾选框：Toggle 的 targetGraphic/graphic 往往都是那张对勾图（Background 是没绑定的子图）
        private sealed class ThmToggleVisual : MonoBehaviour
        {
            public Image box;
            public Color onBg = new Color(0.184f, 0.353f, 0.329f, 1f);   // 选中：深青底
            public Color offBg = new Color(0.196f, 0.235f, 0.290f, 1f);  // 常态：控件底
            private bool _last;

            public void ApplyNow()
            {
                Toggle t = GetComponent<Toggle>();
                _last = t != null && t.isOn;
                if (box != null)
                    box.color = _last ? onBg : offBg;
            }

            private void Update()
            {
                Toggle t = GetComponent<Toggle>();
                if (t == null)
                    return;
                if (t.isOn != _last)
                {
                    _last = t.isOn;
                    if (box != null)
                        box.color = _last ? onBg : offBg;
                }
            }
        }

        private static void ThmStyleCheckbox(Toggle t)
        {
            if (t == null)
                return;

            Graphic check = t.graphic;
            Image box = t.targetGraphic as Image;
            if (box == check)
                box = null;
            if (box == null)
            {
                Transform bgTf = t.transform.Find("Background");
                if (bgTf != null)
                {
                    Image bi = bgTf.GetComponent<Image>();
                    if (bi != null && bi != check)
                        box = bi;
                }
            }

            if (check != null)
            {
                check.color = UiAccent;
                ThmDisableOutline(check.gameObject);
            }

            if (box != null)
            {
                ThmApplyPalette(box);
                box.color = t.isOn ? new Color(0.184f, 0.353f, 0.329f, 1f) : UiToggleBg;
                ThmDisableOutline(box.gameObject);
                Outline ol = ThmEnsureBorder(box.gameObject, UiControlBorder);
                ol.enabled = true;
                ThmSetBorderHover(ol, UiControlBorder, UiAccent);
            }

            ColorBlock cb = t.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = Color.white;
            cb.pressedColor = new Color(0.85f, 0.92f, 0.95f, 1f);
            cb.selectedColor = Color.white;
            cb.disabledColor = new Color(1f, 1f, 1f, 0.45f);
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.08f;
            t.colors = cb;
            t.transition = Selectable.Transition.ColorTint;

            ThmToggleVisual tv = t.gameObject.GetComponent<ThmToggleVisual>();
            if (tv == null)
                tv = t.gameObject.AddComponent<ThmToggleVisual>();
            tv.box = box;
            tv.ApplyNow();
        }

        // 切换按钮式的 Toggle（“全部”）：整块是按钮，按下=开（深青底+强调描边），未按=普通控件底
        private sealed class ThmToggleButtonVisual : MonoBehaviour
        {
            public Image bg;
            public Outline outline;
            public Image ring;
            public Text label;
            private bool _last;
            private bool _hover;
            private bool _inited;

            private static readonly Color OnBg = new Color(0.184f, 0.353f, 0.329f, 1f);   // #2f5a54
            private static readonly Color OnText = new Color(0.659f, 0.871f, 0.831f, 1f); // #a8ded4

            public void Refresh()
            {
                Toggle t = GetComponent<Toggle>();
                bool on = t != null && t.isOn;
                _last = on;
                _inited = true;
                if (bg != null)
                    bg.color = on ? OnBg : UiControlBg;
                if (outline != null)
                    outline.effectColor = (_hover || on) ? UiAccent : UiControlBorder;
                if (ring != null)
                    ring.enabled = _hover;
                if (label != null)
                    label.color = on ? OnText : UiTextMain;
            }

            private void Update()
            {
                Toggle t = GetComponent<Toggle>();
                if (t == null)
                    return;
                bool hover = ThmIsHovered(transform);
                if (!_inited || t.isOn != _last || hover != _hover)
                {
                    _hover = hover;
                    Refresh();
                }
            }
        }

        private static void ThmStyleToggleButton(Toggle t)
        {
            if (t == null)
                return;

            // 原来的勾选框（Background/Checkmark）不再显示，整块按钮本身就是状态指示
            Transform cb = t.transform.Find("Background");
            if (cb != null)
                cb.gameObject.SetActive(false);

            Image bg = t.GetComponent<Image>();
            if (bg == null)
                bg = t.gameObject.AddComponent<Image>();
            bg.sprite = ThmWhiteSprite();
            bg.type = Image.Type.Sliced;
            bg.color = UiControlBg;
            bg.raycastTarget = true;

            Outline ol = ThmEnsureBorder(bg.gameObject, UiControlBorder);
            ol.enabled = true;
            Image hoverRing = ThmAddInnerHoverRing(bg.transform, UiAccent);

            Text label = t.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                ThmText(label, 12, UiTextMain);
                label.alignment = TextAnchor.MiddleCenter;
                RectTransform lrt = (RectTransform)label.transform;
                lrt.anchorMin = Vector2.zero;
                lrt.anchorMax = Vector2.one;
                lrt.offsetMin = new Vector2(4f, 0f);
                lrt.offsetMax = new Vector2(-4f, -2f);
                label.raycastTarget = false;
                ThmDisableOutline(label.gameObject);
            }

            // 不用 ColorTint 整体变色，状态由 ThmToggleButtonVisual 控制
            ColorBlock c = t.colors;
            c.normalColor = Color.white;
            c.highlightedColor = Color.white;
            c.pressedColor = new Color(0.88f, 0.95f, 0.94f, 1f);
            c.selectedColor = Color.white;
            c.disabledColor = new Color(1f, 1f, 1f, 0.5f);
            c.colorMultiplier = 1f;
            c.fadeDuration = 0.08f;
            t.colors = c;
            t.transition = Selectable.Transition.ColorTint;

            ThmToggleButtonVisual v = t.gameObject.GetComponent<ThmToggleButtonVisual>();
            if (v == null)
                v = t.gameObject.AddComponent<ThmToggleButtonVisual>();
            v.bg = bg;
            v.outline = ol;
            v.ring = hoverRing;
            v.label = label;
            v.Refresh();
        }

        #region 分组层级

        // 嵌套层级：每层缩进 12px；组头底色按层级变暗，左侧一条 3px 层级色条，子级再加一条 1px 缩进竖线
        private const int ThmIndentStep = 12;

        private static Color ThmHeaderDepthBg(int level)
        {
            int lv = Mathf.Clamp(level, 0, 2);
            float k = 1f - 0.12f * lv;
            return new Color(0.186f * k, 0.291f * k, 0.323f * k, 1f);
        }

        private static Color ThmHeaderDepthBar(int level)
        {
            int lv = Mathf.Clamp(level, 0, 2);
            float k = 1f - 0.22f * lv;
            return new Color(0.373f * k, 0.796f * k, 0.722f * k, 1f);
        }

        private static Image ThmEnsureLeftStrip(RectTransform container, string name, float width, float x)
        {
            Transform old = container.Find(name);
            Image img;
            if (old != null)
                img = old.GetComponent<Image>();
            else
            {
                GameObject go = new GameObject(name, typeof(RectTransform));
                go.transform.SetParent(container, false);
                img = go.AddComponent<Image>();
                img.sprite = ThmSolidSprite();
                img.type = Image.Type.Simple;
                img.raycastTarget = false;
            }
            RectTransform rt = (RectTransform)img.transform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.offsetMin = new Vector2(x, 1f);
            rt.offsetMax = new Vector2(x + width, -1f);
            img.transform.SetAsFirstSibling();
            return img;
        }

        /// <summary>树形分组的组头：按嵌套深度上色 + 左侧层级色条 + 子级缩进竖线。</summary>
        private void ThmApplyGroupHeader(HeaderDisplay header, int indent)
        {
            if (header == null || header.container == null)
                return;
            int level = Mathf.Max(0, indent / ThmIndentStep);

            Image bg = header.container.GetComponent<Image>();
            if (bg != null)
            {
                ThmApplyPalette(bg);
                bg.color = ThmHeaderDepthBg(level);
            }

            Image bar = ThmEnsureLeftStrip(header.container, "ThmDepthBar", 3f, 1f);
            bar.enabled = true;
            bar.color = ThmHeaderDepthBar(level);

            Image spine = ThmEnsureLeftStrip(header.container, "ThmDepthSpine", 1f, 0f);
            spine.enabled = level > 0;
            spine.color = new Color(0.24f, 0.30f, 0.36f, 1f);

            if (header.name != null)
                ThmText(header.name, 13, UiAccent, FontStyle.Bold);
        }

        #endregion

        #region 游标把手 / 循环区间边界

        private static Sprite _thmTriSprite;

        /// <summary>向下指的三角形（播放游标顶端的把手）。</summary>
        private static Sprite ThmTriangleDownSprite()
        {
            if (_thmTriSprite != null)
                return _thmTriSprite;
            const int w = 16;
            const int h = 12;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.name = "ThmTriDown";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color[] px = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                // y = 0 是底部的尖，y = h-1 是顶边
                float t = y / (h - 1f);
                float halfWidth = w * 0.5f * t;
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Abs(x + 0.5f - w * 0.5f);
                    float a = Mathf.Clamp01(halfWidth - dx + 0.5f);
                    px[y * w + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            _thmTriSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 1f), 100f, 0, SpriteMeshType.FullRect);
            _thmTriSprite.name = "ThmTriDown";
            return _thmTriSprite;
        }

        /// <summary>给播放游标顶端加一个向下的三角把手（高度与顶部时间标尺条一致）。</summary>
        private void ThmAddCursorHead(RectTransform cursor)
        {
            if (cursor == null)
                return;

            // 标尺条在嵌套 Canvas 里，实际渲染尺寸要按 lossyScale 折算到游标所在的空间
            float barHeight = 20f;
            if (_gridTop != null)
            {
                float scale = _gridTop.lossyScale.y / Mathf.Max(0.0001f, cursor.lossyScale.y);
                float layoutHeight = _gridTop.rect.height;
                barHeight = (layoutHeight > 1f ? layoutHeight : 20f) * scale;
            }
            if (barHeight < 8f)
                barHeight = 20f;

            Transform old = cursor.Find("ThmCursorHead");
            Image img;
            if (old != null)
                img = old.GetComponent<Image>();
            else
            {
                GameObject go = new GameObject("ThmCursorHead", typeof(RectTransform));
                go.transform.SetParent(cursor, false);
                img = go.AddComponent<Image>();
                img.sprite = ThmTriangleDownSprite();
                img.type = Image.Type.Simple;
                img.raycastTarget = false;
            }
            RectTransform rt = (RectTransform)img.transform;
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, 0f);
            rt.sizeDelta = new Vector2(barHeight * 1.25f, barHeight);
            img.color = UiAccent;
            img.transform.SetAsLastSibling();
        }

        /// <summary>循环区间：左右各一条 2px 边界线，中间保持很淡的填充。</summary>
        private static void ThmLoopRegionBorders(RectTransform host, Color color)
        {
            if (host == null)
                return;
            ThmEnsureVerticalStrip(host, "ThmLoopEdgeL", 0f, 2f, color);
            ThmEnsureVerticalStrip(host, "ThmLoopEdgeR", 1f, 2f, color);
        }

        private static Image ThmEnsureVerticalStrip(RectTransform host, string name, float anchorX, float width, Color color)
        {
            Transform old = host.Find(name);
            Image img;
            if (old != null)
                img = old.GetComponent<Image>();
            else
            {
                GameObject go = new GameObject(name, typeof(RectTransform));
                go.transform.SetParent(host, false);
                img = go.AddComponent<Image>();
                img.sprite = ThmSolidSprite();
                img.type = Image.Type.Simple;
                img.raycastTarget = false;
            }
            RectTransform rt = (RectTransform)img.transform;
            rt.anchorMin = new Vector2(anchorX, 0f);
            rt.anchorMax = new Vector2(anchorX, 1f);
            if (anchorX <= 0f)
            {
                rt.pivot = new Vector2(0f, 0.5f);
                rt.offsetMin = new Vector2(0f, 0f);
                rt.offsetMax = new Vector2(width, 0f);
            }
            else
            {
                rt.pivot = new Vector2(1f, 0.5f);
                rt.offsetMin = new Vector2(-width, 0f);
                rt.offsetMax = new Vector2(0f, 0f);
            }
            img.color = color;
            img.enabled = true;
            return img;
        }

        #endregion

        // 1px 纯描边九宫格（内部透明）：贴在控件自己身上的描边，不会被相邻行盖掉下边
        private static Sprite _thmRingSprite;

        private static Sprite ThmBuildFrameSprite(ref Sprite cache, string name, float innerAlpha)
        {
            if (cache != null)
                return cache;
            const int size = 24;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = name;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Point;   // 点采样：1px 描边硬边清晰，不会糊成发光
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool edge = x == 0 || y == 0 || x == size - 1 || y == size - 1;
                    px[y * size + x] = new Color(1f, 1f, 1f, edge ? 1f : innerAlpha);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            cache = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(1f, 1f, 1f, 1f));
            cache.name = name;
            return cache;
        }

        private static Sprite ThmRingSprite()
        {
            return ThmBuildFrameSprite(ref _thmRingSprite, "ThmRing", 0f);
        }

        private sealed class ThmRingHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
        {
            public Graphic ring;

            public void OnPointerEnter(PointerEventData eventData)
            {
                if (ring != null)
                    ring.enabled = true;
            }

            public void OnPointerExit(PointerEventData eventData)
            {
                if (ring != null)
                    ring.enabled = false;
            }
        }

        /// <summary>在宿主控件内部加一圈描边（铺满宿主），hover 时才显示。</summary>
        private static Image ThmAddHoverRing(Transform host, Color color)
        {
            Transform old = host.Find("ThmHoverRing");
            Image img;
            if (old != null)
            {
                img = old.GetComponent<Image>();
            }
            else
            {
                GameObject go = new GameObject("ThmHoverRing", typeof(RectTransform));
                go.transform.SetParent(host, false);
                img = go.AddComponent<Image>();
            }
            RectTransform rt = (RectTransform)img.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            img.sprite = ThmRingSprite();
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;
            img.enabled = false;
            img.transform.SetAsLastSibling();
            return img;
        }

        /// <summary>在容器底部加一条 1px 分隔线（用于组与组之间的边界）。</summary>
        private static void ThmAddBottomLine(Transform container, Color color)
        {
            Transform old = container.Find("ThmBottomLine");
            Image img;
            if (old != null)
                img = old.GetComponent<Image>();
            else
            {
                GameObject go = new GameObject("ThmBottomLine", typeof(RectTransform));
                go.transform.SetParent(container, false);
                img = go.AddComponent<Image>();
            }
            RectTransform rt = (RectTransform)img.transform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.offsetMin = new Vector2(0f, 0f);
            rt.offsetMax = new Vector2(0f, 1f);
            img.sprite = ThmWhiteSprite();
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;
        }

        /// <summary>“可用插值模型”区块的组头（还没加到时间轴的）：暗凹槽底 + 次要文字，和真实分组区分开。</summary>
        private static void ThmStyleModelSectionHeader(RectTransform container, Text label)
        {
            if (container != null)
            {
                Image bg = container.GetComponent<Image>();
                if (bg != null)
                {
                    ThmApplyPalette(bg);
                    bg.color = ThmModelHeaderBg;
                }
                // 这些组头不属于树形层级：隐藏分组层级装饰
                Transform bar = container.Find("ThmDepthBar");
                if (bar != null)
                    bar.gameObject.SetActive(false);
                Transform spine = container.Find("ThmDepthSpine");
                if (spine != null)
                    spine.gameObject.SetActive(false);
            }
            if (label != null)
            {
                ThmText(label, 12, UiTextSub, FontStyle.Normal);
                label.fontSize = 12;
                ThmDisableOutline(label.gameObject);
            }
        }

        /// <summary>单条“可用插值模型”行。</summary>
        private static void ThmStyleModelRow(Transform row, Text label)
        {
            if (row != null)
            {
                Image bg = row.GetComponent<Image>();
                if (bg != null)
                {
                    ThmApplyPalette(bg);
                    bg.color = ThmModelRowBg;
                }
            }
            if (label != null)
            {
                ThmText(label, 12, UiTextSub);
                label.fontSize = 12;
                ThmDisableOutline(label.gameObject);
            }
        }

        #region 界面中文化

        // 预制体里的固定英文文案 → 中文（动态生成的菜单项另走 ThmLocalizeContextMenuElements）
        private static readonly Dictionary<string, string> ThmZh = new Dictionary<string, string>
        {
            { "Interpolables", "轨道列表" },
            { "All", "全部" },
            { "Time Scale", "时间倍率" },
            { "Duration", "时长" },
            { "Block Len / Divisions", "块长 / 分格" },
            { "Single Files", "单文件" },
            { "Single File Name", "单文件名" },
            { "File name", "文件名" },
            { "Help", "帮助" },
            { "Load", "载入" },
            { "Save / Overwrite", "保存 / 覆盖" },
            { "Delete", "删除" },
            { "Search interpolables...", "搜索轨道..." },
            { "Copy", "复制" },
            { "Paste", "粘贴" },
            { "Invert", "反转" },
            { "Curve", "曲线" },
            { "Keyframe", "关键帧" },
            { "Value", "数值" },
            { "Time", "时间" },
            { "Selected Point Properties", "选中点属性" },
            { "Left Tangent", "左切线" },
            { "Right Tangent", "右切线" },
            { "Select Prev", "上一帧" },
            { "Select Next", "下一帧" },
            { "Use Current Time", "使用当前时间" },
            { "Drag At Current Time", "拖到当前时间" },
            { "Use Current Value", "使用当前值" },
            { "Property name", "轨道名" },
            { "Enter text...", "输入名称..." },
            // 右键菜单
            { "Select linked GuideObject", "选中关联操作柄" },
            { "Rename", "重命名" },
            { "Group together", "合并为组" },
            { "Select keyframes", "选中关键帧" },
            { "Select keyframes before cursor", "选中游标前的关键帧" },
            { "Select keyframes after cursor", "选中游标后的关键帧" },
            { "Color", "颜色" },
            { "Add keyframe at cursor", "在游标处加关键帧" },
            { "Add keyframes at cursor", "在游标处加关键帧" },
            { "Parent to", "归入分组" },
            { "Disable", "禁用" },
            { "Disable all", "全部禁用" },
            { "Enable", "启用" },
            { "Enable all", "全部启用" },
            { "Move up", "上移" },
            { "Move down", "下移" },
            { "Edit Tags...", "编辑标签..." },
            { "Add Tag...", "添加标签..." },
            { "Remove Tag", "移除标签" },
            { "Clear Tags", "清空标签" },
            { "Clear Tags in Group", "清空组内标签" },
            { "Select Tracks With Tag", "选中含该标签的轨道" },
            { "Bake Loop To Keyframes", "把循环烘焙为关键帧" },
            { "Bake Loop (no tags yet)", "烘焙循环(还没有标签)" },
            { "Select Interpolables under", "选中该组下的轨道" },
            { "Add Tag to Group...", "给组添加标签..." },
            { "Nothing", "（无）" },
        };

        private static string ThmLocalize(string s)
        {
            if (string.IsNullOrEmpty(s))
                return s;
            string raw = s[0] == XuaChar ? s.Substring(1) : s;
            string zh;
            if (ThmZh.TryGetValue(raw.Trim(), out zh))
                return XuaSafe(zh);
            return s;
        }

        /// <summary>把界面里所有已知的固定英文文案换中文（含模板 prefab）。</summary>
        private void ThmLocalizeAllTexts()
        {
            if (_ui != null)
            {
                foreach (Text t in _ui.GetComponentsInChildren<Text>(true))
                {
                    string loc = ThmLocalize(t.text);
                    if (loc != t.text)
                        t.text = loc;
                }
            }
            GameObject[] templates = { _interpolablePrefab, _headerPrefab, _interpolableModelPrefab, _singleFilePrefab, _keyframePrefab };
            foreach (GameObject go in templates)
            {
                if (go == null)
                    continue;
                foreach (Text t in go.GetComponentsInChildren<Text>(true))
                {
                    string loc = ThmLocalize(t.text);
                    if (loc != t.text)
                        t.text = loc;
                }
            }
        }

        /// <summary>右键菜单的元素文案中文化（ShowContextMenu 之前调用）。</summary>
        private static void ThmLocalizeContextMenuElements(List<AContextMenuElement> elements)
        {
            if (elements == null)
                return;
            for (int i = 0; i < elements.Count; i++)
            {
                AContextMenuElement e = elements[i];
                if (e == null)
                    continue;
                e.text = ThmLocalize(e.text);
                GroupElement g = e as GroupElement;
                if (g != null)
                    ThmLocalizeContextMenuElements(g.elements);
            }
        }

        #endregion

        /// <summary>在 Init() 末尾调用：把主窗口与 Keyframe 窗口整体换成 Loop 组那套视觉。</summary>
        private void ThmApplyStaticTheme()
        {
            if (_ui == null)
                return;
            Transform root = _ui.transform;

            // 1) 全量替换灰底贴图为白色九宫格
            foreach (Image img in root.GetComponentsInChildren<Image>(true))
                ThmSwapSprite(img);

            Transform tw = root.Find("Timeline Window");
            if (tw != null)
                ThmStyleTimelineWindow(tw);

            Transform kw = root.Find("Keyframe Window");
            if (kw != null)
                ThmStyleKeyframeWindow(kw);

            Transform tip = root.Find("Tooltip");
            if (tip != null)
            {
                Image tipBg = tip.GetComponent<Image>();
                if (tipBg != null)
                {
                    ThmApplyPalette(tipBg);
                    tipBg.color = new Color(UiPanelBg.r, UiPanelBg.g, UiPanelBg.b, 0.96f);
                }
                Text tipText = tip.Find("Text").GetComponent<Text>();
                ThmText(tipText, 12, UiTextMain);
            }

            ThmStyleTemplates();

            // 固定文案中文化（模板 prefab 的也一起）
            ThmLocalizeAllTexts();
        }

        private void ThmStyleTimelineWindow(Transform tw)
        {
            Image winBg = tw.GetComponent<Image>();
            if (winBg != null)
            {
                ThmApplyPalette(winBg);
                winBg.color = UiWindowBg;
            }

            // 顶栏
            Transform top = tw.Find("Top Container");
            if (top != null)
            {
                Image topImg = top.GetComponent<Image>();
                if (topImg != null)
                {
                    ThmApplyPalette(topImg);
                    topImg.color = UiPanelBg;
                }
                Text title = top.Find("Title Text").GetComponent<Text>();
                ThmText(title, 14, UiAccent, FontStyle.Bold);
                ThmDisableOutline(title.gameObject);
            }

            // 左侧按钮列
            Transform buttons = tw.Find("Buttons");
            if (buttons != null)
            {
                foreach (string n in new[] { "Play", "Pause", "Stop", "PrevFrame", "NextFrame" })
                {
                    Transform t = buttons.Find("Play Buttons/" + n);
                    if (t != null)
                        ThmStyleIconButton(t.GetComponent<Button>());
                }
                ThmStyleInputField(buttons.Find("Play Buttons/FrameRate").GetComponent<InputField>());
                ThmStyleInputField(buttons.Find("Time").GetComponent<InputField>());
                ThmText(buttons.Find("Duration Label").GetComponent<Text>(), 11, UiTextSub).alignment = TextAnchor.MiddleLeft;
                ThmStyleInputField(buttons.Find("Duration").GetComponent<InputField>());
                ThmText(buttons.Find("Block Length Label").GetComponent<Text>(), 11, UiTextSub).alignment = TextAnchor.MiddleLeft;
                ThmStyleInputField(buttons.Find("Block Divisions/Block Length").GetComponent<InputField>());
                ThmStyleInputField(buttons.Find("Block Divisions/Divisions").GetComponent<InputField>());
                ThmText(buttons.Find("Speed Label").GetComponent<Text>(), 11, UiTextSub).alignment = TextAnchor.MiddleLeft;
                ThmStyleInputField(buttons.Find("Speed").GetComponent<InputField>());

                ThmStyleButton(buttons.Find("Single Files").GetComponent<Button>(), BtnNormal, 13);
                ThmStyleButton(buttons.Find("Help").GetComponent<Button>(), BtnNormal, 13);
                Transform loopBtn = buttons.Find("Loop Groups");
                if (loopBtn != null)
                    ThmStyleButton(loopBtn.GetComponent<Button>(), BtnPrimary, 13);
            }

            // 主区域背景
            Transform timeline = tw.Find("Main Container/Timeline");
            if (timeline != null)
            {
                Image tlImg = timeline.GetComponent<Image>();
                if (tlImg != null)
                {
                    ThmApplyPalette(tlImg);
                    tlImg.color = UiWellBg;
                }

                // Interpolables 列表表头
                Transform listTop = timeline.Find("Interpolables/Top");
                if (listTop != null)
                {
                    Image ltImg = listTop.GetComponent<Image>();
                    if (ltImg != null)
                    {
                        ThmApplyPalette(ltImg);
                        ltImg.color = UiPanelBg;
                    }
                    ThmText(listTop.Find("Title").GetComponent<Text>(), 13, UiAccent, FontStyle.Bold);
                }
                if (_allToggle != null)
                {
                    // 「全部」原来是勾选框，改成切换按钮（按下=显示全部轨道）
                    RectTransform art = (RectTransform)_allToggle.transform;
                    art.sizeDelta = new Vector2(54f, -4f);
                    art.anchoredPosition = new Vector2(-4f, -2f);
                    ThmStyleToggleButton(_allToggle);
                }

                // 列表区 / 时间轴区之间：贯穿整高的 1px 分隔线，让两侧分区规整
                Image split = timeline.Find("ThmListSplit")?.GetComponent<Image>();
                float splitX = 225f;
                Transform listCol = timeline.Find("Interpolables");
                if (listCol != null)
                {
                    RectTransform lrt = (RectTransform)listCol;
                    if (Mathf.Approximately(lrt.anchorMin.x, lrt.anchorMax.x))
                        splitX = lrt.sizeDelta.x;
                }
                if (split == null)
                {
                    GameObject divGo = new GameObject("ThmListSplit", typeof(RectTransform));
                    divGo.transform.SetParent(timeline, false);
                    split = divGo.AddComponent<Image>();
                    split.sprite = ThmSolidSprite();
                    split.type = Image.Type.Simple;
                    split.raycastTarget = false;
                }
                split.color = UiBorder;
                split.transform.SetAsLastSibling();
                RectTransform drt = (RectTransform)split.transform;
                drt.anchorMin = new Vector2(0f, 0f);
                drt.anchorMax = new Vector2(0f, 1f);
                drt.pivot = new Vector2(0f, 0.5f);
                drt.offsetMin = new Vector2(splitX, 0f);
                drt.offsetMax = new Vector2(splitX + 1f, 0f);
            }

            // 搜索框
            if (_interpolablesSearchField != null)
                ThmStyleInputField(_interpolablesSearchField);

            // 滚动条
            ThmStyleScrollbar(tw.Find("Main Container/Scrollbar Vertical")?.GetComponent<Scrollbar>());
            ThmStyleScrollbar(tw.Find("Main Container/Scrollbar Horizontal")?.GetComponent<Scrollbar>());

            // 时间轴网格
            if (_gridTop != null)
            {
                RawImage ruler = _gridTop.GetComponent<RawImage>();
                if (ruler != null)
                    ruler.color = UiPanelBg;   // 与左侧“轨道列表”表头同色，顶部连成一条
            }
            if (_gridImage != null && _gridImage.material != null)
                _gridImage.material.SetColor("_Color", ThmGridLine);
            if (_cursor != null)
            {
                RawImage cursorImg = _cursor.GetComponent<RawImage>();
                if (cursorImg != null)
                    cursorImg.color = UiAccent;
                // 游标顶端加一个向下的三角把手，高度与顶部时间标尺条一致
                ThmAddCursorHead(_cursor);
            }
            if (_selectionArea != null)
            {
                Image sel = _selectionArea.GetComponent<Image>();
                if (sel != null)
                    sel.color = ThmSelectionFill;
            }

            // Help / Single Files 面板外框
            foreach (string panelName in new[] { "Help Panel", "Single Files Panel" })
            {
                Transform panel = tw.Find(panelName);
                if (panel == null)
                    continue;
                Image pi = panel.GetComponent<Image>();
                if (pi != null)
                {
                    ThmApplyPalette(pi);
                    pi.color = UiPanelBg;
                }
                Scrollbar vsb = panel.Find("Main Container/Scroll View/Scrollbar Vertical")?.GetComponent<Scrollbar>();
                ThmStyleScrollbar(vsb);
            }

            // Single Files 面板按钮与输入框
            Transform sfp = tw.Find("Single Files Panel/Main Container");
            if (sfp != null)
            {
                ThmStyleInputField(sfp.Find("Buttons/Name")?.GetComponent<InputField>());
                ThmStyleButton(sfp.Find("Buttons/Load")?.GetComponent<Button>(), BtnNormal, 13);
                ThmStyleButton(sfp.Find("Buttons/Save")?.GetComponent<Button>(), BtnNormal, 13);
                ThmStyleButton(sfp.Find("Buttons/Delete")?.GetComponent<Button>(), BtnDanger, 13);
                Transform sfScroll = sfp.Find("Scroll View");
                Image sfScrollImg = sfScroll != null ? sfScroll.GetComponent<Image>() : null;
                if (sfScrollImg != null)
                {
                    ThmApplyPalette(sfScrollImg);
                    sfScrollImg.color = UiWellBg;
                }
            }

            // Help 面板文字
            Transform helpText = tw.Find("Help Panel/Main Container/Scroll View/Viewport/Content/Text");
            if (helpText != null)
            {
                Text ht = helpText.GetComponent<Text>();
                ThmText(ht, 13, UiTextMain);
                helpText.GetComponent<Image>();
            }
        }

        private void ThmStyleKeyframeWindow(Transform kw)
        {
            Image winBg = kw.GetComponent<Image>();
            if (winBg != null)
            {
                ThmApplyPalette(winBg);
                winBg.color = UiWindowBg;
            }

            Transform top = kw.Find("Top Container");
            if (top != null)
            {
                Image topImg = top.GetComponent<Image>();
                if (topImg != null)
                {
                    ThmApplyPalette(topImg);
                    topImg.color = UiPanelBg;
                }
                Text title = top.Find("Title Text").GetComponent<Text>();
                ThmText(title, 14, UiAccent, FontStyle.Bold);
                ThmDisableOutline(title.gameObject);
            }
            ThmStyleButton(kw.Find("Close")?.GetComponent<Button>(), BtnNormal, 12);

            Transform main = kw.Find("Main Container");
            if (main == null)
                return;

            // 左列：字段
            Transform mf = main.Find("Main Fields");
            if (mf != null)
            {
                Text nameText = mf.Find("Interpolable Name").GetComponent<Text>();
                ThmText(nameText, 15, UiTextMain, FontStyle.Bold);
                ThmStyleButton(mf.Find("Prev Next/Prev")?.GetComponent<Button>(), BtnNormal, 12);
                ThmStyleButton(mf.Find("Prev Next/Next")?.GetComponent<Button>(), BtnNormal, 12);
                foreach (Transform tri in mf.Find("Prev Next"))
                {
                    if (tri.name == "Triangle")
                    {
                        RawImage ri = tri.GetComponent<RawImage>();
                        if (ri != null)
                            ri.color = UiAccent;
                    }
                }
                ThmText(mf.Find("Time/Label")?.GetComponent<Text>(), 12, UiTextSub);
                ThmStyleInputField(mf.Find("Time/InputField")?.GetComponent<InputField>());
                ThmStyleButton(mf.Find("Use Current Time")?.GetComponent<Button>(), BtnNormal, 12);
                ThmStyleButton(mf.Find("Drag At Current Time")?.GetComponent<Button>(), BtnNormal, 12);
                ThmText(mf.Find("Value/Label")?.GetComponent<Text>(), 12, UiTextSub);
                Image valueBg = mf.Find("Value/Background")?.GetComponent<Image>();
                if (valueBg != null)
                {
                    ThmApplyPalette(valueBg);
                    valueBg.color = UiWellBg;
                }
                Text valueText = _keyframeValueText != null ? _keyframeValueText : mf.Find("Value/Background/Text")?.GetComponent<Text>();
                ThmText(valueText, 12, UiTextMain);
                ThmStyleButton(mf.Find("Use Current")?.GetComponent<Button>(), BtnNormal, 12);
                ThmStyleButton(mf.Find("Delete")?.GetComponent<Button>(), BtnDanger, 12);
            }

            // 右列：曲线编辑 + 选中点属性
            Transform cf = main.Find("Curve Fields");
            if (cf != null)
            {
                Image cfImg = cf.GetComponent<Image>();
                if (cfImg != null)
                {
                    ThmApplyPalette(cfImg);
                    cfImg.color = UiPanelBg;
                }
                ThmText(cf.Find("Header")?.GetComponent<Text>(), 12, UiAccent, FontStyle.Bold);

                Transform fields = cf.Find("Fields");
                if (fields != null)
                {
                    Image fImg = fields.GetComponent<Image>();
                    if (fImg != null)
                    {
                        ThmApplyPalette(fImg);
                        fImg.color = UiPanelBg;
                    }
                    ThmText(fields.Find("Header")?.GetComponent<Text>(), 12, UiAccent, FontStyle.Bold);

                    foreach (string prop in new[] { "Curve Point Time", "Curve Point Value", "Curve Point InTangent", "Curve Point OutTangent" })
                    {
                        Transform p = fields.Find(prop);
                        if (p == null)
                            continue;
                        ThmText(p.Find("Label")?.GetComponent<Text>(), 11, UiTextSub);
                        ThmStyleInputField(p.Find("InputField")?.GetComponent<InputField>());
                        ThmStyleSlider(p.Find("Slider")?.GetComponent<Slider>());
                    }

                    Transform btnRow = fields.Find("Buttons");
                    if (btnRow != null)
                    {
                        foreach (string bn in new[] { "Copy", "Paste", "Invert" })
                            ThmStyleButton(btnRow.Find(bn)?.GetComponent<Button>(), BtnNormal, 12);
                    }

                    Transform presets = fields.Find("Presets");
                    if (presets != null)
                    {
                        foreach (Transform preset in presets)
                        {
                            Button pb = preset.GetComponent<Button>();
                            if (pb != null)
                            {
                                // 图标本身的颜色在 RawImage 上，tint 必须保持白，否则会被乘暗
                                ColorBlock cb = pb.colors;
                                cb.normalColor = Color.white;
                                cb.highlightedColor = Color.white;
                                cb.pressedColor = new Color(0.80f, 0.86f, 0.86f, 1f);
                                cb.selectedColor = Color.white;
                                cb.disabledColor = new Color(1f, 1f, 1f, 0.35f);
                                cb.colorMultiplier = 1f;
                                cb.fadeDuration = 0.08f;
                                pb.colors = cb;
                                pb.transition = Selectable.Transition.ColorTint;
                            }
                            RawImage ri = preset.GetComponent<RawImage>();
                            if (ri != null)
                                ri.color = UiAccent;
                            ThmDisableOutline(preset.gameObject);
                        }
                    }
                }

                // 曲线区域
                Transform curveGrid = cf.Find("Curve/Grid");
                if (curveGrid != null)
                {
                    RawImage gridImg = curveGrid.GetComponent<RawImage>();
                    if (gridImg != null)
                        gridImg.color = new Color(0.078f, 0.102f, 0.133f, 1f);
                    RawImage gridCursor = curveGrid.Find("Cursor")?.GetComponent<RawImage>();
                    if (gridCursor != null)
                        gridCursor.color = UiAccent;
                }
                if (_curveContainer != null && _curveContainer.material != null)
                    _curveContainer.material.SetColor("_Color", UiAccent);
            }

            // 新增的「编辑关键帧值」两行控件
            ThmStyleKfEditUI();
        }

        private static void ThmStyleSlider(Slider s)
        {
            if (s == null)
                return;
            Image bg = s.transform.Find("Background")?.GetComponent<Image>();
            if (bg != null)
            {
                ThmApplyPalette(bg);
                bg.color = UiWellBg;
            }
            Image fill = s.fillRect != null ? s.fillRect.GetComponent<Image>() : null;
            if (fill != null)
                fill.color = UiAccentLo;
            Image handle = s.handleRect != null ? s.handleRect.GetComponent<Image>() : null;
            if (handle != null)
                handle.color = UiAccent;
            ColorBlock cb = s.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.25f, 1.25f, 1.25f, 1f);
            cb.pressedColor = new Color(0.9f, 1f, 0.98f, 1f);
            cb.selectedColor = Color.white;
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.10f;
            s.colors = cb;
        }

        /// <summary>列表行、分组头、单文件行这些模板 prefab 的样式（它们是克隆源，改一次全局生效）。</summary>
        private void ThmStyleTemplates()
        {
            // ---- 轨道行（颜色由 track color 决定，这里只换贴图与控件外观） ----
            if (_interpolablePrefab != null)
            {
                Transform ip = _interpolablePrefab.transform;
                Transform container = ip.Find("Container");
                Image bg = container.GetComponent<Image>();
                if (bg != null)
                    ThmApplyPalette(bg);

                Toggle en = container.Find("Enabled").GetComponent<Toggle>();
                ThmStyleCheckbox(en);
                // 勾选框缩到设计稿的 12x12（原为整行高-6 的方块）
                RectTransform enRt = (RectTransform)en.transform;
                enRt.anchorMin = new Vector2(0f, 0.5f);
                enRt.anchorMax = new Vector2(0f, 0.5f);
                enRt.pivot = new Vector2(0f, 0.5f);
                enRt.sizeDelta = new Vector2(12f, 12f);
                enRt.anchoredPosition = new Vector2(6f, 0f);

                Text lbl = container.Find("Label").GetComponent<Text>();
                ThmDisableOutline(lbl.gameObject);
                lbl.fontSize = 12;
                // 轨道名居中：文本区让开左侧勾选框，避免长名字压住勾
                lbl.alignment = TextAnchor.MiddleCenter;
                RectTransform lrt = (RectTransform)lbl.transform;
                lrt.offsetMin = new Vector2(20f, 2f);
                lrt.offsetMax = new Vector2(-6f, -2f);

                Image sel = container.Find("SelectedOutline").GetComponent<Image>();
                if (sel != null)
                {
                    // 只留 1px 硬边描边（底色变化在 ThmTrackColors 里整条换）
                    sel.sprite = ThmRingSprite();
                    sel.type = Image.Type.Sliced;
                    sel.color = UiAccentLo;
                    sel.raycastTarget = false;
                    sel.gameObject.SetActive(false);
                    sel.transform.SetAsFirstSibling();
                }

                InputField rename = container.Find("InputField").GetComponent<InputField>();
                ThmStyleInputField(rename);
                RectTransform rrt = (RectTransform)rename.transform;
                rrt.offsetMin = new Vector2(20f, 2f);
                rrt.offsetMax = new Vector2(-6f, -2f);

                // 行 hover：贴在行内侧的 1px 强调描边（不会像 Outline 那样被下一行盖掉底边）
                Image ring = ThmAddHoverRing(container, UiAccent);
                ThmRingHover rh = container.gameObject.GetComponent<ThmRingHover>();
                if (rh == null)
                    rh = container.gameObject.AddComponent<ThmRingHover>();
                rh.ring = ring;
            }

            // ---- 分组头 ----
            if (_headerPrefab != null)
            {
                Transform hp = _headerPrefab.transform;
                Transform hc = hp.Find("Container");
                Image hbg = hc.GetComponent<Image>();
                if (hbg != null)
                {
                    ThmApplyPalette(hbg);
                    hbg.color = ThmHeaderBg;
                }
                Text ht = hc.Find("Text").GetComponent<Text>();
                ThmText(ht, 13, UiAccent, FontStyle.Bold);
                ht.fontSize = 13;
                ThmDisableOutline(ht.gameObject);
                // 左侧给层级色条让出位置（只对横向铺满的文本生效）
                RectTransform htr = (RectTransform)ht.transform;
                if (htr.anchorMin.x == 0f && htr.anchorMax.x == 1f)
                    htr.offsetMin = new Vector2(Mathf.Max(htr.offsetMin.x, 12f), htr.offsetMin.y);
                InputField hf = hc.Find("InputField").GetComponent<InputField>();
                ThmStyleInputField(hf);
                RectTransform hfr = (RectTransform)hf.transform;
                if (hfr.anchorMin.x == 0f && hfr.anchorMax.x == 1f)
                    hfr.offsetMin = new Vector2(Mathf.Max(hfr.offsetMin.x, 12f), hfr.offsetMin.y);
                // 连续多个收起的组之间要有一条边界线
                ThmAddBottomLine(hc, UiBorder);
            }

            // ---- 模型行（未加入列表的插值模型：和真实轨道区分开，用更暗的凹槽底 + 次要文字色） ----
            if (_interpolableModelPrefab != null)
            {
                Transform mp = _interpolableModelPrefab.transform;
                Image mbg = mp.GetComponent<Image>();
                if (mbg != null)
                {
                    ThmApplyPalette(mbg);
                    mbg.color = ThmModelRowBg;
                }
                Text mt = mp.Find("Label").GetComponent<Text>();
                ThmText(mt, 12, UiTextSub);
                mt.resizeTextForBestFit = false;
                ThmDisableOutline(mt.gameObject);
            }

            // ---- Single Files 行 ----
            if (_singleFilePrefab != null)
            {
                Transform sp = _singleFilePrefab.transform;
                Toggle st = sp.GetComponent<Toggle>();
                Image sbg = sp.Find("Background")?.GetComponent<Image>();
                if (sbg != null)
                {
                    ThmApplyPalette(sbg);
                    sbg.color = UiControlBg;
                }
                Image ssel = sp.Find("Background/Selected")?.GetComponent<Image>();
                if (ssel != null)
                {
                    ThmApplyPalette(ssel);
                    ssel.color = new Color(0.373f, 0.796f, 0.722f, 0.30f);
                }
                Text sl = sp.Find("Label")?.GetComponent<Text>();
                ThmText(sl, 13, UiTextMain);
                if (st != null)
                {
                    ColorBlock cb = st.colors;
                    cb.normalColor = Color.white;
                    cb.highlightedColor = new Color(1.25f, 1.25f, 1.25f, 1f);
                    cb.pressedColor = new Color(0.9f, 1f, 0.98f, 1f);
                    cb.selectedColor = Color.white;
                    cb.colorMultiplier = 1f;
                    cb.fadeDuration = 0.10f;
                    st.colors = cb;
                }
            }

            // ---- 关键帧 / 曲线点 ----
            if (_keyframePrefab != null)
            {
                // 亮色菱形 + 一圈暗描边，在浅色刻度线和深色行底上都能看清
                Transform kf = _keyframePrefab.transform.Find("RawImage");
                if (kf != null)
                {
                    Outline kfo = ThmEnsureBorder(kf.gameObject, new Color(0.04f, 0.05f, 0.06f, 0.9f));
                    kfo.effectDistance = new Vector2(1f, -1f);
                }
            }
            if (_curveKeyframePrefab != null)
            {
                Transform ckf = _curveKeyframePrefab.transform.Find("RawImage");
                if (ckf != null)
                {
                    Outline cko = ThmEnsureBorder(ckf.gameObject, new Color(0.04f, 0.05f, 0.06f, 0.9f));
                    cko.effectDistance = new Vector2(1f, -1f);
                }
            }
        }

        #endregion
    }
}
