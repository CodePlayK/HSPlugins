using System.Collections;
using BepInEx.Configuration;
using UnityEngine;

namespace WorkspaceUI
{
    /// <summary>
    /// Workspace 面板「记住窗口位置」。
    /// 面板可以用原生标题栏拖到任何位置；退出工作室时把位置写进配置，
    /// 下次启动等到窗口大小稳定（KKS_StartupWindowSize 会在进入工作室几帧后才应用配置的分辨率）
    /// 再恢复，并按原生拖动的同一套规则把整个面板夹回屏幕内。
    /// 该功能独立于主题美化的 Enable 开关：关掉美化也照样记位置。
    /// </summary>
    public partial class WorkspaceUIPlugin
    {
        private const float WindowPosUnset = -99999f;

        internal ConfigEntry<float> WindowPosX;
        internal ConfigEntry<float> WindowPosY;

        private RectTransform _panelRt;

        internal void BindWindowPosConfig()
        {
            WindowPosX = Config.Bind("窗口位置", "Window X", WindowPosUnset,
                new ConfigDescription("上次退出工作室时 Workspace 面板在画布中的 X 坐标（退出时由插件自动写入）"));
            WindowPosY = Config.Bind("窗口位置", "Window Y", WindowPosUnset,
                new ConfigDescription("上次退出工作室时 Workspace 面板在画布中的 Y 坐标（退出时由插件自动写入）"));
        }

        /// <summary>等面板出现、且 Screen 尺寸连续 20 帧不变后恢复位置；超时 15 秒兜底直接恢复。</summary>
        private IEnumerator RestoreWindowPosWhenReady()
        {
            // 等 Workspace 面板被创建（工作室场景加载后）
            Transform panel = null;
            float findDeadline = Time.realtimeSinceStartup + 180f;
            while (panel == null && Time.realtimeSinceStartup < findDeadline)
            {
                GameObject go = GameObject.Find(PanelPath);
                if (go != null)
                    panel = go.transform;
                else
                    yield return new WaitForSeconds(0.5f);
            }
            if (panel == null)
                yield break;

            _panelRt = panel as RectTransform;
            yield return null;

            // 等窗口大小稳定：恢复得太早会被 StartupWindowSize 的分辨率变化顶掉，夹取也会用错屏幕尺寸
            int lastW = -1;
            int lastH = -1;
            int stableFrames = 0;
            float deadline = Time.realtimeSinceStartup + 15f;
            while (stableFrames < 20 && Time.realtimeSinceStartup < deadline)
            {
                if (Screen.width == lastW && Screen.height == lastH)
                    stableFrames++;
                else
                {
                    stableFrames = 0;
                    lastW = Screen.width;
                    lastH = Screen.height;
                }
                yield return null;
            }

            if (_panelRt == null || WindowPosX.Value < -90000f || WindowPosY.Value < -90000f)
                yield break;

            _panelRt.anchoredPosition = new Vector2(WindowPosX.Value, WindowPosY.Value);
            ClampWindowInsideCanvas(_panelRt);
        }

        /// <summary>退出前记录面板位置。</summary>
        private void SaveWindowPos()
        {
            if (_panelRt == null)
                return;
            try
            {
                WindowPosX.Value = _panelRt.anchoredPosition.x;
                WindowPosY.Value = _panelRt.anchoredPosition.y;
                Config.Save();
            }
            catch (System.Exception e)
            {
                Log.LogWarning("Failed to save window position: " + e.Message);
            }
        }

        /// <summary>与原生 UI_DragWindow 的夹取同一套思路：整个面板保持在画布（屏幕）内。</summary>
        private static void ClampWindowInsideCanvas(RectTransform window)
        {
            if (window == null || !window.gameObject.activeInHierarchy)
                return;
            Canvas canvas = window.GetComponentInParent<Canvas>();
            if (canvas == null)
                return;
            RectTransform canvasRt = (RectTransform)canvas.transform;

            Vector3[] w = new Vector3[4];
            Vector3[] c = new Vector3[4];
            window.GetWorldCorners(w);
            canvasRt.GetWorldCorners(c);
            Vector3 shift = Vector3.zero;
            if (w[0].x < c[0].x) shift.x = c[0].x - w[0].x;
            if (w[2].x > c[2].x) shift.x = c[2].x - w[2].x;
            if (w[0].y < c[0].y) shift.y = c[0].y - w[0].y;
            if (w[2].y > c[2].y) shift.y = c[2].y - w[2].y;
            if (shift != Vector3.zero)
                window.position += shift;
        }
    }
}
