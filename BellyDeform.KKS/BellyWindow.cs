using System;
using System.Collections.Generic;
using Studio;
using UnityEngine;
using UnityEngine.EventSystems;
using KKAPI.Utilities;

namespace BellyDeform
{
    /// <summary>
    /// Belly Deform 参数面板（IMGUI）。
    /// - 跟随 Studio Workspace 当前选中的角色；面板不缓存参数，每次 OnGUI 直接读组件，
    ///   Timeline 写入后滑条位置自动同步；
    /// - Timeline 正在驱动（0.3 秒内有求值写参）时控件只读；
    /// - 鼠标悬停窗口时阻断 EventSystem 与游戏输入，防止点击穿透到 Timeline / Studio；
    /// - 窗口位置写入 BepInEx 配置，跨会话记忆。
    /// </summary>
    internal sealed class BellyWindow : MonoBehaviour
    {
        private const int WindowId = 0xBE11;

        /// <summary>AutoTranslator 的忽略前缀：以此开头的 IMGUI 文本直接判为不可翻译，免疫翻译覆盖。</summary>
        private static string T(string s) { return "\u180e" + s; }

        private Rect _rect;
        private Vector2 _scroll;
        private bool _advanced;
        internal bool Visible { get; private set; }

        private EventSystem _es;
        private bool _esDisabledByUs;
        private float _lastPosSave;

        private void Awake()
        {
            float x = BellyDeformPlugin.Instance.WinX.Value;
            float y = BellyDeformPlugin.Instance.WinY.Value;
            if (x < 0f || y < 0f || x > Screen.width - 100f || y > Screen.height - 100f)
            {
                x = Screen.width - 380f;
                y = 130f;
            }
            _rect = new Rect(x, y, 350f, 520f);
        }

        private void OnDestroy()
        {
            RestoreEventSystem();
        }

        private void OnApplicationQuit()
        {
            SavePosition();
        }

        internal void Toggle()
        {
            Visible = !Visible;
            if (!Visible)
                RestoreEventSystem();
        }

        internal void Show()
        {
            Visible = true;
        }

        private void Update()
        {
            if (!Visible)
            {
                RestoreEventSystem();
                return;
            }

            // 输入阻断：鼠标在窗口上时挡住 uGUI 与轮询输入，IMGUI 自身不受影响
            Vector2 mouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            bool hover = _rect.Contains(mouse);
            if (hover)
            {
                if (_es == null)
                    _es = EventSystem.current;
                if (_es != null && _es.enabled && !_esDisabledByUs)
                {
                    _es.enabled = false;
                    _esDisabledByUs = true;
                }
                Input.ResetInputAxes();
            }
            else
            {
                RestoreEventSystem();
            }

            if (Time.realtimeSinceStartup - _lastPosSave > 3f && Mathf.Abs(_rect.x - BellyDeformPlugin.Instance.WinX.Value) > 1f)
            {
                SavePosition();
            }
        }

        private void SavePosition()
        {
            BellyDeformPlugin.Instance.WinX.Value = _rect.x;
            BellyDeformPlugin.Instance.WinY.Value = _rect.y;
            _lastPosSave = Time.realtimeSinceStartup;
        }

        private void RestoreEventSystem()
        {
            if (_esDisabledByUs && _es != null)
            {
                _es.enabled = true;
                _esDisabledByUs = false;
            }
            _es = null;
        }

        private void OnGUI()
        {
            if (!Visible)
                return;
            GUISkin previous = GUI.skin;
            GUI.skin = IMGUIUtils.SolidBackgroundGuiSkin;
            try
            {
                _rect = GUILayout.Window(WindowId, _rect, DrawWindow, T("Belly Deform v" + BellyDeformPlugin.Version));
            }
            finally
            {
                GUI.skin = previous;
            }
        }

        #region 绘制

        private void DrawWindow(int id)
        {
            OCIChar oci = GetSelectedChar();
            GUILayout.BeginVertical();
            _scroll = GUILayout.BeginScrollView(_scroll, false, true);

            if (oci == null)
            {
                GUILayout.Label(T("未选择角色"), BoldLabel());
                GUILayout.Label(T("请在 Studio Workspace 面板选中一个角色。\n快捷键可在 BepInEx 配置中修改。"), SmallLabel());
            }
            else
            {
                BellyDeformer d = BellyDeformer.Ensure(oci);
                if (d == null)
                {
                    GUILayout.Label(T($"角色不支持：{CharName(oci)}"), BoldLabel());
                    GUILayout.Label(T("未在 body 网格上找到腹部基准骨骼\n（cf_s_spine01 / cf_s_neck / cf_j_kokan），\n或腹部区域顶点数不足。"), SmallLabel());
                }
                else
                {
                    DrawControls(oci, d);
                }
            }

            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUI.DragWindow(new Rect(0, 0, 10000, 24));
        }

        private void DrawControls(OCIChar oci, BellyDeformer d)
        {
            GUILayout.Label(T($"角色：{CharName(oci)}"), BoldLabel());

            // 启用开关
            bool active = GUILayout.Toggle(d.DeformActive, T("  启用小腹形变"));
            if (active != d.DeformActive)
                d.SetDeformActive(active);

            bool timelineDriving = d.IsTimelineDriving;
            if (timelineDriving)
                GUILayout.Label(T("● Timeline 驱动中（只读）— 在时间轴关键帧上修改数值"), drivingLabel());

            bool prevEnabled = GUI.enabled;

            // 正反开关：不属于 Timeline 参数，任何时候可手动翻转
            bool flip = GUILayout.Toggle(d.FlipFront, T("  方向反转（若凸到背面请勾选）"));
            if (flip != d.FlipFront)
            {
                d.FlipFront = flip;
                d.MarkDirty();
            }

            GUILayout.Space(4f);
            GUILayout.Label(T("主参数（单位 cm）"), SectionLabel());

            if (timelineDriving)
                GUI.enabled = false;

            float amount = SliderRow(T("前凸幅度"), d.GetParam(BellyParam.Amount), 0f, 0.15f);
            d.SetParam(BellyParam.Amount, amount, false);
            float width = SliderRow(T("横向宽度"), d.GetParam(BellyParam.Width), 0.01f, 0.20f);
            d.SetParam(BellyParam.Width, width, false);
            float height = SliderRow(T("上缘高度"), d.GetParam(BellyParam.Height), 0.02f, 0.30f);
            d.SetParam(BellyParam.Height, height, false);
            float drop = SliderRow(T("下延范围"), d.GetParam(BellyParam.Drop), 0.02f, 0.45f);
            d.SetParam(BellyParam.Drop, drop, false);
            float roundness = SliderRow(T("圆滑度"), d.GetParam(BellyParam.Roundness), 0f, 1f, false);
            d.SetParam(BellyParam.Roundness, roundness, false);

            // 参数没被滑条改动时 SetParam 内部会因值相同而跳过，不产生多余重算
            GUI.enabled = prevEnabled;

            GUILayout.Space(4f);
            if (_advanced = GUILayout.Toggle(_advanced, T("  高级参数")))
            {
                if (!timelineDriving)
                    GUI.enabled = prevEnabled;
                float offsetY = SliderRow(T("锚点高度"), d.GetParam(BellyParam.OffsetY), -0.30f, 0.25f);
                d.SetParam(BellyParam.OffsetY, offsetY, false);
                float sag = SliderRow(T("下坠程度"), d.GetParam(BellyParam.Sag), 0f, 1f, false);
                d.SetParam(BellyParam.Sag, sag, false);
                float dir = SliderRow(T("方向角 °"), d.GetParam(BellyParam.Dir), -45f, 45f, false);
                d.SetParam(BellyParam.Dir, dir, false);
                GUI.enabled = prevEnabled;

                bool suppress = GUILayout.Toggle(BellyDeformPlugin.Instance.SuppressPregnancyPlus.Value, T("  启用时抑制 Pregnant+（关闭后恢复）"));
                if (suppress != BellyDeformPlugin.Instance.SuppressPregnancyPlus.Value)
                    BellyDeformPlugin.Instance.SuppressPregnancyPlus.Value = suppress;
                GUILayout.Label(T("抑制关键字（逗号分隔）"), SmallLabel());
                string patterns = GUILayout.TextField(BellyDeformPlugin.Instance.SuppressPatterns.Value);
                if (patterns != BellyDeformPlugin.Instance.SuppressPatterns.Value)
                    BellyDeformPlugin.Instance.SuppressPatterns.Value = patterns;
            }

            GUILayout.Space(4f);
            GUILayout.Label(T("预设"), SectionLabel());
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(T("微凸")))
                ApplyPreset(d, 0.02f, 0.06f, 0.10f, 0.16f, 0.45f, 0.20f);
            if (GUILayout.Button(T("中等")))
                ApplyPreset(d, 0.035f, 0.075f, 0.13f, 0.24f, 0.40f, 0.25f);
            if (GUILayout.Button(T("明显")))
                ApplyPreset(d, 0.055f, 0.085f, 0.16f, 0.30f, 0.35f, 0.30f);
            if (GUILayout.Button(T("复位")))
            {
                BellySettings s = BellySettings.Default();
                d.ApplySettings(s);
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            string status = timelineDriving ? "状态：Timeline 驱动中" : (d.DeformActive ? "状态：手动模式" : "状态：未启用");
            GUILayout.Label(T(status + $"　|　作用网格 {d.MeshCount} 件"), SmallLabel());
            GUILayout.Label(T("Timeline 用法：选中角色后添加 Belly 轨道（Amount/Width/Height/\nDrop/Roundness/OffsetY/Sag/Dir 共 8 条），\n即可在时间轴上 K 关键帧驱动本面板全部参数。"), SmallLabel());
        }

        private static void ApplyPreset(BellyDeformer d, float amount, float width, float height, float drop, float roundness, float sag)
        {
            BellySettings s = d.Settings;
            s.Amount = amount;
            s.Width = width;
            s.Height = height;
            s.Drop = drop;
            s.Roundness = roundness;
            s.Sag = sag;
            d.ApplySettings(s);
        }

        private float SliderRow(string label, float value, float min, float max, bool cm = true)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(70f));
            float v = GUILayout.HorizontalSlider(value, min, max, GUILayout.MinWidth(140f));
            GUILayout.Label(cm ? $"{v * 100f:0.0} cm" : $"{v:0.00}", GUILayout.Width(55f));
            GUILayout.EndHorizontal();
            return v;
        }

        #endregion

        #region 辅助

        private static OCIChar GetSelectedChar()
        {
            try
            {
                TreeNodeObject[] nodes = Singleton<Studio.Studio>.Instance.treeNodeCtrl.selectNodes;
                if (nodes == null)
                    return null;
                Dictionary<TreeNodeObject, ObjectCtrlInfo> dic = Singleton<Studio.Studio>.Instance.dicInfo;
                for (int i = 0; i < nodes.Length; i++)
                {
                    ObjectCtrlInfo info;
                    if (nodes[i] != null && dic.TryGetValue(nodes[i], out info) && info is OCIChar)
                        return (OCIChar)info;
                }
            }
            catch (Exception)
            {
                // Studio 尚未就绪
            }
            return null;
        }

        private static string CharName(OCIChar oci)
        {
            try
            {
                return oci.treeNodeObject != null ? oci.treeNodeObject.textName : "?";
            }
            catch
            {
                return "?";
            }
        }

        private static GUIStyle BoldLabel()
        {
            GUIStyle s = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
            return s;
        }

        private static GUIStyle SectionLabel()
        {
            GUIStyle s = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 12 };
            return s;
        }

        private static GUIStyle SmallLabel()
        {
            GUIStyle s = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true };
            return s;
        }

        private static GUIStyle drivingLabel()
        {
            GUIStyle s = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 11, wordWrap = true };
            return s;
        }

        #endregion
    }
}
