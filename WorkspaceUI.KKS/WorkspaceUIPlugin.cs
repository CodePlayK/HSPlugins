using System.Collections;
using System.IO;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace WorkspaceUI
{
    /// <summary>
    /// KKS_WorkspaceUI：工作室 Workspace（对象树）面板的外观改造。
    ///
    /// 阶段 0（当前）：只做一次「控件树转储」。把 Canvas Object List 下每个
    /// GameObject 的层级、尺寸、sprite 名、颜色、交互组件写到 BepInEx\workspace_dump.txt，
    /// 用来确认行结构与勾选框语义。这一步只读，不改界面。
    /// </summary>
    [BepInPlugin(GUID, PluginName, Version)]
    [BepInProcess("CharaStudio")]
    public partial class WorkspaceUIPlugin : BaseUnityPlugin
    {
        public const string PluginName = "KKS_WorkspaceUI";
        public const string GUID = "com.codeplayk.workspaceui";
        public const string Version = "0.2.0";

        internal static ManualLogSource Log;

        internal ConfigEntry<bool> Enable;
        internal ConfigEntry<bool> DumpEnabled;
        internal ConfigEntry<string> DumpPath;

        private bool _dumpRequested;
        private int _dumpedNodes;

        private void Awake()
        {
            Log = Logger;

            Enable = Config.Bind("Style", "Enable", true,
                new ConfigDescription("给 Workspace 面板套用工作室统一的深色主题（只改外观，不动功能）"));

            DumpEnabled = Config.Bind("Diagnostics", "Dump workspace UI on load", false,
                new ConfigDescription("进入工作室时把 Workspace 面板的控件树写进 BepInEx 目录下的 workspace_dump.txt（只读，不改界面）"));
            DumpPath = Config.Bind("Diagnostics", "Dump file", "workspace_dump.txt",
                new ConfigDescription("转储文件名，相对 BepInEx 目录；也可写绝对路径"));

            BindWindowPosConfig();
            // 退出工作室时记住面板位置（Application.quitting 在正常退出时触发）
            Application.quitting += SaveWindowPos;

            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void Start()
        {
            TryStart("Start");
            if (Enable.Value)
                StartCoroutine(StyleRoutine());
            // 记位置与美化无关，始终启动；内部会等窗口大小稳定后再生效
            StartCoroutine(RestoreWindowPosWhenReady());
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SaveWindowPos();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == "StudioStart" || scene.name == "Studio")
                TryStart(scene.name);
        }

        private void TryStart(string reason)
        {
            if (_dumpRequested || !DumpEnabled.Value)
                return;

            string active = SceneManager.GetActiveScene().name;
            if (active != "Studio" && active != "StudioStart")
                return;

            _dumpRequested = true;
            Log.LogInfo("Workspace dump scheduled (" + reason + ")");
            StartCoroutine(DumpRoutine());
        }

        #region 转储

        private IEnumerator DumpRoutine()
        {
            // 等 Workspace 面板被创建（最长 180 秒）
            Transform root = null;
            float deadline = Time.realtimeSinceStartup + 180f;
            while (Time.realtimeSinceStartup < deadline)
            {
                GameObject go = GameObject.Find("StudioScene/Canvas Object List");
                if (go != null)
                {
                    root = go.transform;
                    break;
                }
                yield return null;
            }

            if (root == null)
            {
                Log.LogWarning("Canvas Object List not found, dump skipped");
                yield break;
            }

            // 再等几帧，让树行填充与布局算好
            for (int i = 0; i < 45; i++)
                yield return null;

            _dumpedNodes = 0;
            StringBuilder sb = new StringBuilder(64 * 1024);
            sb.AppendLine("=== Workspace UI Dump ===");
            sb.AppendLine("time        : " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("scene       : " + SceneManager.GetActiveScene().name);
            sb.AppendLine("plugin      : " + Version);
            sb.AppendLine("screen      : " + Screen.width + "x" + Screen.height);
            sb.AppendLine("tree rows   : " + CountContentRows(root));
            sb.AppendLine();

            DumpNode(root, 0, sb);
            sb.AppendLine();
            sb.AppendLine("total nodes : " + _dumpedNodes);

            string path = DumpPath.Value;
            if (!Path.IsPathRooted(path))
                path = Path.Combine(Paths.BepInExRootPath, path);

            try
            {
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
                Log.LogInfo("Workspace dump written to " + path + " (" + _dumpedNodes + " nodes)");
            }
            catch (System.Exception e)
            {
                Log.LogWarning("Failed to write dump: " + e.Message);
            }
        }

        private static int CountContentRows(Transform root)
        {
            Transform content = root.Find("Image Bar/Scroll View/Viewport/Content");
            if (content == null)
                return -1;
            return content.childCount;
        }

        private void DumpNode(Transform t, int depth, StringBuilder sb)
        {
            if (_dumpedNodes > 3000)
                return;
            _dumpedNodes++;

            string indent = new string(' ', depth * 2);
            GameObject go = t.gameObject;
            sb.Append(indent).Append("[").Append(depth).Append("] ").Append(go.name)
              .Append(go.activeSelf ? "" : "  <inactive>")
              .AppendLine();

            RectTransform rt = t as RectTransform;
            if (rt != null)
            {
                sb.Append(indent).Append("    rt   : aMin=").Append(F2(rt.anchorMin)).Append(" aMax=").Append(F2(rt.anchorMax))
                  .Append(" piv=").Append(F2(rt.pivot))
                  .Append(" size=").Append(F1(rt.sizeDelta))
                  .Append(" pos=").Append(F1(rt.anchoredPosition))
                  .Append(" scale=").Append(F2(rt.localScale))
                  .AppendLine();
            }

            Component[] comps = go.GetComponents<Component>();
            for (int i = 0; i < comps.Length; i++)
            {
                Component c = comps[i];
                if (c == null)
                    continue;
                string line = DescribeComponent(c);
                if (line == null)
                    continue;
                sb.Append(indent).Append("    ").Append(c.GetType().Name).Append(": ").Append(line).AppendLine();
            }

            for (int i = 0; i < t.childCount; i++)
                DumpNode(t.GetChild(i), depth + 1, sb);
        }

        private static string DescribeComponent(Component c)
        {
            Image img = c as Image;
            if (img != null)
                return "sprite=" + SpriteName(img.sprite) + " type=" + img.type + " color=" + C(img.color)
                     + " fillCenter=" + img.fillCenter + " raycast=" + img.raycastTarget + " maskable=" + img.maskable;

            RawImage raw = c as RawImage;
            if (raw != null)
                return "texture=" + (raw.texture != null ? raw.texture.name : "null") + " color=" + C(raw.color);

            Text txt = c as Text;
            if (txt != null)
                return "text=\"" + Short(txt.text) + "\" font=" + (txt.font != null ? txt.font.name : "null")
                     + " size=" + txt.fontSize + " style=" + txt.fontStyle + " color=" + C(txt.color)
                     + " align=" + txt.alignment + " bestFit=" + txt.resizeTextForBestFit
                     + " raycast=" + txt.raycastTarget;

            Button btn = c as Button;
            if (btn != null)
                return "onClick=" + btn.onClick.GetPersistentEventCount()
                     + " target=" + (btn.targetGraphic != null ? btn.targetGraphic.name : "null")
                     + " interactable=" + btn.interactable;

            Toggle tg = c as Toggle;
            if (tg != null)
                return "isOn=" + tg.isOn + " graphic=" + (tg.graphic != null ? tg.graphic.name : "null")
                     + " group=" + (tg.group != null ? tg.group.name : "null")
                     + " target=" + (tg.targetGraphic != null ? tg.targetGraphic.name : "null");

            ScrollRect sr = c as ScrollRect;
            if (sr != null)
                return "h=" + sr.horizontal + " v=" + sr.vertical + " movement=" + sr.movementType
                     + " sensitivity=" + sr.scrollSensitivity
                     + " viewport=" + (sr.viewport != null ? sr.viewport.name : "null")
                     + " content=" + (sr.content != null ? sr.content.name : "null");

            Scrollbar sbar = c as Scrollbar;
            if (sbar != null)
                return "dir=" + sbar.direction + " value=" + sbar.value.ToString("F2") + " size=" + sbar.size.ToString("F2")
                     + " handleRect=" + (sbar.handleRect != null ? sbar.handleRect.name : "null");

            Selectable sel = c as Selectable;
            if (sel != null)
                return "transition=" + sel.transition
                     + " normal=" + C(sel.colors.normalColor) + " hi=" + C(sel.colors.highlightedColor)
                     + " pressed=" + C(sel.colors.pressedColor) + " selected=" + C(sel.colors.selectedColor)
                     + " disabled=" + C(sel.colors.disabledColor)
                     + " fade=" + sel.colors.fadeDuration.ToString("F2");

            LayoutGroup lg = c as LayoutGroup;
            if (lg != null)
            {
                HorizontalOrVerticalLayoutGroup hv = lg as HorizontalOrVerticalLayoutGroup;
                string extra = "";
                if (hv != null)
                    extra = " spacing=" + hv.spacing + " controlH=" + hv.childControlHeight + " controlW=" + hv.childControlWidth
                          + " forceH=" + hv.childForceExpandHeight + " forceW=" + hv.childForceExpandWidth;
                return "padding=" + lg.padding.left + "," + lg.padding.right + "," + lg.padding.top + "," + lg.padding.bottom
                     + extra + " align=" + lg.childAlignment;
            }

            LayoutElement le = c as LayoutElement;
            if (le != null)
                return "min=" + le.minWidth + "x" + le.minHeight + " pref=" + le.preferredWidth + "x" + le.preferredHeight
                     + " flexible=" + le.flexibleWidth + "/" + le.flexibleHeight + " ignore=" + le.ignoreLayout;

            ContentSizeFitter csf = c as ContentSizeFitter;
            if (csf != null)
                return "h=" + csf.horizontalFit + " v=" + csf.verticalFit;

            CanvasGroup cg = c as CanvasGroup;
            if (cg != null)
                return "alpha=" + cg.alpha.ToString("F2") + " interactable=" + cg.interactable + " blocksRaycast=" + cg.blocksRaycasts;

            Canvas cv = c as Canvas;
            if (cv != null)
                return "sortingOrder=" + cv.sortingOrder + " overrideSorting=" + cv.overrideSorting + " pixelPerfect=" + cv.pixelPerfect;

            Mask mk = c as Mask;
            if (mk != null)
                return "showMaskGraphic=" + mk.showMaskGraphic;

            RectMask2D rm = c as RectMask2D;
            if (rm != null)
                return "enabled=" + rm.enabled;

            Outline ol = c as Outline;
            if (ol != null)
                return "color=" + C(ol.effectColor) + " dist=" + F1(ol.effectDistance) + " enabled=" + ol.enabled;

            Shadow sh = c as Shadow;
            if (sh != null)
                return "color=" + C(sh.effectColor) + " dist=" + F1(sh.effectDistance) + " enabled=" + sh.enabled;

            string n = c.GetType().Name;
            switch (n)
            {
                case "RectTransform":
                case "Transform":
                    return null;
                default:
                    return "";
            }
        }

        private static string SpriteName(Sprite s)
        {
            return s != null ? s.name : "null";
        }

        private static string C(Color c)
        {
            return "(" + c.r.ToString("F3") + "," + c.g.ToString("F3") + "," + c.b.ToString("F3") + "," + c.a.ToString("F2") + ")";
        }

        private static string F1(Vector2 v)
        {
            return "(" + v.x.ToString("F1") + "," + v.y.ToString("F1") + ")";
        }

        private static string F2(Vector2 v)
        {
            return "(" + v.x.ToString("F2") + "," + v.y.ToString("F2") + ")";
        }

        private static string F1(Vector3 v)
        {
            return "(" + v.x.ToString("F1") + "," + v.y.ToString("F1") + "," + v.z.ToString("F1") + ")";
        }

        private static string F2(Vector3 v)
        {
            return "(" + v.x.ToString("F2") + "," + v.y.ToString("F2") + "," + v.z.ToString("F2") + ")";
        }

        private static string Short(string s)
        {
            if (string.IsNullOrEmpty(s))
                return "";
            s = s.Replace("\r", " ").Replace("\n", " ");
            return s.Length > 40 ? s.Substring(0, 40) + "..." : s;
        }

        #endregion
    }
}
