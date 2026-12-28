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
        /// <summary>横向半径（米）。</summary>
        Width = 1,
        /// <summary>锚点以上的纵向高度（米）。</summary>
        Height = 2,
        /// <summary>锚点高度偏移（米，基于腹部基准锚点）。</summary>
        OffsetY = 3,
        /// <summary>下坠比例 0..1。</summary>
        Sag = 4,
        /// <summary>方向角（度，绕竖直轴，0 = 角色正前）。</summary>
        Dir = 5,
        /// <summary>圆滑度 0..1：0 = 硬圆柱（平顶陡边），1 = 圆润包状。</summary>
        Roundness = 6,
        /// <summary>锚点以下的纵向延伸（米），调到 0.25~0.40 可让凸起下缘到达大腿根部。</summary>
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
                Roundness = 0.45f,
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
    /// 位置场：bind 空间中的圆柱形（矩形化衰减）顶起位移。
    /// 关键点：位移方向沿固定轴向平推而不是沿顶点法线外推（法线外推得到的是球），
    /// 横向半径收窄，形成“被硬物顶起的圆柱”轮廓。
    /// 竖向以上缘 Height / 下缘 Drop 两段独立衰减：下缘 Drop 可以拉长到 0.45m，
    /// 让凸起一路延伸到大腿根部/耻骨区，而上缘保持较短不推胸口。
    /// 轮廓指数由圆滑度 Roundness 控制：低值平顶陡边（硬圆柱），高值缓坡圆包。
    /// 纯函数、无状态，body 与衣物共用同一函数，接缝天然对齐。
    /// </summary>
    internal static class BellyField
    {
        /// <summary>锚点在 cf_s_spine01 之上额外抬升的高度（实测 spine01 就在肚脐高度，0 即可，可调 OffsetY）。</summary>
        internal const float AnchorHeight = 0f;

        /// <summary>圆滑度 0..1 映射到轮廓指数：0 → 0.6（平顶陡边），1 → 2.4（圆润包状）；0.45 ≈ 1.4。</summary>
        internal static float RoundnessToExponent(float roundness)
        {
            return 0.6f + 1.8f * Mathf.Clamp01(roundness);
        }

        private static float Smooth01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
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

            // 竖向衰减：锚点以上用 Height、以下用 Drop，两段各自独立控制
            float hn = (u < 0f) ? (-u / downH) : (u / upH);
            if (hn >= 1f)
                return Vector3.zero;
            float wUp = 1f - Smooth01(hn);
            float wSide = 1f - Smooth01(Mathf.Abs(sd) / width);
            float w = wSide * wUp;
            if (w <= 0.0001f)
                return Vector3.zero;

            // 前面门限：腹部区域顶点在躯干中轴之前才推；背部同高度顶点不推
            float gate = Smooth01((d + 0.06f) / 0.12f);
            if (gate <= 0.0001f)
                return Vector3.zero;
            w *= gate;

            // 轮廓指数：>1 更圆润（峰值集中、边缘缓坡），<1 更硬朗（平顶、边缘陡降）
            float exponent = RoundnessToExponent(s.Roundness);
            if (exponent != 1f)
                w = Mathf.Pow(w, exponent);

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
