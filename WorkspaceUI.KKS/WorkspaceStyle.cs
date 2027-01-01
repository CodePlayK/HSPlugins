using System.Collections;
using System.Collections.Generic;
using Studio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WorkspaceUI
{
    /// <summary>
    /// Workspace 面板主题的应用层。
    /// 只改外观：底色、边框、文字层级、滚动条、勾选与行态；不动任何功能逻辑。
    /// 由于树行是对象池复用的，行样式每 0.4 秒重新套一次，保证被原生代码重设后能复原。
    /// </summary>
    public partial class WorkspaceUIPlugin
    {
        private const string PanelPath = "StudioScene/Canvas Object List";
        private const string ContentPath = "Image Bar/Scroll View/Viewport/Content";

        private readonly Dictionary<int, Color> _typeBase = new Dictionary<int, Color>();
        private readonly Dictionary<int, Color> _typeApplied = new Dictionary<int, Color>();
        private readonly Dictionary<int, float> _rowXBase = new Dictionary<int, float>();
        private readonly Dictionary<int, float> _rowXApplied = new Dictionary<int, float>();
        private TreeNodeCtrl _treeCtrl;
        private TreeNodeObject[] _lastSelection;
        private Transform _panel;
        private Transform _content;
        private Transform _vsb;
        private Transform _hsb;
        private RectTransform _viewport;
        private RectTransform _barRt;
        private Transform _meButton;
        private Studio.Studio _studio;
        private readonly HashSet<int> _openHooked = new HashSet<int>();
        private readonly HashSet<int> _styledRows = new HashSet<int>();
        private bool _rowsLogged;
        private Font _rowFont;
        private bool _panelStyled;
        private int _lastClickRow;
        private float _lastClickTime;

        // 原生每级缩进约 30px，压缩到一半；树很深时左侧不会剩下大片空白
        private const float IndentScale = 0.5f;

        /// <summary>选中状态不靠轮询：每帧比对一次，换选中的瞬间就刷新整行底色。</summary>
        private void Update()
        {
            if (!Enable.Value || _panel == null)
                return;

            TreeNodeObject[] selection = GetSelection();
            if (SameSelection(selection, _lastSelection))
                return;

            _lastSelection = selection;
            RefreshSelection(selection);
        }

        /// <summary>
        /// 几何维护放到 LateUpdate：原生在它自己的 Update 里重排树（折叠、展开、滚动都会改行位置），
        /// 放在 Update 里写会被同一帧覆盖，表现就是整棵树「闪一下」。LateUpdate 渲染前最后执行，不会再被覆盖。
        /// </summary>
        private void LateUpdate()
        {
            if (!Enable.Value || _panel == null)
                return;

            MaintainRows();
            KeepScrollbarsHidden();
        }

        private static bool SameSelection(TreeNodeObject[] a, TreeNodeObject[] b)
        {
            if (a == b)
                return true;
            if (a == null || b == null)
                return false;
            if (a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (!ReferenceEquals(a[i], b[i]))
                    return false;
            }
            return true;
        }

        private void RefreshSelection(TreeNodeObject[] selection)
        {
            Transform content = _content != null ? _content : (_panel != null ? _panel.Find(ContentPath) : null);
            if (content == null)
                return;

            int index = 0;
            for (int i = 0; i < content.childCount; i++)
            {
                Transform row = content.GetChild(i);
                if (!row.gameObject.activeSelf)
                    continue;
                StyleRow(row, index, selection);
                index++;
            }
        }

        private IEnumerator StyleRoutine()
        {
            Transform panel = null;
            while (panel == null)
            {
                GameObject go = GameObject.Find(PanelPath);
                if (go != null)
                    panel = go.transform;
                else
                    yield return new WaitForSeconds(1f);
            }

            yield return null;
            StylePanel(panel);
            _panel = panel;

            while (true)
            {
                StyleToolButtons(panel);
                StyleRows(panel);
                yield return new WaitForSeconds(0.4f);
            }
        }

        #region 面板级

        private void StylePanel(Transform panel)
        {
            if (_panelStyled || panel == null)
                return;
            _panelStyled = true;

            Transform bar = panel.Find("Image Bar");
            Transform content = panel.Find(ContentPath);
            _content = content;

            // 树行字体：中文字形从行文本上取，避免中文显示成方块
            if (content != null)
            {
                Text sample = content.GetComponentInChildren<Text>(true);
                if (sample != null)
                    _rowFont = sample.font;
            }

            if (bar != null)
            {
                // 顶栏继续压低：40 → 32，把高度让给树
                RectTransform barRt = bar as RectTransform;
                _barRt = barRt;
                if (barRt != null && Mathf.Abs(barRt.sizeDelta.y - 32f) > 0.5f)
                    barRt.sizeDelta = new Vector2(barRt.sizeDelta.x, 32f);

                // 原生 PreferredSizeFitter 会按贴图重算高度，把我们的 40 顶回去，先关掉它
                Component[] barComps = bar.GetComponents<Component>();
                for (int ci = 0; ci < barComps.Length; ci++)
                {
                    Component comp = barComps[ci];
                    if (comp != null && comp.GetType().Name == "PreferredSizeFitter")
                    {
                        Behaviour bev = comp as Behaviour;
                        if (bev != null)
                            bev.enabled = false;
                    }
                }

                // 标题栏底
                Image barBg = bar.GetComponent<Image>();
                if (barBg != null)
                    WsTheme.Fill(barBg, WsTheme.Panel);

                // 左侧强调条
                if (bar.Find("WsAccent") == null)
                {
                    Image acc = WsTheme.NewImage(bar, "WsAccent");
                    RectTransform rt = (RectTransform)acc.transform;
                    rt.anchorMin = new Vector2(0f, 1f);
                    rt.anchorMax = new Vector2(0f, 1f);
                    rt.pivot = new Vector2(0f, 1f);
                    rt.sizeDelta = new Vector2(3f, 12f);
                    rt.anchoredPosition = new Vector2(8f, -10f);
                    acc.sprite = WsTheme.SolidSprite();
                    acc.color = WsTheme.Accent;
                }

                // 标题栏分隔线
                if (bar.Find("WsDivider") == null)
                {
                    Image div = WsTheme.NewImage(bar, "WsDivider");
                    RectTransform rt = (RectTransform)div.transform;
                    rt.anchorMin = new Vector2(0f, 0f);
                    rt.anchorMax = new Vector2(1f, 0f);
                    rt.pivot = new Vector2(0.5f, 0f);
                    rt.sizeDelta = new Vector2(0f, 1f);
                    rt.anchoredPosition = Vector2.zero;
                    div.sprite = WsTheme.SolidSprite();
                    div.color = WsTheme.BorderPanel;
                    div.transform.SetAsLastSibling();
                }

                // 标题文字
                Transform titleT = bar.Find("Text Title");
                Text title = titleT != null ? titleT.GetComponent<Text>() : null;
                if (title != null)
                {
                    title.color = WsTheme.TextMain;
                    title.fontSize = 14;
                    title.fontStyle = FontStyle.Bold;
                    RectTransform trt = title.rectTransform;
                    trt.anchoredPosition = new Vector2(14f, -1f);
                }

                // 关闭按钮
                StyleIconButton(bar.Find("Button Close"), 30f);

                // 树区与搜索框、滚动条
                Transform sv = bar.Find("Scroll View");
                if (sv != null)
                {
                    RectTransform svRt = sv as RectTransform;
                    if (svRt != null && Mathf.Abs(svRt.anchoredPosition.y + 32f) > 0.5f)
                        svRt.anchoredPosition = new Vector2(svRt.anchoredPosition.x, -32f);

                    Image svImg = sv.GetComponent<Image>();
                    if (svImg != null)
                        WsTheme.Fill(svImg, WsTheme.Well);

                    Transform search = sv.Find("Search");
                    if (search != null)
                    {
                        Image sImg = search.GetComponent<Image>();
                        if (sImg != null)
                            WsTheme.Fill(sImg, WsTheme.Control);

                        // 搜索框下移，接住树区的底部
                        RectTransform srt = search as RectTransform;
                        if (srt != null && Mathf.Abs(srt.anchoredPosition.y - 50f) > 0.5f)
                            srt.anchoredPosition = new Vector2(srt.anchoredPosition.x, 50f);
                        if (search.Find("WsRing") == null)
                            WsTheme.AddRing(search, "WsRing", 0.5f, WsTheme.BorderControl);

                        if (_rowFont != null)
                        {
                            Text ph = search.Find("Placeholder") != null ? search.Find("Placeholder").GetComponent<Text>() : null;
                            if (ph != null)
                            {
                                ph.font = _rowFont;
                                ph.fontStyle = FontStyle.Normal;
                                ph.fontSize = 13;
                                ph.color = WsTheme.TextSub;
                            }
                            Text tx = search.Find("Text(XUAIGNORE)") != null ? search.Find("Text(XUAIGNORE)").GetComponent<Text>() : null;
                            if (tx != null)
                            {
                                tx.font = _rowFont;
                                tx.fontSize = 13;
                                tx.color = WsTheme.TextMain;
                            }
                        }
                    }

                    // 滚动条直接隐藏：右侧与底部腾出可阅读区，滚轮滚动仍然可用
                    _vsb = sv.Find("Scrollbar Vertical");
                    _hsb = sv.Find("Scrollbar Horizontal");
                    _viewport = sv.Find("Viewport") as RectTransform;
                    KeepScrollbarsHidden();
                }
            }

            // 底部工具按钮（含插件追加的 Button xxx）：在每轮循环里重复调用，
            // 因为其它插件可能在面板初始化之后才往面板里加按钮
            StyleToolButtons(panel);
        }

        private void StyleToolButtons(Transform panel)
        {
            // 工具按钮挂在 Image Bar 下面（与标题、关闭按钮同级），不是 Canvas Object List 的直接子物体
            Transform bar = panel.Find("Image Bar");
            Transform host = bar != null ? bar : panel;
            for (int i = 0; i < host.childCount; i++)
            {
                Transform child = host.GetChild(i);
                if (child.GetComponent<Button>() != null && child.GetComponent<Image>() != null)
                    StyleIconButton(child, 32f);
            }

            LayoutToolButtons(host);
        }

        /// <summary>
        /// 把工具按钮压成 32×32 的两排、右对齐密排。
        /// 按原生 y 分组（同一排 y 差小于 20），层内按 x 排序后从右往左重排，
        /// 所以插件追加的按钮也会自动归入对应行。
        /// </summary>
        private void LayoutToolButtons(Transform host)
        {
            List<RectTransform> buttons = new List<RectTransform>();
            for (int i = 0; i < host.childCount; i++)
            {
                Transform child = host.GetChild(i);
                if (child.name == "Button Close")
                    continue;
                if (child.GetComponent<Button>() == null || child.GetComponent<Image>() == null)
                    continue;
                buttons.Add((RectTransform)child);
            }
            if (buttons.Count == 0)
                return;

            // 第一轮按原生排版（上排先、同排从左到右）确定顺序；之后 y 已统一，按 x 排即可
            buttons.Sort(delegate (RectTransform a, RectTransform b)
            {
                int ya = Mathf.RoundToInt(-a.anchoredPosition.y);
                int yb = Mathf.RoundToInt(-b.anchoredPosition.y);
                if (ya != yb)
                    return ya.CompareTo(yb);
                return a.anchoredPosition.x.CompareTo(b.anchoredPosition.x);
            });

            // 材质编辑器是插件复用 route 按钮生成的，名字看不出语义：
            // 首次出现时用「名字含 clone 且最靠右」定位，找到后记住不再重算
            if (_meButton == null)
            {
                RectTransform best = null;
                for (int i = 0; i < buttons.Count; i++)
                {
                    RectTransform rt = buttons[i];
                    if (!rt.name.ToLowerInvariant().Contains("clone"))
                        continue;
                    if (best == null || rt.anchoredPosition.x > best.anchoredPosition.x)
                        best = rt;
                }
                if (best != null)
                    _meButton = best;
            }

            List<RectTransform> ordered = new List<RectTransform>();
            AddButtonsByName(ordered, buttons, "delete");
            AddButtonsByName(ordered, buttons, "parent");
            AddButtonsByName(ordered, buttons, "duplicate");
            AddButtonsByName(ordered, buttons, "mat");
            RectTransform meRect = _meButton as RectTransform;
            if (meRect != null && buttons.Contains(meRect) && !ordered.Contains(meRect))
                ordered.Add(meRect);
            AddButtonsByName(ordered, buttons, "folder");
            for (int i = 0; i < buttons.Count; i++)
            {
                if (!ordered.Contains(buttons[i]))
                    ordered.Add(buttons[i]);
            }

            float panelWidth = 350f;
            RectTransform hostRt = host as RectTransform;
            if (hostRt != null && hostRt.rect.width > 1f)
                panelWidth = hostRt.rect.width;

            const float pad = 6f;
            const float gap = 3f;
            const float y = -600f;
            int n = ordered.Count;
            float width = Mathf.Clamp((panelWidth - pad * 2f - gap * (n - 1)) / n, 18f, 32f);

            float x = pad;
            for (int i = 0; i < n; i++)
            {
                RectTransform rt = ordered[i];
                if (Mathf.Abs(rt.sizeDelta.x - width) > 0.5f || Mathf.Abs(rt.sizeDelta.y - width) > 0.5f)
                    rt.sizeDelta = new Vector2(width, width);

                Vector2 target = new Vector2(x, y);
                if ((rt.anchoredPosition - target).magnitude > 0.5f)
                    rt.anchoredPosition = target;
                x += width + gap;
            }
        }

        private static void AddButtonsByName(List<RectTransform> dest, List<RectTransform> source, string keyword)
        {
            for (int i = 0; i < source.Count; i++)
            {
                RectTransform rt = source[i];
                if (dest.Contains(rt))
                    continue;
                if (rt.name.ToLowerInvariant().Contains(keyword))
                    dest.Add(rt);
            }
        }

        /// <summary>
        /// 隐藏右侧与下侧两个滚动条，并把树区向右铺满；滚轮滚动不受影响。
        /// 原生在刷新树时会重新启用滚动条，所以每帧确认一次（已生效时是空操作）。
        /// </summary>
        private void KeepScrollbarsHidden()
        {
            HideScrollbar(_vsb);
            HideScrollbar(_hsb);

            if (_viewport != null && Mathf.Abs(_viewport.offsetMax.x + 8f) > 0.01f)
                _viewport.offsetMax = new Vector2(-8f, _viewport.offsetMax.y);

            // 树区向下延伸到搜索框上方（原本给水平滚动条留的那一行收回来）
            if (_viewport != null && Mathf.Abs(_viewport.offsetMin.y - 62f) > 0.01f)
                _viewport.offsetMin = new Vector2(_viewport.offsetMin.x, 62f);

            // 顶栏高度每帧确认（原生布局会把它改回去）
            if (_barRt != null && Mathf.Abs(_barRt.sizeDelta.y - 32f) > 0.5f)
                _barRt.sizeDelta = new Vector2(_barRt.sizeDelta.x, 32f);
        }

        /// <summary>
        /// 光 SetActive 不够：原生刷新树时会把滚动条重新打开。
        /// 这里连轨道与滑块的 Image 一起禁用，即使 GameObject 被重新激活也不会画出来。
        /// </summary>
        private static void HideScrollbar(Transform sb)
        {
            if (sb == null)
                return;

            if (sb.gameObject.activeSelf)
                sb.gameObject.SetActive(false);

            Image track = sb.GetComponent<Image>();
            if (track != null && track.enabled)
                track.enabled = false;

            Transform handle = sb.Find("Sliding Area/Handle");
            if (handle != null)
            {
                Image h = handle.GetComponent<Image>();
                if (h != null && h.enabled)
                    h.enabled = false;
            }
        }

        /// <summary>行点击：单击选中，双击展开/收起（直接调用原生箭头按钮的事件，保证与原生行为一致）。</summary>
        private void OnRowClicked(Transform row)
        {
            float now = Time.unscaledTime;
            int id = row.GetInstanceID();
            bool isDoubleClick = _lastClickRow == id && now - _lastClickTime < 0.35f;

            if (isDoubleClick)
            {
                _lastClickRow = 0;
                _lastClickTime = now;
                ToggleRow(row);
                return;
            }

            _lastClickRow = id;
            _lastClickTime = now;
            SelectRow(row);
        }

        private void SelectRow(Transform row)
        {
            // 转发给原生名字块的点击事件，而不是直接 SelectSingle：
            // 原生会自己判断 Ctrl / Shift，多选与范围选才能保留
            Transform nameT = row.Find("Select Button");
            if (nameT != null)
            {
                Button nameButton = nameT.GetComponent<Button>();
                if (nameButton != null)
                {
                    nameButton.onClick.Invoke();
                    return;
                }
            }

            TreeNodeObject node = row.GetComponent<TreeNodeObject>();
            if (node == null)
                return;

            if (_treeCtrl == null)
                GetSelection();
            if (_treeCtrl != null)
                _treeCtrl.SelectSingle(node);
        }

        private void ToggleRow(Transform row)
        {
            Transform open = row.Find("Open Tree");
            if (open == null)
                return;

            // 收起时连带把整棵子树也收起来；展开保持现状
            TreeNodeObject node = row.GetComponent<TreeNodeObject>();
            if (node != null && node.treeState == TreeNodeObject.TreeState.Open)
                CollapseDescendants(node);

            Button b = open.GetComponent<Button>();
            if (b != null)
                b.onClick.Invoke();
        }

        /// <summary>
        /// 递归把子孙节点折起来。
        /// 直接调用原生 TreeNodeObject.SetTreeState(Close)：它内部就是 OnClickState 的同一段逻辑
        /// （写 m_TreeState + 换三角贴图 + SetVisibleLoop 隐藏整条子树），
        /// 所以字段与界面始终一致；且不依赖子行是否可见、按钮是否可点，避免「有时候第一层不收」。
        /// </summary>
        private void CollapseDescendants(TreeNodeObject node)
        {
            if (node == null || node.child == null)
                return;

            for (int i = 0; i < node.child.Count; i++)
            {
                TreeNodeObject child = node.child[i];
                if (child == null)
                    continue;

                if (child.treeState == TreeNodeObject.TreeState.Open)
                    child.SetTreeState(TreeNodeObject.TreeState.Close);

                // 先关掉自己这一层再往下走：关掉时整条子树已被隐藏，但字段仍是各自的状态
                CollapseDescendants(child);
            }
        }

        private Transform FindRow(TreeNodeObject node)
        {
            if (_content == null)
                return null;

            for (int i = 0; i < _content.childCount; i++)
            {
                Transform row = _content.GetChild(i);
                if (!row.gameObject.activeSelf)
                    continue;
                TreeNodeObject n = row.GetComponent<TreeNodeObject>();
                if (ReferenceEquals(n, node))
                    return row;
            }
            return null;
        }

        /// <summary>每帧遍历活跃行，只做几何与指示器维护（颜色/文字仍由 0.4 秒的轮次处理）。</summary>
        private void MaintainRows()
        {
            if (_content == null)
                return;

            TreeNodeObject[] selection = null;
            int index = 0;
            for (int i = 0; i < _content.childCount; i++)
            {
                Transform row = _content.GetChild(i);
                if (!row.gameObject.activeSelf)
                    continue;

                MaintainRow(row);

                // 新行（以及折叠后被重新启用的行）立刻套样式，不用等 0.4 秒轮次，避免闪一下原生外观
                if (_styledRows.Add(row.GetInstanceID()))
                {
                    if (selection == null)
                        selection = GetSelection();
                    StyleRow(row, index, selection);
                }
                index++;
            }
        }

        private void MaintainRow(Transform row)
        {
            // 只做缩进压缩这一项轻量维护（无 Find、无尺寸写入），每帧成本可忽略
            CompressIndent(row);
        }

        // 兼容旧调用名
        private void CompressRows()
        {
            MaintainRows();
        }

        /// <summary>
        /// 工具按钮 / 关闭按钮：原生按钮的 Image 就是图标本身（sp_sn_*），
        /// 所以把按钮自身改造成深色底，图标搬到子物体上缩到 66%，再补 1px 边框。
        /// </summary>
        private void StyleIconButton(Transform btn, float size)
        {
            if (btn == null)
                return;
            Image img = btn.GetComponent<Image>();
            if (img == null)
                return;
            Button button = btn.GetComponent<Button>();

            if (btn.Find("WsRing") == null)
            {
                Sprite iconSprite = img.sprite;
                Color iconColor = img.color;
                bool native = iconSprite != null && !string.IsNullOrEmpty(iconSprite.name) && iconSprite.name.StartsWith("sp_sn_");

                if (native)
                {
                    // 原生按钮：按钮自身改作底，图标搬到子物体，按按钮尺寸铺满
                    img.sprite = WsTheme.WhiteSprite();
                    img.type = Image.Type.Sliced;
                    img.color = WsTheme.Control;

                    Image icon = WsTheme.NewImage(btn, "WsIcon");
                    RectTransform irt = (RectTransform)icon.transform;
                    irt.anchorMin = new Vector2(0.5f, 0.5f);
                    irt.anchorMax = new Vector2(0.5f, 0.5f);
                    irt.pivot = new Vector2(0.5f, 0.5f);
                    irt.sizeDelta = new Vector2(size, size);
                    irt.anchoredPosition = Vector2.zero;
                    icon.sprite = iconSprite;
                    icon.color = iconColor;
                }
                // 非标准贴图（插件按钮，图标自带底色与文字）：不能垫底，
                // 子物体永远画在父级图形之上，垫底会把图标盖掉。只补边框。

                WsTheme.AddRing(btn, "WsRing", 0.5f, WsTheme.BorderControl);
            }

            // 按钮可能被压到 32，图标按实际尺寸同步缩放
            Transform iconT = btn.Find("WsIcon");
            if (iconT != null)
            {
                RectTransform irt = (RectTransform)iconT;
                RectTransform brt = (RectTransform)btn;
                float inner = Mathf.Min(brt.sizeDelta.x, brt.sizeDelta.y);
                float s = Mathf.Max(18f, inner);
                if (Mathf.Abs(irt.sizeDelta.x - s) > 0.5f)
                    irt.sizeDelta = new Vector2(s, s);
            }

            if (button != null)
            {
                ColorBlock cb = button.colors;
                cb.normalColor = Color.white;
                cb.highlightedColor = new Color(1.14f, 1.14f, 1.14f, 1f);
                cb.pressedColor = new Color(0.86f, 0.86f, 0.86f, 1f);
                cb.selectedColor = Color.white;
                cb.disabledColor = new Color(0.62f, 0.62f, 0.62f, 0.5f);
                cb.fadeDuration = 0.1f;
                button.colors = cb;
            }
        }

        #endregion

        #region 树行

        private void StyleRows(Transform panel)
        {
            if (panel == null)
                return;

            Transform content = _content != null ? _content : panel.Find(ContentPath);
            if (content == null)
                return;

            TreeNodeObject[] selection = GetSelection();
            int index = 0;
            for (int i = 0; i < content.childCount; i++)
            {
                Transform row = content.GetChild(i);
                if (!row.gameObject.activeSelf)
                    continue;
                StyleRow(row, index, selection);
                index++;
            }

            UpdateEmptyHint(content.parent, index);

            // 首次出现活跃行时写一份行信息，便于核对类型判定（人物 / 文件夹 / 道具）
            if (!_rowsLogged && index > 0)
            {
                _rowsLogged = true;
                WriteRowLog(content);
            }
        }

        private static string DotInfo(Transform row)
        {
            Transform openT = row.Find("Open Tree");
            if (openT == null)
                return "-";
            RectTransform rt = (RectTransform)openT;
            Image img = openT.GetComponent<Image>();
            return "pos=" + rt.anchoredPosition.x.ToString("F1") + "," + rt.anchoredPosition.y.ToString("F1")
                 + " size=" + rt.sizeDelta.x.ToString("F1") + "x" + rt.sizeDelta.y.ToString("F1")
                 + " sprite=" + (img != null && img.sprite != null ? img.sprite.name : "null")
                 + " active=" + openT.gameObject.activeSelf;
        }

        private static string VisInfo(Transform row)
        {
            Transform visT = row.Find("Visible");
            if (visT == null)
                return "-";
            RectTransform rt = (RectTransform)visT;
            Image img = visT.GetComponent<Image>();
            return "pos=" + rt.anchoredPosition.x.ToString("F1") + " size=" + rt.sizeDelta.x.ToString("F1")
                 + " sprite=" + (img != null && img.sprite != null ? img.sprite.name : "null")
                 + " active=" + visT.gameObject.activeSelf;
        }

        private static string KidsInfo(Transform row)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < row.childCount; i++)
            {
                Transform c = row.GetChild(i);
                RectTransform rt = c as RectTransform;
                Image img = c.GetComponent<Image>();
                sb.Append(c.name)
                  .Append('(').Append(rt != null ? rt.anchoredPosition.x.ToString("F0") + "," + rt.anchoredPosition.y.ToString("F0") : "-")
                  .Append(' ').Append(rt != null ? rt.sizeDelta.x.ToString("F0") + "x" + rt.sizeDelta.y.ToString("F0") : "-")
                  .Append(" spr=").Append(img != null && img.sprite != null ? img.sprite.name : "-")
                  .Append(" en=").Append(img != null ? img.enabled.ToString() : "-")
                  .Append(" act=").Append(c.gameObject.activeSelf)
                  .Append(") ");
            }
            return sb.ToString();
        }

        private static string NameInfo(Transform row)
        {
            Transform nameT = row.Find("Select Button");
            if (nameT == null)
                return "-";
            RectTransform rt = (RectTransform)nameT;
            Image img = nameT.GetComponent<Image>();
            Transform textT = nameT.Find("Text");
            RectTransform trt = textT != null ? (RectTransform)textT : null;
            return "pos=" + rt.anchoredPosition.x.ToString("F1") + "," + rt.anchoredPosition.y.ToString("F1")
                 + " size=" + rt.sizeDelta.x.ToString("F1") + "x" + rt.sizeDelta.y.ToString("F1")
                 + " imgEnabled=" + (img != null ? img.enabled.ToString() : "null")
                 + " imgSprite=" + (img != null && img.sprite != null ? img.sprite.name : "null")
                 + " textPos=" + (trt != null ? trt.anchoredPosition.x.ToString("F1") + "," + trt.anchoredPosition.y.ToString("F1") : "-");
        }

        private void WriteRowLog(Transform content)
        {
            try
            {
                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                for (int i = 0; i < content.childCount; i++)
                {
                    Transform row = content.GetChild(i);
                    if (!row.gameObject.activeSelf)
                        continue;

                    TreeNodeObject node = row.GetComponent<TreeNodeObject>();
                    string kind = "-";
                    int children = -1;
                    if (node != null)
                    {
                        children = node.child != null ? node.child.Count : 0;
                        if (_studio == null)
                            _studio = Studio.Studio.Instance;
                        if (_studio != null && _studio.dicInfo != null)
                        {
                            ObjectCtrlInfo info = null;
                            if (_studio.dicInfo.TryGetValue(node, out info) && info != null)
                                kind = info.GetType().Name;
                        }
                    }

                    Color c = Color.white;
                    Transform nameT = row.Find("Select Button");
                    if (nameT != null)
                    {
                        Image im = nameT.GetComponent<Image>();
                        if (im != null)
                            c = im.color;
                    }

                    sb.AppendLine("row=" + (node != null ? node.textName : row.name)
                        + " | kind=" + kind
                        + " | typeColor=" + c.r.ToString("F2") + "," + c.g.ToString("F2") + "," + c.b.ToString("F2")
                        + " | children=" + children
                        + " | rowX=" + ((RectTransform)row).anchoredPosition.x.ToString("F1")
                        + " | rowH=" + ((RectTransform)row).rect.height.ToString("F1")
                        + " | dot=" + DotInfo(row)
                        + " | vis=" + VisInfo(row)
                        + " | name=" + NameInfo(row)
                        + " | kids=" + KidsInfo(row));
                }

                string path = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "workspace_rows.txt");
                System.IO.File.WriteAllText(path, sb.ToString(), new System.Text.UTF8Encoding(true));
                Log.LogInfo("Workspace row log written to " + path);
            }
            catch (System.Exception e)
            {
                Log.LogWarning("row log failed: " + e.Message);
            }
        }

        private void StyleRow(Transform row, int index, TreeNodeObject[] selection)
        {
            MaintainRow(row);

            Transform bgT = row.Find("WsRowBg");
            Image bg = bgT != null ? bgT.GetComponent<Image>() : null;
            if (bg == null)
                bg = WsTheme.AddRowBackground(row, "WsRowBg", WsTheme.RowA);

            // 选中描边不再使用（那圈描边在窄行上会被拉成竖条，看着像错位），只用行底色表达选中
            Transform ringT = row.Find("WsRowRing");
            if (ringT != null && ringT.gameObject.activeSelf)
                ringT.gameObject.SetActive(false);

            // 行底向右多伸一截：原生给的 Node 宽度有时比文字还短（根节点常见），拉伸后再由树区裁切
            RectTransform bgRt = (RectTransform)bg.transform;
            if (bgRt.offsetMax.x < 400f)
                bgRt.offsetMax = new Vector2(500f, bgRt.offsetMax.y);
            if (Mathf.Abs(bgRt.offsetMin.x) > 0.01f)
                bgRt.offsetMin = new Vector2(0f, bgRt.offsetMin.y);

            TreeNodeObject node = row.GetComponent<TreeNodeObject>();
            bool selected = node != null && selection != null && System.Array.IndexOf(selection, node) >= 0;

            // 整行可点：行底自身当按钮（勾选框、箭头、名字块在上层，优先命中，不会被抢）
            bg.raycastTarget = true;
            Button rowButton = bg.gameObject.GetComponent<Button>();
            if (rowButton == null)
            {
                rowButton = bg.gameObject.AddComponent<Button>();
                rowButton.transition = Selectable.Transition.None;
            }
            rowButton.onClick.RemoveAllListeners();
            Transform rowRef = row;
            rowButton.onClick.AddListener(delegate { OnRowClicked(rowRef); });

            // 名字块：取类型色（只看 RGB，色块本体不绘制），用行底色与左侧色条表达类型
            Transform nameT = row.Find("Select Button");
            Color typeColor = Color.white;
            Image nameImg = null;
            if (nameT != null)
            {
                nameImg = nameT.GetComponent<Image>();
                if (nameImg != null)
                {
                    Color c = nameImg.color;
                    typeColor = new Color(c.r, c.g, c.b, 1f);
                }
            }

            Color baseRow = index % 2 == 0 ? WsTheme.RowA : WsTheme.RowB;

            string kind = GetObjectKind(node);
            bool isCharacter = kind != null && kind.IndexOf("Char", System.StringComparison.OrdinalIgnoreCase) >= 0;
            bool isFolder = !isCharacter && kind != null && kind.IndexOf("Folder", System.StringComparison.OrdinalIgnoreCase) >= 0;

            Color fill;
            Color tagColor;
            if (isCharacter)
            {
                // 人物统一一套色：暗粉底 + 亮粉类型条
                fill = WsTheme.CharRowFill;
                tagColor = WsTheme.CharTag;
            }
            else
            {
                // 文件夹行底庄得更暗（占位大、数量多，太亮会很吵）；类型条统一提亮，保证一眼可见
                float mix = isFolder ? 0.12f : 0.28f;
                fill = Color.Lerp(baseRow, typeColor, mix);
                tagColor = WsTheme.Brighten(typeColor);
            }

            bg.color = selected ? WsTheme.SelFill : fill;

            // 左侧类型色条已去掉（它跨行、和原生引导线打架），类型区分只靠整行底色
            Transform tagT = row.Find("WsRowTag");
            if (tagT != null && tagT.gameObject.activeSelf)
                tagT.gameObject.SetActive(false);

            if (nameT != null)
            {
                // 名字块保留原生绘制（第二个绿色勾选框），颜色与文字交给原生，我们不写色，避免闪烁
                if (nameImg != null && !nameImg.enabled)
                    nameImg.enabled = true;

                Transform textT = nameT.Find("Text");
                Text text = textT != null ? textT.GetComponent<Text>() : null;
                if (text != null)
                {
                    text.color = WsTheme.TextMain;
                    text.fontSize = 13;
                    if (_rowFont != null)
                        text.font = _rowFont;

                    // 文字本身接点击：单击选中、双击展开收起
                    text.raycastTarget = true;
                    Button textButton = text.gameObject.GetComponent<Button>();
                    if (textButton == null)
                    {
                        textButton = text.gameObject.AddComponent<Button>();
                        textButton.transition = Selectable.Transition.None;
                    }
                    textButton.onClick.RemoveAllListeners();
                    Transform rowRefText = row;
                    textButton.onClick.AddListener(delegate { OnRowClicked(rowRefText); });
                }
            }

            // 展开/收起沿用原生三角；在它前面插一个 PointerDown 钩子，收起时连带收起整棵子树
            EnsureOpenHook(row);
        }

        /// <summary>给原生展开按钮挂一次 PointerDown 钩子：展开→收起时先把子孙节点全部折起来。</summary>
        private void EnsureOpenHook(Transform row)
        {
            Transform openT = row.Find("Open Tree");
            if (openT == null)
                return;
            if (!_openHooked.Add(openT.GetInstanceID()))
                return;

            EventTrigger trigger = openT.gameObject.GetComponent<EventTrigger>();
            if (trigger == null)
                trigger = openT.gameObject.AddComponent<EventTrigger>();

            EventTrigger.Entry entry = new EventTrigger.Entry();
            entry.eventID = EventTriggerType.PointerDown;
            Transform rowRef = row;
            entry.callback.AddListener(delegate (BaseEventData data)
            {
                CollapseIfOpen(rowRef);
            });
            trigger.triggers.Add(entry);
            DebugLog("hook added on " + row.name + " triggers=" + trigger.triggers.Count);
        }

        private void CollapseIfOpen(Transform row)
        {
            TreeNodeObject node = row.GetComponent<TreeNodeObject>();
            string name = node != null ? node.textName : row.name;
            bool isOpen = node != null && node.treeState == TreeNodeObject.TreeState.Open;
            DebugLog("pointerdown row=" + name + " isOpen=" + isOpen);
            if (isOpen)
                CollapseDescendants(node);
        }

        private static void DebugLog(string msg)
        {
            try
            {
                string path = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "workspace_debug.txt");
                System.IO.File.AppendAllText(path, msg + "\n", new System.Text.UTF8Encoding(false));
            }
            catch
            {
            }
        }

        /// <summary>把子元素下移到新行高的垂直中心（原生原本贴顶）。</summary>
        private static void ShiftY(Transform t, float dy)
        {
            RectTransform rt = t as RectTransform;
            if (rt == null)
                return;
            if (Mathf.Abs(rt.anchoredPosition.y - dy) > 0.01f)
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, dy);
        }

        /// <summary>根据 Studio 的对象表取类型名（OCICharFemale / OCIFolder / OCIItem ...）。</summary>
        private string GetObjectKind(TreeNodeObject node)
        {
            if (node == null)
                return null;

            if (_studio == null)
                _studio = Studio.Studio.Instance;
            if (_studio == null || _studio.dicInfo == null)
                return null;

            ObjectCtrlInfo info = null;
            if (!_studio.dicInfo.TryGetValue(node, out info) || info == null)
                return null;

            return info.GetType().Name;
        }

        /// <summary>
        /// 行被复用时原生会重设类型色，所以先判断“当前色是否还是我们上次写的”，
        /// 不是就当成新的原始色重新混合，避免反复压暗越来越黑。
        /// </summary>
        private void ApplyTypeColor(Image img)
        {
            int id = img.GetInstanceID();
            Color current = img.color;

            Color applied;
            if (_typeApplied.TryGetValue(id, out applied) && WsTheme.Approx(current, applied))
            {
                // 没被外部改过
            }
            else
            {
                _typeBase[id] = current;
            }

            Color baseColor;
            if (!_typeBase.TryGetValue(id, out baseColor))
                baseColor = current;

            Color mixed = WsTheme.DimTypeColor(baseColor);
            img.color = mixed;
            _typeApplied[id] = mixed;
        }

        /// <summary>
        /// 原生每级缩进约 30px，深层节点会把文字推到面板右半边。
        /// 这里记住行自己“原始的 x”，再按 IndentScale 压小；
        /// 原生重新排版时会改 x，所以先比对再更新基准值，避免反复缩放。
        /// </summary>
        private void CompressIndent(Transform row)
        {
            RectTransform rt = row as RectTransform;
            if (rt == null)
                return;

            int id = row.GetInstanceID();
            float current = rt.anchoredPosition.x;

            float applied;
            if (_rowXApplied.TryGetValue(id, out applied) && Mathf.Abs(current - applied) < 0.5f)
            {
                // 仍然是我们上次写的值，原始 x 不动
            }
            else
            {
                _rowXBase[id] = current;
            }

            float baseX;
            if (!_rowXBase.TryGetValue(id, out baseX))
                baseX = current;

            float newX = baseX * IndentScale;
            if (Mathf.Abs(current - newX) > 0.01f)
                rt.anchoredPosition = new Vector2(newX, rt.anchoredPosition.y);
            _rowXApplied[id] = newX;
        }

        private TreeNodeObject[] GetSelection()
        {
            if (_treeCtrl == null)
                _treeCtrl = UnityEngine.Object.FindObjectOfType<TreeNodeCtrl>();
            return _treeCtrl != null ? _treeCtrl.selectNodes : null;
        }

        private void UpdateEmptyHint(Transform viewport, int activeRows)
        {
            if (viewport == null)
                return;

            Transform hint = viewport.Find("WsEmptyHint");
            if (activeRows > 0)
            {
                if (hint != null && hint.gameObject.activeSelf)
                    hint.gameObject.SetActive(false);
                return;
            }

            if (hint == null)
            {
                GameObject go = new GameObject("WsEmptyHint", typeof(RectTransform));
                go.transform.SetParent(viewport, false);
                Text text = go.AddComponent<Text>();
                if (_rowFont != null)
                    text.font = _rowFont;
                text.fontSize = 12;
                text.alignment = TextAnchor.UpperCenter;
                text.color = WsTheme.TextSub;
                text.raycastTarget = false;
                text.text = "场景里还没有对象";
                RectTransform rt = (RectTransform)go.transform;
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.sizeDelta = new Vector2(0f, 24f);
                rt.anchoredPosition = new Vector2(0f, -28f);
                hint = go.transform;
            }

            if (!hint.gameObject.activeSelf)
                hint.gameObject.SetActive(true);
        }

        #endregion
    }
}
