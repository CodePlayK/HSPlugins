using UnityEngine;
using UnityEngine.UI;

namespace WorkspaceUI
{
    /// <summary>
    /// Workspace 面板的主题常量与通用工具。
    /// 配色与「工作室 UI 风格与细节指南」完全一致，不引入新色值。
    /// </summary>
    internal static class WsTheme
    {
        private static Color Rgb(int r, int g, int b)
        {
            return new Color(r / 255f, g / 255f, b / 255f, 1f);
        }

        // 四档明度分层 + 强调色
        internal static readonly Color Panel = Rgb(0x25, 0x2e, 0x3c);        // 面板 / 标题栏 / 按钮区
        internal static readonly Color Control = Rgb(0x32, 0x3c, 0x4a);      // 控件底
        internal static readonly Color ControlHover = Rgb(0x40, 0x4c, 0x5d);
        internal static readonly Color Well = Rgb(0x14, 0x1a, 0x22);         // 树区 / 输入框（凹陷）
        internal static readonly Color Accent = Rgb(0x5f, 0xcb, 0xb8);
        internal static readonly Color AccentDim = Rgb(0x4a, 0xa1, 0x96);
        internal static readonly Color SelFill = Rgb(0x2f, 0x5a, 0x54);      // 选中行底
        internal static readonly Color BorderPanel = Rgb(0x34, 0x40, 0x4d);
        internal static readonly Color BorderControl = Rgb(0x4f, 0x5f, 0x71);
        internal static readonly Color TextMain = Rgb(0xe8, 0xec, 0xf2);
        internal static readonly Color TextSub = Rgb(0x93, 0xa1, 0xb1);
        internal static readonly Color RowA = Rgb(0x1f, 0x28, 0x36);         // 行底 A
        internal static readonly Color RowB = Rgb(0x22, 0x2c, 0x3a);         // 行底 B
        internal static readonly Color RowTarget = Rgb(0x18, 0x1e, 0x27);    // 类型色混合目标
        internal static readonly Color CharRowFill = Rgb(0x4a, 0x33, 0x41);   // 人物行底（暗粉）
        internal static readonly Color CharTag = Rgb(0xff, 0x99, 0xcc);       // 人物行类型条（亮粉）

        #region 贴图

        private static Sprite _white;
        private static Sprite _solid;
        private static Sprite _ring;

        /// <summary>白色圆角九宫格：所有面板 / 按钮底都用它换色，不依赖原资源贴图。</summary>
        internal static Sprite WhiteSprite()
        {
            if (_white != null)
                return _white;
            const int size = 24;
            const float radius = 4f;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "WsWhite";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    px[y * size + x] = new Color(1f, 1f, 1f, RoundAlpha(x + 0.5f, y + 0.5f, size, radius));
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            _white = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(radius + 1f, radius + 1f, radius + 1f, radius + 1f));
            _white.name = "WsWhite";
            return _white;
        }

        /// <summary>纯白实心贴图：1~2px 细线、色条用。</summary>
        internal static Sprite SolidSprite()
        {
            if (_solid != null)
                return _solid;
            Texture2D tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            tex.name = "WsSolid";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Point;
            Color[] px = new Color[16];
            for (int i = 0; i < 16; i++)
                px[i] = Color.white;
            tex.SetPixels(px);
            tex.Apply();
            _solid = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            _solid.name = "WsSolid";
            return _solid;
        }

        /// <summary>1px 圆角描边环：hover / 选中框用它，贴在控件内侧，不会被相邻控件裁掉。</summary>
        internal static Sprite RingSprite()
        {
            if (_ring != null)
                return _ring;
            const int size = 16;
            const float radius = 3f;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "WsRing";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float a = RoundAlpha(x + 0.5f, y + 0.5f, size, radius);
                    // 只在边界过渡带（a 介于 0 与 1 之间）出像素，形成 1px 环
                    float ring = Mathf.Clamp01(4f * a * (1f - a));
                    px[y * size + x] = new Color(1f, 1f, 1f, ring);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            _ring = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(radius + 1f, radius + 1f, radius + 1f, radius + 1f));
            _ring.name = "WsRing";
            return _ring;
        }

        private static float RoundAlpha(float fx, float fy, int size, float radius)
        {
            float cx = Mathf.Clamp(fx, radius, size - radius);
            float cy = Mathf.Clamp(fy, radius, size - radius);
            float d = Mathf.Sqrt((fx - cx) * (fx - cx) + (fy - cy) * (fy - cy));
            return Mathf.Clamp01(radius - d + 0.5f);
        }

        private static Sprite _dot;

        /// <summary>实心圆点：用作展开状态指示器，比三角更轻、更亮。</summary>
        internal static Sprite DotSprite()
        {
            if (_dot != null)
                return _dot;

            const int size = 16;
            float radius = size * 0.5f - 0.5f;
            float center = size * 0.5f;

            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "WsDot";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - center;
                    float dy = y + 0.5f - center;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    px[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(radius - d + 0.5f));
                }
            }
            tex.SetPixels(px);
            tex.Apply();

            _dot = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            _dot.name = "WsDot";
            return _dot;
        }

        #endregion

        #region 控件组装

        internal static Image NewImage(Transform parent, string name)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Image img = go.AddComponent<Image>();
            img.raycastTarget = false;
            return img;
        }

        internal static Image AddStretch(Transform parent, string name, float inset, Sprite sprite, Color color)
        {
            Image img = NewImage(parent, name);
            RectTransform rt = (RectTransform)img.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
            img.sprite = sprite;
            img.type = HasBorder(sprite) ? Image.Type.Sliced : Image.Type.Simple;
            img.color = color;
            return img;
        }

        internal static Image AddRing(Transform parent, string name, float inset, Color color)
        {
            return AddStretch(parent, name, inset, RingSprite(), color);
        }

        /// <summary>行底这类不参与布局的铺底：加 LayoutElement.ignoreLayout 并置于首位。</summary>
        internal static Image AddRowBackground(Transform parent, string name, Color color)
        {
            Image img = AddStretch(parent, name, 0f, WhiteSprite(), color);
            LayoutElement le = img.gameObject.AddComponent<LayoutElement>();
            le.ignoreLayout = true;
            img.transform.SetSiblingIndex(0);
            return img;
        }

        internal static bool HasBorder(Sprite s)
        {
            if (s == null)
                return false;
            Vector4 b = s.border;
            return b.x + b.y + b.z + b.w > 0f;
        }

        internal static void Fill(Image img, Color color)
        {
            if (img == null)
                return;
            img.sprite = WhiteSprite();
            img.type = Image.Type.Sliced;
            img.color = color;
        }

        /// <summary>把原来灰底/图标贴图换成可上色的白九宫格（只换底，不动图标子物体）。</summary>
        internal static void FillPanel(Image img, Color color)
        {
            Fill(img, color);
        }

        #endregion

        #region 颜色换算

        /// <summary>把对象树里的类型色压暗（保留色相），让名字块落在深底上又不丢语义。</summary>
        internal static Color DimTypeColor(Color c)
        {
            Color mixed = Color.Lerp(c, RowTarget, 0.62f);
            mixed.a = 1f;
            return mixed;
        }

        /// <summary>把类型色提亮，用于行左侧的 4px 色条（在深底上要足够显眼）。</summary>
        internal static Color Brighten(Color c)
        {
            return new Color(
                Mathf.Clamp01(c.r * 1.3f + 0.14f),
                Mathf.Clamp01(c.g * 1.3f + 0.14f),
                Mathf.Clamp01(c.b * 1.3f + 0.14f),
                1f);
        }

        internal static bool Approx(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < 0.002f && Mathf.Abs(a.g - b.g) < 0.002f
                && Mathf.Abs(a.b - b.b) < 0.002f && Mathf.Abs(a.a - b.a) < 0.002f;
        }

        #endregion
    }
}
