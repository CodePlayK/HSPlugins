using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;
using UnityEngine.EventSystems;
using Kf = Timeline.Keyframe;

namespace PapapaAudio
{
    /// <summary>
    /// Papapa 管理窗口：Timeline 中选中（或再次选中）Papapa 关键帧时立即弹出；
    /// 点击窗口外部、按 ESC、或选中内容不再包含 Papapa 关键帧时关闭。
    /// 独立 IMGUI 窗口：整窗可拖动、自动置顶、窗口位置跨会话记忆（存 library.xml）。
    /// 上半区为当前关键帧的播放规则与条目配置，下半区为全局音频库管理。
    /// </summary>
    public class PapapaWindow : MonoBehaviour
    {
        private const int WindowId = 0x7ABA;
        private static readonly string[] RuleNames = { "固定", "随机", "随机防重", "顺序循环", "加权随机" };

        /// <summary>单例（由插件入口创建）。</summary>
        internal static PapapaWindow Instance { get; private set; }

        private Rect _rect;
        private bool _open;
        private Kf _boundKeyframe;
        private float _boundTime;
        private Vector2 _configScroll = Vector2.zero;
        private Vector2 _libraryScroll = Vector2.zero;
        private string _search = "";
        private string _renameId;
        private string _renameBuffer = "";
        private bool _posDirty;
        private float _nextPosSave;
        private EventSystem _blockedEventSystem;
        private bool _weDisabledEventSystem;
        private volatile bool _pickerRunning;
        private volatile bool _pickerDone;
        private volatile string[] _pendingImport;

        private void Awake()
        {
            Instance = this;
            float x = Mathf.Max(10f, Screen.width - 580f);
            float y = 90f;
            if (float.IsNaN(PapapaLibrary.Data.winX) == false && float.IsNaN(PapapaLibrary.Data.winY) == false)
            {
                x = PapapaLibrary.Data.winX;
                y = PapapaLibrary.Data.winY;
            }
            _rect = new Rect(x, y, 560f, 660f);
        }

        private void OnApplicationQuit()
        {
            RestoreEventSystem();
            SaveWindowPosition();
        }

        private void OnDestroy()
        {
            RestoreEventSystem();
        }

        private void Update()
        {
            try
            {
                UpdateInputBlock();
                // 窗口位置持久化（节流：拖动后 3 秒内落盘一次）
                if (_posDirty && Time.realtimeSinceStartup >= _nextPosSave)
                    SaveWindowPosition();

                // 文件选择结果回主线程处理（选择框在后台线程，不阻塞游戏）
                if (_pickerDone)
                {
                    _pickerDone = false;
                    _pickerRunning = false;
                    string[] picked = _pendingImport;
                    _pendingImport = null;
                    if (picked != null && picked.Length > 0)
                    {
                        int count = PapapaLibrary.ImportFiles(picked).Count;
                        PapapaLog.Info($"导入完成：{count} 个文件");
                        PapapaAudioPlugin.Log.LogMessage($"[Papapa] 已导入 {count} 个音频文件到 {PapapaLibrary.AudioDir}");
                    }
                    else
                        PapapaLog.Info("文件选择框取消/无选择");
                }

                // 关闭条件轮询：Timeline 面板关闭、或当前选择已不含 Papapa 关键帧
                // （覆盖不经 SelectKeyframes 的清选路径，如清空选择/删除关键帧/删除轨道）
                if (_open)
                {
                    if (Timeline.Timeline.InterfaceVisible == false)
                    {
                        Close();
                        return;
                    }
                    bool anyPapapa = false;
                    foreach (KeyValuePair<float, Kf> pair in Timeline.Timeline.GetSelectedKeyframes())
                    {
                        if (IsPapapa(pair.Value))
                        {
                            anyPapapa = true;
                            break;
                        }
                    }
                    if (anyPapapa == false)
                        Close();
                }
            }
            catch (Exception e)
            {
                PapapaAudioPlugin.Log.LogError($"[Papapa] 窗口轮询异常：{e}");
            }
        }

        /// <summary>
        /// 输入焦点捕获：鼠标悬停在窗口上时阻断游戏输入，防止点击穿透到后面的 Timeline / Studio。
        /// 1) 禁用 EventSystem —— 挡住 uGUI 输入（Timeline 关键帧点击、拖拽、缩放等）；
        /// 2) 每帧 Input.ResetInputAxes() —— 挡住直接轮询 Input 的游戏输入（Studio 相机拖拽等）。
        /// IMGUI 自身事件走独立管线，不受影响；鼠标离开窗口后立即恢复。
        /// 只恢复自己禁用的实例，避免与其它插件的同类逻辑互相干扰。
        /// </summary>
        private void UpdateInputBlock()
        {
            bool block = false;
            if (_open && _boundKeyframe != null)
            {
                Vector2 mouseGui = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
                block = _rect.Contains(mouseGui);
            }

            if (block)
            {
                EventSystem es = EventSystem.current;
                if (es != null && es.enabled)
                {
                    es.enabled = false;
                    _blockedEventSystem = es;
                    _weDisabledEventSystem = true;
                }
                Input.ResetInputAxes();
            }
            else
            {
                RestoreEventSystem();
            }
        }

        /// <summary>恢复被本窗口禁用的 EventSystem（仅限自己禁用的那个实例）。</summary>
        private void RestoreEventSystem()
        {
            if (_weDisabledEventSystem && _blockedEventSystem != null && _blockedEventSystem.enabled == false)
                _blockedEventSystem.enabled = true;
            _blockedEventSystem = null;
            _weDisabledEventSystem = false;
        }

        /// <summary>
        /// 由 Harmony 补丁在 Timeline.SelectKeyframes 之后调用：
        /// 选中结果里含 Papapa 关键帧时弹出（再次选中同一个也会重新弹出），否则关闭。
        /// </summary>
        internal static void NotifyKeyframeSelection(IEnumerable<KeyValuePair<float, Kf>> keyframes)
        {
            PapapaWindow self = Instance;
            if (self == null || keyframes == null)
                return;
            foreach (KeyValuePair<float, Kf> pair in keyframes)
            {
                if (IsPapapa(pair.Value))
                {
                    self._boundKeyframe = pair.Value;
                    self._boundTime = pair.Key;
                    PapapaLog.Info($"选中关键帧 @ {pair.Key:0.000}s");
                    self.Open();
                    return;
                }
            }
            self.Close();
        }

        /// <summary>判断某个 Timeline 关键帧是否属于 Papapa 轨道。</summary>
        internal static bool IsPapapa(Kf keyframe)
        {
            return keyframe != null
                && keyframe.parent != null
                && keyframe.parent.owner == PapapaTrack.OwnerId
                && keyframe.parent.id == PapapaTrack.TrackId;
        }

        private void Open()
        {
            if (_open == false)
                PapapaLog.Info("管理窗口弹出");
            _open = true;
            _renameId = null;
        }

        private void Close()
        {
            if (_open)
                PapapaLog.Info("管理窗口关闭");
            _open = false;
            _renameId = null;
        }

        private void OnGUI()
        {
            if (_open == false || _boundKeyframe == null)
                return;
            try
            {
                // 点击窗口外部：自动关闭
                if (Event.current.type == EventType.MouseDown && _rect.Contains(Event.current.mousePosition) == false)
                {
                    Close();
                    return;
                }
                // ESC：关闭
                if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
                {
                    Close();
                    return;
                }
                Rect before = _rect;
                _rect = GUILayout.Window(WindowId, _rect, DrawWindow, $"Papapa 音频 — 关键帧 @ {_boundTime:0.000}s");
                if (Mathf.Abs(_rect.x - before.x) > 0.01f || Mathf.Abs(_rect.y - before.y) > 0.01f)
                    _posDirty = true;
                _rect.x = Mathf.Clamp(_rect.x, -_rect.width + 80f, Screen.width - 80f);
                _rect.y = Mathf.Clamp(_rect.y, 0f, Mathf.Max(0f, Screen.height - 60f));
                GUI.BringWindowToFront(WindowId);
            }
            catch (Exception e)
            {
                PapapaAudioPlugin.Log.LogError($"[Papapa] 窗口绘制异常：{e}");
            }
        }

        private void SaveWindowPosition()
        {
            _posDirty = false;
            _nextPosSave = Time.realtimeSinceStartup + 3f;
            PapapaLibrary.Data.winX = _rect.x;
            PapapaLibrary.Data.winY = _rect.y;
            PapapaLibrary.Save();
        }

        private PapapaKeyframeConfig EnsureConfig()
        {
            if (_boundKeyframe == null)
                return null;
            if (_boundKeyframe.value is PapapaKeyframeConfig config)
                return config;
            config = new PapapaKeyframeConfig();
            _boundKeyframe.value = config;
            return config;
        }

        private void DrawWindow(int windowId)
        {
            PapapaKeyframeConfig config = EnsureConfig();
            if (config == null)
            {
                GUILayout.Label("当前关键帧没有 Papapa 配置");
                GUI.DragWindow();
                return;
            }

            List<PapapaFile> files = FilteredFiles();

            // ---------------- 上半区：当前关键帧播放配置 ----------------
            if (config.entries.Count == 0)
            {
                Color prevColor = GUI.color;
                GUI.color = Color.yellow;
                GUILayout.Label("⚠ 该打点未配置任何音频条目——播放经过时不会发声");
                GUI.color = prevColor;
            }
            int totalKeyframes = 0, configuredKeyframes = 0;
            if (_boundKeyframe.parent != null)
            {
                foreach (KeyValuePair<float, Kf> pair in _boundKeyframe.parent.keyframes)
                {
                    totalKeyframes++;
                    if (pair.Value.value is PapapaKeyframeConfig c && c.entries.Count > 0)
                        configuredKeyframes++;
                }
            }
            GUILayout.Label($"规则与条目仅作用于该打点（已选 {config.entries.Count} 个条目）— 本轨道 {totalKeyframes} 个打点，其中 {configuredKeyframes} 个已配置");

            GUILayout.BeginHorizontal();
            GUILayout.Label("播放规则", GUILayout.Width(56));
            int rule = GUILayout.Toolbar((int)config.rule, RuleNames);
            if (rule != (int)config.rule)
                config.rule = (PapapaRule)rule;
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("整体音量", GUILayout.Width(56));
            config.volumeScale = GUILayout.HorizontalSlider(config.volumeScale, 0f, 1f, GUILayout.Width(200f));
            GUILayout.Label(config.volumeScale.ToString("0.00"), GUILayout.Width(36));
            GUILayout.EndHorizontal();

            _configScroll = GUILayout.BeginScrollView(_configScroll, false, true, GUILayout.Height(230));
            if (files.Count == 0)
                GUILayout.Label(string.IsNullOrEmpty(_search) ? "（库为空，请先在下方导入音频文件）" : "（没有匹配搜索的文件）");
            foreach (PapapaFile file in files)
                DrawConfigRow(config, file);
            GUILayout.EndScrollView();

            GUILayout.Box(GUIContent.none, GUILayout.Height(2f)); // 分隔线

            // ---------------- 下半区：全局音频库 ----------------
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("导入音频...", GUILayout.Width(96)))
                ImportDialog();
            _search = GUILayout.TextField(_search ?? "", GUILayout.Width(150));
            GUILayout.Label("搜索", GUILayout.Width(30));
            GUILayout.Label("最大同播", GUILayout.Width(52));
            string maxText = GUILayout.TextField(PapapaLibrary.Data.maxSimultaneous.ToString(), GUILayout.Width(32));
            if (int.TryParse(maxText, out int newMax) && newMax >= 1 && newMax <= 64 && newMax != PapapaLibrary.Data.maxSimultaneous)
            {
                PapapaLibrary.Data.maxSimultaneous = newMax;
                PapapaLibrary.Save();
            }
            GUILayout.EndHorizontal();

            _libraryScroll = GUILayout.BeginScrollView(_libraryScroll, false, true, GUILayout.Height(170));
            if (files.Count == 0)
                GUILayout.Label("（库为空）");
            foreach (PapapaFile file in files)
                DrawLibraryRow(file);
            GUILayout.EndScrollView();

            // 整窗可拖动（按钮/滑条等控件自身会先消费鼠标事件，不受影响）
            GUI.DragWindow();
        }

        /// <summary>关键帧条目行：勾选加入本打点，加入后可调权重/音量/音调并试听。</summary>
        private void DrawConfigRow(PapapaKeyframeConfig config, PapapaFile file)
        {
            PapapaEntryRef entry = config.entries.FirstOrDefault(e => e.fileId == file.id);
            bool included = entry != null;

            GUILayout.BeginHorizontal();
            bool nowIncluded = GUILayout.Toggle(included, GUIContent.none, GUILayout.Width(18));
            if (nowIncluded && entry == null)
                config.entries.Add(new PapapaEntryRef { fileId = file.id });
            else if (nowIncluded == false && entry != null)
                config.entries.Remove(entry);

            GUILayout.Label(file.name, GUILayout.Width(126));
            if (GUILayout.Button("试听", GUILayout.Width(40)))
                PapapaManager.Preview(file, included ? entry.volume : 1f, included ? entry.pitch : 1f);

            if (included)
            {
                GUILayout.Label("权重", GUILayout.Width(26));
                entry.weight = GUILayout.HorizontalSlider(entry.weight, 0f, 10f, GUILayout.Width(50));
                GUILayout.Label(entry.weight.ToString("0.0"), GUILayout.Width(26));
                GUILayout.Label("音量", GUILayout.Width(26));
                entry.volume = GUILayout.HorizontalSlider(entry.volume, 0f, 1f, GUILayout.Width(50));
                GUILayout.Label(entry.volume.ToString("0.00"), GUILayout.Width(28));
                GUILayout.Label("音调", GUILayout.Width(26));
                entry.pitch = GUILayout.HorizontalSlider(entry.pitch, 0.25f, 3f, GUILayout.Width(50));
                GUILayout.Label(entry.pitch.ToString("0.00"), GUILayout.Width(28));
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        /// <summary>库管理行：重命名/试听/删除。</summary>
        private void DrawLibraryRow(PapapaFile file)
        {
            GUILayout.BeginHorizontal();
            if (_renameId == file.id)
            {
                _renameBuffer = GUILayout.TextField(_renameBuffer, GUILayout.Width(170));
                if (GUILayout.Button("确定", GUILayout.Width(44)))
                {
                    PapapaLibrary.RenameFile(file.id, _renameBuffer);
                    _renameId = null;
                }
                if (GUILayout.Button("取消", GUILayout.Width(44)))
                    _renameId = null;
            }
            else
            {
                GUILayout.Label(file.name, GUILayout.Width(170));
                if (GUILayout.Button("重命名", GUILayout.Width(52)))
                {
                    _renameId = file.id;
                    _renameBuffer = file.name;
                }
            }
            GUILayout.Label(file.fileName, GUILayout.Width(110));
            if (GUILayout.Button("试听", GUILayout.Width(44)))
                PapapaManager.Preview(file);
            if (GUILayout.Button("删除", GUILayout.Width(44)))
            {
                PapapaLibrary.DeleteEntry(file.id);
                _renameId = null;
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        /// <summary>按搜索词过滤库文件列表。</summary>
        private List<PapapaFile> FilteredFiles()
        {
            IEnumerable<PapapaFile> files = PapapaLibrary.Data.files;
            if (string.IsNullOrEmpty(_search) == false)
                files = files.Where(f => f.name != null && f.name.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0);
            return files.ToList();
        }

        /// <summary>
        /// 打开 Windows 原生文件选择框（WAV/OGG 多选），不阻塞游戏主线程：
        /// 对话框在独立 STA 线程上运行，并挂一个置顶的所有者窗口，保证它显示在游戏画面之上
        /// （否则会被全屏/无框游戏窗口压在下面，看起来像“没弹出”）；
        /// 选完后由 Update 回主线程导入，期间 Studio 照常运行。
        /// </summary>
        private void ImportDialog()
        {
            if (_pickerRunning)
                return;
            PapapaLog.Info("打开系统文件选择框（后台线程）");
            _pickerRunning = true;
            _pickerDone = false;
            _pendingImport = null;
            Thread picker = new Thread(() =>
            {
                try
                {
                    using (System.Windows.Forms.Form ownerForm = new System.Windows.Forms.Form
                    {
                        TopMost = true, // 置顶所有者 → 对话框浮在游戏之上
                        ShowInTaskbar = false,
                        WindowState = System.Windows.Forms.FormWindowState.Minimized // 不可见占位
                    })
                    using (System.Windows.Forms.OpenFileDialog dialog = new System.Windows.Forms.OpenFileDialog
                    {
                        Title = "选择要导入的音频文件（仅支持 WAV / OGG）",
                        Filter = "音频文件 (*.wav;*.ogg)|*.wav;*.ogg",
                        Multiselect = true
                    })
                    {
                        if (dialog.ShowDialog(ownerForm) == System.Windows.Forms.DialogResult.OK)
                            _pendingImport = dialog.FileNames;
                    }
                }
                catch (Exception e)
                {
                    PapapaAudioPlugin.Log.LogError($"[Papapa] 文件选择框异常：{e}");
                    PapapaLog.Error($"文件选择框异常：{e}");
                }
                finally
                {
                    _pickerDone = true;
                }
            });
            picker.SetApartmentState(ApartmentState.STA);
            picker.IsBackground = true;
            picker.Start();
            GUIUtility.ExitGUI();
        }
    }
}
