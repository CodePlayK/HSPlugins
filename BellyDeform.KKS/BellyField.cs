using UnityEngine;

namespace BellyDeform
{
    /// <summary>
    /// 可被 Timeline 驱动 / 面板调节的形变参数。
    /// 单位为米（面板显示时换算成 cm），保存进 Timeline 场景 XML。
    /// 枚举值即 Timeline 的 parameter 索引，只能追加不能改号（场景卡已按索引持久化）。
    /// </summary>
    internal enum BellyParam
    {
        /// <summary>前凸幅度（米）。</summary>
        Amount = 0,
        /// <summary>横向半宽（米）。</summary>
        Width = 1,
        /// <summary>凸起带的上缘到锚点的距离（米）。</summary>
        Height = 2,
        /// <summary>锚点高度偏移（米，基于腹部基准锚点）。</summary>
        OffsetY = 3,
        /// <summary>下坠比例 0..1。</summary>
        Sag = 4,
        /// <summary>方向角（度，绕竖直轴，0 = 角色正前）。</summary>
        Dir = 5,
        /// <summary>圆滑度 0..1：0 = 平台宽、边缘窄（硬圆柱），1 = 全区间缓坡（圆顶）。</summary>
        Roundness = 6,
        /// <summary>凸起带的下缘到锚点的距离（米），0.25~0.45 可让下缘到达大腿根部。</summary>
        Drop = 7,
        /// <summary>根部收缩 0..1：凸起与身体交界的一圈朝凸起横截面圆心径向收紧（挤出感），幅度 = Tuck × Amount。</summary>
        Tuck = 8,
        /// <summary>过渡平滑 0..1：凸起外侧向正常身体渐隐的裙边宽度（0 = 到边即止，1 = 最缓的过渡坡）。</summary>
        Blend = 9,
    }

    /// <summary>一组形变参数（值语义）。</summary>
    internal struct BellySettings
    {
        public float Amount;
        public float Width;
        public float Height;
        public float OffsetY;
        public float Sag;
        public float Dir;
        public float Roundness;
        public float Drop;
        public float Tuck;
        public float Blend;

        public static BellySettings Default()
        {
            return new BellySettings
            {
                Amount = 0f,
                Width = 0.07f,
                Height = 0.12f,
                OffsetY = 0f,
                Sag = 0.25f,
                Dir = 0f,
                Roundness = 0.40f,
                Drop = 0.20f,
                Tuck = 0f,
                Blend = 0.25f,
            };
        }

        /// <summary>单个参数的默认值（面板逐条复位用）。</summary>
        public static float DefaultValue(BellyParam p)
        {
            return Default().Get(p);
        }

        public float Get(BellyParam p)
        {
            switch (p)
            {
                case BellyParam.Amount: return Amount;
                case BellyParam.Width: return Width;
                case BellyParam.Height: return Height;
                case BellyParam.OffsetY: return OffsetY;
                case BellyParam.Sag: return Sag;
                case BellyParam.Dir: return Dir;
                case BellyParam.Roundness: return Roundness;
                case BellyParam.Drop: return Drop;
                case BellyParam.Tuck: return Tuck;
                case BellyParam.Blend: return Blend;
                default: return 0f;
            }
        }

        public void Set(BellyParam p, float v)
        {
            switch (p)
            {
                case BellyParam.Amount: Amount = v; break;
                case BellyParam.Width: Width = v; break;
                case BellyParam.Height: Height = v; break;
                case BellyParam.OffsetY: OffsetY = v; break;
                case BellyParam.Sag: Sag = v; break;
                case BellyParam.Dir: Dir = v; break;
                case BellyParam.Roundness: Roundness = v; break;
                case BellyParam.Drop: Drop = v; break;
                case BellyParam.Tuck: Tuck = v; break;
                case BellyParam.Blend: Blend = v; break;
            }
        }
    }

    /// <summary>
    /// 位置场：bind 空间中的“圆柱撑起”位移。
    ///
    /// 形状 = 圆角矩形平台：整个凸起带占据竖向区间 [anchor-Drop, anchor+Height]、横向
    /// |sd| &lt;= Width。带的内部是权重恒为 1 的平台（等幅前推 → 圆柱顶面，不尖），
    /// 靠近外缘按 smoothstep 平滑降到 0：
    ///   - 圆滑度 Roundness 决定平台自身的边缘圆角（过渡带占半轴的比例，内侧）；
    ///   - 过渡平滑 Blend 决定外缘之外再拖出多宽的裙边渐渐融进正常身体（外侧）。
    /// 位移方向沿固定轴向平推而不是沿顶点法线外推（法线外推得到的是球）。
    /// 竖向两段独立：下缘 Drop 可拉长到 0.45m 直达大腿根部/耻骨区，上缘 Height 保持较短不推胸口。
    ///
    /// 根部收缩 Tuck：只作用于凸起自身（权重 w 从 1 过渡到 0 的交界圈，不受影响的平台顶部与
    /// 正常身体都保持原位）。交界圈上取 rim = 4·w·(1-w)（在 w=0.5 处峰值为 1），q = Tuck·rim：
    ///   - 前凸分量乘 (1-q) 回缩；
    ///   - 再把顶点沿横截面平面 (up/right) 朝凸起圆心轴 (u=vc, sd=0) 推 q·Amount。
    /// 效果相当于把半圆横截面的根部朝圆心捏进去，形成挤出式凹槽；幅度随 Amount 等比缩放。
    ///
    /// 纯函数、无状态，body 与衣物共用同一函数，接缝天然对齐。
    /// </summary>
    internal static class BellyField
    {
        /// <summary>锚点在 cf_s_spine01 之上额外抬升的高度（实测 spine01 就在肚脐高度，0 即可，可调 OffsetY）。</summary>
        internal const float AnchorHeight = 0f;

        /// <summary>圆滑度 → 边缘过渡带占半轴的比例：0 → 0.08（平台占 92%，硬圆柱），1 → 1（全区间缓坡圆顶）。</summary>
        internal static float EdgeBand(float roundness)
        {
            return 0.08f + 0.92f * Mathf.Clamp01(roundness);
        }

        /// <summary>过渡平滑 → 外裙边占半轴的比例：0 → 无裙边，1 → 0.6。</summary>
        internal static float Skirt(float blend)
        {
            return 0.6f * Mathf.Clamp01(blend);
        }

        /// <summary>C2 连续的 smootherstep（6x⁵−15x⁴+10x³）：两端一阶、二阶导均为 0，比 smoothstep 少一道曲率折痕。</summary>
        private static float Smooth01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * x * (x * (x * 6f - 15f) + 10f);
        }

        /// <summary>归一距离 t(0=中心 1=平台边) 的权重：平台内恒 1，从 (1-band) 起按 smoothstep 降 0，外裙边 skirt 处归零。</summary>
        private static float Fade(float t, float band, float skirt)
        {
            float start = 1f - band;
            if (t <= start)
                return 1f;
            return 1f - Smooth01((t - start) / (band + skirt));
        }

        /// <summary>计算 bind 空间顶点 p 的位移。flip=true 时前后方向反转（用户手动纠正镜像网格）。</summary>
        public static Vector3 Displacement(Vector3 p, Vector3 anchor, Vector3 up, Vector3 fwd, Vector3 right, BellySettings s, bool flip)
        {
            if (s.Amount <= 0.0001f)
                return Vector3.zero;

            Vector3 rel = p - anchor;
            float u = Vector3.Dot(rel, up);      // 锚点上下（正=朝上）
            float sd = Vector3.Dot(rel, right);  // 左右
            float d = Vector3.Dot(rel, fwd);     // 前后（正=身体前面）

            float width = Mathf.Max(0.01f, s.Width);
            float upH = Mathf.Max(0.01f, s.Height);
            float downH = Mathf.Max(0.01f, s.Drop);

            // 竖向：凸起带 [anchor-Drop, anchor+Height]，中心 vc、半高 vh，归一距离 tv
            float vh = 0.5f * (upH + downH);
            float vc = 0.5f * (upH - downH);
            float tv = Mathf.Abs(u - vc) / vh;
            float th = Mathf.Abs(sd) / width;

            float band = EdgeBand(s.Roundness);
            float skirt = Skirt(s.Blend);
            float tEnd = 1f + skirt;
            if (tv >= tEnd || th >= tEnd)
                return Vector3.zero;

            float w = Fade(tv, band, skirt) * Fade(th, band, skirt);
            if (w <= 0.0001f)
                return Vector3.zero;

            // 前面门限：腹部区域顶点在躯干中轴之前才推；背部同高度顶点不推
            float gate = Smooth01((d + 0.06f) / 0.12f);
            if (gate <= 0.0001f)
                return Vector3.zero;
            w *= gate;

            // 方向角：绕 up 旋转 fwd（平面旋转，保持平推语义）；flip 时整向取反
            float rad = s.Dir * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);
            Vector3 dir = fwd * cos + right * sin;
            if (flip)
                dir = -dir;

            Vector3 disp = dir * (s.Amount * w);

            // 根部收缩：只捏凸起自身的交界圈（w=0.5 处最强），不动平台顶部与正常身体
            float tuck = Mathf.Clamp01(s.Tuck);
            if (tuck > 0.0001f)
            {
                float rim = 4f * w * (1f - w); // 0..1，峰值 1 在交界圈
                float q = tuck * rim;
                disp *= 1f - q;                 // 前凸分量回缩（朝身体表面）
                // 横截面内朝圆心轴 (u=vc, sd=0) 径向收缩
                Vector3 radial = up * (u - vc) + right * sd;
                float r = radial.magnitude;
                if (r > 1e-6f)
                    disp -= radial * (q * s.Amount / r);
            }

            // 下坠：锚点以下的顶点额外获得向下分量，模拟软组织被挑起后的下坠（只作用于凸起本体）
            float sagW = 0.5f + 0.5f * Mathf.Clamp01(-u / downH);
            disp -= up * (s.Amount * s.Sag * 0.6f * w * sagW);
            return disp;
        }
    }
}
