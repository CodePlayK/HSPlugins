using System;
using System.Collections.Generic;
using Studio;
using Timeline;

namespace PapapaAudio
{
    /// <summary>
    /// 负责向 Timeline 注册 "Papapa" 触发型轨道，并在每帧求值回调中做打点穿越检测。
    /// 检测原理：正常播放时 Timeline 每帧调用 interpolate 回调；回调里读取公开的
    /// Timeline.playbackTime，与上次求值的时间做区间比较——播放头在 (lastTime, t] 之间
    /// 跨越了哪些关键帧时间戳，就触发哪些打点；循环回绕（t 变小）时按
    /// (lastTime, duration] + [0, t] 两段收。该方式对单打点、密集打点、低帧率漏帧、
    /// 循环回绕均严格正确，拖动/Stop 的同步求值由 Harmony 帧抑制标记挡掉。
    /// Papapa 是全局单实例轨（同 timeScale）：轨道已存在时，"可添加轨道"列表中的模型行会隐藏，
    /// 需要多组不同音频的打点请放在同一条轨道上分别配置。
    /// </summary>
    public static class PapapaTrack
    {
        /// <summary>轨道归属 owner（Timeline 添加轨道列表中的分组名）。</summary>
        public const string OwnerId = "PapapaAudio";
        /// <summary>轨道 id。</summary>
        public const string TrackId = "PapapaTrack";

        private static bool _registered;

        /// <summary>向 Timeline 注册 Papapa 轨道模型（幂等）。</summary>
        public static void Register()
        {
            if (_registered)
                return;
            _registered = true;

            Timeline.Timeline.AddInterpolableModelDynamic(
                owner: OwnerId,
                id: TrackId,
                name: "Papapa",
                interpolateBefore: Evaluate,
                interpolateAfter: null,
                isCompatibleWithTarget: (oci) => ShouldOfferAdd(),
                getValue: (oci, parameter) => new PapapaKeyframeConfig(),
                readValueFromXml: (parameter, node) => PapapaKeyframeConfig.ReadFromXml(node),
                writeValueToXml: (parameter, writer, value) => PapapaKeyframeConfig.WriteToXml(writer, value),
                getParameter: (oci) => new PapapaTriggerState(),
                useOciInHash: false);
            PapapaLog.Info("Papapa 轨道模型注册完成");
        }

        /// <summary>
        /// "可添加轨道"列表的过滤谓词：轨道尚未创建时显示 Papapa 模型行，已创建时隐藏。
        /// 否则添加一次之后列表里仍会显示第二个 "Papapa" 行，看起来像重复建了两条轨道。
        /// </summary>
        private static bool ShouldOfferAdd()
        {
            try
            {
                foreach (Timeline.Interpolable interpolable in Timeline.Timeline.GetAllInterpolables(false))
                {
                    if (interpolable.owner == OwnerId && interpolable.id == TrackId)
                        return false;
                }
                return true;
            }
            catch
            {
                return true; // Timeline 尚未就绪时保守显示
            }
        }

        /// <summary>把运行时状态绑定到它所属的 Timeline 轨道实例（按 parameter 引用匹配）。</summary>
        private static void BindState(PapapaTriggerState state)
        {
            try
            {
                foreach (Timeline.Interpolable interpolable in Timeline.Timeline.GetAllInterpolables(false))
                {
                    if (ReferenceEquals(interpolable.parameter, state))
                    {
                        state.interpolable = interpolable;
                        return;
                    }
                }
            }
            catch (Exception e)
            {
                PapapaLog.Error($"轨道状态绑定失败：{e.Message}");
            }
        }

        /// <summary>Timeline 每帧求值回调：按播放时间区间检测穿越的打点并触发。</summary>
        /// <param name="oci">轨道关联对象（本轨道为全局轨，通常为 null）。</param>
        /// <param name="parameter">轨道运行时状态。</param>
        /// <param name="leftValue">当前区段起始关键帧的配置（本检测方式不依赖此参数）。</param>
        /// <param name="rightValue">当前区段结束关键帧的配置。</param>
        /// <param name="factor">区段内插值因子。</param>
        private static void Evaluate(ObjectCtrlInfo oci, object parameter, object leftValue, object rightValue, float factor)
        {
            PapapaTriggerState state = parameter as PapapaTriggerState;
            if (state == null)
            {
                PapapaLog.Error("求值回调收到 null 状态（parameter 类型异常）");
                return;
            }
            try
            {
                float t = Timeline.Timeline.playbackTime;

                // 诊断：记录前几次求值的原始参数
                if (state.evalLogCount < 6)
                {
                    state.evalLogCount++;
                    PapapaLog.Info($"求值#{state.evalLogCount}：时间={t:0.000} left={leftValue?.GetType().Name ?? "null"} factor={factor:0.000} 抑制={PapapaManager.IsEvaluationSuppressed} 播放中={Timeline.Timeline.isPlaying}");
                }

                // 拖动/Stop 的同步求值（Timeline 内部临时置 isPlaying）：只把时间基线挪到目标位置，绝不触发
                if (PapapaManager.IsEvaluationSuppressed)
                {
                    state.hasPrev = true;
                    state.lastTime = t;
                    return;
                }
                if (state.hasPrev == false)
                {
                    // 首次正常播放求值仅建立基线，不触发
                    state.hasPrev = true;
                    state.lastTime = t;
                    PapapaLog.Info($"建立播放时间基线 t={t:0.000}");
                    return;
                }

                if (state.interpolable == null)
                    BindState(state);

                float last = state.lastTime;
                if (t != last && state.interpolable != null)
                {
                    if (t > last)
                    {
                        foreach (KeyValuePair<float, Timeline.Keyframe> pair in state.interpolable.keyframes)
                        {
                            if (pair.Key > last && pair.Key <= t)
                                TriggerKeyframe(pair);
                        }
                    }
                    else
                    {
                        // 循环回绕：收 (last, duration] 和 [0, t] 两段
                        float duration = Timeline.Timeline.duration;
                        foreach (KeyValuePair<float, Timeline.Keyframe> pair in state.interpolable.keyframes)
                        {
                            if (pair.Key > last && pair.Key <= duration)
                                TriggerKeyframe(pair);
                        }
                        foreach (KeyValuePair<float, Timeline.Keyframe> pair in state.interpolable.keyframes)
                        {
                            if (pair.Key >= 0f && pair.Key <= t)
                                TriggerKeyframe(pair);
                        }
                    }
                }
                state.lastTime = t;
            }
            catch (Exception e)
            {
                PapapaLog.Error($"轨道求值异常：{e}");
                PapapaAudioPlugin.Log.LogError($"[Papapa] 轨道求值异常：{e}");
            }
        }

        /// <summary>触发一个被穿越的关键帧（未配置条目时只记日志）。</summary>
        private static void TriggerKeyframe(KeyValuePair<float, Timeline.Keyframe> pair)
        {
            if (pair.Value.value is PapapaKeyframeConfig config && config.entries.Count > 0)
            {
                PapapaLog.Info($"穿越打点 @ {pair.Key:0.000}s");
                PapapaManager.Trigger(config, pair.Value.parent.parameter as PapapaTriggerState);
            }
            else
                PapapaLog.Info($"穿越打点 @ {pair.Key:0.000}s，但该关键帧没有配置任何条目");
        }
    }
}
