using System;
using System.Xml;
using Studio;
using UnityEngine;
using T = Timeline.Timeline;

namespace BellyDeform
{
    /// <summary>
    /// 向 Timeline 注册 Belly Deform 的参数轨道（Interpolable）。
    /// 与内置 Clothes State / Mouth Open 轨同一套机制：
    /// - 每个参数（Amount/Width/Height/OffsetY/Sag/Dir）一条模型，parameter 区分；
    /// - interpolateBefore 只写入参数并标脏，LateUpdate 统一重算顶点；
    /// - 曲线随场景卡通过 value/parameter 的 XML 读写持久化；
    /// - Timeline 播放 / 拖动 / 单帧步进都会触发求值，行为一致。
    /// </summary>
    internal static class BellyTimeline
    {
        internal const string OwnerId = "BellyDeform";
        internal const string TrackId = "belly";

        private static bool _registered;

        private static string ParamLabel(BellyParam p)
        {
            switch (p)
            {
                case BellyParam.Amount: return "Amount";
                case BellyParam.Width: return "Width";
                case BellyParam.Height: return "Height";
                case BellyParam.OffsetY: return "OffsetY";
                case BellyParam.Sag: return "Sag";
                case BellyParam.Dir: return "Dir";
                case BellyParam.Roundness: return "Roundness";
                case BellyParam.Drop: return "Drop";
                case BellyParam.Tuck: return "Tuck";
                case BellyParam.Blend: return "Blend";
                default: return p.ToString();
            }
        }

        /// <summary>注册所有参数轨道（幂等；Timeline 未加载时不调用）。</summary>
        internal static void Register()
        {
            if (_registered)
                return;
            try
            {
                foreach (BellyParam p in Enum.GetValues(typeof(BellyParam)))
                {
                    // 注意：重载场景时 Timeline 只按 owner+id 取第一条模型（Amount）再用 XML 的 parameter 重建 Interpolable，
                    // 所以回调必须按传入的 parameter 分派，不能捕获注册时的 p，否则重载后所有轨道都会退化为 Amount。
                    T.AddInterpolableModelStatic(
                        owner: OwnerId,
                        id: TrackId,
                        parameter: (int)p,
                        name: "Belly " + ParamLabel(p),
                        interpolateBefore: (oci, parameter, leftValue, rightValue, factor) =>
                        {
                            BellyDeformer d = BellyDeformer.Find(oci as OCIChar);
                            if (d == null)
                                return;
                            float v = Mathf.LerpUnclamped((float)leftValue, (float)rightValue, factor);
                            d.SetParam((BellyParam)Convert.ToInt32(parameter), v, true);
                        },
                        interpolateAfter: null,
                        isCompatibleWithTarget: oci => oci is OCIChar && BellyDeformer.Ensure((OCIChar)oci) != null,
                        getValue: (oci, parameter) =>
                        {
                            BellyDeformer d = BellyDeformer.Find((OCIChar)oci);
                            return d != null ? d.GetParam((BellyParam)Convert.ToInt32(parameter)) : 0f;
                        },
                        readValueFromXml: (parameter, node) => XmlConvert.ToSingle(node.Attributes["value"].Value),
                        writeValueToXml: (parameter, writer, value) => writer.WriteAttributeString("value", XmlConvert.ToString((float)value)),
                        readParameterFromXml: (oci, node) => XmlConvert.ToInt32(node.Attributes["parameter"].Value),
                        writeParameterToXml: (oci, writer, parameter) => writer.WriteAttributeString("parameter", XmlConvert.ToString((int)parameter)),
                        checkIntegrity: (oci, leftValue, rightValue, parameter) =>
                        {
                            BellyDeformer d = BellyDeformer.Find(oci as OCIChar);
                            return d != null && d.Supported;
                        },
                        getFinalName: (n, oci, parameter) => "Belly " + ParamLabel((BellyParam)Convert.ToInt32(parameter)));
                }
                _registered = true;
                BellyDeformPlugin.Log.LogInfo($"[Belly] Timeline 轨道注册完成（{Enum.GetValues(typeof(BellyParam)).Length} 参数）");
            }
            catch (Exception e)
            {
                BellyDeformPlugin.Log.LogError($"[Belly] Timeline 轨道注册失败：{e}");
            }
        }
    }
}
