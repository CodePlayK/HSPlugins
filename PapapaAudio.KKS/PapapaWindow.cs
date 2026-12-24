using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Kf = Timeline.Keyframe;

namespace PapapaAudio
{
    /// <summary>
    /// Papapa 管理窗口：在 Timeline 中选中 Papapa 关键帧时自动弹出，
    /// 鼠标点击窗口外部或按 ESC 自动关闭（选中其它 Papapa 关键帧会重新弹出并绑定）。
    /// 上半区为当前关键帧的播放规则与条目配置，下半区为全局音频库管理。
    /// </summary>
    public class PapapaWindow : MonoBehaviour
    {
        private const int WindowId = 0x7ABA;
        private static readonly string[] RuleNames = { "固定", "随机", "随机防重", "顺序循环", "加权随机" };

        private Rect _rect;
        private bool _open;
        private Kf _boundKeyframe;
        private float _boundTime;
        private readonly List<Kf> _lastSelection = new List<Kf>();
        private Vector2 _configScroll = Vector2.zero;
        private Vector2 _libraryScroll = Vector2.zero;
        private string _search = "";
        private string _renameId;
        private string _renameBuffer = "";

        private void Awake()
        {
            float x = Mathf.Max(10f, Screen.width - 580f);
            _rect = new Rect(x, 90f, 560f, 660f);
        }

        private void Update()
        {
            try
            {
                WatchSelection();
            }
            catch (Exception e)
            {
                PapapaAudioPlugin.Log.LogError($"[Papapa] 窗口轮询异常：{e}");
            }
        }

        /// <summary>监视 Timeline 关键帧选择：Papapa 关键帧被选中时自动弹出，选择变化时重新绑定/关闭。</summary>
        private void WatchSelection()
        {
            if (Timeline.Timeline.InterfaceVisible == false)
            {
                if (_open)
                    Close();
                _lastSelection.Clear();
                return;
            }

            List<Kf> current = new List<Kf>();
            foreach (KeyValuePair<float, Kf> pair in Timeline.Timeline.GetSelectedKeyframes())
            {
                if (IsPapapa(pair.Value))
                    current.Add(pair.Value);
            }

            bool changed = current.Count != _lastSelection.Count || current.Except(_lastSelection).Any();
            if (changed == false)
                return;

            _lastSelection.Clear();
            _lastSelection.AddRange(current);

            if (current.Count > 0)
            {
                _boundKeyframe = current[0];
                _boundTime = 0f;
                foreach (KeyValuePair<float, Kf> pair in Timeline.Timeline.GetSelectedKeyframes())
                {
                    if (ReferenceEquals(pair.Value, current[0]))
                    {
                        _boundTime = pair.Key;
                        break;
                    }
                }
                Open();
            }
            else
            {
                Close();
            }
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
            _open = true;
            _renameId = null;
        }

        private void Close()
        {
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
                _rect = GUILayout.Window(WindowId, _rect, DrawWindow, $"Papapa 音频 — 关键帧 @ {_boundTime:0.000}s");
                _rect.x = Mathf.Clamp(_rect.x, -_rect.width + 60f, Screen.width - 60f);
                _rect.y = Mathf.Clamp(_rect.y, 0f, Mathf.Max(0f, Screen.height - 80f));
            }
            catch (Exception e)
            {
                PapapaAudioPlugin.Log.LogError($"[Papapa] 窗口绘制异常：{e}");
            }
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
                GUI.DragWindow(new Rect(0, 0, 100000, 22));
                return;
            }

            List<PapapaFile> files = FilteredFiles();

            // ---------------- 上半区：当前关键帧播放配置 ----------------
            GUILayout.Label($"规则与条目仅作用于该打点（已选 {config.entries.Count} 个条目）");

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

            GUI.DragWindow(new Rect(0, 0, 100000, 22));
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

        /// <summary>打开系统文件选择框导入音频（阻塞式，仅支持 WAV/OGG 多选）。</summary>
        private void ImportDialog()
        {
            try
            {
                using (System.Windows.Forms.OpenFileDialog dialog = new System.Windows.Forms.OpenFileDialog
                {
                    Title = "选择要导入的音频文件（仅支持 WAV / OGG）",
                    Filter = "音频文件 (*.wav;*.ogg)|*.wav;*.ogg",
                    Multiselect = true
                })
                {
                    if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    {
                        int count = PapapaLibrary.ImportFiles(dialog.FileNames).Count;
                        PapapaAudioPlugin.Log.LogMessage($"[Papapa] 已导入 {count} 个音频文件到 {PapapaLibrary.AudioDir}");
                    }
                }
            }
            catch (Exception e)
            {
                PapapaAudioPlugin.Log.LogError($"[Papapa] 导入窗口异常：{e}");
            }
            GUIUtility.ExitGUI();
        }
    }
}
