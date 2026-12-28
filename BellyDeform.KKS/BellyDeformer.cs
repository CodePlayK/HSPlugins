using System;
using System.Collections.Generic;
using System.Text;
using Studio;
using UnityEngine;

namespace BellyDeform
{
    /// <summary>
    /// 挂在每个角色 ChaControl 上的形变控制器。
    /// - 管理 body 与所有衣物网格的 MeshDeformer；
    /// - 参数（BellySettings）为唯一真源：面板与 Timeline 都只通过 SetParam/ApplySettings 写入，
    ///   每帧参数有变化才重算（脏标记），静止帧零开销；
    /// - 周期性对比网格签名，换装/换体型的网格重建后自动重新 Bake；
    /// - 启用形变时可选抑制 Pregnancy+/Pregnancy 类组件（记录原 enabled，禁用后可还原）。
    /// </summary>
    internal sealed class BellyDeformer : MonoBehaviour
    {
        private const float RefreshInterval = 2f;

        internal OCIChar Oci { get; private set; }
        internal ChaControl Cha { get; private set; }
        /// <summary>该角色是否支持（body 上找到腹部基准骨骼且有足够热区顶点）。</summary>
        internal bool Supported { get; private set; }

        /// <summary>形变当前是否作用于网格。</summary>
        internal bool DeformActive { get; private set; }

        /// <summary>Timeline 最近一次写入参数的时间（Time.time），驱动期间面板转只读。</summary>
        internal float LastTimelineWrite { get; private set; }

        private readonly List<MeshDeformer> _deformers = new List<MeshDeformer>();
        private BellySettings _settings = BellySettings.Default();
        private bool _dirty = true;
        private string _meshSignature;
        private float _nextRefresh;

        // Pregnancy+ 抑制
        private readonly List<KeyValuePair<Behaviour, bool>> _suppressed = new List<KeyValuePair<Behaviour, bool>>();
        private bool _suppressing;

        #region 生命周期

        internal void Initialize(ChaControl cha, OCIChar oci)
        {
            Cha = cha;
            Oci = oci;
            FlipFront = BellyDeformPlugin.Instance.DefaultFlip.Value;
            Rebuild();
        }

        private void Start()
        {
            // 组件可能被 Ensure 立即使用；Start 再延迟校验一次（初始衣物异步加载）
            _nextRefresh = Time.time + 0.5f;
        }

        private void OnDestroy()
        {
            SetDeformActive(false);
            DisposeAll();
        }

        private void LateUpdate()
        {
            try
            {
                if (Time.time >= _nextRefresh)
                {
                    _nextRefresh = Time.time + RefreshInterval;
                    RefreshMeshes();
                }

                if (!DeformActive)
                    return;
                if (!_dirty)
                    return;
                ApplySettings();
            }
            catch (Exception e)
            {
                BellyDeformPlugin.Log.LogError($"[Belly] {name} LateUpdate 异常：{e}");
                enabled = false;
            }
        }

        #endregion

        #region 参数访问（面板与 Timeline 的唯一写入口）

        internal float GetParam(BellyParam p)
        {
            return _settings.Get(p);
        }

        internal void SetParam(BellyParam p, float v, bool fromTimeline)
        {
            if (fromTimeline)
                LastTimelineWrite = Time.time;
            float clamped = ClampParam(p, v);
            if (Math.Abs(_settings.Get(p) - clamped) < 0.00001f)
                return; // 值未变：不标脏（但时间戳已更新，避免平台期误报手动模式）
            _settings.Set(p, clamped);
            _dirty = true;
        }

        internal BellySettings Settings => _settings;

        internal void ApplySettings(BellySettings s)
        {
            _settings = s;
            _dirty = true;
        }

        /// <summary>Timeline 是否正在驱动（最近 0.3 秒内有求值写参）。</summary>
        internal bool IsTimelineDriving => Time.time - LastTimelineWrite < 0.3f;

        /// <summary>前后方向手动反转（凸到背面时打开；新角色取配置默认值）。</summary>
        internal bool FlipFront { get; set; }

        /// <summary>标记参数脏，下一帧重算顶点（供翻转开关等直接变更状态用）。</summary>
        internal void MarkDirty() { _dirty = true; }

        /// <summary>当前注册的位移网格数量（body + 覆盖腹部的衣物）。</summary>
        internal int MeshCount => _deformers.Count;

        internal static float ClampParam(BellyParam p, float v)
        {
            switch (p)
            {
                case BellyParam.Amount: return Mathf.Clamp(v, 0f, 0.15f);
                case BellyParam.Width: return Mathf.Clamp(v, 0.01f, 0.20f);
                case BellyParam.Height: return Mathf.Clamp(v, 0.02f, 0.30f);
                case BellyParam.OffsetY: return Mathf.Clamp(v, -0.30f, 0.25f);
                case BellyParam.Sag: return Mathf.Clamp(v, 0f, 1f);
                case BellyParam.Dir: return Mathf.Clamp(v, -45f, 45f);
                case BellyParam.Roundness: return Mathf.Clamp(v, 0f, 1f);
                case BellyParam.Drop: return Mathf.Clamp(v, 0.02f, 0.45f);
                case BellyParam.Tuck: return Mathf.Clamp(v, 0f, 1f);
                case BellyParam.Blend: return Mathf.Clamp(v, 0f, 1f);
                default: return v;
            }
        }

        #endregion

        #region 启用 / 禁用

        /// <summary>开关形变。开启时替换网格实例并抑制 Pregnancy 类组件；关闭时全部还原。</summary>
        internal void SetDeformActive(bool active)
        {
            if (DeformActive == active)
                return;
            if (active && !Supported)
                return;

            DeformActive = active;
            if (active)
            {
                ApplySettings();
                SetSuppression(true);
            }
            else
            {
                for (int i = 0; i < _deformers.Count; i++)
                    _deformers[i].Deactivate();
                SetSuppression(false);
            }
        }

        private void ApplySettings()
        {
            for (int i = _deformers.Count - 1; i >= 0; i--)
            {
                MeshDeformer d = _deformers[i];
                if (d == null || d.Owner == null)
                    continue;
                d.Apply(_settings, FlipFront);
            }
            _dirty = false;
        }

        #endregion

        #region Pregnancy+ 互斥

        /// <summary>
        /// 抑制 / 恢复 Pregnant+ 类组件。只在本角色所在 GameObject 上找
        /// 类型全名含配置关键字的 Behaviour，记录原 enabled 值后禁用；
        /// 恢复时只还原自己禁用的实例，不碰其它插件改过的状态。
        /// </summary>
        private void SetSuppression(bool on)
        {
            if (!BellyDeformPlugin.Instance.SuppressPregnancyPlus.Value)
                on = false;
            if (on == _suppressing)
                return;

            try
            {
                if (on)
                {
                    _suppressed.Clear();
                    string[] patterns = BellyDeformPlugin.GetSuppressPatterns();
                    Behaviour[] behaviours = GetComponents<Behaviour>();
                    for (int i = 0; i < behaviours.Length; i++)
                    {
                        Behaviour b = behaviours[i];
                        if (b == null || b == this)
                            continue;
                        Type t = b.GetType();
                        if (Matches(t, patterns))
                        {
                            _suppressed.Add(new KeyValuePair<Behaviour, bool>(b, b.enabled));
                            b.enabled = false;
                        }
                    }
                    _suppressing = true;
                }
                else
                {
                    for (int i = 0; i < _suppressed.Count; i++)
                    {
                        Behaviour b = _suppressed[i].Key;
                        if (b != null)
                            b.enabled = _suppressed[i].Value;
                    }
                    _suppressed.Clear();
                    _suppressing = false;
                }
            }
            catch (Exception e)
            {
                BellyDeformPlugin.Log.LogError($"[Belly] Pregnancy 抑制切换异常：{e}");
            }
        }

        private static bool Matches(Type t, string[] patterns)
        {
            string fullName = t.FullName;
            if (fullName == null)
                return false;
            for (int i = 0; i < patterns.Length; i++)
            {
                if (string.IsNullOrEmpty(patterns[i]))
                    continue;
                if (fullName.IndexOf(patterns[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        #endregion

        #region 网格管理

        /// <summary>对比当前网格签名，换装 / 换体型 / uncensor 重载后自动重建。</summary>
        private void RefreshMeshes()
        {
            if (Cha == null)
                return;
            string sig = BuildSignature();
            if (sig == _meshSignature)
                return;
            Rebuild();
        }

        private string BuildSignature()
        {
            StringBuilder sb = new StringBuilder(256);
            AppendSignature(sb, Cha.objBody);
            GameObject[] clothes = Cha.objClothes;
            if (clothes != null)
            {
                for (int i = 0; i < clothes.Length; i++)
                    AppendSignature(sb, clothes[i]);
            }
            return sb.ToString();
        }

        private static void AppendSignature(StringBuilder sb, GameObject go)
        {
            if (go == null)
                return;
            SkinnedMeshRenderer[] renderers = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                SkinnedMeshRenderer r = renderers[i];
                sb.Append(r.GetInstanceID()).Append(':');
                sb.Append(r.sharedMesh != null ? r.sharedMesh.GetInstanceID() : 0).Append(';');
            }
        }

        private void Rebuild()
        {
            bool wasActive = DeformActive;
            if (wasActive)
            {
                for (int i = 0; i < _deformers.Count; i++)
                    _deformers[i].Deactivate();
            }
            DisposeAll();

            GameObject body = Cha != null ? Cha.objBody : null;
            Register(body);
            GameObject[] clothes = Cha != null ? Cha.objClothes : null;
            if (clothes != null)
            {
                for (int i = 0; i < clothes.Length; i++)
                    Register(clothes[i]);
            }

            _meshSignature = BuildSignature();
            Supported = _deformers.Count > 0;
            _dirty = true;

            // 重建时保持网格签名一致但组件列表可能变化；若之前开着则保持
            if (wasActive && Supported)
                SetDeformActiveInternal(true);
            else if (wasActive)
            {
                DeformActive = false;
                SetSuppression(false);
            }
        }

        private void SetDeformActiveInternal(bool active)
        {
            DeformActive = false;
            SetDeformActive(active);
        }

        private void Register(GameObject go)
        {
            if (go == null)
                return;
            try
            {
                SkinnedMeshRenderer[] renderers = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    string reason;
                    MeshDeformer d = MeshDeformer.TryCreate(go, renderers[i], out reason);
                    if (d != null)
                        _deformers.Add(d);
                    else if (go == Cha.objBody)
                        BellyDeformPlugin.Log.LogWarning($"[Belly] body 网格 {renderers[i].name} 未注册：{reason}");
                }
            }
            catch (Exception e)
            {
                BellyDeformPlugin.Log.LogWarning($"[Belly] Bake {go.name} 失败：{e.Message}");
            }
        }

        private void DisposeAll()
        {
            for (int i = 0; i < _deformers.Count; i++)
            {
                MeshDeformer d = _deformers[i];
                if (d != null)
                    d.Dispose();
            }
            _deformers.Clear();
        }

        #endregion

        #region 查找 / 挂载

        /// <summary>找到已有控制器（不创建，可能为 null）。</summary>
        internal static BellyDeformer Find(OCIChar oci)
        {
            ChaControl cha = oci != null ? oci.charInfo : null;
            if (cha == null)
                return null;
            return cha.GetComponent<BellyDeformer>();
        }

        /// <summary>获取或创建控制器；角色不支持时返回 null。</summary>
        internal static BellyDeformer Ensure(OCIChar oci)
        {
            try
            {
                ChaControl cha = oci != null ? oci.charInfo : null;
                if (cha == null)
                    return null;
                BellyDeformer d = cha.GetComponent<BellyDeformer>();
                if (d == null)
                {
                    d = cha.gameObject.AddComponent<BellyDeformer>();
                    d.Initialize(cha, oci);
                }
                return d.Supported ? d : null;
            }
            catch (Exception e)
            {
                BellyDeformPlugin.Log.LogWarning($"[Belly] Ensure 异常：{e.Message}");
                return null;
            }
        }

        #endregion
    }
}
