using UnityEngine;

namespace BellyDeform
{
    /// <summary>
    /// 可被 Timeline 驱动 / 面板调节的形变参数。
    /// 单位为米（面板显示时换算成 cm），保存进 Timeline 场景 XML。
    /// </summary>
    internal enum BellyParam
    {
        /// <summary>前凸幅度（米）。</summary>
        Amount = 0,
        /// <summary>横向半径（米）。</summary>
        Width = 1,
        /// <summary>纵向半高（米）。</summary>
        Height = 2,
        /// <summary>锚点高度偏移（米，基于腹部基准锚点）。</summary>
        OffsetY = 3,
        /// <summary>下坠比例 0..1。</summary>
        Sag = 4,
        /// <summary>方向角（度，绕竖直轴，0 = 角色正前）。</summary>
        Dir = 5,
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
            }
        }
    }

    /// <summary>
    /// 位置场：bind 空间中的圆柱形（矩形化衰减）顶起位移。
    /// 关键点：位移方向沿固定轴向平推而不是沿顶点法线外推（法线外推得到的是球），
    /// 横向半径收窄、上缘衰减更陡，形成“被硬物顶起的圆柱”轮廓。
    /// 纯函数、无状态，body 与衣物共用同一函数，接缝天然对齐。
    /// </summary>
    internal static class BellyField
    {
        /// <summary>锚点在 cf_s_spine01 之上额外抬升的高度（实测 spine01 就在肚脐高度，0 即可，可调 OffsetY）。</summary>
        internal const float AnchorHeight = 0f;

        /// <summary>边缘锐度指数：>1 更接近圆柱硬边，&lt;1 更圆润。</summary>
        private const float Exponent = 1.4f;

        private static float Smooth01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        /// <summary>
        /// 计算 bind 空间顶点 p 的位移。
        /// anchor/up/fwd/right 为该网格的 bind 空间基准（由骨骼 bindpose 反推）。
        /// 位移在 bind 空间表达，skinning 阶段会随骨骼与体型缩放一起变换。
        /// </summary>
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
            float height = Mathf.Max(0.01f, s.Height);

            // 竖向衰减：上缘收得更快（圆柱顶面的硬感），下缘稍缓（过渡自然）
            float hn = (u < 0f) ? (-u / height) : (u / (height * 0.8f));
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

            if (Exponent != 1f)
                w = Mathf.Pow(w, Exponent);

            // 方向角：绕 up 旋转 fwd（平面旋转，保持平推语义）；flip 时整向取反
            float rad = s.Dir * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);
            Vector3 dir = fwd * cos + right * sin;
            if (flip)
                dir = -dir;

            Vector3 disp = dir * (s.Amount * w);

            // 下坠：锚点以下的顶点额外获得向下分量，模拟软组织被挑起后的下坠
            float sagW = 0.5f + 0.5f * Mathf.Clamp01(-u / height);
            disp -= up * (s.Amount * s.Sag * 0.6f * w * sagW);
            return disp;
        }
    }
}
