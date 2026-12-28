using System;
using BepInEx;
using BepInEx.Logging;

namespace PpeTimeline
{
    /// <summary>
    /// KKS_PpeTimeline 插件入口。
    /// 给 PPE（KKS_PostProcessingEffect / PostProcessingEffectsV3）的景深接上 Timeline 轨道：
    /// 只通过 PPv2 公共 API（PostProcessVolume.profile 里的 DepthOfField）写入，
    /// 不依赖 PPE 的内部类型，也不修改 PPE 的配置。
    /// </summary>
    [BepInPlugin(GUID, PluginName, Version)]
    [BepInProcess("CharaStudio")]
    [BepInDependency(Timeline.Timeline.GUID, BepInDependency.DependencyFlags.SoftDependency)]
    public class PpeTimelinePlugin : BaseUnityPlugin
    {
        public const string PluginName = "KKS_PpeTimeline";
        public const string GUID = "com.codeplayk.ppetimeline";
        public const string Version = "1.0.0";

        internal static ManualLogSource Log;

        private void Awake()
        {
            Log = Logger;
        }

        private void Start()
        {
            // Timeline 为软依赖：存在才注册轨道
            if (Type.GetType("Timeline.Timeline,Timeline") != null)
                DofTimeline.Register();
            else
                Log.LogWarning("[PPETimeline] 未检测到 Timeline，未注册轨道");
        }

        private void LateUpdate()
        {
            try
            {
                DofTimeline.LateApply();
            }
            catch (Exception e)
            {
                Log.LogError($"[PPETimeline] LateUpdate 异常：{e}");
            }
        }
    }
}
