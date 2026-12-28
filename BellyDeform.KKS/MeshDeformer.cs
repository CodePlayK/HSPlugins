using System.Collections.Generic;
using UnityEngine;

namespace BellyDeform
{
    /// <summary>
    /// 单个 SkinnedMeshRenderer 的顶点位移器。
    ///
    /// 全部计算在 bind 空间进行：
    /// - 锚点与轴向由 cf_j_spine01 / cf_j_neck / cf_j_kokan 的 bindpose 逆矩阵平移量反推，
    ///   与骨架当前姿势、体型滑块无关（skinning 时位移随骨骼一起变换）；
    /// - 热区顶点（位置场覆盖范围内）与受影响三角形在 Bake 时一次性筛出；
    /// - 每帧只更新热区顶点位置，并仅在受影响三角形上以面积加权重建法线、
    ///   对切线做 Gram-Schmidt 正交化（不重跑 MikkTSpace，不打 RecalculateNormals）。
    ///
    /// 原网格被完整 Instantiate 为独立实例后再替换 sharedMesh，
    /// 同款服装的其它角色不受影响；Deactivate 时换回原网格即可完全还原。
    /// </summary>
    internal sealed class MeshDeformer
    {
        // KKS 女体 body/衣物 SMR 实际绑的是 cf_s_* 蒙皮骨（实测 oo_base.unity3d o_body_a 的
        // 100 根 bones）：cf_s_waist01/02 → cf_s_spine01/02/03 → cf_s_neck，另有 cf_j_kokan/ana。
        // cf_j_* 解剖骨不在 body SMR 的 bones 列表里，只能作后备。
        // 少量小配件只挂部分骨，用 AnchorDelta 归一回到 cf_s_spine01 高度。
        private static readonly string[] AnchorBones = { "cf_s_spine01", "cf_s_spine02", "cf_s_waist01", "cf_s_waist02", "cf_j_spine01", "cf_j_waist01", "cf_j_waist02" };
        private static readonly string[] UpBones = { "cf_s_neck", "cf_s_spine03", "cf_s_spine02", "cf_j_neck", "cf_j_head" };
        private static readonly string[] FrontBones = { "cf_j_kokan", "cf_j_ana", "cf_d_kokan" };
        /// <summary>臀骨：在脊柱后方 6~7cm（实测 z=-0.0666），是辨别正反面的强信号（kokan 前后差仅 3mm，太弱）。</summary>
        private static readonly string[] BackBones = { "cf_s_siri_L", "cf_s_siri_R" };

        /// <summary>锚点骨相对 cf_s_spine01 的竖直偏移（米，来自 oo_base 实测 bind 位置）。</summary>
        private static float AnchorDelta(string boneName)
        {
            switch (boneName)
            {
                case "cf_s_spine02": return 0.09f;
                case "cf_s_spine03": return 0.18f;
                case "cf_s_neck": return 0.30f;
                case "cf_s_waist01": return -0.01f;
                case "cf_s_waist02": return -0.145f;
                case "cf_j_waist01": return -0.01f;
                case "cf_j_waist02": return -0.145f;
                default: return 0f;
            }
        }

        // 热区筛选的宽松边界（米），需覆盖各参数的最大取值范围
        private const float HotSide = 0.28f;
        private const float HotDown = 0.32f;
        private const float HotUp = 0.38f;
        private const float HotBack = 0.32f;
        private const int MinHotVerts = 8;

        private readonly SkinnedMeshRenderer _renderer;
        private readonly Mesh _srcMesh;
        private Mesh _mesh;

        private readonly Vector3[] _baseVerts;
        private readonly Vector3[] _baseNormals;
        private readonly Vector4[] _baseTangents;
        private readonly Vector3[] _workVerts;
        private readonly Vector3[] _workNormals;
        private readonly Vector4[] _workTangents;
        private readonly Vector3[] _accNormals;

        private readonly int[] _hotVerts;     // 位移顶点索引
        private readonly int[] _triVerts;     // 受影响三角形的顶点索引（每 3 个一组）
        private readonly int[] _normalVerts;  // 法线需要重算的顶点索引
        private readonly int[] _normalRep;    // 顶点 → 法线累加代表顶点（接缝合并，长度=顶点数）

        private readonly Vector3 _anchorBase; // bind 空间锚点（不含 OffsetY）
        private readonly Vector3 _up;
        private readonly Vector3 _fwd;
        private readonly Vector3 _right;

        private bool _boundsSet;

        public GameObject Owner { get; }
        public bool Activated { get; private set; }

        private MeshDeformer(SkinnedMeshRenderer renderer, Mesh original, Mesh mesh,
            Vector3[] baseVerts, Vector3[] baseNormals, Vector4[] baseTangents,
            int[] hotVerts, int[] triVerts, int[] normalVerts, int[] normalRep,
            Vector3 anchor, Vector3 up, Vector3 fwd, Vector3 right)
        {
            _renderer = renderer;
            _srcMesh = original;
            _mesh = null;
            _baseVerts = baseVerts;
            _baseNormals = baseNormals;
            _baseTangents = baseTangents;
            _workVerts = (Vector3[])baseVerts.Clone();
            _workNormals = (Vector3[])baseNormals.Clone();
            _workTangents = (Vector4[])baseTangents.Clone();
            _accNormals = new Vector3[baseVerts.Length];
            _hotVerts = hotVerts;
            _triVerts = triVerts;
            _normalVerts = normalVerts;
            _normalRep = normalRep;
            _anchorBase = anchor;
            _up = up;
            _fwd = fwd;
            _right = right;
            Owner = renderer.gameObject;
        }

        /// <summary>
        /// 从 renderer 构建位移器。找不到基准骨骼、或腹部区域顶点数不足以成形时返回 null。
        /// </summary>
        public static MeshDeformer TryCreate(GameObject owner, SkinnedMeshRenderer renderer, out string failReason)
        {
            failReason = null;
            if (owner == null || renderer == null)
            {
                failReason = "owner/renderer 为空";
                return null;
            }
            Mesh src = renderer.sharedMesh;
            if (src == null || src.vertexCount == 0)
            {
                failReason = "mesh 为空";
                return null;
            }

            Transform[] bones = renderer.bones;
            Matrix4x4[] bindposes = src.bindposes;
            if (bones == null || bindposes == null || bones.Length != bindposes.Length)
            {
                failReason = $"bones({(bones == null ? 0 : bones.Length)})/bindposes({(bindposes == null ? 0 : bindposes.Length)}) 数量不一致";
                return null;
            }

            string anchorName;
            int iKosi = FindBone(bones, AnchorBones, out anchorName);
            if (iKosi < 0)
            {
                failReason = "未找到锚点骨 cf_s_spine01/02/waist01/02";
                return null;
            }
            int iUp = FindBone(bones, UpBones, out _);
            int iFront = FindBone(bones, FrontBones, out _);
            if (iUp < 0)
            {
                failReason = "未找到 up 参考骨 cf_s_neck/spine03/spine02";
                return null;
            }

            // bindpose 逆矩阵的零点变换 = 该骨骼 bind 位置在 mesh 空间中的坐标
            Vector3 kosi = bindposes[iKosi].inverse.MultiplyPoint3x4(Vector3.zero);
            Vector3 upPos = bindposes[iUp].inverse.MultiplyPoint3x4(Vector3.zero);

            Vector3 up = (upPos - kosi);
            if (up.sqrMagnitude < 1e-8f)
            {
                failReason = "up 向量为零";
                return null;
            }
            up.Normalize();

            // 把锚点归一化到 cf_s_spine01 高度（部分配件只挂 spine02/waist 等部分骨）
            Vector3 anchor = kosi + up * (BellyField.AnchorHeight - AnchorDelta(anchorName));

            // 正面方向：bind 空间 +Z 为候选（实测 cf_s_siri 臀骨 z=-0.0666 在脊髓后方，+Z 为前）。
            // 再用强/弱信号校验符号：优先臀骨（6.7cm 偏移，抗噪）；fallback kokan（3mm，需投影后判定）。
            // modded/uncensor 网格可能是镜像 bind 空间，符号必需逐网格判定。
            Vector3 fwd = Vector3.ProjectOnPlane(Vector3.forward, up);
            if (fwd.sqrMagnitude < 1e-6f)
                fwd = Vector3.ProjectOnPlane(Vector3.right, up);
            fwd.Normalize();
            string signSource = "+Z";
            int iSiri = FindBone(bones, BackBones, out _);
            if (iSiri >= 0)
            {
                Vector3 siriPos = bindposes[iSiri].inverse.MultiplyPoint3x4(Vector3.zero);
                Vector3 relP = Vector3.ProjectOnPlane(siriPos - kosi, up);
                if (relP.sqrMagnitude > 1e-6f)
                {
                    signSource = "siri";
                    if (Vector3.Dot(relP, fwd) > 0f)
                    {
                        fwd = -fwd; // 臀骨跑到 +Z 侧 -> +Z 是背面，翻转
                        signSource = "siri(flip)";
                    }
                }
            }
            else if (iFront >= 0)
            {
                Vector3 fp = bindposes[iFront].inverse.MultiplyPoint3x4(Vector3.zero);
                Vector3 relP = Vector3.ProjectOnPlane(fp - kosi, up);
                if (relP.sqrMagnitude > 1e-6f)
                {
                    signSource = "kokan";
                    if (Vector3.Dot(relP, fwd) < 0f)
                    {
                        fwd = -fwd;
                        signSource = "kokan(flip)";
                    }
                }
            }
            Vector3 right = Vector3.Cross(up, fwd).normalized;
            fwd = Vector3.Cross(right, up).normalized;

            Vector3[] verts = src.vertices;
            bool[] hot = new bool[verts.Length];

            int hotCount = 0;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 rel = verts[i] - anchor;
                float u = Vector3.Dot(rel, up);
                float sd = Vector3.Dot(rel, right);
                float d = Vector3.Dot(rel, fwd);
                if (u < -HotDown || u > HotUp)
                    continue;
                if (Mathf.Abs(sd) > HotSide)
                    continue;
                if (d < -HotBack)
                    continue;
                hot[i] = true;
                hotCount++;
            }
            if (hotCount < MinHotVerts)
            {
                failReason = $"热区顶点不足({hotCount})";
                return null;
            }

            BellyDeformPlugin.Log.LogInfo($"[Belly] Bake {renderer.name}: anchor={anchorName} 正反判定={signSource} fwd=({fwd.x:0.000},{fwd.y:0.000},{fwd.z:0.000}) hot={hotCount}/{verts.Length}");

            // 收集受影响三角形：含任一热区顶点的三角形整体参与法线重建
            int[] tris = src.triangles;
            List<int> triList = new List<int>(hotCount * 6);
            for (int t = 0; t < tris.Length; t += 3)
            {
                if (hot[tris[t]] || hot[tris[t + 1]] || hot[tris[t + 2]])
                {
                    triList.Add(tris[t]);
                    triList.Add(tris[t + 1]);
                    triList.Add(tris[t + 2]);
                }
            }

            // 法线重算顶点 = 受影响三角形的全部顶点
            bool[] nv = new bool[verts.Length];
            List<int> normalList = new List<int>(triList.Count);
            for (int i = 0; i < triList.Count; i++)
            {
                int v = triList[i];
                if (!nv[v])
                {
                    nv[v] = true;
                    normalList.Add(v);
                }
            }

            // 热区顶点索引
            int hi = 0;
            int[] hotIdx = new int[hotCount];
            for (int i = 0; i < verts.Length; i++)
                if (hot[i])
                    hotIdx[hi++] = i;

            // 接缝归并：UV 裂口兕同一位置有多个顶点（索引不同、原始法线一致）。
            // 法线重算时让它们共用同一份累加结果，保证接缝两侧法线一致；
            // 否则 TESS 细分 shader 沿法线位移时接缝会裂开（破皮）。
            // 只归并原始法线朝向一致（dot>0.5）的重合顶点，硬边/双面不合并。
            Vector3[] baseNormals = src.normals;
            int[] repOf = new int[verts.Length];
            for (int i = 0; i < verts.Length; i++)
                repOf[i] = i;
            Dictionary<long, List<int>> seamGroups = new Dictionary<long, List<int>>(normalList.Count);
            for (int i = 0; i < normalList.Count; i++)
            {
                int v = normalList[i];
                long key = PosKey(verts[v]);
                List<int> group;
                if (!seamGroups.TryGetValue(key, out group))
                {
                    group = new List<int>(1);
                    seamGroups[key] = group;
                }
                int rep = v;
                for (int k = 0; k < group.Count; k++)
                {
                    int u = group[k];
                    if (Vector3.Dot(baseNormals[v], baseNormals[u]) > 0.5f)
                    {
                        rep = repOf[u];
                        break;
                    }
                }
                repOf[v] = rep;
                group.Add(v);
            }

            Mesh mesh = null;

            return new MeshDeformer(renderer, src, mesh, verts, baseNormals, src.tangents,
                hotIdx, triList.ToArray(), normalList.ToArray(), repOf, anchor, up, fwd, right);
        }

        /// <summary>位置量化键（0.1mm 精度），用于识别接缝处重合顶点。</summary>
        private static long PosKey(Vector3 p)
        {
            long x = (long)Mathf.RoundToInt(p.x * 10000f) + 100000L;
            long y = (long)Mathf.RoundToInt(p.y * 10000f) + 100000L;
            long z = (long)Mathf.RoundToInt(p.z * 10000f) + 100000L;
            return (x << 40) | (y << 20) | z;
        }

        private static int FindBone(Transform[] bones, string[] candidates, out string matchedName)
        {
            matchedName = null;
            for (int c = 0; c < candidates.Length; c++)
            {
                for (int i = 0; i < bones.Length; i++)
                {
                    if (bones[i] != null && bones[i].name == candidates[c])
                    {
                        matchedName = candidates[c];
                        return i;
                    }
                }
            }
            return -1;
        }

        /// <summary>把网格实例替换到 renderer 上（幂等）。首次激活时才实例化网格，未启用时零内存开销。</summary>
        public void Activate()
        {
            if (_renderer == null || _srcMesh == null)
                return;
            if (_mesh == null)
            {
                _mesh = Object.Instantiate(_srcMesh);
                _mesh.name = _srcMesh.name + ".BellyDeform";
            }
            if (Activated)
                return;
            _renderer.sharedMesh = _mesh;
            if (!_boundsSet)
            {
                // 前凸最大 ~0.15m，扩一下剔除边界防止裙摆/腹部被裁掉
                Bounds b = _renderer.localBounds;
                b.Expand(0.35f);
                _renderer.localBounds = b;
                _boundsSet = true;
            }
            Activated = true;
        }

        /// <summary>换回原网格（幂等）；网格实例保留待再次激活，Dispose 才销毁。</summary>
        public void Deactivate()
        {
            if (!Activated || _renderer == null)
                return;
            _renderer.sharedMesh = _srcMesh;
            Activated = false;
        }

        /// <summary>销毁网格实例并还原 renderer。</summary>
        public void Dispose()
        {
            Deactivate();
            if (_mesh != null)
                Object.Destroy(_mesh);
        }

        /// <summary>按当前参数重算热区顶点/法线/切线并上传。flip=true 时前后方向反转。</summary>
        public void Apply(BellySettings s, bool flip)
        {
            if (_renderer == null)
                return;
            Activate();
            if (_mesh == null)
                return;

            Vector3 anchor = _anchorBase + _up * s.OffsetY;

            for (int k = 0; k < _hotVerts.Length; k++)
            {
                int i = _hotVerts[k];
                Vector3 disp = BellyField.Displacement(_baseVerts[i], anchor, _up, _fwd, _right, s, flip);
                _workVerts[i] = disp == Vector3.zero ? _baseVerts[i] : _baseVerts[i] + disp;
            }

            // 面积加权法线（与 RecalculateNormals 同公式：叉积不归一化做累加）
            for (int i = 0; i < _normalVerts.Length; i++)
                _accNormals[_normalVerts[i]] = Vector3.zero;

            for (int t = 0; t < _triVerts.Length; t += 3)
            {
                int i0 = _triVerts[t];
                int i1 = _triVerts[t + 1];
                int i2 = _triVerts[t + 2];
                Vector3 a = _workVerts[i0];
                Vector3 b = _workVerts[i1];
                Vector3 c = _workVerts[i2];
                Vector3 n = Vector3.Cross(b - a, c - a);
                _accNormals[_normalRep[i0]] += n;
                _accNormals[_normalRep[i1]] += n;
                _accNormals[_normalRep[i2]] += n;
            }

            for (int i = 0; i < _normalVerts.Length; i++)
            {
                int v = _normalVerts[i];
                Vector3 n = _accNormals[_normalRep[v]];
                if (n.sqrMagnitude > 1e-12f)
                    n.Normalize();
                else
                    n = _baseNormals[v];
                _workNormals[v] = n;

                // 切线：基切线对新法线做 Gram-Schmidt 正交化，保留手性（w）
                Vector4 bt = _baseTangents[v];
                Vector3 t3 = new Vector3(bt.x, bt.y, bt.z);
                t3 -= n * Vector3.Dot(t3, n);
                if (t3.sqrMagnitude > 1e-12f)
                    t3.Normalize();
                else
                    t3 = new Vector3(n.y, n.z, n.x);
                _workTangents[v] = new Vector4(t3.x, t3.y, t3.z, bt.w);
            }

            _mesh.vertices = _workVerts;
            _mesh.normals = _workNormals;
            _mesh.tangents = _workTangents;
        }
    }
}
