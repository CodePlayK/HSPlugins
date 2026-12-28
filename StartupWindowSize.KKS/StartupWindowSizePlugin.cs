using System;
using System.Collections;
using System.Runtime.InteropServices;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace StartupWindowSize
{
    /// <summary>
    /// KKS_StartupWindowSize 插件入口。
    ///
    /// 在 F1 菜单（BepInEx Configuration Manager）里提供「启动时窗口大小」设置：
    ///   - 启动：游戏在 Init 场景里会先按 UserData\setup.xml 调一次 Screen.SetResolution，
    ///     所以本插件等到进入 StudioStart / Studio 场景后再延迟几帧应用配置的宽高（窗口模式），
    ///     可选把窗口居中到当前显示器的工作区；
    ///   - F1 菜单里改动宽高/开关会立即生效（预览）并写入配置文件，下次启动继续沿用。
    /// </summary>
    [BepInPlugin(GUID, PluginName, Version)]
    [BepInProcess("CharaStudio")]
    public class StartupWindowSizePlugin : BaseUnityPlugin
    {
        public const string PluginName = "KKS_StartupWindowSize";
        public const string GUID = "com.codeplayk.startupwindowsize";
        public const string Version = "1.0.0";

        public const int MinWidth = 320;
        public const int MaxWidth = 7680;
        public const int MinHeight = 240;
        public const int MaxHeight = 4320;

        internal static ManualLogSource Log;

        internal ConfigEntry<bool> Enabled;
        internal ConfigEntry<int> Width;
        internal ConfigEntry<int> Height;
        internal ConfigEntry<bool> CenterWindow;

        private bool _pendingApply;
        private int _applyAtFrame;
        private bool _startupHandled;
        private Coroutine _centerRoutine;

        private void Awake()
        {
            Log = Logger;

            Enabled = Config.Bind("Startup window", "Enable", true,
                new ConfigDescription("启动工作室时按下面的宽高设置窗口大小。关闭则沿用游戏自带的分辨率设置（UserData\\setup.xml / 上次窗口大小）"));
            Width = Config.Bind("Startup window", "Window width", 1920,
                new ConfigDescription("启动时的窗口宽度，单位像素（有效范围 320 ~ 7680）"));
            Height = Config.Bind("Startup window", "Window height", 1080,
                new ConfigDescription("启动时的窗口高度，单位像素（有效范围 240 ~ 4320）"));
            CenterWindow = Config.Bind("Startup window", "Center window", true,
                new ConfigDescription("调整窗口大小后把窗口居中到当前显示器的工作区"));

            Enabled.SettingChanged += OnSettingChanged;
            Width.SettingChanged += OnSettingChanged;
            Height.SettingChanged += OnSettingChanged;
            CenterWindow.SettingChanged += OnSettingChanged;

            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void Start()
        {
            // 兜底：万一插件 Awake 时已经进入了工作室场景
            if (_startupHandled) return;
            string active = SceneManager.GetActiveScene().name;
            if (active == "StudioStart" || active == "Studio")
                HandleStartupScene();
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "StudioStart" && scene.name != "Studio") return;
            HandleStartupScene();
        }

        private void HandleStartupScene()
        {
            if (_startupHandled) return;
            _startupHandled = true;

            if (!Enabled.Value)
            {
                Log.LogInfo("Startup window size is disabled; keeping the game's own resolution");
                return;
            }

            // Init 场景里 InitScene.Start() 会先按 setup.xml 调 Screen.SetResolution，
            // 等进入工作室场景后再延迟几帧应用，避免被覆盖。
            RequestApply(3);
        }

        private void OnSettingChanged(object sender, EventArgs e)
        {
            // 在 F1 菜单里修改后立即生效（预览），并合并短时间内连续触发的改动
            RequestApply(3);
        }

        private void RequestApply(int delayFrames)
        {
            _pendingApply = true;
            _applyAtFrame = Time.frameCount + delayFrames;
        }

        private void Update()
        {
            if (!_pendingApply || Time.frameCount < _applyAtFrame) return;
            _pendingApply = false;
            ApplyNow();
        }

        private void ApplyNow()
        {
            if (!Enabled.Value) return;

            int w = Width.Value;
            int h = Height.Value;
            int cw = Mathf.Clamp(w, MinWidth, MaxWidth);
            int ch = Mathf.Clamp(h, MinHeight, MaxHeight);
            if (cw != w || ch != h)
                Log.LogWarning("Requested window size " + w + "x" + h + " is out of range, clamped to " + cw + "x" + ch);
            w = cw;
            h = ch;

            bool already = Screen.width == w && Screen.height == h && !Screen.fullScreen;
            if (already)
            {
                Log.LogInfo("Window is already " + w + "x" + h + " (" + Screen.fullScreenMode + ")");
                if (CenterWindow.Value) ScheduleCenter(w, h);
                return;
            }

            Log.LogInfo("Setting window size: " + Screen.width + "x" + Screen.height + " (" + Screen.fullScreenMode + ") -> " + w + "x" + h);
            Screen.SetResolution(w, h, FullScreenMode.Windowed);
            if (CenterWindow.Value) ScheduleCenter(w, h);
        }

        private void ScheduleCenter(int w, int h)
        {
            if (_centerRoutine != null) StopCoroutine(_centerRoutine);
            _centerRoutine = StartCoroutine(CenterRoutine(w, h));
        }

        private IEnumerator CenterRoutine(int w, int h)
        {
            // 等待 SetResolution 生效：Screen 尺寸变成目标值后再多等两帧，让窗口外框尺寸稳定
            float deadline = Time.realtimeSinceStartup + 2f;
            while ((Screen.width != w || Screen.height != h) && Time.realtimeSinceStartup < deadline)
                yield return null;
            yield return null;
            yield return null;

            if (!CenterWindow.Value)
            {
                _centerRoutine = null;
                yield break;
            }

            IntPtr hwnd = GetGameWindow();
            if (hwnd == IntPtr.Zero)
                Log.LogWarning("Game window handle not found, skip centering");
            else if (CenterWindowOnMonitor(hwnd))
                Log.LogInfo("Window centered (screen " + Screen.width + "x" + Screen.height + ")");
            else
                Log.LogWarning("Failed to center the game window");

            _centerRoutine = null;
        }

        private const uint MONITOR_DEFAULTTONEAREST = 2;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();

        private static IntPtr GetGameWindow()
        {
            IntPtr hwnd = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
            if (hwnd != IntPtr.Zero) return hwnd;
            hwnd = FindWindow("UnityWndClass", null);
            if (hwnd != IntPtr.Zero) return hwnd;
            return GetActiveWindow();
        }

        private static bool CenterWindowOnMonitor(IntPtr hwnd)
        {
            RECT rect;
            if (!GetWindowRect(hwnd, out rect)) return false;

            IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            if (monitor == IntPtr.Zero) return false;

            MONITORINFO info = new MONITORINFO();
            info.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            if (!GetMonitorInfo(monitor, ref info)) return false;

            int width = rect.Right - rect.Left;
            int height = rect.Bottom - rect.Top;
            int workWidth = info.rcWork.Right - info.rcWork.Left;
            int workHeight = info.rcWork.Bottom - info.rcWork.Top;

            int x = info.rcWork.Left + Math.Max(0, (workWidth - width) / 2);
            int y = info.rcWork.Top + Math.Max(0, (workHeight - height) / 2);

            return SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
        }
    }
}
