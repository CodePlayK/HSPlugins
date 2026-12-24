using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace PapapaAudio
{
    /// <summary>
    /// Papapa 音频插件入口。
    /// 在 Timeline 上注册 "Papapa" 触发型音频轨道：播放头经过打点关键帧时按规则播放音频，
    /// 播放与 Timeline 时间轴彻底解耦（不受 timescale / 暂停 / 停止影响，拖动与回退不触发）。
    /// </summary>
    [BepInPlugin(GUID, PluginName, Version)]
    [BepInProcess("CharaStudio")]
    [BepInDependency(Timeline.Timeline.GUID)]
    public class PapapaAudioPlugin : BaseUnityPlugin
    {
        /// <summary>插件显示名。</summary>
        public const string PluginName = "KKS_PapapaAudio";
        /// <summary>插件 GUID。</summary>
        public const string GUID = "com.codeplayk.papapaaudio";
        /// <summary>插件版本。</summary>
        public const string Version = "1.0.0";

        /// <summary>全局日志输出。</summary>
        internal static ManualLogSource Log;

        private Harmony _harmony;

        private void Awake()
        {
            Log = Logger;
            PapapaLog.StartNewSession();
            PapapaLog.Info($"Awake：插件 {GUID} v{Version}");
            PapapaLibrary.Load();
            PapapaLog.Info($"音频库：{PapapaLibrary.Data.files.Count} 个文件，最大同播 {PapapaLibrary.Data.maxSimultaneous}");

            _harmony = new Harmony(GUID);
            PapapaManager.InstallHarmonyPatches(_harmony);

            GameObject managerGo = new GameObject("PapapaAudioManager");
            DontDestroyOnLoad(managerGo);
            managerGo.AddComponent<PapapaManager>();

            gameObject.AddComponent<PapapaWindow>();
            PapapaLog.Info("Awake 完成");
        }

        private void Start()
        {
            // Timeline 的轨道模型字典在其 Awake 时即可用；放在 Start 注册避免过早访问。
            PapapaTrack.Register();
            PapapaLog.Info("Start 完成（轨道模型已注册）");
        }
    }
}
