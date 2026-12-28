using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Studio;
using UnityEngine;

namespace BellyDeform
{
    /// <summary>
    /// KKS_BellyDeform 插件入口。
    /// 小腹凸起形变：bind 空间圆柱位置场顶点位移（方案 A），
    /// body 与全部衣物共用同一位置场，局部重建法线/切线，
    /// Timeline Interpolable 轨道 + IMGUI 面板双入口控制，
    /// 启用时可抑制 Pregnant+ 类组件（关闭恢复）。
    /// </summary>
    [BepInPlugin(GUID, PluginName, Version)]
    [BepInProcess("CharaStudio")]
    [BepInDependency(Timeline.Timeline.GUID, BepInDependency.DependencyFlags.SoftDependency)]
    public class BellyDeformPlugin : BaseUnityPlugin
    {
        public const string PluginName = "KKS_BellyDeform";
        public const string GUID = "com.codeplayk.bellydeform";
        public const string Version = "1.4.1";

        internal static ManualLogSource Log;
        internal static BellyDeformPlugin Instance;

        internal ConfigEntry<KeyboardShortcut> Hotkey;
        internal ConfigEntry<bool> ShowAtStart;
        internal ConfigEntry<bool> SuppressPregnancyPlus;
        internal ConfigEntry<string> SuppressPatterns;
        internal ConfigEntry<bool> DefaultFlip;
        internal ConfigEntry<float> WinX;
        internal ConfigEntry<float> WinY;

        private BellyWindow _window;
        private float _nextScan;
        private static string[] _patternCache;
        private static string _patternCacheSrc;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            Hotkey = Config.Bind("UI", "Toggle hotkey", new KeyboardShortcut(KeyCode.B),
                new ConfigDescription("显示 / 隐藏 Belly Deform 面板"));
            ShowAtStart = Config.Bind("UI", "Show window at start", false,
                new ConfigDescription("进入 Studio 后自动显示面板"));
            SuppressPregnancyPlus = Config.Bind("Compatibility", "Suppress pregnancy components", true,
                new ConfigDescription("启用形变的角色上自动禁用 Pregnant+ 等同类组件，关闭形变后恢复原状"));
            SuppressPatterns = Config.Bind("Compatibility", "Suppression patterns", "PregnancyPlus,Pregnancy",
                new ConfigDescription("组件类型全名匹配关键字，逗号分隔，不区分大小写"));
            DefaultFlip = Config.Bind("Compatibility", "Flip direction by default", false,
                new ConfigDescription("默认反转凸起方向：自动判定失误、凸到背面时打开（也可在面板里逐角色勾选）"));
            WinX = Config.Bind("UI", "Window X", -1f, "面板窗口 X（-1 = 默认位置）");
            WinY = Config.Bind("UI", "Window Y", -1f, "面板窗口 Y（-1 = 默认位置）");

            _window = gameObject.AddComponent<BellyWindow>();
        }

        private void Start()
        {
            // Timeline 为软依赖：存在才注册轨道
            if (Type.GetType("Timeline.Timeline,Timeline") != null)
                BellyTimeline.Register();
            else
                Log.LogWarning("[Belly] 未检测到 Timeline，仅面板手调可用");

            if (ShowAtStart.Value)
                _window.Show();
        }

        private void Update()
        {
            try
            {
                if (Hotkey.Value.IsDown())
                    _window.Toggle();

                // 周期性为新角色挂载控制器（Studio 加载角色 / 粘贴 / 场景载入）
                if (Time.time >= _nextScan)
                {
                    _nextScan = Time.time + 1f;
                    EnsureAllChars();
                }
            }
            catch (Exception e)
            {
                Log.LogError($"[Belly] Update 异常：{e}");
            }
        }

        private static void EnsureAllChars()
        {
            Studio.Studio studio = Singleton<Studio.Studio>.Instance;
            if (studio == null)
                return;
            foreach (KeyValuePair<TreeNodeObject, ObjectCtrlInfo> pair in studio.dicInfo)
            {
                OCIChar oci = pair.Value as OCIChar;
                if (oci != null)
                    BellyDeformer.Ensure(oci);
            }
        }

        /// <summary>抑制关键字（带缓存，避免每帧切分字符串）。</summary>
        internal static string[] GetSuppressPatterns()
        {
            string src = Instance.SuppressPatterns.Value;
            if (_patternCache == null || _patternCacheSrc != src)
            {
                _patternCache = (src ?? "").Split(',');
                _patternCacheSrc = src;
            }
            return _patternCache;
        }
    }
}
