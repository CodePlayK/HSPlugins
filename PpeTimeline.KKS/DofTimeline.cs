using System;
using System.Xml;
using Studio;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;
using T = Timeline.Timeline;

namespace PpeTimeline
{
    /// <summary>
    /// 把 PPE（KKS_PostProcessingEffect / PostProcessingEffectsV3）的景深参数接到 Timeline 上。
    /// 6 条全局轨道（useOciInHash:false，无需选中对象；关键帧随场景卡走 Timeline 自己的 extended data）：
    ///   Focus Distance / Aperture / Focal Length / Max Blur Size / Enable / Focus Target。
    /// 写入方式与 PPE.Settings() 相同：直接 Override 全局 PostProcessVolume.profile 里的 PPv2 DepthOfField，
    /// 不写 PPE 的 ConfigEntry（BepInEx 每次写值都会存盘并触发 SettingChanged → Settings() 全量重刷）。
    /// Timeline 的 interpolateBefore 回调只记录本帧求值结果，统一在 LateUpdate 写回：
    ///   - 一定晚于 PPE.Update（AutoFocus 每帧回写 focusDistance）和任何 Settings() 重刷；
    ///   - 不受轨道在 Timeline 树里的先后顺序影响（Focus Target 的优先级在这里统一裁决）。
    /// Focus Target 关键帧值：0 = 不锁定；-1 = 相机注视点；-2 = 离画面中心最近的角色；>0 = 场景对象 dicKey + 1。
    /// 目标不可用（被删除/隐藏/无相机）时保持当前焦点，不做任何写入，并拦截 Focus Distance 轨。
    /// </summary>
    internal static class DofTimeline
    {
        internal const string OwnerId = "PPE";
        internal const string TrackId = "dof";

        internal const int TargetNone = 0;
        internal const int TargetCamTarget = -1;
        internal const int TargetNearestCenter = -2;

        // 与 PPE 面板配置范围一致（PPv2 运行时本身不 clamp）
        private const float FocusMin = 0.1f, FocusMax = 100f;
        private const float ApertureMin = 0.05f, ApertureMax = 32f;
        private const float FocalMin = 1f, FocalMax = 300f;

        // 取不到运行时 DOF 时 getValue 的兜底默认值（同 PPE 默认配置）
        private const float DefaultFocusDistance = 10f;
        private const float DefaultAperture = 5.6f;
        private const float DefaultFocalLength = 50f;
        private const float DefaultKernelSize = 1f;
        private const float DefaultEnable = 0f;

        private const string HipsPath = "BodyTop/p_cf_body_bone/cf_j_root/cf_n_height/cf_j_hips";

        private static bool _registered;
        private static bool _resolveErrorLogged;

        // 运行时对象缓存（PPE 关闭 / 切场景后 Unity 空值比较会自动触发重建）
        private static PostProcessVolume _volume;
        private static DepthOfField _dof;

        // interpolateBefore 本帧记录，LateUpdate 统一写回
        private static readonly int[] _numStamp = new int[5] { -1, -1, -1, -1, -1 };
        private static readonly float[] _numValue = new float[5];
        private static int _targetStamp = -1;
        private static int _targetLeft, _targetRight;
        private static float _targetFactor;

        // NearestCenter 每帧只找一次
        private static int _nearestFrame = -1;
        private static Transform _nearestTarget;

        internal enum DofParam
        {
            FocusDistance = 0,
            Aperture = 1,
            FocalLength = 2,
            KernelSize = 3,
            Enable = 4,
            FocusTarget = 5,
        }

        private static string ParamLabel(DofParam p)
        {
            switch (p)
            {
                case DofParam.FocusDistance: return "DOF Focus Distance";
                case DofParam.Aperture: return "DOF Aperture";
                case DofParam.FocalLength: return "DOF Focal Length";
                case DofParam.KernelSize: return "DOF Max Blur Size";
                case DofParam.Enable: return "DOF Enable";
                case DofParam.FocusTarget: return "DOF Focus Target";
                default: return p.ToString();
            }
        }

        /// <summary>注册所有轨道（幂等；Timeline 未加载时不调用）。</summary>
        internal static void Register()
        {
            if (_registered)
                return;
            try
            {
                foreach (DofParam p in Enum.GetValues(typeof(DofParam)))
                {
                    T.AddInterpolableModelStatic(
                        owner: OwnerId,
                        id: TrackId,
                        parameter: (int)p,
                        name: "PPE " + ParamLabel(p),
                        // 重载场景时 Timeline 只按 owner+id 取第一条模型（FocusDistance）再用 XML 的 parameter 重建 Interpolable，
                        // 所以所有回调必须按传入的 parameter 分派，不能捕获注册时的 p，
                        // 否则重载后所有轨道都会退化为 FocusDistance（函数和名字都错）。
                        interpolateBefore: (oci, parameter, leftValue, rightValue, factor) => OnInterpolate(ParamOf(parameter), leftValue, rightValue, factor),
                        interpolateAfter: null,
                        isCompatibleWithTarget: oci => true,
                        getValue: (oci, parameter) => GetValue(ParamOf(parameter)),
                        readValueFromXml: (parameter, node) => ReadValue(ParamOf(parameter), node),
                        writeValueToXml: (parameter, writer, value) => WriteValue(ParamOf(parameter), writer, value),
                        readParameterFromXml: (oci, node) => XmlConvert.ToInt32(node.Attributes["parameter"].Value),
                        writeParameterToXml: (oci, writer, parameter) => writer.WriteAttributeString("parameter", XmlConvert.ToString(ToInt(parameter))),
                        checkIntegrity: null,
                        useOciInHash: false,
                        getFinalName: (n, oci, parameter) => "PPE " + ParamLabel(ParamOf(parameter)));
                }
                _registered = true;
                PpeTimelinePlugin.Log.LogInfo($"[PPETimeline] Timeline 轨道注册完成（{Enum.GetValues(typeof(DofParam)).Length} 条，owner={OwnerId}, id={TrackId}）");
                try { T.RefreshInterpolablesList(); } catch { }
            }
            catch (Exception e)
            {
                PpeTimelinePlugin.Log.LogError($"[PPETimeline] Timeline 轨道注册失败：{e}");
            }
        }

        #region Timeline 回调（只记录，不写入）

        private static void OnInterpolate(DofParam param, object leftValue, object rightValue, float factor)
        {
            int frame = Time.frameCount;
            if (param == DofParam.FocusTarget)
            {
                _targetStamp = frame;
                _targetLeft = ToInt(leftValue);
                _targetRight = ToInt(rightValue);
                _targetFactor = factor;
                return;
            }
            int idx = (int)param;
            _numStamp[idx] = frame;
            _numValue[idx] = Mathf.LerpUnclamped(ToFloat(leftValue), ToFloat(rightValue), factor);
        }

        private static object ReadValue(DofParam param, XmlNode node)
        {
            string raw = node.Attributes["value"].Value;
            if (param == DofParam.FocusTarget)
                return XmlConvert.ToInt32(raw);
            return XmlConvert.ToSingle(raw);
        }

        private static void WriteValue(DofParam param, XmlTextWriter writer, object value)
        {
            if (param == DofParam.FocusTarget)
                writer.WriteAttributeString("value", XmlConvert.ToString(ToInt(value)));
            else
                writer.WriteAttributeString("value", XmlConvert.ToString(ToFloat(value)));
        }

        private static object GetValue(DofParam param)
        {
            if (param == DofParam.FocusTarget)
                return GetCurrentTargetValue();

            DepthOfField dof = GetDof();
            switch (param)
            {
                case DofParam.FocusDistance: return dof != null ? dof.focusDistance.value : DefaultFocusDistance;
                case DofParam.Aperture: return dof != null ? dof.aperture.value : DefaultAperture;
                case DofParam.FocalLength: return dof != null ? dof.focalLength.value : DefaultFocalLength;
                case DofParam.KernelSize: return dof != null ? (float)(int)dof.kernelSize.value : DefaultKernelSize;
                case DofParam.Enable: return dof != null ? (dof.enabled.value ? 1f : 0f) : DefaultEnable;
                default: return 0f;
            }
        }

        #endregion

        #region LateUpdate 写回

        /// <summary>在插件的 LateUpdate 里调用：把本帧 Timeline 的求值结果写进 PPv2 DepthOfField。</summary>
        internal static void LateApply()
        {
            int frame = Time.frameCount;

            bool hasNumeric = false;
            for (int i = 0; i < _numStamp.Length; i++)
            {
                if (_numStamp[i] == frame)
                {
                    hasNumeric = true;
                    break;
                }
            }
            bool hasTarget = _targetStamp == frame;
            if (!hasNumeric && !hasTarget)
                return;

            DepthOfField dof = GetDof();
            if (dof == null)
                return;

            bool targetEngaged = false;
            if (hasTarget)
            {
                _targetStamp = -1;
                int left = _targetLeft;
                if (left != TargetNone)
                {
                    // 只要左侧关键帧请求了锁定就拦截 Focus Distance 轨：
                    // 目标不可用时按要求“保持当前焦点”（不写 focusDistance），也不让低优先级轨道改写。
                    targetEngaged = true;
                    float? dLeft = ResolveTargetDistance(left, frame);
                    if (dLeft.HasValue)
                    {
                        float d = dLeft.Value;
                        if (_targetRight != left && _targetRight != TargetNone)
                        {
                            float? dRight = ResolveTargetDistance(_targetRight, frame);
                            if (dRight.HasValue)
                                d = Mathf.LerpUnclamped(dLeft.Value, dRight.Value, _targetFactor);
                            // 右侧目标不可用 → 保持左侧目标的距离
                        }
                        dof.focusDistance.Override(Mathf.Clamp(d, FocusMin, FocusMax));
                    }
                }
            }

            if (!targetEngaged && Consume(_numStamp, (int)DofParam.FocusDistance, frame))
                dof.focusDistance.Override(Mathf.Clamp(_numValue[(int)DofParam.FocusDistance], FocusMin, FocusMax));
            if (Consume(_numStamp, (int)DofParam.Aperture, frame))
                dof.aperture.Override(Mathf.Clamp(_numValue[(int)DofParam.Aperture], ApertureMin, ApertureMax));
            if (Consume(_numStamp, (int)DofParam.FocalLength, frame))
                dof.focalLength.Override(Mathf.Clamp(_numValue[(int)DofParam.FocalLength], FocalMin, FocalMax));
            if (Consume(_numStamp, (int)DofParam.KernelSize, frame))
                dof.kernelSize.Override((KernelSize)Mathf.Clamp(Mathf.RoundToInt(_numValue[(int)DofParam.KernelSize]), (int)KernelSize.Small, (int)KernelSize.VeryLarge));
            if (Consume(_numStamp, (int)DofParam.Enable, frame))
                dof.enabled.Override(_numValue[(int)DofParam.Enable] >= 0.5f);
        }

        private static bool Consume(int[] stamps, int idx, int frame)
        {
            if (stamps[idx] != frame)
                return false;
            stamps[idx] = -1;
            return true;
        }

        #endregion

        #region 运行时对象与目标解析

        private static DepthOfField GetDof()
        {
            if (_dof != null && _volume != null)
                return _dof;
            _dof = null;
            _volume = null;
            try
            {
                PostProcessVolume volume = UnityEngine.Object.FindObjectOfType<PostProcessVolume>();
                if (volume == null)
                    return null;
                PostProcessProfile profile = volume.profile;
                if (profile == null)
                    return null;
                DepthOfField dof;
                if (profile.TryGetSettings<DepthOfField>(out dof) == false || dof == null)
                    return null;
                _volume = volume;
                _dof = dof;
                return dof;
            }
            catch (Exception e)
            {
                if (_resolveErrorLogged == false)
                {
                    _resolveErrorLogged = true;
                    PpeTimelinePlugin.Log.LogWarning($"[PPETimeline] 获取 PostProcessVolume / DepthOfField 失败：{e.Message}");
                }
                return null;
            }
        }

        private static float? ResolveTargetDistance(int code, int frame)
        {
            Transform t = ResolveTarget(code, frame);
            if (t == null)
                return null;
            if (t.gameObject == null || t.gameObject.activeInHierarchy == false)
                return null;
            Camera cam = GetCamera();
            if (cam == null)
                return null;
            return Vector3.Distance(t.position, cam.transform.position);
        }

        private static Transform ResolveTarget(int code, int frame)
        {
            if (code == TargetCamTarget)
            {
                Studio.Studio studio = Studio.Studio.Instance;
                Transform target = studio != null && studio.cameraCtrl != null ? studio.cameraCtrl.targetObj : null;
                if (target == null)
                {
                    GameObject go = GameObject.Find("CameraTarget");
                    if (go != null)
                        target = go.transform;
                }
                return target;
            }
            if (code == TargetNearestCenter)
            {
                if (_nearestFrame != frame)
                {
                    _nearestFrame = frame;
                    _nearestTarget = FindNearestCenterTarget();
                }
                return _nearestTarget;
            }
            if (code > 0)
            {
                Studio.Studio studio = Studio.Studio.Instance;
                if (studio == null || studio.dicObjectCtrl == null)
                    return null;
                ObjectCtrlInfo oci;
                if (studio.dicObjectCtrl.TryGetValue(code - 1, out oci) == false || oci == null)
                    return null;
                return GetAnchor(oci);
            }
            return null;
        }

        private static Transform FindNearestCenterTarget()
        {
            Studio.Studio studio = Studio.Studio.Instance;
            Camera cam = GetCamera();
            if (studio == null || studio.dicObjectCtrl == null || cam == null)
                return null;
            Vector2 center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            Transform best = null;
            float bestDist = float.MaxValue;
            foreach (ObjectCtrlInfo oci in studio.dicObjectCtrl.Values)
            {
                OCIChar oc = oci as OCIChar;
                if (oc == null)
                    continue;
                if (oc.treeNodeObject == null || oc.treeNodeObject.visible == false)
                    continue;
                Transform anchor = GetAnchor(oc);
                if (anchor == null || anchor.gameObject == null || anchor.gameObject.activeInHierarchy == false)
                    continue;
                Vector3 sp = cam.WorldToScreenPoint(anchor.position);
                if (sp.z <= 0f)
                    continue;
                Vector2 diff = new Vector2(sp.x, sp.y) - center;
                float d = diff.sqrMagnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    best = anchor;
                }
            }
            return best;
        }

        private static Camera GetCamera()
        {
            Studio.Studio studio = Studio.Studio.Instance;
            Camera cam = studio != null && studio.cameraCtrl != null ? studio.cameraCtrl.mainCmaera : null;
            if (cam == null)
                cam = Camera.main;
            return cam;
        }

        /// <summary>目标锚点：角色用 hips 骨骼（与 PPE 自动对焦一致），其它对象用 transformTarget。</summary>
        private static Transform GetAnchor(ObjectCtrlInfo oci)
        {
            if (oci == null)
                return null;
            OCIChar oc = oci as OCIChar;
            if (oc != null)
            {
                ChaControl cha = oc.charInfo;
                if (cha == null)
                    return null;
                Transform hips = cha.transform.Find(HipsPath);
                return hips != null ? hips : cha.transform;
            }
            GuideObject guide = oci.guideObject;
            return guide != null ? guide.transformTarget : null;
        }

        /// <summary>“用当前值打关键帧”：Focus Target 取 Studio 当前选中的单个对象（dicKey + 1），否则 0。</summary>
        private static int GetCurrentTargetValue()
        {
            try
            {
                Studio.Studio studio = Studio.Studio.Instance;
                if (studio == null || studio.treeNodeCtrl == null || studio.dicInfo == null)
                    return TargetNone;
                TreeNodeObject[] nodes = studio.treeNodeCtrl.selectNodes;
                if (nodes == null || nodes.Length != 1)
                    return TargetNone;
                ObjectCtrlInfo oci;
                if (studio.dicInfo.TryGetValue(nodes[0], out oci) == false || oci == null || oci.objectInfo == null)
                    return TargetNone;
                if (GetAnchor(oci) == null)
                    return TargetNone;
                return oci.objectInfo.dicKey + 1;
            }
            catch
            {
                return TargetNone;
            }
        }

        #endregion

        private static float ToFloat(object v)
        {
            return v == null ? 0f : Convert.ToSingle(v);
        }

        private static int ToInt(object v)
        {
            return v == null ? 0 : Convert.ToInt32(v);
        }

        /// <summary>把 Timeline 回调传入的 parameter（注册时是 int，读档后来自 XML 的 parameter 属性）还原为轨道参数枚举。</summary>
        private static DofParam ParamOf(object parameter)
        {
            int v = ToInt(parameter);
            if (v < (int)DofParam.FocusDistance || v > (int)DofParam.FocusTarget)
                return DofParam.FocusDistance;
            return (DofParam)v;
        }
    }
}
