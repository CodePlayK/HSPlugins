using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;

namespace PapapaAudio
{
    /// <summary>
    /// 运行时播放器：负责加载/缓存 AudioClip，按打点配置挑选音频并通过 2D AudioSource 实时播放。
    /// 播放与 Timeline 时间轴彻底解耦：音频走 Unity 实时钟，不受 timescale / 暂停 / 停止影响，播完为止。
    /// 同时承载全部 Harmony 运行时补丁（观察性钩子，不修改 Timeline 源码与行为）。
    /// </summary>
    public class PapapaManager : MonoBehaviour
    {
        private static readonly System.Random _rng = new System.Random();
        private static readonly Dictionary<string, AudioClip> _clipCache = new Dictionary<string, AudioClip>();
        private static readonly List<AudioSource> _active = new List<AudioSource>();

        /// <summary>单例（由插件入口创建，常驻）。</summary>
        public static PapapaManager Instance { get; private set; }

        private static int _suppressedFrame = -1;

        /// <summary>当前帧的求值是否为"非播放求值"（拖动/Stop 的同步求值），此类求值不得触发音频。</summary>
        internal static bool IsEvaluationSuppressed => Time.frameCount == _suppressedFrame;

        private void Awake()
        {
            Instance = this;
        }

        #region Harmony 补丁

        /// <summary>
        /// 安装 Harmony 补丁：
        /// 1) Timeline.SeekPlaybackTime（拖动、逐帧、跳转）与 Timeline.Stop —— 在执行的帧打抑制标记。
        ///    这两个路径内部会临时把 isPlaying 置真并同步求值，不抑制的话拖动时间轴会误触发打点音频。
        /// 2) Timeline.SelectKeyframes（所有关键帧选中的唯一入口）—— 选中/再次选中 Papapa 关键帧时
        ///    通知管理窗口弹出。
        /// </summary>
        internal static void InstallHarmonyPatches(Harmony harmony)
        {
            MethodInfo seek = AccessTools.Method(typeof(Timeline.Timeline), "SeekPlaybackTime");
            if (seek != null)
            {
                harmony.Patch(seek, prefix: new HarmonyMethod(typeof(PapapaManager), nameof(MarkSuppressed)));
                PapapaLog.Info("补丁 SeekPlaybackTime 安装成功");
            }
            else
            {
                PapapaAudioPlugin.Log.LogWarning("[Papapa] 未找到 Timeline.SeekPlaybackTime，拖动时间轴可能会误触发音频");
                PapapaLog.Error("补丁 SeekPlaybackTime 安装失败：方法不存在");
            }

            MethodInfo stop = AccessTools.Method(typeof(Timeline.Timeline), "Stop");
            if (stop != null)
            {
                harmony.Patch(stop, prefix: new HarmonyMethod(typeof(PapapaManager), nameof(MarkSuppressed)));
                PapapaLog.Info("补丁 Stop 安装成功");
            }
            else
                PapapaLog.Error("补丁 Stop 安装失败：方法不存在");

            MethodInfo selectKeyframes = AccessTools.Method(typeof(Timeline.Timeline), "SelectKeyframes",
                new[] { typeof(IEnumerable<KeyValuePair<float, Timeline.Keyframe>>) });
            if (selectKeyframes != null)
            {
                harmony.Patch(selectKeyframes, postfix: new HarmonyMethod(typeof(PapapaManager), nameof(SelectKeyframesPostfix)));
                PapapaLog.Info("补丁 SelectKeyframes 安装成功");
            }
            else
            {
                PapapaAudioPlugin.Log.LogWarning("[Papapa] 未找到 Timeline.SelectKeyframes，选中关键帧时窗口不会自动弹出");
                PapapaLog.Error("补丁 SelectKeyframes 安装失败：方法不存在");
            }
        }

        private static void MarkSuppressed()
        {
            _suppressedFrame = Time.frameCount;
        }

        /// <summary>Timeline.SelectKeyframes 后缀：把选中结果转告管理窗口（含再次选中同一关键帧的情况）。</summary>
        private static void SelectKeyframesPostfix(IEnumerable<KeyValuePair<float, Timeline.Keyframe>> keyframes)
        {
            try
            {
                PapapaWindow.NotifyKeyframeSelection(keyframes);
            }
            catch (Exception e)
            {
                PapapaAudioPlugin.Log.LogError($"[Papapa] 关键帧选中回调异常：{e}");
            }
        }

        #endregion

        /// <summary>打点触发：按配置规则挑选一个条目并播放。</summary>
        /// <param name="config">命中的关键帧配置。</param>
        /// <param name="state">轨道运行时状态（随机防重/顺序游标记忆）。</param>
        internal static void Trigger(PapapaKeyframeConfig config, PapapaTriggerState state)
        {
            PapapaLog.Info($"打点触发：规则={config.rule} 条目数={config.entries.Count} 整体音量={config.volumeScale:0.00}");
            PapapaEntryRef entry = PickEntry(config, state);
            if (entry == null)
            {
                PapapaLog.Error("挑选条目返回空，放弃播放");
                return;
            }
            PapapaLog.Info($"挑选：id={entry.fileId} 音量={entry.volume:0.00} 音调={entry.pitch:0.00} 权重={entry.weight:0.00}");
            PlayEntry(entry, config.volumeScale, "打点");
        }

        /// <summary>试听库文件。</summary>
        /// <param name="file">要试听的库文件。</param>
        /// <param name="volume">音量（0..1）。</param>
        /// <param name="pitch">音调。</param>
        internal static void Preview(PapapaFile file, float volume = 1f, float pitch = 1f)
        {
            if (file == null)
                return;
            PapapaLog.Info($"试听：{file.name}（{file.fileName}）");
            PlayEntry(new PapapaEntryRef { fileId = file.id, volume = volume, pitch = pitch }, 1f, "试听");
        }

        /// <summary>从缓存与播放列表中移除某个库文件的音频（库删除时调用）。</summary>
        internal static void DropClip(string fileId)
        {
            if (_clipCache.TryGetValue(fileId, out AudioClip clip))
                UnityEngine.Object.Destroy(clip);
            _clipCache.Remove(fileId);
        }

        private static void PlayEntry(PapapaEntryRef entry, float volumeScale, string source)
        {
            PapapaManager self = Instance;
            if (self == null)
                return;
            PapapaFile file = PapapaLibrary.GetFile(entry.fileId);
            if (file == null)
            {
                PapapaAudioPlugin.Log.LogWarning($"[Papapa] {source}：音频库中不存在 id={entry.fileId}（文件可能已被删除）");
                PapapaLog.Error($"{source}：音频库中不存在 id={entry.fileId}");
                return;
            }
            PapapaLog.Info($"{source}：解析文件 → {file.name}（{file.fileName}）");
            if (_clipCache.TryGetValue(file.id, out AudioClip cached) && cached != null)
            {
                PapapaLog.Info($"{source}：命中缓存，直接播放");
                PlayClip(cached, entry, volumeScale);
            }
            else
                self.StartCoroutine(self.LoadThenPlay(file, entry, volumeScale));
        }

        /// <summary>按规则挑选条目。</summary>
        private static PapapaEntryRef PickEntry(PapapaKeyframeConfig config, PapapaTriggerState state)
        {
            List<PapapaEntryRef> entries = config.entries;
            int count = entries.Count;
            if (count == 0)
                return null;
            PickerState picker = state.GetPicker(config);

            int idx;
            switch (config.rule)
            {
                case PapapaRule.Random:
                    idx = _rng.Next(count);
                    break;
                case PapapaRule.RandomNoRepeat:
                    idx = _rng.Next(count);
                    if (count > 1)
                        for (int guard = 0; idx == picker.lastPick && guard < 32; guard++)
                            idx = _rng.Next(count);
                    break;
                case PapapaRule.Sequence:
                    idx = picker.seqCursor % count;
                    picker.seqCursor++;
                    break;
                case PapapaRule.WeightedRandom:
                    idx = PickWeighted(entries, count);
                    break;
                case PapapaRule.Single:
                default:
                    idx = 0;
                    break;
            }
            picker.lastPick = idx;
            return entries[idx];
        }

        private static int PickWeighted(List<PapapaEntryRef> entries, int count)
        {
            float total = 0f;
            for (int i = 0; i < count; i++)
                total += Mathf.Max(0f, entries[i].weight);
            if (total <= 0f)
                return _rng.Next(count);
            float r = (float)_rng.NextDouble() * total;
            for (int i = 0; i < count; i++)
            {
                r -= Mathf.Max(0f, entries[i].weight);
                if (r <= 0f)
                    return i;
            }
            return count - 1;
        }

        /// <summary>
        /// 加载音频并播放。WAV 走自研 RIFF/PCM 解析（Unity 运行时解码器不支持 WAV，
        /// 只认 OGG VORBIS）；OGG 走 UnityWebRequest 解码。
        /// </summary>
        private IEnumerator LoadThenPlay(PapapaFile file, PapapaEntryRef entry, float volumeScale)
        {
            string path = PapapaLibrary.GetAudioPath(file);
            if (string.IsNullOrEmpty(path) || File.Exists(path) == false)
            {
                PapapaAudioPlugin.Log.LogError($"[Papapa] 音频文件不存在：{path}");
                PapapaLog.Error($"音频文件不存在：{path}");
                yield break;
            }

            AudioClip clip;
            if (file.fileName.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase))
            {
                clip = null;
                using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip("file:///" + path.Replace('\\', '/'), AudioType.OGGVORBIS))
                {
                    yield return request.SendWebRequest();
                    if (request.isNetworkError || request.isHttpError)
                    {
                        PapapaAudioPlugin.Log.LogError($"[Papapa] OGG 加载失败 {file.name}：{request.error}");
                        yield break;
                    }
                    clip = DownloadHandlerAudioClip.GetContent(request);
                }
                if (clip == null)
                {
                    PapapaAudioPlugin.Log.LogError($"[Papapa] OGG 解码失败 {file.name}");
                    PapapaLog.Error($"OGG 解码失败 {file.name}");
                    yield break;
                }
                PapapaLog.Info($"OGG 解码成功：长={clip.length:0.00}s {clip.frequency}Hz {clip.channels}ch");
            }
            else
            {
                clip = LoadWavFile(file, path);
                if (clip == null)
                    yield break;
            }

            _clipCache[file.id] = clip;
            PapapaAudioPlugin.Log.LogDebug($"[Papapa] 已加载 {file.name}：{clip.length:0.00}s / {clip.frequency}Hz / {clip.channels}ch");
            PlayClip(clip, entry, volumeScale);
        }

        /// <summary>自研 WAV 解析器：支持 PCM 8/16/24/32-bit 与 IEEE float 32-bit，含 WAVE_FORMAT_EXTENSIBLE。</summary>
        /// <param name="file">库条目（用于命名与日志）。</param>
        /// <param name="path">音频文件完整路径。</param>
        /// <returns>解析出的 AudioClip，失败时为 null。</returns>
        private static AudioClip LoadWavFile(PapapaFile file, string path)
        {
            try
            {
                byte[] data = File.ReadAllBytes(path);
                if (data.Length < 12
                    || data[0] != (byte)'R' || data[1] != (byte)'I' || data[2] != (byte)'F' || data[3] != (byte)'F'
                    || data[8] != (byte)'W' || data[9] != (byte)'A' || data[10] != (byte)'V' || data[11] != (byte)'E')
                {
                    PapapaAudioPlugin.Log.LogError($"[Papapa] 不是有效的 WAV 文件：{file.name}");
                    return null;
                }

                ushort format = 0, channels = 0, bits = 0;
                int sampleRate = 0;
                byte[] pcm = null;

                int pos = 12; // 跳过 RIFF 头
                while (pos + 8 <= data.Length)
                {
                    string chunkId = Encoding.ASCII.GetString(data, pos, 4);
                    int size = BitConverter.ToInt32(data, pos + 4);
                    int body = pos + 8;
                    if (body + size > data.Length)
                        size = data.Length - body; // 尾块截断容错

                    if (chunkId == "fmt ")
                    {
                        format = BitConverter.ToUInt16(data, body);
                        channels = BitConverter.ToUInt16(data, body + 2);
                        sampleRate = BitConverter.ToInt32(data, body + 4);
                        bits = BitConverter.ToUInt16(data, body + 14);
                        if (format == 0xFFFE && size >= 40)
                        {
                            // WAVE_FORMAT_EXTENSIBLE：用 SubFormat GUID 前 2 字段判断（1=PCM, 3=IEEE float）
                            ushort subFormat = BitConverter.ToUInt16(data, body + 24);
                            if (subFormat == 0x0001 || subFormat == 0x0003)
                                format = subFormat;
                        }
                    }
                    else if (chunkId == "data")
                    {
                        pcm = new byte[size];
                        Array.Copy(data, body, pcm, 0, size);
                    }
                    pos = body + size + (size & 1); // 奇数长度块有 1 字节对齐填充
                }

                if (pcm == null || format == 0 || channels == 0 || sampleRate == 0 || bits == 0)
                {
                    PapapaAudioPlugin.Log.LogError($"[Papapa] WAV 结构不完整（format={format}, channels={channels}, bits={bits}）：{file.name}");
                    return null;
                }

                int bytesPerSample = bits / 8;
                int frameSize = bytesPerSample * channels;
                if (frameSize == 0)
                {
                    PapapaAudioPlugin.Log.LogError($"[Papapa] WAV 位宽不支持（{bits} bit）：{file.name}");
                    return null;
                }
                int frames = pcm.Length / frameSize;
                if (frames <= 0)
                {
                    PapapaAudioPlugin.Log.LogError($"[Papapa] WAV 数据块为空：{file.name}");
                    return null;
                }

                float[] samples = new float[frames * channels];
                bool ok;
                if (format == 1) // PCM 整数
                    ok = ConvertPcm(pcm, samples, bits, frames * channels);
                else if (format == 3 && bits == 32) // IEEE float 32
                {
                    for (int i = 0; i < samples.Length; i++)
                        samples[i] = BitConverter.ToSingle(pcm, i * 4);
                    ok = samples.Length * 4 <= pcm.Length;
                }
                else
                {
                    PapapaAudioPlugin.Log.LogError($"[Papapa] WAV 编码不支持（format={format}, bits={bits}）：{file.name}");
                    return null;
                }
                if (ok == false)
                {
                    PapapaAudioPlugin.Log.LogError($"[Papapa] WAV 数据长度异常：{file.name}");
                    return null;
                }

                AudioClip clip = AudioClip.Create(file.name, frames, channels, sampleRate, false);
                clip.SetData(samples, 0);
                PapapaLog.Info($"WAV 解码成功 {file.name}：{frames} 帧 {channels}ch {sampleRate}Hz {bits}bit fmt={format}");
                return clip;
            }
            catch (Exception e)
            {
                PapapaAudioPlugin.Log.LogError($"[Papapa] WAV 解析异常 {file.name}：{e}");
                return null;
            }
        }

        /// <summary>PCM 整数样本归一化为 [-1,1] 浮点。</summary>
        private static bool ConvertPcm(byte[] pcm, float[] samples, int bits, int count)
        {
            int stride = bits / 8;
            if (pcm.Length < (long)count * stride)
                return false;
            switch (bits)
            {
                case 8: // 无符号 8-bit
                    for (int i = 0; i < count; i++)
                        samples[i] = (pcm[i] - 128) / 128f;
                    return true;
                case 16:
                    for (int i = 0; i < count; i++)
                    {
                        short v = (short)(pcm[i * 2] | (pcm[i * 2 + 1] << 8));
                        samples[i] = v / 32768f;
                    }
                    return true;
                case 24:
                    for (int i = 0; i < count; i++)
                    {
                        int o = i * 3;
                        int v = pcm[o] | (pcm[o + 1] << 8) | (pcm[o + 2] << 16);
                        if (v >= 0x800000)
                            v -= 0x1000000;
                        samples[i] = v / 8388608f;
                    }
                    return true;
                case 32:
                    for (int i = 0; i < count; i++)
                        samples[i] = BitConverter.ToInt32(pcm, i * 4) / 2147483648f;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>创建 2D AudioSource 立即播放；超过全局最大同播数时偷掉最旧的。</summary>
        private static void PlayClip(AudioClip clip, PapapaEntryRef entry, float volumeScale)
        {
            PapapaManager self = Instance;
            if (self == null)
                return;

            int max = Mathf.Max(1, PapapaLibrary.Data.maxSimultaneous);
            while (_active.Count >= max)
            {
                AudioSource oldest = _active[0];
                _active.RemoveAt(0);
                if (oldest != null)
                {
                    oldest.Stop();
                    UnityEngine.Object.Destroy(oldest.gameObject);
                }
            }

            GameObject go = new GameObject("PapapaSource");
            go.transform.SetParent(self.transform, false);
            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f; // 2D 直出，不随镜头距离衰减
            source.clip = clip;
            source.volume = Mathf.Clamp01(entry.volume) * Mathf.Clamp01(volumeScale);
            source.pitch = Mathf.Clamp(entry.pitch, 0.25f, 3f);
            source.Play();
            _active.Add(source);
            PapapaLog.Info($"开始播放：长={clip.length:0.00}s 音量={source.volume:0.00} 音调={source.pitch:0.00} 活跃={_active.Count}/{max}");
            self.StartCoroutine(self.CleanupWhenDone(go, source));
        }

        /// <summary>实时等待播放结束后回收 AudioSource（WaitForSecondsRealtime 不受 timescale 影响）。</summary>
        private IEnumerator CleanupWhenDone(GameObject go, AudioSource source)
        {
            float wait = Mathf.Max(0.1f, source.clip.length / Mathf.Max(0.05f, Mathf.Abs(source.pitch))) + 0.1f;
            yield return new WaitForSecondsRealtime(wait);
            while (source != null && source.isPlaying)
                yield return new WaitForSecondsRealtime(0.1f);
            _active.Remove(source);
            if (go != null)
                UnityEngine.Object.Destroy(go);
        }
    }
}
