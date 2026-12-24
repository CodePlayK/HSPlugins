using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;

namespace PapapaAudio
{
    /// <summary>关键帧的音频挑选规则。</summary>
    public enum PapapaRule
    {
        /// <summary>固定播放列表第一个条目。</summary>
        Single = 0,
        /// <summary>完全随机。</summary>
        Random = 1,
        /// <summary>随机，且不与上一次触发重复同一个条目。</summary>
        RandomNoRepeat = 2,
        /// <summary>按列表顺序循环播放。</summary>
        Sequence = 3,
        /// <summary>按权重加权随机（权重 0 表示几乎不会被选中）。</summary>
        WeightedRandom = 4,
    }

    /// <summary>全局音频库中的一个文件条目。</summary>
    public class PapapaFile
    {
        /// <summary>库内唯一 id（GUID 字符串），场景关键帧通过它引用。</summary>
        public string id = "";
        /// <summary>显示名。</summary>
        public string name = "";
        /// <summary>存放在音频目录内的实际文件名（id + 扩展名）。</summary>
        public string fileName = "";
    }

    /// <summary>关键帧对某个库文件的引用与播放参数。</summary>
    public class PapapaEntryRef
    {
        /// <summary>引用的库文件 id。</summary>
        public string fileId = "";
        /// <summary>加权随机时的权重（其它规则下忽略）。</summary>
        public float weight = 1f;
        /// <summary>该文件的音量（0..1）。</summary>
        public float volume = 1f;
        /// <summary>该文件的音调（0.25..3）。</summary>
        public float pitch = 1f;
    }

    /// <summary>单个打点关键帧的完整播放配置（作为 Timeline keyframe.value 存储）。</summary>
    public class PapapaKeyframeConfig
    {
        /// <summary>播放规则。</summary>
        public PapapaRule rule = PapapaRule.Single;
        /// <summary>本关键帧整体音量系数（0..1，与各条目音量相乘）。</summary>
        public float volumeScale = 1f;
        /// <summary>参与本关键帧的文件引用列表（顺序即"固定/顺序循环"的顺序）。</summary>
        public List<PapapaEntryRef> entries = new List<PapapaEntryRef>();

        /// <summary>从 Timeline 场景 XML 的 keyframe 节点读取配置；缺失时返回默认配置。</summary>
        /// <param name="keyframeNode">keyframe XML 节点。</param>
        public static PapapaKeyframeConfig ReadFromXml(XmlNode keyframeNode)
        {
            PapapaKeyframeConfig config = new PapapaKeyframeConfig();
            try
            {
                XmlNode valueNode = keyframeNode?.SelectSingleNode("value");
                if (valueNode == null)
                    return config;

                XmlAttribute ruleAttr = valueNode.Attributes?["rule"];
                if (ruleAttr != null && int.TryParse(ruleAttr.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int rule)
                    && Enum.IsDefined(typeof(PapapaRule), rule))
                    config.rule = (PapapaRule)rule;

                XmlAttribute volumeAttr = valueNode.Attributes?["volumeScale"];
                if (volumeAttr != null && float.TryParse(volumeAttr.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float volumeScale))
                    config.volumeScale = volumeScale;

                XmlNodeList entryNodes = valueNode.SelectNodes("entry");
                if (entryNodes != null)
                {
                    foreach (XmlNode entryNode in entryNodes)
                    {
                        XmlAttribute idAttr = entryNode.Attributes?["fileId"];
                        if (idAttr == null || string.IsNullOrEmpty(idAttr.Value))
                            continue;
                        PapapaEntryRef entry = new PapapaEntryRef { fileId = idAttr.Value };
                        XmlAttribute attr = entryNode.Attributes?["weight"];
                        if (attr != null) float.TryParse(attr.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out entry.weight);
                        attr = entryNode.Attributes?["volume"];
                        if (attr != null) float.TryParse(attr.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out entry.volume);
                        attr = entryNode.Attributes?["pitch"];
                        if (attr != null) float.TryParse(attr.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out entry.pitch);
                        config.entries.Add(entry);
                    }
                }
            }
            catch (Exception e)
            {
                PapapaAudioPlugin.Log.LogError($"[Papapa] 读取关键帧配置失败，使用默认配置：{e}");
            }
            return config;
        }

        /// <summary>把配置写入 Timeline 场景 XML 的 keyframe 节点（作为 value 子元素）。</summary>
        /// <param name="writer">Timeline 提供的 XML 写入器。</param>
        /// <param name="value">要写入的配置对象。</param>
        public static void WriteToXml(System.Xml.XmlTextWriter writer, object value)
        {
            PapapaKeyframeConfig config = value as PapapaKeyframeConfig ?? new PapapaKeyframeConfig();
            writer.WriteStartElement("value");
            writer.WriteAttributeString("rule", ((int)config.rule).ToString(CultureInfo.InvariantCulture));
            writer.WriteAttributeString("volumeScale", config.volumeScale.ToString("0.######", CultureInfo.InvariantCulture));
            foreach (PapapaEntryRef entry in config.entries)
            {
                writer.WriteStartElement("entry");
                writer.WriteAttributeString("fileId", entry.fileId ?? "");
                writer.WriteAttributeString("weight", entry.weight.ToString("0.######", CultureInfo.InvariantCulture));
                writer.WriteAttributeString("volume", entry.volume.ToString("0.######", CultureInfo.InvariantCulture));
                writer.WriteAttributeString("pitch", entry.pitch.ToString("0.######", CultureInfo.InvariantCulture));
                writer.WriteEndElement();
            }
            writer.WriteEndElement();
        }
    }

    /// <summary>全局音频库数据（UserData/PapapaAudio/library.xml）。</summary>
    public class PapapaLibraryData
    {
        /// <summary>全局最大同时播放数（超限偷掉最旧的，防叠音）。</summary>
        public int maxSimultaneous = 8;
        /// <summary>库内文件列表。</summary>
        public List<PapapaFile> files = new List<PapapaFile>();
        /// <summary>管理窗口记忆的屏幕位置 X（float.NaN 表示尚未保存过）。</summary>
        public float winX = float.NaN;
        /// <summary>管理窗口记忆的屏幕位置 Y。</summary>
        public float winY = float.NaN;
    }

    /// <summary>
    /// Papapa 轨道的运行时状态，作为 Timeline 轨道 parameter 存在。
    /// 仅存活于内存（场景加载时通过 getParameter 重建），不参与序列化。
    /// </summary>
    public class PapapaTriggerState
    {
        /// <summary>是否已记录过求值基线。</summary>
        internal bool hasPrev;
        /// <summary>上一次求值的左值引用（区段起始关键帧的配置）。</summary>
        internal object prevLeft;
        /// <summary>上一次求值的右值引用。</summary>
        internal object prevRight;
        /// <summary>上一次求值的插值因子。</summary>
        internal float prevFactor;

        private readonly Dictionary<PapapaKeyframeConfig, PickerState> _pickers = new Dictionary<PapapaKeyframeConfig, PickerState>();

        /// <summary>前几次求值的日志计数（诊断用，超过 6 次后不再逐帧记录）。</summary>
        internal int evalLogCount;

        /// <summary>取某个关键帧配置对应的挑选状态（随机防重 / 顺序游标按关键帧独立记忆）。</summary>
        internal PickerState GetPicker(PapapaKeyframeConfig config)
        {
            if (_pickers.TryGetValue(config, out PickerState state) == false)
            {
                state = new PickerState();
                _pickers.Add(config, state);
            }
            return state;
        }
    }

    /// <summary>单个关键帧的挑选记忆（上次选中项、顺序游标）。</summary>
    public class PickerState
    {
        /// <summary>上一次挑选的条目索引（随机防重用）。</summary>
        internal int lastPick = -1;
        /// <summary>顺序循环游标。</summary>
        internal int seqCursor;
    }

    /// <summary>
    /// 插件自带的文件诊断日志（UserData/PapapaAudio/debug.log）。
    /// 每次游戏启动重写，不依赖 BepInEx 控制台是否开启，用于排查播放链路问题。
    /// </summary>
    internal static class PapapaLog
    {
        private static readonly object _lock = new object();

        private static string LogPath => System.IO.Path.Combine(PapapaLibrary.RootDir, "debug.log");

        /// <summary>开新会话：清空旧日志并写入会话头。</summary>
        internal static void StartNewSession()
        {
            try
            {
                System.IO.Directory.CreateDirectory(PapapaLibrary.RootDir);
                System.IO.File.WriteAllText(LogPath,
                    $"KKS_PapapaAudio v{PapapaAudioPlugin.Version} — 会话 {DateTime.Now:yyyy-MM-dd HH:mm:ss}\r\n");
            }
            catch { }
        }

        /// <summary>记录一条信息。</summary>
        internal static void Info(string message) => Write("INFO ", message);

        /// <summary>记录一条错误。</summary>
        internal static void Error(string message) => Write("ERROR", message);

        private static void Write(string level, string message)
        {
            try
            {
                lock (_lock)
                    System.IO.File.AppendAllText(LogPath, $"{DateTime.Now:HH:mm:ss.fff} [{level}] {message}\r\n");
            }
            catch { }
        }
    }
}
