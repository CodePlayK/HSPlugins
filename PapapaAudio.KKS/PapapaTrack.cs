using System;
using Studio;
using Timeline;

namespace PapapaAudio
{
    /// <summary>
    /// 负责向 Timeline 注册 "Papapa" 触发型轨道，并在每帧求值回调中做打点穿越检测。
    /// 检测原理：正常播放时 Timeline 会持续调用 interpolate 回调，回调携带当前区段
    /// （左值 = 区段起始关键帧配置，右值 = 区段结束关键帧配置）与插值因子。
    /// 当区段身份发生变化（引用改变）或因子回绕时，说明播放头刚刚越过一个打点关键帧，
    /// 此时应触发该关键帧（即新进入区段的左值）。该方式天然兼容循环播放、循环区与单打点轨道。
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

        /// <summary>Timeline 每帧求值回调：仅在正常播放时做穿越检测，命中则触发播放。</summary>
        /// <param name="oci">轨道关联对象（本轨道为全局轨，通常为 null）。</param>
        /// <param name="parameter">轨道运行时状态。</param>
        /// <param name="leftValue">当前区段起始关键帧的配置。</param>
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
                // 诊断：记录前几次求值的原始参数
                if (state.evalLogCount < 6)
                {
                    state.evalLogCount++;
                    PapapaLog.Info($"求值#{state.evalLogCount}：left={leftValue?.GetType().Name ?? "null"} right={rightValue?.GetType().Name ?? "null"} factor={factor:0.000} 抑制={PapapaManager.IsEvaluationSuppressed} 播放中={Timeline.Timeline.isPlaying}");
                }
                // 拖动/Stop 引起的同步求值（Timeline 内部临时置 isPlaying）：只更新基线，绝不触发
                if (PapapaManager.IsEvaluationSuppressed)
                {
                    Record(state, leftValue, rightValue, factor);
                    return;
                }
                if (state.hasPrev == false)
                {
                    // 首次求值仅建立基线（例如刚加载场景开始播放），不触发
                    PapapaLog.Info("建立求值基线（首次正常播放求值）");
                    Record(state, leftValue, rightValue, factor);
                    return;
                }

                bool crossed = ReferenceEquals(state.prevLeft, leftValue) == false
                            || ReferenceEquals(state.prevRight, rightValue) == false
                            || factor < state.prevFactor - 0.001f;
                if (crossed && leftValue is PapapaKeyframeConfig config)
                {
                    if (config.entries.Count > 0)
                        PapapaManager.Trigger(config, state);
                    else
                        PapapaLog.Info("穿越打点，但该关键帧没有配置任何条目");
                }
                Record(state, leftValue, rightValue, factor);
            }
            catch (Exception e)
            {
                PapapaLog.Error($"轨道求值异常：{e}");
                PapapaAudioPlugin.Log.LogError($"[Papapa] 轨道求值异常：{e}");
            }
        }

        private static void Record(PapapaTriggerState state, object leftValue, object rightValue, float factor)
        {
            state.prevLeft = leftValue;
            state.prevRight = rightValue;
            state.prevFactor = factor;
            state.hasPrev = true;
        }
    }
}
