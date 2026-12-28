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
            };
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
            }
        }
    }

    /// <summary>
    /// 位置场：bind 空间中的“圆柱撑起”位移。
    ///
    /// 形状 = 圆角矩形平台：整个凸起带占据竖向区间 [anchor-Drop, anchor+Height]、横向
    /// |sd| &lt;= Width。带的内部是权重恒为 1 的平台（等幅前推 → 圆柱顶面，不尖），
    /// 只有靠近外缘的一圈按 smoothstep 平滑降到 0（圆滑度控制这一圈占半轴的比例）。
    /// 位移方向沿固定轴向平推而不是沿顶点法线外推（法线外推得到的是球）。
    /// 竖向两段独立：下缘 Drop 可拉长到 0.45m 直达大腿根部/耻骨区，上缘 Height 保持较短不推胸口。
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

        private static float Smooth01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        /// <summary>归一距离 t(0=中心 1=边缘) 在过渡带 band 内的平台化权重：内侧恒 1，外缘平滑降到 0。</summary>
        private static float Plateau(float t, float band)
        {
            float start = 1f - band;
            if (t <= start)
                return 1f;
            return 1f - Smooth01((t - start) / band);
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
            if (tv >= 1f)
                return Vector3.zero;
            float th = Mathf.Abs(sd) / width;
            if (th >= 1f)
                return Vector3.zero;

            // 圆角矩形平台：内平台恒 1，边缘过渡带按圆滑度平滑收口
            float band = EdgeBand(s.Roundness);
            float w = Plateau(tv, band) * Plateau(th, band);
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

            // 下坠：锚点以下的顶点额外获得向下分量，模拟软组织被挑起后的下坠
            float sagW = 0.5f + 0.5f * Mathf.Clamp01(-u / downH);
            disp -= up * (s.Amount * s.Sag * 0.6f * w * sagW);
            return disp;
        }
    }
}
