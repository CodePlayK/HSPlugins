using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;

namespace PapapaAudio
{
    /// <summary>
    /// 运行时播放器：负责加载/缓存 AudioClip，按打点配置挑选音频并通过 2D AudioSource 实时播放。
    /// 播放与 Timeline 时间轴彻底解耦：音频走 Unity 实时钟，不受 timescale / 暂停 / 停止影响，播完为止。
    /// </summary>
    public class PapapaManager : MonoBehaviour
    {
        private static readonly System.Random _rng = new System.Random();
        private static readonly Dictionary<string, AudioClip> _clipCache = new Dictionary<string, AudioClip>();
        private static readonly List<AudioSource> _active = new List<AudioSource>();

        /// <summary>单例（由插件入口创建，常驻）。</summary>
        public static PapapaManager Instance { get; private set; }

        private static int _suppressedFrame = -1;
        private static readonly FieldInfo _ociField = AccessTools.Field(typeof(Timeline.Interpolable), "oci");

        private float _nextDetachScan;

        /// <summary>当前帧的求值是否为"非播放求值"（拖动/Stop 的同步求值），此类求值不得触发音频。</summary>
        internal static bool IsEvaluationSuppressed => Time.frameCount == _suppressedFrame;

        private void Awake()
        {
            Instance = this;
        }

        private void Update()
        {
            // 低频自愈：把已绑定到工作区对象的 Papapa 轨道解绑为全局轨（删除对象不应连带删轨）
            if (Time.realtimeSinceStartup >= _nextDetachScan)
            {
                _nextDetachScan = Time.realtimeSinceStartup + 5f;
                try
                {
                    DetachFromObjects();
                }
                catch (Exception e)
                {
                    PapapaAudioPlugin.Log.LogError($"[Papapa] 轨道解绑扫描异常：{e}");
                }
            }
        }

        /// <summary>把所有 Papapa 轨道的 oci 引用清空：轨道变为全局轨，不再随对象删除而删除。</summary>
        private static void DetachFromObjects()
        {
            if (_ociField == null)
                return;
            foreach (Timeline.Interpolable interpolable in Timeline.Timeline.GetAllInterpolables(false))
            {
                if (interpolable.oci != null
                    && interpolable.owner == PapapaTrack.OwnerId
                    && interpolable.id == PapapaTrack.TrackId)
                    _ociField.SetValue(interpolable, null);
            }
        }

        #region Harmony 补丁

        /// <summary>
        /// 安装 Harmony 补丁：
        /// 1) Timeline.SeekPlaybackTime（拖动、逐帧、跳转）与 Timeline.Stop —— 在执行的帧打抑制标记。
        ///    这两个路径内部会临时把 isPlaying 置真并同步求值，不抑制的话拖动时间轴会误触发打点音频。
        /// 2) Timeline.AddInterpolable —— 新建的 Papapa 轨道若绑定了当前选中对象，立即解绑为全局轨。
        /// </summary>
        internal static void InstallHarmonyPatches(Harmony harmony)
        {
            MethodInfo seek = AccessTools.Method(typeof(Timeline.Timeline), "SeekPlaybackTime");
            if (seek != null)
                harmony.Patch(seek, prefix: new HarmonyMethod(typeof(PapapaManager), nameof(MarkSuppressed)));
            else
                PapapaAudioPlugin.Log.LogWarning("[Papapa] 未找到 Timeline.SeekPlaybackTime，拖动时间轴可能会误触发音频");

            MethodInfo stop = AccessTools.Method(typeof(Timeline.Timeline), "Stop");
            if (stop != null)
                harmony.Patch(stop, prefix: new HarmonyMethod(typeof(PapapaManager), nameof(MarkSuppressed)));

            MethodInfo addInterpolable = AccessTools.Method(typeof(Timeline.Timeline), "AddInterpolable");
            if (addInterpolable != null)
                harmony.Patch(addInterpolable, postfix: new HarmonyMethod(typeof(PapapaManager), nameof(AddInterpolablePostfix)));
            else
                PapapaAudioPlugin.Log.LogWarning("[Papapa] 未找到 Timeline.AddInterpolable，选中对象时添加的轨道最多 5 秒后由自愈扫描解绑");
        }

        private static void MarkSuppressed()
        {
            _suppressedFrame = Time.frameCount;
        }

        /// <summary>Timeline.AddInterpolable 后缀：Papapa 轨道新建时立即解除与选中对象的绑定。</summary>
        private static void AddInterpolablePostfix(object __result)
        {
            try
            {
                if (__result is Timeline.Interpolable interpolable
                    && interpolable.oci != null
                    && interpolable.owner == PapapaTrack.OwnerId
                    && interpolable.id == PapapaTrack.TrackId)
                    DetachFromObjects();
            }
            catch (Exception e)
            {
                PapapaAudioPlugin.Log.LogError($"[Papapa] 新轨道解绑异常：{e}");
            }
        }

        #endregion

        /// <summary>打点触发：按配置规则挑选一个条目并播放。</summary>
        /// <param name="config">命中的关键帧配置。</param>
        /// <param name="state">轨道运行时状态（随机防重/顺序游标记忆）。</param>
        internal static void Trigger(PapapaKeyframeConfig config, PapapaTriggerState state)
        {
            PapapaEntryRef entry = PickEntry(config, state);
            if (entry == null)
                return;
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
                return;
            }
            if (_clipCache.TryGetValue(file.id, out AudioClip cached) && cached != null)
                PlayClip(cached, entry, volumeScale);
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

        private IEnumerator LoadThenPlay(PapapaFile file, PapapaEntryRef entry, float volumeScale)
        {
            string path = PapapaLibrary.GetAudioPath(file);
            if (string.IsNullOrEmpty(path))
                yield break;
            AudioType type = file.fileName.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) ? AudioType.OGGVORBIS : AudioType.WAV;
            using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip("file:///" + path.Replace('\\', '/'), type))
            {
                yield return request.SendWebRequest();
                if (request.isNetworkError || request.isHttpError)
                {
                    PapapaAudioPlugin.Log.LogError($"[Papapa] 音频加载失败 {file.name}：{request.error}");
                    yield break;
                }
                AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
                if (clip == null)
                {
                    PapapaAudioPlugin.Log.LogError($"[Papapa] 音频解码失败 {file.name}（仅支持 WAV / OGG）");
                    yield break;
                }
                _clipCache[file.id] = clip;
                PlayClip(clip, entry, volumeScale);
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
