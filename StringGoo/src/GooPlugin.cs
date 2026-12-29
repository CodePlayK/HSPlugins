// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using KKAPI.Studio;
using KKAPI.Studio.SaveLoad;
using UnityEngine;


namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin (formerly String Goo): stringy, bubbly goo for Studio.
    ///
    /// Not a fluid: strings of blobs that stretch, thin out, gather into heads and snap, stick to skin as webs,
    /// and pile up in slow heaps. Drawn flat, as camera-facing splats merged and cut in one pass, so it costs
    /// little and merges with rounded edges.
    /// </summary>
    [BepInPlugin(Guid, Name, Version)]
    [BepInProcess("CharaStudio")]
    [BepInDependency(KKAPI.KoikatuAPI.GUID)]
    [BepInDependency(TimelineClock.TimelineGuid, BepInDependency.DependencyFlags.SoftDependency)]
    public class GooPlugin : BaseUnityPlugin
    {
        /// <summary>Kept from String Goo: scenes, Timeline keys and the config file are saved under it.</summary>
        public const string Guid = "studio.string.goo";
        public const string Name = "IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin";
        public const string Version = "0.20.3";

        internal static ManualLogSource Log;
        internal static ConfigEntry<KeyboardShortcut> WindowHotkey;
        internal static ConfigEntry<string> ClosedFolds;
        internal static ConfigEntry<bool> PairStill;
        internal static ConfigEntry<float> PairBend, PairSwing;

        private void Awake()
        {
            Log = Logger;
            WindowHotkey = Config.Bind("General", "WindowHotkey", new KeyboardShortcut(KeyCode.G, KeyCode.LeftControl, KeyCode.LeftAlt), "打开插件窗口。");
            ClosedFolds = Config.Bind("General", "ClosedFolds", "", "窗口中哪些小节是折叠的（由窗口自己保存）。");
            PairStill = Config.Bind("New two-point strings", "NoPhysics", false, "新建的两点拉丝保持形状（同窗口中最后一次的选择）。");
            PairBend = Config.Bind("New two-point strings", "BendsDown", 0.1f, "下垂量，以两端距离为倍数（同窗口中最后一次的选择）。");
            PairSwing = Config.Bind("New two-point strings", "摆动", 0f, "跟随移动身体时的摆幅，0～1（同窗口中最后一次的选择）。");
            if (!StudioAPI.InsideStudio) return;

            GooSystem.Create();
            GooWindow.Create();
            StudioSaveLoadApi.RegisterExtraBehaviour<GooSceneData>(Guid);
            // KKAPI refuses Timeline registration while plugins are still loading
            StartCoroutine(RegisterWhenReady());
            Log.LogInfo(Name + " " + Version + " loaded. Timeline " + (TimelineClock.Installed ? "found." : "not found."));
        }

        private System.Collections.IEnumerator RegisterWhenReady()
        {
            yield return null;
            GooInterpolables.RegisterAll();
            MaskPass.Hook();
            StudioUndo.Hook();
        }

        private void OnApplicationQuit() { ParallelFor.Shutdown(); }
    }
}
