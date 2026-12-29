// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using System.Linq;
using KKAPI.Studio;
using Studio;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    // 0.20.1: GUILayout without its garbage
    using GUILayout = Lay;
    using static Lay;

    /// <summary>
    /// The window, built like BubbleBody's. At the top: counts and time, the goo being edited (◄ ►, + New, Remove), the
    /// action buttons with their Timeline keys. On the left the pages, each made of sections that fold; on the right the
    /// presets; at the bottom what the control under the mouse does.
    ///
    /// Its height follows the open page. The height is worked out once a frame, before the frame's first event, and
    /// never while a mouse button is held in it: within a frame every event sees the same window (no flicker).
    /// </summary>
    internal class GooWindow : MonoBehaviour
    {
        private const int WindowId = 0x53474F4F;
        private const float TitleH = 20f, LeftW = 110f, RightW = 190f, MinPage = 240f;
        private const float Grip = 34f;            // the corner to resize from: within the line of help at the foot of the window

        internal static GooWindow Instance;
        public static bool Visible;
        internal static Emitter Selected;
        /// <summary>The two-point string open on the Surfaces page.</summary>
        internal static GooPair SelectedPair;
        internal readonly PaintTool Paint = new PaintTool();

        private Rect _rect = new Rect(160, 60, 900, 640);
        private Vector2 _scroll, _scrollR;
        private int _tab;
        private bool _confirmSave;
        internal static readonly string[] Pages = { "源头", "喷射", "丝线", "附着", "外观", "表面", "时间轴", "速度" };
        private string _newPreset = "", _newLook = "";
        private LineRenderer[] _arrow;

        // the height: the window without its page (measured), the open page's list (measured), the most the corner allows
        private float _fixed = 300f, _fixedNext = 300f, _content = 300f, _contentNext = 300f;
        private float _userMaxH = 4000f;
        private float _before = -1f;       // the height before the last change: one that flips straight back to it is not taken
        private int _changedAt = -10, _flips;
        private bool _swing;
        private int _fitFrame = -1;
        private bool _held, _sizing, _resize;
        private Vector2 _sizeMouse;
        private Rect _sizeStart;
        private float _newW, _newH;
        private static int _forceNext = -1;

        /// <summary>Messages go to the window's top line, where they fade.</summary>
        private string _status { set { GooUI.Say(value); } }

        /// <summary>For tests: the window as it is, and a log of what each event drew with (frame, event, rect, page).</summary>
        internal Rect WindowRect => _rect;
        internal static List<string> EventLog;
        /// <summary>For the tests: what the Surfaces page drew in each event (source, keys, scroll, page and content height).</summary>
        internal static List<string> SurfaceLog;
        internal static int TestFold = -1;

        internal static void Create()
        {
            if (Instance != null) return;
            var go = new GameObject("GooWindow");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<GooWindow>();
            Instance.Paint.PairStill = GooPlugin.PairStill.Value;
            Instance.Paint.PairBend = GooPlugin.PairBend.Value;
            Instance.Paint.PairSwing = GooPlugin.PairSwing.Value;
        }

        private bool OverWindow => Visible && _rect.Contains(new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y));

        // 汉化版: BepInEx 的 KeyboardShortcut.IsDown 太挑——只要按着别的任意键、用右侧 Ctrl/Alt、或三键快按(主键按下那帧修饰键已松开)就不响应。
        // 这里改为: 主键按下 且 修饰键此刻或最近几帧内按着; 左右 Ctrl/Alt/Shift 通用; 不管其他键。
        private const int ModGrace = 3;
        private int _ctrlAt = -99, _altAt = -99, _shiftAt = -99;

        private bool HotkeyDown()
        {
            int f = Time.frameCount;
            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) _ctrlAt = f;
            if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) _altAt = f;
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) _shiftAt = f;
            var k = GooPlugin.WindowHotkey.Value;
            if (k.MainKey == KeyCode.None || !Input.GetKeyDown(k.MainKey)) return false;
            foreach (var m in k.Modifiers)
            {
                bool ok;
                if (m == KeyCode.LeftControl || m == KeyCode.RightControl) ok = _ctrlAt >= f - ModGrace;
                else if (m == KeyCode.LeftAlt || m == KeyCode.RightAlt) ok = _altAt >= f - ModGrace;
                else if (m == KeyCode.LeftShift || m == KeyCode.RightShift) ok = _shiftAt >= f - ModGrace;
                else ok = Input.GetKey(m);
                if (!ok) return false;
            }
            return true;
        }

        private void Update()
        {
            if (HotkeyDown()) Visible = !Visible;
            var sys = GooSystem.Instance;
            if (Selected != null && !sys.Emitters.Contains(Selected)) Selected = null;
            if (Selected == null && sys.Emitters.Count > 0) Selected = sys.Emitters[0];
            Listed(sys);
            bool over = OverWindow;
            if (_undoFrame != Time.frameCount && TakesUndo) { _undoFrame = Time.frameCount; UndoStroke(sys); }
            long pt = Prof.Now;
            Paint.Update(sys, Selected, over || !Visible);
            Prof.Lap(Prof.Brush, pt);
            if (Paint.NewPuddle != null)
            {
                // 0.20.0: painted on from here: its own page has the brush too
                Selected = Paint.NewPuddle; Paint.NewPuddle = null;
                _tab = 1; _scroll = Vector2.zero;
                _status = Selected.Name + " 已创建在它自己的文件夹上。在它上面继续绘制可以把它变大。";
            }
            if (Paint.Refused != null) { _status = Paint.Refused; Paint.Refused = null; }
            CameraGuard.SetSuspended(over || _held || _sizing || (Visible && Paint.TakesMouse));
            if (Visible) WindowBlocker.Cover(_rect); else WindowBlocker.Hide();
            Arrows(sys);
        }

        private int _undoFrame = -1;

        /// <summary>0.19.0: Ctrl+Z takes back a stroke of the brush now (Studio's own undo then waits).</summary>
        internal bool TakesUndo
        {
            get
            {
                if (_undoFrame == Time.frameCount) return true;
                var sys = GooSystem.Instance;
                if (!Visible || !Paint.On || sys == null || (sys.Strokes.Count == 0 && !Paint.Drawing) || sys.Rec.Playing(sys)) return false;
                if (!Input.GetKeyDown(KeyCode.Z) || !(Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))) return false;
                return !Input.GetKey(KeyCode.LeftShift) && !Input.GetKey(KeyCode.RightShift) && !Singleton<Studio.Studio>.Instance.isInputNow;
            }
        }

        internal void UndoStroke(GooSystem sys)
        {
            string was = Paint.Undo(sys);
            // the puddle it made is gone: back to the source it was painted from
            if (Selected != null && !sys.Emitters.Contains(Selected)) Selected = sys.Strokes.Back != null && sys.Emitters.Contains(sys.Strokes.Back) ? sys.Strokes.Back : null;
            _status = was != null ? "已撤销最近 " + was + " 笔。" : "没有可撤销的笔画。";
        }

        private int _listed;

        /// <summary>Another goo, or another one open: Timeline's list is redrawn, because it lists what is open here.</summary>
        private void Listed(GooSystem sys)
        {
            int h = sys.Emitters.Count * 100003 + (Selected != null ? Selected.Id : 0);
            foreach (var e in sys.Emitters) unchecked { h = h * 31 + (e.Name ?? "").GetHashCode(); }
            if (h == _listed) return;
            _listed = h;
            if (TimelineClock.Installed) TimelineKeys.Refresh();
        }

        private void OnDisable()
        {
            CameraGuard.SetSuspended(false);
            WindowBlocker.Hide();
        }

        /// <summary>Markers on the two ends: only while the window is open, never in a capture.</summary>
        private void Arrows(GooSystem sys)
        {
            bool show = Visible && Selected != null && !sys.Capturing;
            if (_arrow == null)
            {
                var sh = show ? Shader.Find("Sprites/Default") : null;
                if (sh == null) return;
                var mat = new Material(sh);
                _arrow = new LineRenderer[2];
                for (int i = 0; i < 2; i++)
                {
                    var go = new GameObject("stringgoo_marker" + i) { layer = 10 };
                    go.transform.SetParent(transform, false);
                    _arrow[i] = go.AddComponent<LineRenderer>();
                    _arrow[i].sharedMaterial = mat;
                    _arrow[i].startColor = _arrow[i].endColor = i == 0 ? new Color(0.3f, 0.9f, 1f) : new Color(0.6f, 1f, 0.4f);
                    _arrow[i].startWidth = 0.004f; _arrow[i].endWidth = 0.0005f;
                    _arrow[i].positionCount = 2;
                }
            }
            for (int i = 0; i < 2; i++)
            {
                var p = show ? (i == 0 ? Selected.Src : Selected.Second) : null;
                _arrow[i].enabled = p != null && p.Ok;
                if (!_arrow[i].enabled) continue;
                _arrow[i].SetPosition(0, p.Pos);
                _arrow[i].SetPosition(1, p.Pos + p.Dir * 0.07f);
            }
        }

        // ------------------------------------------------------------------ the window and its height

        private void OnGUI()
        {
            if (!Visible) return;
            long pt = Prof.Now;
            Gui();
            Prof.Lap(Prof.Window, pt);
        }

        private void Gui()
        {
            GooUI.Styles();
            var ev = Event.current;
            if (ev.rawType == EventType.MouseUp) { _held = false; LetGo(); }
            // the frame's first event: the height for the whole frame
            if (ev.type == EventType.Layout && Time.frameCount != _fitFrame) { _fitFrame = Time.frameCount; Fit(); }
            if (Paint.On && Paint.HasHit && ev.type == EventType.Repaint) Ring(Paint.At, Paint.Normal, Paint.Radius);
            if (ev.type == EventType.Repaint) PairRings();
            _rect = GUI.Window(WindowId, _rect, _drawIt ?? (_drawIt = Draw), Title(), GooUI.Win);
            if (_resize)
            {
                // the corner dragged: the window follows the mouse, and the height dragged to is the most it grows to
                _resize = false;
                _rect.width = _newW;
                _rect.height = _newH;
                _userMaxH = _newH;
            }
        }

        private GUI.WindowFunction _drawIt;
        private string _title = "", _keyText = "";
        private BepInEx.Configuration.KeyboardShortcut _titleKey;

        private string Title()
        {
            var k = GooPlugin.WindowHotkey.Value;
            if (_title == "" || !k.Equals(_titleKey))
            {
                _titleKey = k;
                _keyText = k.ToString();
                _title = GooPlugin.Name + " " + GooPlugin.Version + "  (" + _keyText + "）";
            }
            return _title;
        }

        /// <summary>Where a two-point string is being put (its first point), and the two ends of the one open.</summary>
        private void PairRings()
        {
            var sys = GooSystem.Instance;
            if (sys == null) return;
            if (Paint.On && Paint.HasFirst) Ring(Paint.First.Point, Paint.First.Normal, 0.006f);
            var p = SelectedPair;
            if (p == null || !sys.Pairs.List.Contains(p) || Pages[_tab] != "表面") return;
            var S = sys.Strands;
            foreach (int i in new[] { p.A[0], p.B[0] })
                if (i >= 0 && i < S.NCount && S.N[i].St == Ns.Stuck) Ring(S.N[i].P, S.N[i].N, Mathf.Max(0.004f, 1.6f * S.N[i].R));
        }

        /// <summary>The paint brush: a ring of dots on the surface under the mouse.</summary>
        private static void Ring(Vector3 at, Vector3 n, float r)
        {
            var cam = GooSystem.SceneCamera();
            if (cam == null || n.sqrMagnitude < 0.5f) return;
            Vector3 t1 = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized, t2 = Vector3.Cross(n, t1);
            var was = GUI.color;
            for (int k = 0; k < 40; k++)
            {
                float a = k * 6.2832f / 40f;
                Vector3 sp = cam.WorldToScreenPoint(at + (t1 * Mathf.Cos(a) + t2 * Mathf.Sin(a)) * r + n * 0.001f);
                if (sp.z <= 0f) continue;
                float x = sp.x, y = Screen.height - sp.y;
                GUI.color = new Color(0f, 0f, 0f, 0.6f);
                GUI.DrawTexture(new Rect(x - 1.5f, y - 1.5f, 3f, 3f), Texture2D.whiteTexture);
                GUI.color = new Color(1f, 1f, 1f, 0.9f);
                GUI.DrawTexture(new Rect(x - 0.5f, y - 0.5f, 1f, 1f), Texture2D.whiteTexture);
            }
            GUI.color = was;
        }

        /// <summary>The height for this frame, from what the last frame measured; not while a mouse button is held in the window.</summary>
        private void Fit()
        {
            _fixed = _fixedNext;
            _content = _contentNext;
            if (!Input.GetMouseButton(0) && !Input.GetMouseButton(1)) { _held = false; LetGo(); }
            if (_held || _sizing) return;
            float most = Mathf.Max(300f, Mathf.Min(_userMaxH, Screen.height - 8f));
            // the scroll view's own padding too, or a page that just fits shows a scrollbar
            float pad = GUI.skin != null ? GUI.skin.scrollView.padding.vertical + GUI.skin.scrollView.border.vertical : 0f;
            float want = Mathf.Clamp(_fixed + Mathf.Max(_content + 4f + pad, MinPage), 300f, most);
            if (Mathf.Abs(want - _rect.height) > 2f)
            {
                // 0.7.1: a size swinging to and fro every frame (back to the one before, several times running): the taller
                // one stays. A single change back (a page or a fold that changed a frame late) is still taken.
                bool back = Mathf.Abs(want - _before) <= 2f;
                if (_swing && back) want = _rect.height;      // still between the same two: stays
                else
                {
                    _swing = false;
                    _flips = back && Time.frameCount - _changedAt <= 2 ? _flips + 1 : 0;
                    if (_flips >= 3) { _swing = true; want = Mathf.Max(want, _rect.height); }
                }
                if (Mathf.Abs(want - _rect.height) > 2f)
                {
                    _before = _rect.height;
                    _changedAt = Time.frameCount;
                    _rect.height = want;
                }
            }
            // kept on the screen: moved up rather than made shorter
            if (_rect.yMax > Screen.height) _rect.y = Mathf.Max(0f, Screen.height - _rect.height);
            _rect.x = Mathf.Clamp(_rect.x, 60f - _rect.width, Screen.width - 60f);
        }

#if !KKS
        /// <summary>KK draws plugin windows without the step from linear light to screen colours: grey comes out nearly
        /// black, and buttons and slider tracks could not be seen. On for this window only.</summary>
        private void Draw(int id)
        {
            bool was = GL.sRGBWrite;
            GL.sRGBWrite = true;
            try { DrawAll(id); }
            finally { GL.sRGBWrite = was; }
        }

        private void DrawAll(int id)
#else
        private void Draw(int id)
#endif
        {
            var ev = Event.current;
            long pt = Prof.Now;
            NewEvent();
            if (ev.type == EventType.MouseDown) _held = true;
            var sys = GooSystem.Instance;
            float pageH = Mathf.Max(MinPage, _rect.height - _fixed);
            if (EventLog != null) EventLog.Add(Time.frameCount + " " + ev.type + " " + _rect.x.ToString("0") + " " + _rect.y.ToString("0") + " " + _rect.width.ToString("0") + " " + _rect.height.ToString("0") + " " + pageH.ToString("0"));

            GUILayout.BeginArea(new Rect(6f, TitleH, _rect.width - 12f, _rect.height - TitleH - 4f));
            GUILayout.BeginVertical();
            Header(sys);
            EditBar(sys);
            ActionBar(sys);

            GUILayout.BeginHorizontal();
            // the pages
            GUILayout.BeginVertical(GUILayout.Width(LeftW));
            if (!PageShown(_tab)) _tab = 0;
            for (int i = 0; i < Pages.Length; i++)
            {
                if (!PageShown(i)) continue;
                if (GUILayout.Button(PageLabel(i), i == _tab ? GooUI.TabOn : GooUI.TabOff, GUILayout.Height(26f))) { _tab = i; _scroll = Vector2.zero; }
            }
            GUILayout.EndVertical();

            // the page
            float pageW = Mathf.Max(380f, _rect.width - 12f - LeftW - RightW - 16f);
            GUILayout.BeginVertical(GUILayout.Width(pageW));
            GooUI.Page = Pages[_tab];
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            int force = -1;
            if (GUILayout.Button(C("全部展开", "展开本页所有小节"), GooUI.PillOff, GUILayout.Width(80f))) force = 1;
            if (GUILayout.Button(C("全部折叠", "折叠本页所有小节"), GooUI.PillOff, GUILayout.Width(80f))) force = 0;
            GUILayout.EndHorizontal();
            // Open all / Close all reach the folds at the next layout pass
            GooUI.ForceAll = ev.type == EventType.Layout ? _forceNext : -1;
            if (ev.type == EventType.Layout) _forceNext = -1;
            if (force >= 0) _forceNext = force;
            if (TestFold >= 0) { _forceNext = TestFold; TestFold = -1; }
            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.Height(pageH));
            // 0.7.1: always as wide as with a scrollbar, so wrapped lines (and so the height) do not change when it
            // shows; else the height swings between two sizes every frame
            var sb = GUI.skin.verticalScrollbar;
            GUILayout.BeginVertical(GUILayout.Width(Mathf.Max(100f, pageW - sb.fixedWidth - sb.margin.horizontal - 6f)));
            DrawPage(sys);
            GooUI.EndFold();
            GooUI.ForceAll = -1;
            GUILayout.EndVertical();
            if (ev.type == EventType.Repaint) _contentNext = GUILayoutUtility.GetLastRect().height;
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            // the presets
            GUILayout.BeginVertical(GUILayout.Width(RightW));
            // up and down only: the presets are made to fit its width
            _scrollR = GUILayout.BeginScrollView(_scrollR, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.Height(pageH + 22f));
            Presets(sys);
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();

            // what the control under the mouse does
            // (as far as the corner to resize from)
            GUILayout.Label(string.IsNullOrEmpty(GUI.tooltip) ? " " : GUI.tooltip, GooUI.Wrap, GUILayout.Width(_rect.width - 12f - Grip), GUILayout.Height(34f));
            GUILayout.EndVertical();
            if (ev.type == EventType.Repaint)
            {
                // all of it but the page's list: the next frame's window is this plus the list
                _fixedNext = TitleH + 4f + GUILayoutUtility.GetLastRect().height - pageH;
            }
            GUILayout.EndArea();

            // the corner to resize from
            int gripId = GUIUtility.GetControlID(FocusType.Passive);
            var grip = new Rect(_rect.width - Grip, _rect.height - Grip, Grip, Grip);
            GUI.Label(grip, C("", "拖动可把窗口拉宽或拉高（到最大为止）"), GooUI.Dim);
            if (ev.type == EventType.Repaint)
            {
                var was = GUI.color;
                GUI.color = _sizing || grip.Contains(ev.mousePosition) ? GooUI.Gold : new Color(0.75f, 0.75f, 0.75f);
                GUI.DrawTexture(new Rect(Mathf.Round(_rect.width) - GooUI.CornerSize - 4f, Mathf.Round(_rect.height) - GooUI.CornerSize - 4f, GooUI.CornerSize, GooUI.CornerSize), GooUI.Corner);
                GUI.color = was;
            }
            if (ev.type == EventType.MouseDown && grip.Contains(ev.mousePosition))
            {
                _sizing = true;
                // the mouse is this corner's until it is let go: pulled outward it is outside the window at once (0.20.3)
                GUIUtility.hotControl = _gripHot = gripId;
                _sizeStart = _rect;
                _sizeMouse = GUIUtility.GUIToScreenPoint(ev.mousePosition);
                ev.Use();
            }
            else if (_sizing && ev.type == EventType.MouseDrag)
            {
                Vector2 m = GUIUtility.GUIToScreenPoint(ev.mousePosition);
                Resize(_sizeStart.width + m.x - _sizeMouse.x, _sizeStart.height + m.y - _sizeMouse.y);
                ev.Use();
            }
            GUI.DragWindow();
            // what no control took must not reach another window underneath
            if (ev.type == EventType.MouseDown || ev.type == EventType.ScrollWheel) ev.Use();
            Prof.Lap(Prof.Window, pt);
        }

        /// <summary>The corner is let go.</summary>
        private void LetGo()
        {
            _sizing = false;
            if (_gripHot != 0 && GUIUtility.hotControl == _gripHot) GUIUtility.hotControl = 0;
            _gripHot = 0;
        }

        private int _gripHot;

        private void Resize(float w, float h)
        {
            _newW = Mathf.Clamp(w, 780f, 1700f);
            _newH = Mathf.Clamp(h, 300f, Screen.height);
            _resize = true;
        }

        /// <summary>For tests: what a mouse drag does, a frame's worth: the title bar moves the window, the corner sizes it.</summary>
        internal void TestDrag(float dx, float dy, bool corner)
        {
            if (corner)
            {
                if (!_sizing) { _sizing = true; _sizeStart = _rect; _sizeMouse = Vector2.zero; _testCorner = Vector2.zero; }
                _testCorner += new Vector2(dx, dy);
                Resize(_sizeStart.width + _testCorner.x, _sizeStart.height + _testCorner.y);
                _rect.width = _newW; _rect.height = _newH; _userMaxH = _newH; _resize = false;
            }
            else { _held = true; _rect.x += dx; _rect.y += dy; }
        }

        private Vector2 _testCorner;

        internal void TestRelease() { _held = false; _sizing = false; }

        internal void TestRect(float x, float y, float w, float h) { _rect = new Rect(x, y, w, _rect.height); _userMaxH = h; }

        // ------------------------------------------------------------------ the top

        private int _cSources = -1, _cBlobs, _cPieces;
        private bool _cFrozen;
        private string _counts = "";

        /// <summary>What the scene holds: a new text only when a number changed.</summary>
        private string Counts(GooSystem sys)
        {
            int n = sys.Emitters.Count, b = sys.Strands.Alive, p = sys.Pools.Alive;
            if (n == _cSources && b == _cBlobs && p == _cPieces && sys.Frozen == _cFrozen) return _counts;
            _cSources = n; _cBlobs = b; _cPieces = p; _cFrozen = sys.Frozen;
            return _counts = n + " 个源  ·  " + b + " 个液滴  ·  " + p + " 个液池块" + (sys.Frozen ? "  ·  已冻结" : "");
        }

        private void Header(GooSystem sys)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(Counts(sys), GooUI.Dim);
            GUILayout.FlexibleSpace();
            GUILayout.Label(J(N(Mathf.Round((sys.MsBake + sys.MsStep + sys.MsDraw) * 10f) * 0.1f, "F1"), " ms/帧"), GooUI.Dim);
            if (GUILayout.Button(C("×", J("关闭窗口（", _keyText, " 可再次打开）")), GUILayout.Width(24f))) Visible = false;
            GUILayout.EndHorizontal();
            if (!sys.Draw.Ok) GUILayout.Label("无法绘制：" + sys.Draw.Problem, GooUI.Warn);
            if (sys.Note != "") GUILayout.Label("错误：" + sys.Note, GooUI.Warn);
            GooUI.Message();
        }

        private void EditBar(GooSystem sys)
        {
            var all = sys.Emitters;
            int at = Selected != null ? all.IndexOf(Selected) : -1;
            GUILayout.BeginHorizontal();
            GUI.enabled = all.Count > 1;
            if (GUILayout.Button(C("◄", "上一个粘液源"), GUILayout.Width(26f), GUILayout.Height(26f))) Selected = all[(at - 1 + all.Count) % all.Count];
            GUI.enabled = true;
            string box = Selected == null
                ? "还没有粘液源：按 + 新建（先在 Workspace 里选中一个物品或文件夹，源就会建在那里）"
                : J("正在编辑   ", Selected.Name, J("     （", I(at + 1), " / ", I(all.Count)), J("）   ", Selected.Src.IsSet ? "挂在 " : "尚未挂上", Selected.Src.IsSet ? Selected.Src.Label : ""));
            GUILayout.Box(box, GooUI.EditBox, GUILayout.Height(26f), GUILayout.ExpandWidth(true));
            GUI.enabled = all.Count > 1;
            if (GUILayout.Button(C("►", "下一个粘液源"), GUILayout.Width(26f), GUILayout.Height(26f))) Selected = all[(at + 1) % all.Count];
            GUI.enabled = true;
            if (GUILayout.Button(C("+ 新建", "新建粘液源，挂在 Workspace 里选中的物品或文件夹上"), GUILayout.Width(64f), GUILayout.Height(26f)))
            {
                var from = Selected;
                var e = sys.AddEmitter();
                if (e != null) sys.TakeSetup(e, from);
                if (e != null) { Selected = e; e.Src.Set(SelectedObject()); _status = e.Name + " 已创建。"; }
            }
            GUI.enabled = Selected != null;
            if (GooUI.Sure("remove", "移除", "删除这个粘液源及其粘液", 64f)) { _status = Selected.Name + " 已移除。"; sys.RemoveEmitter(Selected); Selected = null; }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        private static int KindNow => Selected != null ? Selected.Kind : 0;

        /// <summary>0.10.0: a rain shows no strings; a puddle neither strings nor landing.</summary>
        private static bool PageShown(int i)
        {
            int k = KindNow;
            if (k == 1) return i != 2;
            if (k == 2) return i != 2 && i != 3;
            return true;
        }

        private static string PageLabel(int i)
        {
            int k = KindNow;
            if (i == 1 && k == 1) return "雨";
            if (i == 1 && k == 2) return "水洼";
            return Pages[i];
        }

        private void ActionBar(GooSystem sys)
        {
            int sel = Selected != null ? Selected.Id : -1;
            bool em = Selected != null && Selected[Pm.Emitting] > 0.5f;
            GUILayout.BeginHorizontal();
            GUI.enabled = Selected != null;
            if (KindNow == 1)
            {
                if (GUILayout.Button(C(em ? "停止下雨" : "下雨", "雨开关（雨页）"), em ? GooUI.PillOn : GooUI.PillOff, GUILayout.Height(28f))) Selected.P[(int)Pm.Emitting] = em ? 0f : 1f;
                KeyButton("g_Emitting", sel, em ? "开雨" : "关雨", em ? 1f : 0f);
            }
            else if (KindNow == 2)
            {
                if (GUILayout.Button(C("平静", "波纹立即平息"), GUILayout.Height(28f))) Selected.Calm.Press();
                KeyButton("g_calm", sel, "平静", null);
            }
            if (KindNow != 0) GUILayout.FlexibleSpace();
            else {
            if (GUILayout.Button(C(em ? "停止" : "倾倒", "持续流淌开关"), em ? GooUI.PillOn : GooUI.PillOff, GUILayout.Height(28f))) Selected.P[(int)Pm.Emitting] = em ? 0f : 1f;
            KeyButton("g_Emitting", sel, em ? "倾倒开" : "倾倒关", em ? 1f : 0f);
            if (GUILayout.Button(C("喷出", "几下强力脉冲（喷射页）"), GUILayout.Height(28f))) Selected.Squirt.Press();
            KeyButton("g_squirt", sel, "喷出", null);
            if (GUILayout.Button(C("爆射", "一次喷出一大团（喷射页）"), GUILayout.Height(28f))) Selected.Burst.Press();
            KeyButton("g_burst", sel, "爆射", null);
            if (GUILayout.Button(C("消散爆射", "粘液很快消散、可穿透一切的一次爆射（喷射页）"), GUILayout.Height(28f))) Selected.FadeBurst.Press();
            KeyButton("g_fburst", sel, "消散爆射", null);
            if (GUILayout.Button(C("拉丝", "从源头射向另一端的粘液丝（丝线页）"), GUILayout.Height(28f))) Selected.Between.Press();
            KeyButton("g_between", sel, "丝线", null);
            if (_rect.width >= 680f) BubblesButton(sel, 28f);
            }
            GUI.enabled = true;
            GUILayout.Space(10f);
            if (GUILayout.Button(C(sys.Frozen ? "已冻结" : "冻结", "让所有粘液停在原地"), sys.Frozen ? GooUI.PillOn : GooUI.PillOff, GUILayout.Width(80f), GUILayout.Height(28f))) sys.Frozen = !sys.Frozen;
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUI.enabled = Selected != null;
            if (GUILayout.Button(C("清空此源", "清除这个源的粘液"), GUILayout.Width(100f))) sys.DoClear(Selected);
            GUI.enabled = true;
            if (GUILayout.Button(C("全部清空", "清除所有粘液（撤销清空可恢复）"), GUILayout.Width(100f))) sys.DoClearAll(true);
            KeyButton("clearall", -1, "全部清空", null);
            GUI.enabled = sys.CanUndo;
            if (GUILayout.Button(C("撤销清空", "恢复上一次清空的粘液"), GUILayout.Width(100f))) sys.Undo();
            GUI.enabled = Selected != null;
            // a narrow window has no room for it in the row above
            if (KindNow == 0 && _rect.width < 680f) BubblesButton(sel, 0f);
            GUI.enabled = true;
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            // 0.10.1: how much rain and how hard, at hand on every page (each can be keyed)
            if (KindNow == 1 && Selected != null) Rows(Selected, "雨势");
        }

        private void BubblesButton(int sel, float height)
        {
            var c = C("气泡", "成批冒出、互相推挤并破裂的气泡（喷射页）");
            if (height > 0f ? GUILayout.Button(c, GUILayout.Height(height)) : GUILayout.Button(c, GUILayout.Width(80f))) Selected.Foam.Press();
            KeyButton("g_foam", sel, "生成气泡", null);
        }

        /// <summary>K beside an action: keys it at Timeline's cursor (makes the track if there is none).</summary>
        private void KeyButton(string id, int em, string name, float? state)
        {
            bool was = GUI.enabled;
            GUI.enabled = was && TimelineClock.Installed && (em >= 0 || id == "clearall");
            if (GUILayout.Button(C("K", J("给 ", name, " 打关键帧")), GUILayout.Width(22f), GUILayout.Height(28f))) _status = TimelineKeys.Key(id, em, name, state);
            GUI.enabled = was;
        }

        // ------------------------------------------------------------------ pages

        private void DrawPage(GooSystem sys)
        {
            bool needs = _tab <= 3;
            if (needs && Selected == null)
            {
                GUILayout.Label("按顶部的 + 新建来添加粘液源。先在 Workspace 里选中一个物品或文件夹，源就会从那里开始。", GooUI.Wrap);
                return;
            }
            switch (_tab)
            {
                case 0: PageSource(Selected); break;
                case 1 when Selected.IsRain:
                    Group(Selected, "雨", "下雨", "液滴在源物品上垂直于其轴线的区域里随机生成，并沿轴线方向下落。当源为 -Y 朝向时，该区域水平铺在物品下方。");
                    Group(Selected, "水花", "水花", "液滴落地处会溅起水花：落在硬物上溅成雾状并留下会变干的湿痕；落进水洼或粘液里则溅成皇冠形并消失。「留在表面」会让部分液滴留下成为可能流下的粘液。液滴、水花和湿痕的样式（大小、颜色、强度）在外观页。\n\n水花贴图：Raindrop Animations 作者 Michael Dashow（https://mdashow.itch.io/），Watercolor Splatter 作者 Applesplosion，CC BY 4.0，经裁切为帧并缩放。");
                    break;
                case 1 when Selected.IsPuddle:
                    Group(Selected, "水洼", "水洼", "在源物品处、垂直于其轴线的一层薄液面（-Y 朝向时水平放置，物品的上方即水洼的上方）：可以是边缘圆润不规则的水洼、矩形（铺在浴缸上即浴水），或任意手绘形状。颜色和透明度在外观页。");
                    Group(Selected, "波纹", "波纹", "当粘液或雨落入水中（在附着页开启「落入水洼」的源），以及表面页中的身体穿过水面时都会激起波纹：移动越快，波浪越高，重击会溅起水花。");
                    break;
                case 1:
                    Group(Selected, "倾倒", "倾倒", "倾倒开启时的持续水流：多快、多少、多粗。");
                    Group(Selected, "喷出", "喷出", "喷出：连续几下强力脉冲。");
                    Group(Selected, "爆射", "爆射", "爆射：一次喷出一大团，飞行途中裂成丝。");
                    Group(Selected, "消散爆射", "消散爆射", "消散爆射：一次会慢慢变透明直至消失、并可穿透一切的爆射。开启「保持形状」后就是汁液：歪斜的汁丝射出、脱离源继续飞行并碎裂，散布角度、不均度和持续时间沿用上方「爆射」的设置。关闭：与「爆射」相同的粘液。按动作自动打关键帧：时间轴页。");
                    Group(Selected, "泡沫", "气泡", "顶部的气泡按钮：一批透明气泡，会长大、互相推挤并破裂。它们聚在源头处；关闭「粘在源上」则飞离。开启「持续」会不断冒出。外观见外观页。");
                    break;
                case 2:
                    Group(Selected, "丝线", "拉丝", "粘液丝在空气中如何拉伸、变细、聚成液头并断裂。");
                    Group(Selected, "两端", "两端", "顶部的拉丝按钮：从源头射向另一端的粘液丝，悬垂在两端之间。");
                    Group(Selected, "气泡", "粘液中的气泡", "粘液里的气泡，以及液池边缘的泡沫。（独立气泡见喷射页。）");
                    break;
                case 3 when Selected.IsRain:
                    Group(Selected, "附着", "表面附着", "留下的液滴在落点处如何附着、滑动和流淌。");
                    break;
                case 3:
                    Group(Selected, "附着", "表面附着", "粘液落在身体或物品上后如何附着、下滑、滴落并结成丝网。");
                    Group(Selected, "液池", "液池", "落在平面上的粘液会堆成一堆并慢慢蔓延。");
                    break;
                case 4: PageLook(sys); break;
                case 5: PageSurfaces(sys); break;
                case 6: PageTimeline(sys); break;
                default: PageSpeed(sys); break;
            }
        }

        private void PageSource(Emitter e)
        {
            GooUI.Fold("类型", "粘液、雨（或淋浴）或水洼（或浴水）。每个源是其中一种。");
            GUILayout.BeginHorizontal();
            for (int k = 0; k < 3; k++)
                if (GUILayout.Button(KindNames[k], e.Kind == k ? GooUI.PillOn : GooUI.PillOff) && e.Kind != k)
                {
                    GooSystem.Instance?.SetKind(e, k);
                    _status = e.Name + " 现在是" + (k == 0 ? "粘液" : k == 1 ? "雨" : "水洼") + "。";
                }
            GUILayout.EndHorizontal();
            GooUI.Fold("名称", "这个粘液源在窗口和时间轴里的名字。");
            e.Name = GUILayout.TextField(e.Name ?? "", GUILayout.Width(220f));
            GooUI.Fold("源头", "粘液从哪里出来：一个物品、文件夹或骨骼，以及沿它的哪个方向。");
            PlaceRow(e.Src, "src", e.Id);
            GooUI.Fold("另一端", "「拉丝」射向的另一端。");
            PlaceRow(e.Second, "sec", e.Id);
        }

        private static int _selFrame = -1;
        private static ObjectCtrlInfo _selObject, _selCollider;

        /// <summary>What is selected in the Workspace, looked up once a frame.</summary>
        private static void Workspace()
        {
            if (_selFrame == Time.frameCount) return;
            _selFrame = Time.frameCount;
            _selObject = _selCollider = null;
            foreach (var o in StudioAPI.GetSelectedObjects())
            {
                if (_selObject == null && Place.Usable(o)) _selObject = o;
                if (_selCollider == null && MeshFinder.Usable(o)) _selCollider = o;
            }
        }

        private static ObjectCtrlInfo SelectedObject() { Workspace(); return _selObject; }

        private static readonly string[] AxisNames = { "+X", "-X", "+Y", "-Y", "+Z", "-Z" }, KindNames = { "粘液", "雨 / 淋浴", "水洼 / 浴水" }, DetailNames = { "快速", "正常", "精确" };
        private static readonly int[] Queues = { 2450, 3000, 3100 };

        private void PlaceRow(Place p, string track, int em)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(p.IsSet ? p.Label : "没有挂在任何东西上", p.IsSet && !p.Ok ? GooUI.Warn : GooUI.Head, GUILayout.MinWidth(120f));
            GUILayout.FlexibleSpace();
            GUI.enabled = SelectedObject() != null;
            if (GUILayout.Button(C("设为当前选中", "Workspace 中选中的物品、文件夹或角色"))) p.Set(SelectedObject());
            GUI.enabled = p.IsSet;
            if (GUILayout.Button(C(AxisNames[Mathf.Clamp(p.Axis, 0, 5)], "粘液沿它的哪个方向离开（点击切换下一个）"), GUILayout.Width(40f))) p.Axis = (p.Axis + 1) % 6;
            if (GUILayout.Button(C("无", "不挂在任何东西上"), GUILayout.Width(46f))) p.Set(null);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (!p.IsSet) return;
            p.Offset.x = Slide("偏移 X", p.Offset.x, -0.5f, 0.5f, 0, "沿其 X 轴移动，m", J(track, "_ox"), em);
            p.Offset.y = Slide("偏移 Y", p.Offset.y, -0.5f, 0.5f, 0, "沿其 Y 轴移动，m", J(track, "_oy"), em);
            p.Offset.z = Slide("偏移 Z", p.Offset.z, -0.5f, 0.5f, 0, "沿其 Z 轴移动，m", J(track, "_oz"), em);
            p.Pitch = Slide("俯仰对准", p.Pitch, -180, 180, 0, "度", J(track, "_pitch"), em);
            p.Yaw = Slide("左右对准", p.Yaw, -180, 180, 0, "度", J(track, "_yaw"), em);
        }

        /// <summary>The track of a look slider: the selected source's own, or the old one for all goo when there is none.</summary>
        private static string LookId(string field) => Selected != null ? J("gl_", field) : GooInterpolables.LookTrack(field);
        private static int LookEm => Selected != null ? Selected.Id : -1;

        private static readonly GooLook Fresh = new GooLook();       // the defaults, only read

        private void PageLook(GooSystem sys)
        {
            var k = Selected != null ? Selected.Look : sys.Look;
            var d = Fresh;
            if (Selected == null || !Selected.IsRain) GooUI.Fold("绘制方式", "这些粘液用插件自带的平面外观绘制，或以网格形式套用某个物品的材质（任意着色器）绘制。");
            if (Selected == null) GUILayout.Label("还没有粘液源：下面的外观应用于全部粘液。", GooUI.Wrap);
            else
            {
                var e = Selected;
                if (e.IsPuddle)
                {
                    GooUI.Fold("颜色", "水的颜色和清澈度。", ColourOf(e));
                    Rows(e, "颜色");
                    GUILayout.Label("水洼用专用的水面着色器绘制：上方是颜色和透明度，波浪和折射在水洼页。", GooUI.Wrap);
                    return;
                }
                if (e.IsRain)
                {
                    GooUI.Fold("颜色", "水的颜色和清澈度（越清越亮）。下方各部件还可以在此基础上单独染色。", ColourOf(e));
                    Rows(e, "颜色");
                    Group(e, "液滴外观", "液滴与拖尾", "下落的液滴及其身后的拖尾。");
                    Group(e, "水花外观", "水花", "水花贴图：落在硬物上的雾状飞溅、落入水洼或粘液时的皇冠形水花。");
                    Group(e, "湿痕外观", "湿痕", "液滴落在硬物上留下的湿痕。变暗和湿痕颜色会改变所在表面的颜色；白色 = 只变暗。");
                    GooUI.Fold("留下的液滴", "留下来的液滴的样式（雨页的「留在表面」）：用插件自带的平面外观绘制，或以网格形式套用某个物品的材质（任意着色器）绘制。");
                }
                bool own = e[Pm.Material] > 0.5f;
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("内置 2D 外观", own ? GooUI.PillOff : GooUI.PillOn)) e.P[(int)Pm.Material] = 0f;
                if (GUILayout.Button("物品的材质（任意着色器）", own ? GooUI.PillOn : GooUI.PillOff)) e.P[(int)Pm.Material] = 1f;
                GUILayout.EndHorizontal();
                if (own)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("物品：" + (e.Shader.IsSet ? Place.NameOf(e.Shader.Key) : "无"), GooUI.Head);
                    GUILayout.FlexibleSpace();
                    GUI.enabled = SelectedObject() is OCIItem;
                    if (GUILayout.Button("设为当前选中物品")) e.Shader.Set(SelectedObject());
                    GUI.enabled = true;
                    GUILayout.EndHorizontal();
                    var mat = e.Shader.Current();
                    if (mat != null) GUILayout.Label("材质 " + mat.name + "，着色器 " + mat.shader.name, GooUI.Dim);
                    else GUILayout.Label(e.Shader.Problem + "：暂时用内置外观绘制", GooUI.Warn);
                    var names = e.Shader.Names();
                    if (names.Count > 1)
                        foreach (var n in names)
                            if (GUILayout.Button(n, e.Shader.MaterialName == n ? GooUI.PillOn : GooUI.PillOff)) e.Shader.MaterialName = n;
                    GUILayout.Label("在该物品上用 MaterialEditor 修改着色器、颜色和贴图，粘液会立刻跟随变化。物品可以隐藏。透明着色器不会自行让尾部变淡，且 3D / 360 捕获看到的是为主视角制作的形状。", GooUI.Wrap);
                    Rows(e, "着色器");
                    GUILayout.Label(sys.MeshTris + " 个三角面，" + sys.MsMesh.ToString("F1") + " ms", GooUI.Dim);
                    if (sys.MeshFull) GUILayout.Label("在 KK 中这些粘液超出了单个网格的容量（65,000 个顶点角）：有一部分未被绘制。请调低「网格精度」。", GooUI.Warn);
                }
                else if (!e.IsRain)
                {
                    GooUI.Fold("颜色", "这些粘液的颜色，以及稀薄部分的清澈度。", ColourOf(e));
                    Rows(e, "颜色");
                }
                if (e.IsGoo) Group(e, "泡沫外观", "气泡", "「气泡」按钮产生的气泡。它们使用本源的色调和不透明度。默认是透明的独立画法；开启「使用粘液的着色器」后，每个气泡都变成与这些粘液相同外观的小球（本页外观或其物品材质）。");
                if (own) return;
                if (sys.Emitters.Count > 1)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("下面的外观是这个源自己的。", GooUI.Dim);
                    GUILayout.FlexibleSpace();
                    if (GooUI.Sure("look/all", "复制到所有源", "让其他所有粘液源也使用这个外观（不含颜色）", 130f))
                    {
                        foreach (var o in sys.Emitters) if (o != e) o.Look.CopyFrom(e.Look);
                        _status = "所有源现在都使用了 " + e.Name + " 的外观。";
                    }
                    GUILayout.EndHorizontal();
                }
            }
            if (GooUI.Fold("不透明度", "粗部、细部和边缘的透明程度。", LookReset1))
            {
                k.Opacity = Slide("不透明度", k.Opacity, 0, 1, d.Opacity, "整个粘液", LookId("不透明度"), LookEm);
                k.AlphaHead = Slide("粗部不透明度", k.AlphaHead, 0, 1, d.AlphaHead, "液头和粗的部分", LookId("AlphaHead"), LookEm);
                k.AlphaTail = Slide("细部不透明度", k.AlphaTail, 0, 1, d.AlphaTail, "细丝和尾端", LookId("AlphaTail"), LookEm);
                k.Fresnel = Slide("边缘不透明度", k.Fresnel, 0, 1, d.Fresnel, "边缘看起来更实的程度", LookId("Fresnel"), LookEm);
            }
            if (GooUI.Fold("明暗", "粘液上的光影、高光，以及受场景光照染色的程度。", LookReset2))
            {
                k.Shade = Slide("明暗", k.Shade, 0, 1, d.Shade, "", LookId("Shade"), LookEm);
                k.DepthRelief = Slide("堆叠明暗", k.DepthRelief, 0, 2, d.DepthRelief, "粘液叠在粘液上处的阴影", LookId("DepthRelief"), LookEm);
                k.Spec = Slide("高光", k.Spec, 0, 1, d.Spec, "", LookId("Spec"), LookEm);
                k.SpecSize = Slide("高光大小", k.SpecSize, 0.005f, 0.2f, d.SpecSize, "", LookId("SpecSize"), LookEm);
                k.Relief = Slide("立体感", k.Relief, 0, 30, d.Relief, "粘液看起来有多圆润", LookId("立体感"), LookEm);
                k.Light = Slide("场景光照", k.Light, 0, 1, d.Light, "场景光对粘液的染色程度", LookId("Light"), LookEm);
            }
            if (GooUI.Fold("透明液体", "用于汁液等透明液体的画法：几乎不填充，边缘一线亮边，浓处有大而硬的高光，周围有淡淡的光晕。着色器预设「爱液」会把这些一次设好；全部为 0 = 关闭。", LookReset3))
            {
                k.Clarity = Slide("内部透明", k.Clarity, 0, 1, d.Clarity, "内部填充褪去的程度，好让后面的皮肤透出来；边缘和高光保留", LookId("Clarity"), LookEm);
                k.Rim = Slide("亮边", k.Rim, 0, 1, d.Rim, "紧贴边缘内侧的一条亮线，朝光的一侧更亮。细丝几乎全是亮边", LookId("Rim"), LookEm);
                k.RimWidth = Slide("亮边宽度", k.RimWidth, 0.5f, 8, d.RimWidth, "像素，以 960 高画面为准", LookId("RimWidth"), LookEm);
                k.Glint = Slide("闪点", k.Glint, 0, 1, d.Glint, "液滴和粗丝上的大块硬高光", LookId("Glint"), LookEm);
                k.GlintSize = Slide("闪点大小", k.GlintSize, 0.02f, 0.5f, d.GlintSize, "", LookId("GlintSize"), LookEm);
                k.Shine = Slide("细粘液亮芯", k.Shine, 0, 1, d.Shine, "消散爆射的丝和短段中轴上的一条硬白亮线，无论多细都有", LookId("光泽"), LookEm);
                k.Glow = Slide("光晕", k.Glow, 0, 1, d.Glow, "周围一圈淡光晕", LookId("光晕"), LookEm);
                k.GlowWidth = Slide("光晕宽度", k.GlowWidth, 1, 30, d.GlowWidth, "像素，以 960 高画面为准", LookId("GlowWidth"), LookEm, null, 0.5f, 100f);
                k.Contour = Slide("外轮廓暗线", k.Contour, 0, 1, d.Contour, "紧贴亮边外侧的一条柔和暗线：没有它，透明液体在浅色皮肤上很难看清。颜色沿用描边色", LookId("外轮廓暗线"), LookEm);
            }
            if (GooUI.Fold("描边与边缘", "粘液外圈的描边，以及边缘的柔和程度。", LookReset4))
            {
                k.LineAlpha = Slide("轮廓", k.LineAlpha, 0, 1, d.LineAlpha, "", LookId("LineAlpha"), LookEm);
                k.LineWidth = Slide("描边宽度", k.LineWidth, 0.5f, 6, d.LineWidth, "像素", LookId("LineWidth"), LookEm);
                k.EdgeSoft = Slide("边缘柔和度", k.EdgeSoft, 0, 0.9f, d.EdgeSoft, "", LookId("EdgeSoft"), LookEm);
            }
            if (GooUI.Fold("形状", "粘液画得多粗，以及屏幕上哪些部分会融在一起。", LookReset5))
            {
                k.Iso = 1f - FatSlide(1f - k.Iso, 1f - d.Iso);
                k.MergeRange = Slide("融合深度", k.MergeRange, 0.002f, 0.1f, d.MergeRange, "深度上相隔超过这个距离的粘液不会在屏幕上融成一体", LookId("MergeRange"), LookEm);
                k.Bias = Slide("表面重叠", k.Bias, 0, 0.02f, d.Bias, "粘液画在所在表面之前多少", LookId("Bias"), LookEm);
            }
            DrawOrder(k);
        }

        /// <summary>0.7.0: the render queue the goo is sorted at, like MaterialEditor's; Last = after everything see-through.</summary>
        private void DrawOrder(GooLook k)
        {
            if (!GooUI.Fold("绘制顺序", "粘液在半透明物体（玻璃、透明衣物、发梢、特效）之间的绘制次序：「最后」表示盖在它们全部之上；渲染队列则与它们一起按队列值和距离排序。", LookReset6)) return;
            var sys = GooSystem.Instance;
            if (sys != null && sys.Draw.Ok && !sys.Draw.CanPlace) GUILayout.Label("渲染队列用的着色器未加载：这些粘液将最后绘制。", GooUI.Warn);
            bool last = k.Queue < 0f;
            const string tip = "渲染队列，含义同 MaterialEditor：2000 实心物体，2450 镂空物体（多数头发），3000 半透明物体；按此顺序绘制，同队列远的先画。「最后」：在一切之后（0.7.0 之前本插件的画法）。不能在 Timeline 打关键帧。";
            GUILayout.BeginHorizontal();
            GUILayout.Label(C("渲染队列", tip), last ? GUI.skin.label : GooUI.Changed, GUILayout.Width(150f));
            if (GUILayout.Button(C("最后", "在所有半透明物体之后（同以前）"), last ? GooUI.PillOn : GooUI.PillOff, GUILayout.Width(44f))) k.Queue = -1f;
            foreach (int q in Queues)
                if (GUILayout.Button(I(q), Mathf.RoundToInt(k.Queue) == q ? GooUI.PillOn : GooUI.PillOff, GUILayout.Width(44f))) k.Queue = q;
            GUILayout.FlexibleSpace();
            float t = GooUI.Number("queue", last ? 3000f : k.Queue, 1000f, 5000f, "F0");
            if (!last && Mathf.Round(t) != k.Queue) k.Queue = Mathf.Round(t);
            else if (last && t != 3000f) k.Queue = Mathf.Round(t);
            GUI.enabled = !last;
            if (GUILayout.Button(C("R", "恢复为「最后」"), GUILayout.Width(22f))) k.Queue = -1f;
            GUI.enabled = true;
            bool help = GooUI.HelpButton("queue", tip);
            GUILayout.EndHorizontal();
            if (help) GUILayout.Label(tip, GooUI.Wrap);
            // a character's hidden shadow mesh is at 2000 and its body at 2350: at 2000 or lower the goo can go black
            // (with "遮挡其后的物体") or vanish under the body (without)
            if (!last && k.Queue <= 2000f) GUILayout.Label("2000 或更低时粘液会画在角色之前：可能显示为黑色或被身体遮住。2001 及以上是安全的。", GooUI.Warn);
            GUI.enabled = !last;
            bool wd = GUILayout.Toggle(k.WriteDepth > 0.5f, C(" 遮挡其后的物体", "实心粘液会遮住其后绘制且位于它后面的物体（半透明细尾不会）"));
            k.WriteDepth = wd ? 1f : 0f;
            GUI.enabled = true;
        }

        private System.Action _lr1, _lr2, _lr3, _lr4, _lr5, _lr6;
        private System.Action LookReset1 => _lr1 ?? (_lr1 = () => LookReset("opacity", "不透明度", "AlphaHead", "AlphaTail", "Fresnel"));
        private System.Action LookReset2 => _lr2 ?? (_lr2 = () => LookReset("shading", "Shade", "DepthRelief", "Spec", "SpecSize", "立体感", "Light"));
        private System.Action LookReset3 => _lr3 ?? (_lr3 = () => LookReset("clear", "Clarity", "Rim", "RimWidth", "Glint", "GlintSize", "光晕", "GlowWidth", "外轮廓暗线", "光泽"));
        private System.Action LookReset4 => _lr4 ?? (_lr4 = () => LookReset("outline", "LineAlpha", "LineWidth", "EdgeSoft"));
        private System.Action LookReset5 => _lr5 ?? (_lr5 = () => LookReset("shape", "Iso", "MergeRange", "Bias"));
        private System.Action LookReset6 => _lr6 ?? (_lr6 = () => LookReset("order", "Queue", "WriteDepth"));

        /// <summary>Reset beside a look section: those fields back to how a new look has them.</summary>
        private void LookReset(string key, params string[] fields)
        {
            if (!GooUI.Sure(J("look/", key), "重置", "将本小节恢复默认（此源）", 56f)) return;
            var d = new GooLook();
            var k = Selected != null ? Selected.Look : GooSystem.Instance.Look;
            foreach (var f in fields)
            {
                var fi = typeof(GooLook).GetField(f);
                if (fi != null) fi.SetValue(k, fi.GetValue(d));
            }
            _status = "外观小节已恢复默认。";
        }

        /// <summary>Fatness is the look's Iso turned round: its track keys Iso, its K keys what is shown turned back.</summary>
        private float FatSlide(float fat, float def)
        {
            const string tip = "粘液画在液滴周围有多粗";
            GUILayout.BeginHorizontal();
            bool changed = Mathf.Abs(fat - def) > 1e-5f;
            GUILayout.Label(C("胖瘦", tip), changed ? GooUI.Changed : GUI.skin.label, GUILayout.Width(150f));
            float n = GUILayout.HorizontalSlider(fat, 0.2f, 0.92f, GUILayout.ExpandWidth(true));
            float t = GooUI.Number("fatness", fat, 0.03f, 0.98f, "F2");
            if (t != fat) n = t;
            GUI.enabled = changed;
            if (GUILayout.Button(C("R", J("恢复为 ", N(def, "0.##"))), GUILayout.Width(22f))) n = def;
            GUI.enabled = true;
            TlButtons(LookId("Iso"), LookEm, "胖瘦", 1f - n, true);
            bool open = GooUI.HelpButton("fatness", tip);
            GUILayout.EndHorizontal();
            if (open) GUILayout.Label(tip, GooUI.Wrap);
            return n;
        }

        private readonly MeshScan _scan = new MeshScan();

        internal MeshScan Scan => _scan;

        private static ObjectCtrlInfo SelectedCollider() { Workspace(); return _selCollider; }

        private void PageSurfaces(GooSystem sys)
        {
            var e = Selected;
            var keys = sys.SurfacesOf(e);
            var picked = sys.PickedOf(e);
            if (SurfaceLog != null) SurfaceLog.Add(Time.frameCount + " " + Event.current.type + " src=" + (e != null ? e.Name : "-") + " keys=" + string.Join(",", keys.Select(x => x.ToString()).ToArray()) + " scroll=" + _scroll.y.ToString("0") + " h=" + _rect.height.ToString("0") + " fixed=" + _fixed.ToString("0") + " content=" + _content.ToString("0") + " next=" + _contentNext.ToString("0"));
            if (e != null && e.IsPuddle)
                GUILayout.Label("让 " + e.Name + " 起波纹的东西：此处添加的身体和物品，穿过水面时就会搅动它。除此之外只有落入其中的粘液和雨会起作用。平面和地板对水洼没有作用。", GooUI.Wrap);
            bool pud = e != null && e.IsPuddle;
            if (e != null && sys.Emitters.Count > 1 && !pud)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(e.Name + " 的粘液落在哪些东西上；每个源各自独立。", GooUI.Dim);
                GUILayout.FlexibleSpace();
                if (GooUI.Sure("surf/all", "复制到所有源", "让其他所有粘液源也落在同样的东西、地板和平面上", 130f))
                {
                    foreach (var o in sys.Emitters)
                        if (o != e) { o.TakeSurfaces(e.Surfaces, e.Picked); o.FloorOn = e.FloorOn; o.UsePlanes = e.UsePlanes; }
                    sys.RefreshSurfaces();
                    _status = "所有源现在都落在与 " + e.Name + " 相同的地方。";
                }
                GUILayout.EndHorizontal();
            }
            if (!pud) {
            GooUI.Fold("平面与地板", "没有网格也能让粘液落上的平面物体。");
            bool planes = e != null ? e.UsePlanes : sys.UsePlanes, floor = e != null ? e.FloorOn : sys.FloorOn;
            bool np = GUILayout.Toggle(planes, PlaneBridge.Available ? " DynamicBone Plane Collider 平面" : " DynamicBone Plane Collider 平面（未安装该插件）");
            bool nf = GUILayout.Toggle(floor, " 地板");
            if (np != planes || nf != floor)
            {
                if (e != null) { e.UsePlanes = np; e.FloorOn = nf; } else { sys.UsePlanes = np; sys.FloorOn = nf; }
                sys.RefreshSurfaces();
            }
            if (nf) sys.FloorY = Slide("地板高度", sys.FloorY, -3, 3, 0, "米（对所有粘液通用）", "floory", -1);
            }

            if (pud) GooUI.Fold("什么让它起波纹", "穿过水面时会搅动它的角色（身体和衣服）与物品。可以添加当前选中项，或扫描后逐个勾选网格。");
            else GooUI.Fold("粘液落在什么上面", "角色（身体和衣服）与物品。可以添加当前选中项，或扫描后逐个勾选网格。");
            GUILayout.BeginHorizontal();
            GUI.enabled = SelectedCollider() != null;
            if (GUILayout.Button(C("添加选中项", "整个物品；角色的身体和衣服")))
                foreach (var o in StudioAPI.GetSelectedObjects().Where(MeshFinder.Usable)) sys.AddSurface(Place.KeyOf(o), null, e);
            if (GUILayout.Button(C("扫描选中项", "列出选中物品的网格，逐个勾选"))) _scan.Selected(sys);
            GUI.enabled = true;
            if (GUILayout.Button(C("扫描整个场景", "列出整个场景的网格"))) _scan.Scene(sys);
            GUILayout.EndHorizontal();
            if (_scan.Any)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("全选", GUILayout.Width(40))) _scan.TickAll(true);
                if (GUILayout.Button("全不选", GUILayout.Width(50))) _scan.TickAll(false);
                if (GUILayout.Button("添加已勾选", GUILayout.Width(90))) _status = _scan.Add(sys);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(C("关闭列表", "关闭扫描出的列表"), GUILayout.Width(80))) _scan.Close();
                GUILayout.EndHorizontal();
                _scan.Draw(GooUI.PillOn, GooUI.Dim, GooUI.Warn);
            }
            if (keys.Count == 0) GUILayout.Label("尚未添加任何东西。", GooUI.Dim);
            int drop = -1;
            foreach (int k in keys)
            {
                GUILayout.BeginHorizontal();
                HashSet<string> pick;
                GUILayout.Label(Place.NameOf(k), GooUI.Head, GUILayout.Width(180f));
                GUILayout.Label(MeshScan.Say(picked.TryGetValue(k, out pick) ? pick : null, Place.Lookup(k) is OCIChar), GooUI.Dim);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(C("x", "粘液不再落在它上面"), GUILayout.Width(24))) drop = k;
                GUILayout.EndHorizontal();
            }
            if (drop >= 0) sys.RemoveSurface(drop, e);
            if (sys.Strands.Skin.Meshes.Count > 400) GUILayout.Label(sys.Strands.Skin.Meshes.Count + " 个网格：每一个每帧都耗一点时间，即使那里没有粘液。", GooUI.Warn);

            // a puddle is not painted, and has no two-point strings
            if (pud) return;
            GooUI.Fold("画笔", "按住鼠标左键，把粘液手动画到粘液可落之处和地板上，或在平面上画水洼。");
            Paint.On = GUILayout.Toggle(Paint.On, " 按住鼠标左键绘制");
            if (Paint.On) GUILayout.Label("转视角：按住 Ctrl 拖动，或在身体旁边拖动，或用鼠标右键/中键。" + (Paint.Kind == 5 ? "两次点击之间可以转动视角。" : "鼠标在身体上的滚轮可调整笔刷大小。"), GooUI.Dim);
            GUILayout.BeginHorizontal();
            string[] kinds = { "溅点", "滴线", "细丝", "涂抹", "擦除", "两点拉丝" };
            string[] tips = { "在点击处画一个带丝网的溅点", "拖动时画出一串液滴", "拖动时画出一根细丝", "拖动时画出一道细痕，像血迹拖痕", "在拖动处擦除粘液",
                              "在两个位置之间拉丝：先点一处，再点另一处。两点分开时会断裂，靠近时重新形成（见下方「两点拉丝」）" };
            for (int i = 0; i < kinds.Length; i++) if (GUILayout.Button(C(kinds[i], tips[i]), Paint.Kind == i ? GooUI.PillOn : GooUI.PillOff)) Paint.Kind = i;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(C("汁丝", "拖动时画出一根弯曲的汁丝，松开处以一滴液滴收尾"), Paint.Kind == 6 ? GooUI.PillOn : GooUI.PillOff)) Paint.Kind = 6;
            if (GUILayout.Button(C("环形汁丝", "点一下：以点击处为中心向四周皮肤放射出汁丝"), Paint.Kind == 7 ? GooUI.PillOn : GooUI.PillOff)) Paint.Kind = 7;
            if (GUILayout.Button(C("水洼", "在平板或其他平面上，用任意形状画出真正的积水：会起波纹、会溅水花。第一笔会自动创建一个水洼源和它自己的文件夹"), Paint.Kind == 8 ? GooUI.PillOn : GooUI.PillOff)) Paint.Kind = 8;
            GUILayout.FlexibleSpace();
            if (e != null && GUILayout.Button(C("给这个源套用「爱液」外观", J("手绘内容使用其源的外观：将 ", e.Name, " 的颜色和外观设为着色器预设「爱液」。白色粘液请另用一个源"))))
            {
                GooPresets.PutLook("爱液", e, e.Look);
                _status = e.Name + " 已套用「爱液」外观。";
            }
            GUILayout.EndHorizontal();
            if (Paint.Kind == 6 || Paint.Kind == 7) GUILayout.Label("汁液画在哪就挂在哪，并跟随皮肤运动。它使用本源的绘制外观，所以白色粘液请用另一个源（+ 新建）。", GooUI.Dim);
            if (Paint.Kind == 8) GUILayout.Label("在地板或其他平面上绘制。第一笔会创建新水洼并打开它的水洼页，在那里可以继续画、擦除以及设置深度。", GooUI.Dim);
            if (Paint.Kind == 5) GUILayout.Label(Paint.HasFirst ? "现在点击另一个位置（短按右键重新开始）。" : "点击第一个位置，例如上唇。", GooUI.Warn);
            if (Paint.Kind == 5) NewPairs();
            else Paint.Size = Slide("大小", Paint.Size, 0.2f, 4, 1, "笔画的粗细大小");
            if (Paint.Kind == 7)
            {
                Paint.Around = Mathf.RoundToInt(Slide("汁丝数量", Paint.Around, 1, 30, 9, "点一下生成多少根丝", null, -1, "F0", 1f, 200f));
                Paint.Reach = Slide("汁丝长度", Paint.Reach, 0.01f, 0.2f, 0.045f, "丝的长度，m（乘以「大小」）", null, -1, null, 0.003f, 1f);
            }
            if (Paint.Kind == 6 || Paint.Kind == 7) Paint.Crook = Slide("汁丝弯曲", Paint.Crook, 0, 1.5f, 0.5f, "丝的弯曲程度；0 = 按你画的样子", null, -1, null, 0f, 4f);
            if (Paint.Kind == 6 || Paint.Kind == 7) Paint.Uneven = Slide("汁丝粗细不均", Paint.Uneven, 0, 1, 0.7f, "丝沿途鼓起变粗又收细成颈的程度；0 = 通体一致", null, -1, null, 0f, 1f);
            if (Paint.Kind == 4) Paint.EraseOwn = GUILayout.Toggle(Paint.EraseOwn, C(" 仅当前源", "关：擦除所有粘液；开：只擦除当前选中源的粘液"));
            sys.ProtectPaint = GUILayout.Toggle(sys.ProtectPaint, " 清空时保留手绘粘液");
            GUILayout.BeginHorizontal();
            bool could = GUI.enabled;
            GUI.enabled = could && sys.Strokes.Count > 0;
            if (GUILayout.Button(C(sys.Strokes.Count > 0 ? J("撤销笔画（", I(sys.Strokes.Count), "）") : "撤销笔画", "撤回画笔上一次的操作，或恢复它擦掉的内容；可撤最近 20 笔。画笔开启时 Ctrl+Z 等效"), GUILayout.Width(150f))) UndoStroke(sys);
            GUI.enabled = could;
            if (GUILayout.Button("同时清除手绘粘液")) sys.ClearEverything();
            GUILayout.EndHorizontal();
            if (e != null && e.IsGoo) Group(e, "汁液", "颤动", "让手绘汁液和保持形状的消散爆射轻微晃动，仅影响画面：位置不变。");
            Pairs(sys, e);
        }

        private const string StillTip = "开：丝是两端之间的一条曲线，不受任何力推动：在下方设置下垂多少、是否摆动。仍会变细、断裂、重新形成，并直接穿过两端之间的任何东西。关：有重量的粘液，随身体运动会甩动";
        private const string BendTip = "中点下垂量，以两端距离为倍数：0 = 笔直，0.1 = 10 cm 的丝垂 1 cm。水平时全量，倾斜时递减，竖直时为 0";
        private const string SwingTip = "身体移动时中点落后多少并回摆：0 = 像僵硬一样紧跟身体";

        /// <summary>What the next two-point string starts with.</summary>
        private void NewPairs()
        {
            Paint.PairStill = GUILayout.Toggle(Paint.PairStill, C(" 新建丝不模拟物理（保持形状）", StillTip));
            if (Paint.PairStill)
            {
                Paint.PairBend = Slide("下垂量", Paint.PairBend, 0f, 0.5f, 0.1f, BendTip, null, -1, null, 0f, 3f);
                Paint.PairSwing = Slide("摆动", Paint.PairSwing, 0f, 1f, 0f, SwingTip, null, -1, null, 0f, 3f);
            }
            KeepPairs();
        }

        /// <summary>The next strings start as last set, also after Studio was closed.</summary>
        private void KeepPairs()
        {
            if (Input.GetMouseButton(0)) return;
            if (GooPlugin.PairStill.Value != Paint.PairStill) GooPlugin.PairStill.Value = Paint.PairStill;
            if (GooPlugin.PairBend.Value != Paint.PairBend) GooPlugin.PairBend.Value = Paint.PairBend;
            if (GooPlugin.PairSwing.Value != Paint.PairSwing) GooPlugin.PairSwing.Value = Paint.PairSwing;
        }

        private void Pairs(GooSystem sys, Emitter e)
        {
            if (Paint.Made != null) { SelectedPair = Paint.Made; Paint.Made = null; _status = SelectedPair.Name + " 已创建。"; }
            GooUI.Fold("两点拉丝", "两个位置靠近又分开时形成的丝，比如嘴唇之间的唾液。用「两点拉丝」画笔：先点一处再点另一处。两点拉开时丝会变细，达到「断裂距离」时断开，两半缩回成珠。靠近到小于「形成距离」时重新形成新丝。");
            if (e == null) { GUILayout.Label("请先选一个源：丝使用它的粘液。", GooUI.Dim); return; }
            var mine = sys.Pairs.Of(e);
            if (SelectedPair != null && !sys.Pairs.List.Contains(SelectedPair)) SelectedPair = null;
            if (mine.Count == 0) { GUILayout.Label("还没有 " + e.Name + " 的拉丝。", GooUI.Dim); return; }
            foreach (var p in mine)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(C(p.Name, "打开这一条"), p == SelectedPair ? GooUI.PillOn : GooUI.PillOff, GUILayout.Width(120f))) SelectedPair = p;
                string now = p.Dist < 0f ? "一端不见了（它挂着的那个还在吗？）" : (p.Joined > 0 ? "已连接 " + p.Joined + "/" + p.Strings : "已断开") + "，" + GooUI.F(p.Dist * 100f, "0.0") + " cm" + (p.On ? "" : "，已关闭");
                GUILayout.Label(now, GooUI.Dim);
                GUILayout.EndHorizontal();
            }
            var q = SelectedPair;
            if (q == null || q.Em != e) return;
            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("名称", GUILayout.Width(150f));
            q.Name = GUILayout.TextField(q.Name, GUILayout.Width(140f));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            bool on = GUILayout.Toggle(q.On, C(" 启用", "关：它的丝会断开且不再形成新丝"), GUILayout.Width(150f));
            if (on != q.On) { q.On = on; if (on) q.JoinAll = true; }
            GUILayout.FlexibleSpace();
            TlButtons("pr_on", q.Id, J(q.Name, " 启用"), q.On ? 1f : 0f, false);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            q.Through = GUILayout.Toggle(q.Through, C(" 穿透表面", "开：丝以及断后留下的珠不会落在任何东西上，会穿过去悬着。两种情况下两端都留在你点选的位置"), GUILayout.Width(190f));
            GUILayout.FlexibleSpace();
            TlButtons("pr_through", q.Id, J(q.Name, " 穿透"), q.Through ? 1f : 0f, false);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            bool still = GUILayout.Toggle(q.Still, C(" 无物理（保持形状）", StillTip), GUILayout.Width(210f));
            if (still != q.Still) { q.Still = Paint.PairStill = still; if (still) { Paint.PairBend = q.Bend; Paint.PairSwing = q.Swing; } KeepPairs(); }
            GUILayout.FlexibleSpace();
            TlButtons("pr_still", q.Id, J(q.Name, " 无物理"), q.Still ? 1f : 0f, false);
            GUILayout.EndHorizontal();
            if (q.Still)
            {
                float bend = Slide("下垂量", q.Bend, 0f, 0.5f, 0.1f, BendTip, "pr_bend", q.Id, null, 0f, 3f), swing = Slide("摆动", q.Swing, 0f, 1f, 0f, SwingTip, "pr_swing", q.Id, null, 0f, 3f);
                // as last set by hand (a Timeline key moves the slider without that)
                if (bend != q.Bend) q.Bend = Paint.PairBend = bend;
                if (swing != q.Swing) q.Swing = Paint.PairSwing = swing;
                KeepPairs();
            }
            q.Strings = Mathf.RoundToInt(Slide("丝线", q.Strings, 1, GooPair.Most, 3, "两点之间并排的丝数。它们会在两个位置周围略微散开，并逐根先后断开", "pr_strings", q.Id, "F0", 1f, GooPair.Most));
            q.SnapsAt = Slide("断裂距离 (cm)", q.SnapsAt * 100f, 0.5f, 30f, 5f, "两点拉开到多远时丝会断开：逐根断开，在 0.8～1.2 倍此值之间", "pr_snaps", q.Id) / 100f;
            q.FormsAt = Slide("形成距离 (cm)", q.FormsAt * 100f, 0.1f, 5f, 1f, "两点靠近到此值以内时生成新丝（最多为断裂距离的 0.75，否则会立刻再断）", "pr_forms", q.Id) / 100f;
            q.Thick = Slide("粗细", q.Thick, 0.1f, 3f, 0.5f, "丝的粗细，相对于源的粗细（物理页）的倍数。拉伸时会变细", "pr_thick", q.Id);
            q.Spread = Slide("展开宽度 (cm)", q.Spread * 100f, 0f, 6f, 1.2f, "一排丝的宽度，沿两点连线方向（沿嘴唇方向）分布。改动后会重新生成丝", "pr_spread", q.Id) / 100f;
            if (q.FormsAt > 0.75f * q.SnapsAt) GUILayout.Label("形成距离超过了断裂距离的 0.75：丝将在 " + GooUI.F(75f * q.SnapsAt, "0.0") + " cm 处形成。", GooUI.Dim);
            GUILayout.Label("已断开 " + q.Snaps + " 次" + (q.LastSnap > 0f ? "，最近一次在 " + GooUI.F(q.LastSnap * 100f, "0.0") + " cm" : "") + "。", GooUI.Dim);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(C("立即连接", "若两点距离小于断裂距离，立即形成所有丝"))) q.JoinAll = true;
            if (GUILayout.Button(C("立即断开", "立即断开所有丝；两点再次靠近时重新形成"))) q.SnapAll = true;
            if (GooUI.Sure(J("pair/del/", I(q.Id)), "移除", "移除这对拉丝、它的丝以及两端的粘液", 80f)) { sys.Pairs.Remove(sys, q); SelectedPair = null; _status = "已移除 " + q.Name + "。"; }
            GUILayout.EndHorizontal();
        }

        private void TriggerRow(string name, Trigger t, string id, int em, string tip)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(C(name, tip), GUILayout.Width(150f));
            bool was = GUI.enabled;
            GUI.enabled = TimelineClock.Installed;
            if (GUILayout.Button(C("在此打帧", J("把 ", name, " 写入时间轴光标处")), GUILayout.Width(74f))) _status = TimelineKeys.Key(id, em, name, null);
            GUI.enabled = was;
            if (GUILayout.Button(C(t.Value > 0.5f ? "帧值 1" : "帧值 0", J("把「", name, "」的这个值写入时间轴")), t.Value > 0.5f ? GooUI.PillOn : GooUI.PillOff, GUILayout.Width(74f)))
                t.Value = t.Value > 0.5f ? 0f : 1f;
            if (GUILayout.Button(C("立即", "现在就执行"), GUILayout.Width(50f))) t.Press();
            GUILayout.EndHorizontal();
        }

        private void PageTimeline(GooSystem sys)
        {
            GooUI.Fold("触发器", "「在此打帧」会在时间轴光标处打一个关键帧，没有轨道则自动创建。触发器在数值从 0 变成 1 时触发一次，每个循环都会再触发。");
            TriggerRow("全部清空", sys.ClearAll, "clearall", -1, "清除所有粘液");
            if (Selected != null)
            {
                TriggerRow("喷出", Selected.Squirt, "g_squirt", Selected.Id, "几下强力脉冲");
                TriggerRow("爆射", Selected.Burst, "g_burst", Selected.Id, "一次喷出一大团");
                TriggerRow("消散爆射", Selected.FadeBurst, "g_fburst", Selected.Id, "很快消散的爆射");
                TriggerRow("生成气泡", Selected.Foam, "g_foam", Selected.Id, "一批会破裂的气泡");
                TriggerRow("两端拉丝", Selected.Between, "g_between", Selected.Id, "射向另一端的丝");
                TriggerRow("清空此源", Selected.Clear, "g_clear", Selected.Id, "清除这个源的粘液");
            }

            if (TimelineClock.Installed && Selected != null && Selected.IsGoo) StrokeRows(Selected);

            GooUI.Fold("循环与速度", "时间轴循环时会发生什么，以及粘液运行得多快。");
            if (Selected != null)
            {
                var c = Selected;
                if (sys.Emitters.Count > 1) GUILayout.Label(J("清空设置属于 ", c.Name, "；每个源各自独立。"), GooUI.Dim);
                c.ClearAtLoop = GUILayout.Toggle(c.ClearAtLoop, " 循环开始时清空（关 = 粘液延续到下一轮）");
                c.ClearFade = Slide("清空渐隐时长", c.ClearFade, 0, 3, 0, "清空时这个源的粘液淡出所需秒数", "g_clearfade", c.Id);
            }
            else
            {
                sys.ClearAtLoop = GUILayout.Toggle(sys.ClearAtLoop, " 循环开始时清空（关 = 粘液延续到下一轮）");
                sys.ClearFade = Slide("清空渐隐时长", sys.ClearFade, 0, 3, 0, "清空时粘液淡出所需秒数", "clearfade", -1);
            }
            sys.SimSpeed = Slide("粘液速度", sys.SimSpeed, 0, 2, 1, "1 = 正常速度", "simspeed", -1, null, 0f, 10f);
            sys.FollowScale = GUILayout.Toggle(sys.FollowScale, " 时间缩放同时加速粘液（关 = 粘液保持自身速度）");
            // Timescale can be keyed, so the line is always there
            LiveUI.LiveRow.Text(Mathf.Abs(Time.timeScale - 1f) <= 0.005f ? "时间缩放为 1：粘液和动画都以正常速度运行。" : sys.FollowScale ? "时间缩放为 " + Time.timeScale.ToString("0.##") + "：粘液和动画以 " + Time.timeScale.ToString("0.##") + " 倍速运行。" : "时间缩放为 " + Time.timeScale.ToString("0.##") + "（仅作用于动画）；粘液保持自然速度。", GooUI.Dim);
            float dur = TimelineClock.Duration;
            if (TimelineClock.Installed && dur > 0f)
            {
                var e = sys.Emitters.FirstOrDefault(x => !x.ClearAtLoop && x[Pm.Lifetime] > dur * 3f);
                if (e != null) GUILayout.Label(e.Name + " 的寿命是 " + e[Pm.Lifetime].ToString("F0") + " 秒，而循环是 " + dur.ToString("F1") + " 秒：粘液会一圈圈堆积，循环无法无缝衔接。请调低「寿命」、开启「循环开始时清空」，或给「全部清空」打关键帧。", GooUI.Warn);
            }

            if (TimelineClock.Installed)
            {
                GooUI.Fold("时间轴列表", "每个滑块旁：R 恢复默认，O 选中后时间轴列表才会提供它，K 把它的值打到时间轴光标处。倾倒、喷出、爆射、拉丝、清空和冻结始终可用。");
                GUILayout.BeginHorizontal();
                GUILayout.Label(J("已用 O 选中的滑块：", I(GooInterpolables.Picks.Count)), GooUI.Dim);
                GUILayout.FlexibleSpace();
                GUI.enabled = GooInterpolables.Picks.Count > 0;
                if (GUILayout.Button("取消全部选中", GUILayout.Width(90))) { GooInterpolables.Picks.Clear(); TimelineKeys.Refresh(); _status = "时间轴中现在不提供任何滑块；按钮仍然可用。"; }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }

            GooUI.Fold("录制", "逐帧记录一遍时间轴播放。之后拖动时间轴显示的就是录制的那一帧，导出视频也和你看到的一致。");
            GUI.enabled = TimelineClock.Installed;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(sys.Rec.Recording ? "录制中..." : "录制一遍", sys.Rec.Recording ? GooUI.PillOn : GooUI.PillOff)) sys.Rec.Start(sys);
            GUI.enabled = sys.Rec.Frames.Count > 0;
            sys.Rec.Enabled = GUILayout.Toggle(sys.Rec.Enabled, " 使用录制", GUILayout.Width(70));
            if (GUILayout.Button("删除", GUILayout.Width(60))) sys.Rec.Drop();
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            sys.Rec.Prewarm = Mathf.RoundToInt(Slide("先播循环数", sys.Rec.Prewarm, 0, 6, 1, "在正式录制前先播的循环圈数", null, -1, null, 0f, 50f));
            float blend = Slide("循环融合", sys.Rec.Blend, 0, 2, 0.5f, "循环末尾融进开头的时长（秒），使循环无跳变。会随录制一起保存：改后需重录。0 = 关", null, -1, null, 0f, 30f);
            if (Mathf.Abs(blend - sys.Rec.Blend) > 1e-4f) sys.Rec.Blend = Mathf.Round(blend * 100f) / 100f;
            GUILayout.Label("无缝循环必须录制：粘液是模拟，不会自己重复。做视频循环时，VideoExport 关闭 Realign、Prewarm 设为 3。", GooUI.Wrap);
            if (!sys.Rec.Ready) return;
            string mb = (sys.Rec.Bytes / 1048576f).ToString("F1") + " MB";
            GUILayout.Label(sys.Rec.Frames.Count + " 帧，" + mb + (sys.Rec.Tail.Count > 0 ? "，接缝融合 " + sys.Rec.BlendTime.ToString("0.##") + " 秒" : "，无接缝融合"), GooUI.Dim);
            bool want = GUILayout.Toggle(sys.Rec.SaveInScene, " 保存到场景文件（文件增加 " + mb + "）");
            if (want && !sys.Rec.SaveInScene) _confirmSave = true;
            if (!want && sys.Rec.SaveInScene) sys.Rec.SaveInScene = false;
            if (_confirmSave)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("确实要写入场景文件吗？", GooUI.Warn);
                if (GUILayout.Button("是", GUILayout.Width(50))) { sys.Rec.SaveInScene = true; _confirmSave = false; }
                if (GUILayout.Button("否", GUILayout.Width(50))) _confirmSave = false;
                GUILayout.EndHorizontal();
            }
        }

        /// <summary>0.13.0: FADE BURST keyed at every stroke of a movement, as Plap Generator keys sounds.</summary>
        private void StrokeRows(Emitter e)
        {
            if (!GooUI.Fold("从动作生成消散爆射", "给时间轴里某个动作（胯部、骨骼、物品）的每一次抽动打上「消散爆射」。在时间轴中选中该动作最深处的那一帧，按「使用时间轴选区」，再按「写入关键帧」。写进去的是普通关键帧。")) return;
            var s = e.Strokes;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(C("使用时间轴选区", "取时间轴中选中关键帧的轨道和时间：即最深处"), GUILayout.Width(170f))) { bool ok; _status = StrokeKeys.TakeSelection(s, out ok); }
            GUILayout.Label(s.IsSet ? s.Alias + "，最深处在 " + s.Time.ToString("F2") + " s" : "尚未选择动作", s.IsSet ? GooUI.Head : GooUI.Dim);
            GUILayout.EndHorizontal();
            if (!s.IsSet) return;
            s.PushIn = Slide("最小推进", s.PushIn, 0.1f, 1, 0.8f, "要推进多少才算数，相对于上次推出距离的比例。越低 = 触发越早，浅的抽动也算", null, -1, null, 0.01f, 1f);
            s.PullOut = Slide("最小拉出", s.PullOut, 0, 0.9f, 0.2f, "要拉回多少之后下一次才算数，相对于上一次行程的比例", null, -1, null, 0f, 1f);
            s.Offset = Slide("提前 / 延后", s.Offset, -0.5f, 0.5f, 0, "每个关键帧加上多少秒：小于 0 = 早于最深处");
            float dur = Mathf.Max(1f, TimelineClock.Duration);
            s.From = Slide("起始", s.From, 0, dur, 0, "只取此时间之后的抽动，s");
            s.To = Slide("结束", s.To, 0, dur, 0, "只取此时间之前的抽动，s；0 = 到结尾");
            s.Invert = GUILayout.Toggle(s.Invert, C(" 反向", "改为寻找推出的那一程，而不是推进的一程"));
            s.Replace = GUILayout.Toggle(s.Replace, C(" 替换这个源的消散爆射关键帧", "关：新关键帧追加到已有的后面"));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(C("写入关键帧", J("在每次抽动处写入 ", e.Name, " 的消散爆射")), GUILayout.Width(170f))) { int n; _status = StrokeKeys.Write(s, e, out n); }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        private float _c, _st, _dr, _me;

        private static void TimeRow(string what, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(what, GooUI.Dim, GUILayout.Width(200f));
            GUILayout.Label(value);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        private static void SetCap(GooSystem sys, int n)
        {
            if (Selected != null) Selected.MaxBlobs = n; else sys.Strands.MaxNodes = n;
        }

        private readonly LiveUI.HeldValue _behind = new LiveUI.HeldValue();

        private void PageSpeed(GooSystem sys)
        {
            _c += (sys.MsBake - _c) * 0.05f; _st += (sys.MsStep - _st) * 0.05f; _dr += (sys.MsDraw - sys.MsMesh - _dr) * 0.05f; _me += (sys.MsMesh - _me) * 0.05f;
            GooUI.Fold("耗时", "每帧毫秒数（取平均）。");
            // the speed swings around the limit while a scene plays, so the line's place is always kept
            float behind = _behind.Of(1f - sys.Speed);
            LiveUI.LiveRow.Text(behind > 0.05f ? "这个场景太慢，粘液在屏幕上跟不上：它只以 " + ((1f - behind) * 100f).ToString("F0") + " % 的速度运行。导出时按完整速度显示。" : "粘液能跟上场景。", behind > 0.05f ? GooUI.Warn : GooUI.Dim, 2);
            TimeRow("碰撞体", J(N(_c, "F2"), " ms"));
            TimeRow("丝与液池", J(N(_st, "F2"), " ms"));
            TimeRow("绘制列表", J(N(_dr, "F2"), " ms"));
            TimeRow("物品材质网格", J(N(_me, "F2"), " ms"));
            TimeRow("跟随角色", J(N(sys.MsLate, "F2"), " ms"));
            TimeRow("液滴 / 液池块", sys.Strands.Alive + " / " + sys.Pools.Alive);
            TimeRow("溅点", sys.SplatCount.ToString());
            TimeRow("表面查询", sys.Strands.Skin.Questions.ToString());
            TimeRow("使用中的网格", sys.Strands.Skin.Used + ", " + sys.Strands.Skin.TrisLast + " 个三角面靠近粘液");
            TimeRow("绘制场", sys.Draw.LastW + " x " + sys.Draw.LastH);

            GooUI.Fold("精度", "粘液更轻量或更精细。下面两个开关只影响工作时看到的效果，绝不影响截图或导出。");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(C("快速", "更少液滴（此源）、更粗的碰撞和绘制"))) { sys.Strands.Skin.Detail = 0; SetCap(sys, 600); sys.Look.AutoDetail = 1f; sys.Look.FieldScale = 0.6f; }
            if (GUILayout.Button(C("正常", "启动时的设置"))) { sys.Strands.Skin.Detail = 1; SetCap(sys, 1200); sys.Look.AutoDetail = 1f; sys.Look.FieldScale = 1f; }
            GUILayout.EndHorizontal();
            if (Selected != null)
                Selected.MaxBlobs = Mathf.RoundToInt(Slide("最大液滴数（此源）", Selected.MaxBlobs, 200, StrandSolver.HardMax, 1200, J(Selected.Name, " 的最大液滴数：超过时最旧的腾位给新的"), "g_maxblobs", Selected.Id, null, 200f, StrandSolver.HardMax));
            else
                sys.Strands.MaxNodes = Mathf.RoundToInt(Slide("最大液滴数", sys.Strands.MaxNodes, 200, StrandSolver.HardMax, 1200, "最旧的腾位给新的", null, -1, null, 200f, StrandSolver.HardMax));
            if (sys.Emitters.Count > 1) GUILayout.Label("所有源合计最多 " + sys.TotalCap() + " 个液滴（总共最多 " + StrandSolver.HardMax + " 个）。", GooUI.Dim);
            if (sys.TotalCap() > 5000) GUILayout.Label("超过 5,000 个液滴：每帧开销增大，大致与液滴数成正比。", GooUI.Warn);
            sys.Look.FieldScale = Slide("绘制精度", sys.Look.FieldScale, 0.25f, 1, 1f, "屏幕上粘液绘制得多细（所有粘液）。越低 = 越快、越柔和", GooInterpolables.LookTrack("FieldScale"), -1, null, 0.25f, 1f);
            GUILayout.BeginHorizontal();
            GUILayout.Label(C("碰撞精度", "跟随角色和物品的精细程度"), GUILayout.Width(150f));
            for (int i = 0; i < 3; i++) if (GUILayout.Button(DetailNames[i], sys.Strands.Skin.Detail == i ? GooUI.PillOn : GooUI.PillOff)) sys.Strands.Skin.Detail = i;
            GUILayout.EndHorizontal();
            sys.Look.AutoDetail = GUILayout.Toggle(sys.Look.AutoDetail > 0.5f, C(" 自动降精度：粘液占屏幕很大时降低画面精度", "截屏和导出时绝不生效")) ? 1f : 0f;
            sys.Lod = GUILayout.Toggle(sys.Lod, C(" 工作时降低细节（截屏、导出和录制中永不生效）", "视野外的粘液不绘制，静止不动的粘液减少刷新"));

            GooUI.Fold("碰撞体", "每个粘液可落上的网格，以及它的跟随方式。");
            foreach (var m in sys.Strands.Skin.Meshes)
            {
                if (m.Rend == null) continue;
                GUILayout.Label(Place.NameOf(m.OwnerKey) + " / " + m.Rend.name + ": " + (m.Problem != "" ? m.Problem : m.Ready ? m.Triangles + " / " + m.FullTriangles + " 个三角面" + (m.Skinned ? "，带动画" : "") : m.FullTriangles > 0 ? "正在生成" : "附近还没有粘液"), m.Problem != "" ? GooUI.Warn : GooUI.Dim);
            }
        }

        // ------------------------------------------------------------------ rows

        /// <summary>A section of the selected goo's numbers: a heading that folds, with Reset, then its rows.</summary>
        private void Group(Emitter e, string group, string title, string what)
        {
            _foldOf = e; _foldGroup = group;
            // 0.20.1: a closed section's rows are not laid out at all (they were, off the window)
            if (GooUI.Fold(title, what, _resetIt ?? (_resetIt = () => ResetButton(_foldOf, _foldGroup)))) Rows(e, group);
        }

        // whose Reset the heading being drawn has
        private Emitter _foldOf;
        private string _foldGroup;
        private System.Action _resetIt, _colourIt;

        /// <summary>The right side of a COLOUR heading: a patch of it, and Reset.</summary>
        private System.Action ColourOf(Emitter e)
        {
            _foldOf = e;
            return _colourIt ?? (_colourIt = () =>
            {
                var o = _foldOf;
                GooUI.Swatch(new Color(o[Pm.ColR], o[Pm.ColG], o[Pm.ColB]), 40f, 16f);
                GUILayout.Space(8f);
                ResetButton(o, "颜色");
            });
        }

        private void ResetButton(Emitter e, string group)
        {
            if (!GooUI.Sure(J("reset/", group, "/", I(e.Id)), "重置", "将本小节恢复默认（此粘液）", 56f)) return;
            foreach (var d in InGroup(group))
                if (d.Id != Pm.Emitting && d.Id != Pm.Material) e.P[(int)d.Id] = d.Default;
            _status = e.Name + " 的「" + group + "」已恢复默认。";
        }

        /// <summary>0.11.0, 0.12.0: sections whose rows are not simply their group's, in the order they read best.</summary>
        private static readonly Dictionary<string, Pm[]> Lists = new Dictionary<string, Pm[]>
        {
            { "雨", new[] { Pm.RainX, Pm.RainZ, Pm.RainRound, Pm.RainRate, Pm.RainSize, Pm.RainSizeVary, Pm.RainSpeed, Pm.RainSpread, Pm.WindX, Pm.WindZ } },
            { "水花", new[] { Pm.SplashLife, Pm.WetPatchLife, Pm.RainStick, Pm.WetLife } },
            { "液滴外观", new[] { Pm.DropLook, Pm.DropStretch, Pm.DropAlpha, Pm.RainStreak, Pm.TrailWidth, Pm.TrailAlpha, Pm.RainR, Pm.RainG, Pm.RainB, Pm.RainBright, Pm.RainLight } },
            { "水花外观", new[] { Pm.SprSize, Pm.SprHeight, Pm.SprCrown, Pm.SprVary, Pm.SprAlpha, Pm.SprR, Pm.SprG, Pm.SprB, Pm.SprBright, Pm.SprLight } },
            { "湿痕外观", new[] { Pm.WetSize, Pm.WetVary, Pm.WetAlpha, Pm.WetDark, Pm.WetSkinDark, Pm.WetShine, Pm.WetR, Pm.WetG, Pm.WetB } },
            { "泡沫外观", new[] { Pm.BbGoo, Pm.BbFill, Pm.BbRim, Pm.BbGlint, Pm.BbContour } },
            { "波纹", new[] { Pm.WaveSpeed, Pm.RippleFade, Pm.RippleStrength, Pm.RippleHeight, Pm.PudFoam, Pm.PudSplash, Pm.PudSplashV, Pm.PudSplashSize, Pm.IdleWaves, Pm.IdleSize } },
            { "水洼", new[] { Pm.PudX, Pm.PudZ, Pm.PudDepth, Pm.PudBottom, Pm.PudRound, Pm.PudUneven, Pm.PudSeed, Pm.PudCorner, Pm.PudEdge, Pm.PudDetail, Pm.Refraction, Pm.PudReflect, Pm.PudSpec, Pm.PudQueue } },
        };

        private static readonly Dictionary<string, ParamDef[]> Groups = new Dictionary<string, ParamDef[]>();

        private static ParamDef[] InGroup(string group)
        {
            ParamDef[] a;
            if (Groups.TryGetValue(group, out a)) return a;
            Pm[] list;
            return Groups[group] = Lists.TryGetValue(group, out list) ? list.Select(id => Params.All[(int)id]).ToArray() : Params.All.Where(d => d.Group == group).ToArray();
        }

        /// <summary>0.12.0: a tint's three rows start with a patch of it.</summary>
        private static string TintTitle(Pm id) => id == Pm.RainR ? "雨色" : id == Pm.SprR ? "水花颜色" : id == Pm.WetR ? "湿痕颜色" : null;

        private void Rows(Emitter e, string group)
        {
            foreach (var d in InGroup(group))
            {
                // 0.12.0: a puddle's shape: two pills, and only its own rows
                if (d.Id == Pm.PudRound)
                {
                    bool painted = e.IsPainted, pud = e[Pm.PudRound] > 0.5f && !painted, rect = !pud && !painted;
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(C("形状", d.Tip), GUILayout.Width(120f));
                    if (GUILayout.Button(C("水洼", "椭圆形，边缘圆润不规则"), pud ? GooUI.PillOn : GooUI.PillOff)) { e.P[(int)Pm.PudRound] = 1f; if (rect) e.P[(int)Pm.PudBottom] = 0f; NoPaint(e); }
                    if (GUILayout.Button(C("矩形", "平整的矩形（浴缸的水），四角可直可圆"), rect ? GooUI.PillOn : GooUI.PillOff)) { e.P[(int)Pm.PudRound] = 0f; if (!rect) e.P[(int)Pm.PudBottom] = 1f; NoPaint(e); }
                    if (GUILayout.Button(C("手绘", "用画笔随手画出的任意形状"), painted ? GooUI.PillOn : GooUI.PillOff) && !painted)
                    {
                        if (rect) e.P[(int)Pm.PudBottom] = 0f;
                        e.P[(int)Pm.PudPaint] = 1f;
                        Paint.On = true; Paint.Kind = 8; Paint.Another = false;
                    }
                    TlButtons(J("g_", d.Key), e.Id, d.Label, e.P[(int)d.Id], false);
                    GUILayout.EndHorizontal();
                    if (painted) PaintPuddle(e);
                    continue;
                }
                if ((d.Id == Pm.PudX || d.Id == Pm.PudZ) && e.IsPainted) continue;
                if ((d.Id == Pm.PudUneven || d.Id == Pm.PudSeed) && e[Pm.PudRound] <= 0.5f && !e.IsPainted) continue;
                if (d.Id == Pm.PudCorner && (e[Pm.PudRound] > 0.5f || e.IsPainted)) continue;
                if ((d.Id == Pm.PudBottom || d.Id == Pm.PudFoam) && e[Pm.PudDepth] <= 0f) continue;
                if ((d.Id == Pm.PudSplashV || d.Id == Pm.PudSplashSize) && e[Pm.PudSplash] <= 0f) continue;
                if (((d.Id >= Pm.FbStrands && d.Id <= Pm.FbDrops) || (d.Id >= Pm.FbFly && d.Id <= Pm.FbVaried)) && e[Pm.FbKeep] <= 0.5f) continue;
                // 0.14.0: how they fly, only for those that do
                if ((d.Id == Pm.BbSpeed || d.Id == Pm.BbSpread || d.Id == Pm.BbGravity) && e[Pm.BbStick] > 0.5f) continue;
                // 0.15.0: with the goo's shader the goo's own look stands for these; an item's material has no fill either
                if ((d.Id == Pm.BbRim || d.Id == Pm.BbGlint || d.Id == Pm.BbContour) && e[Pm.BbGoo] > 0.5f) continue;
                if (d.Id == Pm.BbFill && BallsOf(e)) { GUILayout.Label("气泡是套用该物品材质的球体，透明度由该材质决定。", GooUI.Dim); continue; }
                string tint = TintTitle(d.Id);
                if (tint != null)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(tint, GooUI.Head);
                    GUILayout.Space(8f);
                    GooUI.Swatch(new Color(e.P[(int)d.Id], e.P[(int)d.Id + 1], e.P[(int)d.Id + 2]), 40f, 16f);
                    GUILayout.FlexibleSpace();
                    GUILayout.EndHorizontal();
                }
                if (!d.Toggle) { e.P[(int)d.Id] = Slide(d.Label, e.P[(int)d.Id], d.Min, d.Max, d.Default, d.Tip, J("g_", d.Key), e.Id, null, d.Least, d.Most); continue; }
                bool on = e.P[(int)d.Id] > 0.5f;
                bool changed = on != d.Default > 0.5f;
                GUILayout.BeginHorizontal();
                on = GUILayout.Toggle(on, C(J(" ", d.Label), d.Tip), changed ? Toggled : GUI.skin.toggle);
                e.P[(int)d.Id] = on ? 1f : 0f;
                GUILayout.FlexibleSpace();
                GUI.enabled = changed;
                if (GUILayout.Button(C("R", d.Default > 0.5f ? "恢复为开" : "恢复为关"), GUILayout.Width(22f))) e.P[(int)d.Id] = d.Default;
                GUI.enabled = true;
                TlButtons(J("g_", d.Key), e.Id, d.Label, e.P[(int)d.Id], false);
                bool open = GooUI.HelpButton(J("g_", d.Key, "_", I(e.Id)), d.Tip);
                GUILayout.EndHorizontal();
                if (open) GUILayout.Label(d.Tip, GooUI.Wrap);
            }
        }

        /// <summary>Its shape is an oval or a rectangle now; what was painted is kept, for when Painted is chosen again.</summary>
        private void NoPaint(Emitter e)
        {
            e.P[(int)Pm.PudPaint] = 0f;
            if (Paint.Kind == 8 || Paint.Kind == 9) Paint.On = false;
        }

        /// <summary>0.20.0: the brush of a painted puddle, on its own page.</summary>
        private void PaintPuddle(Emitter e)
        {
            var sys = GooSystem.Instance;
            bool water = Paint.Kind == 8 || Paint.Kind == 9, on = Paint.On && water;
            bool now = GUILayout.Toggle(on, C(" 按住鼠标左键绘制", "在地板或水洼所在平面上拖动。转视角：按住 Ctrl 拖动，或用右键/中键；滚轮调整笔刷大小"));
            if (now != on) { Paint.On = now; if (now && !water) Paint.Kind = 8; }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(C("加水", "沿绘制轨迹补水。相接的笔画会连成一片"), on && Paint.Kind == 8 && !Paint.Another ? GooUI.PillOn : GooUI.PillOff)) { Paint.On = true; Paint.Kind = 8; Paint.Another = false; }
            if (GUILayout.Button(C("擦除水", "在绘制处擦掉这个水洼的水"), on && Paint.Kind == 9 ? GooUI.PillOn : GooUI.PillOff)) { Paint.On = true; Paint.Kind = 9; Paint.Another = false; }
            if (GUILayout.Button(C("另起水洼", "下一笔开始一个新水洼，拥有自己的源和文件夹：可在别处、更高或更低，或使用不同外观"), on && Paint.Kind == 8 && Paint.Another ? GooUI.PillOn : GooUI.PillOff)) { Paint.On = true; Paint.Kind = 8; Paint.Another = true; }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            Paint.Size = Slide("笔刷大小", Paint.Size, 0.2f, 4, 1, "1 = 直径 10 cm。鼠标在地板上滚动滚轮等效");
            GUILayout.BeginHorizontal();
            bool could = GUI.enabled;
            GUI.enabled = could && sys.Strokes.Count > 0;
            if (GUILayout.Button(C(sys.Strokes.Count > 0 ? J("撤销笔画（", I(sys.Strokes.Count), "）") : "撤销笔画", "撤回上一笔；最多 20 笔。画笔开启时 Ctrl+Z 等效"))) UndoStroke(sys);
            GUI.enabled = could && e.Shape.HasWater;
            if (GUILayout.Button(C("清空形状", "移走它的所有水，以便重新绘制。撤销笔画可恢复"))) { Paint.ClearShape(sys, e); _status = e.Name + " 的形状已清空。撤销笔画可恢复。"; }
            GUI.enabled = could;
            GUILayout.EndHorizontal();
            if (!e.Shape.HasWater) GUILayout.Label("还没有水：开启画笔并在地板上绘制。", GooUI.Warn);
        }

        /// <summary>0.15.0: this source's bubbles are drawn with an item's material.</summary>
        private static bool BallsOf(Emitter e) => e[Pm.BbGoo] > 0.5f && e[Pm.Material] > 0.5f && e.Shader.Current() != null;

        private static GUIStyle _toggled;

        /// <summary>A switch that is not as it starts: its label in the heading colour.</summary>
        private static GUIStyle Toggled
        {
            get
            {
                if (_toggled != null) return _toggled;
                _toggled = new GUIStyle(GUI.skin.toggle);
                _toggled.normal.textColor = _toggled.onNormal.textColor = _toggled.hover.textColor = _toggled.onHover.textColor = GooUI.Gold;
                return _toggled;
            }
        }

        /// <summary>
        /// A slider row: its name (in the heading colour once changed), the slider, a box to type into, R (back to the
        /// default), O and K for one Timeline can key (O picks it so that Timeline's list offers it, as MaterialEditor's
        /// O does; K keys its value at the cursor), and "?" that shows what it does under the row.
        /// </summary>
        private float Slide(string label, float v, float min, float max, float def, string tip = "", string track = null, int em = -1, string fmt = null, float least = float.NaN, float most = float.NaN)
        {
            float lo, hi;
            Params.Limits(min, max, out lo, out hi);
            if (!float.IsNaN(least)) lo = least;
            if (!float.IsNaN(most)) hi = most;
            string key = J(track ?? label, "_", I(em));
            bool changed = Mathf.Abs(v - def) > 1e-6f;
            // from the right: "?" 22, K and O 22 each, R 22, the box 58, with 4 between them; the slider has the rest
            var row = Row();
            float x = row.width - 22f, help = x;
            if (track != null && TimelineClock.Installed) x -= 52f;
            else if (TimelineClock.Installed) x -= 56f;
            float tl = x, back = x - 26f, box = back - 62f;
            GUI.Label(LabelAt(row, 0f, 150f), C(label, tip), changed ? GooUI.Changed : GUI.skin.label);
            float n = GUI.HorizontalSlider(SliderAt(row, 154f, Mathf.Max(60f, box - 158f)), v, min, max);
            float t = GooUI.Number(TextAt(row, box, 58f), key, v, lo, hi, fmt ?? (max <= 0.2f ? "F4" : max < 30f ? "F2" : "F0"));
            if (t != v) n = t;
            GUI.enabled = changed;
            if (GUI.Button(ButtonAt(row, back, 22f), C("R", J("恢复为 ", N(def, "0.####"))))) n = def;
            GUI.enabled = true;
            if (track != null) TlButtons(ButtonAt(row, tl, 22f), ButtonAt(row, tl + 26f, 22f), track, em, label, n, true);
            bool open = GooUI.HelpButton(ButtonAt(row, help, 22f), key, tip);
            if (open) GUILayout.Label(tip, GooUI.Wrap);
            return n;
        }

        private void TlButtons(string track, int em, string label, float value, bool slider)
        {
            if (!TimelineClock.Installed) return;
            bool on = GooInterpolables.Picked(track, em);
            Picking(track, em, label, on, GUILayout.Button(C("O", on ? J("已选中：时间轴会提供「", label, "」（点击取消）") : J("选中「", label, "」，让时间轴提供它")), on ? GooUI.PillOn : GooUI.PillOff, GUILayout.Width(22f)));
            if (GUILayout.Button(C("K", J("在时间轴光标处为「", label, "」以当前值打关键帧")), GUILayout.Width(22f)))
                _status = TimelineKeys.Key(track, em, label, value, slider);
        }

        private void TlButtons(Rect o, Rect k, string track, int em, string label, float value, bool slider)
        {
            if (!TimelineClock.Installed) return;
            bool on = GooInterpolables.Picked(track, em);
            Picking(track, em, label, on, GUI.Button(o, C("O", on ? J("已选中：时间轴会提供「", label, "」（点击取消）") : J("选中「", label, "」，让时间轴提供它")), on ? GooUI.PillOn : GooUI.PillOff));
            if (GUI.Button(k, C("K", J("在时间轴光标处为「", label, "」以当前值打关键帧"))))
                _status = TimelineKeys.Key(track, em, label, value, slider);
        }

        private void Picking(string track, int em, string label, bool on, bool pressed)
        {
            if (!pressed) return;
            GooInterpolables.Pick(track, em, !on);
            TimelineKeys.Refresh();
            _status = on ? label + " 已不再出现在时间轴列表中。" : label + " 已出现在时间轴列表中。";
        }

        // ------------------------------------------------------------------ presets (right)

        private void Presets(GooSystem sys)
        {
            if (Selected != null && Selected.IsPuddle)
            {
                // a puddle has no goo physics: only its colour comes from a preset
                GUILayout.Label("水洼没有物理预设；用下方的着色器预设给它定颜色（水、清澈湿润、乳白……）。", GooUI.Wrap);
                GUILayout.Space(10f);
            }
            else PhysicsPresets();
            ShaderPresets(sys);
        }

        private void PhysicsPresets()
        {
            GUILayout.Label("物理预设", GooUI.Head);
            GUILayout.Label("只改当前粘液的运动方式，不改颜色。", GooUI.Wrap);
            GUI.enabled = Selected != null;
            foreach (var n in GooPresets.BuiltIn.Keys)
                if (GUILayout.Button(n)) { GooPresets.Put(n, Selected); _status = Selected.Name + " 已应用物理预设 " + n + "。"; }
            GUI.enabled = true;
            GUILayout.Label("我的预设", GooUI.Dim);
            string del = null, save = null;
            foreach (var n in GooPresets.OwnNames)
            {
                GUILayout.BeginHorizontal();
                GUI.enabled = Selected != null;
                if (GUILayout.Button(C(n, "把这个预设应用到正在编辑的粘液"))) { GooPresets.Put(n, Selected); _status = Selected.Name + " 已应用物理预设 " + n + "。"; }
                if (GooUI.Sure(J("save/", n), "保存", "把正在编辑的粘液存进这个预设", 40f)) save = n;
                GUI.enabled = true;
                if (GooUI.Sure(J("del/", n), "删", "删除这个预设", 22f)) del = n;
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            _newPreset = GUILayout.TextField(_newPreset, GUILayout.Width(92f));
            GUI.enabled = Selected != null && _newPreset.Trim() != "";
            if (GUILayout.Button(C("另存为新预设", "用正在编辑的粘液创建新预设"), GUILayout.Width(66f))) { save = _newPreset.Trim(); _newPreset = ""; }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (del != null) { GooPresets.Delete(del); _status = "已删除 " + del + "。"; }
            if (save != null) { GooPresets.Save(save, Selected); _status = "已保存 " + save + "。"; }
            GUILayout.Space(10f);
        }

        private void ShaderPresets(GooSystem sys)
        {
            string del = null, save = null;
            GUILayout.Label("着色器预设", GooUI.Head);
            GUILayout.Label("正在编辑的粘液的颜色和外观。", GooUI.Wrap);
            if (Selected != null && Selected[Pm.Material] > 0.5f) GUILayout.Label("这些粘液使用了物品材质：着色器预设只会改它的颜色数值和内置外观（用于内置绘制时）。", GooUI.Wrap);
            var look = Selected != null ? Selected.Look : sys.Look;
            foreach (var n in GooPresets.BuiltInLooks.Keys)
                if (GUILayout.Button(n)) { GooPresets.PutLook(n, Selected, look); _status = "已应用着色器预设 " + n + "。"; }
            GUILayout.Label("我的预设", GooUI.Dim);
            del = null; save = null;
            foreach (var n in GooPresets.OwnLookNames)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(C(n, "应用这个着色器预设"))) { GooPresets.PutLook(n, Selected, look); _status = "已应用着色器预设 " + n + "。"; }
                if (GooUI.Sure(J("savelook/", n), "保存", "把当前的颜色和外观存进这个预设", 40f)) save = n;
                if (GooUI.Sure(J("dellook/", n), "删", "删除这个预设", 22f)) del = n;
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            _newLook = GUILayout.TextField(_newLook, GUILayout.Width(92f));
            GUI.enabled = _newLook.Trim() != "";
            if (GUILayout.Button(C("另存为新预设", "用当前颜色和外观创建新着色器预设"), GUILayout.Width(66f))) { save = _newLook.Trim(); _newLook = ""; }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (del != null) { GooPresets.DeleteLook(del); _status = "已删除 " + del + "."; }
            if (save != null) { GooPresets.SaveLook(save, Selected, look); _status = "已保存着色器预设 " + save + "。"; }
        }
    }
}
