// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>Everything about an emitter that is a number. The window, Timeline, presets and scenes all read this list.</summary>
    internal enum Pm
    {
        // pour
        Emitting, Speed, Rate, Thickness, Spread, Scatter, Lifetime, StayOn, OutletWidth, OutletLength, OutletAngle, Pulse, PulseRate,
        // squirt
        Pulses, Interval, RopeTime, Fade, Vary,
        // burst
        BurstMl, BurstSpeed, BurstSpread, BurstHold, BurstFingers, BurstDrops, BurstUneven, BurstDrop, BurstTime, BurstCling, BurstJoin,
        // strings
        Gravity, Stretch, Snap, Head, Beads, AirDrag, Wobble, Runny,
        // surface
        Grip, Slide, DripSize, Web, WebReach, Bridge, LieWidth, MeltTime, WebCells, Smear, StreakLife,
        // between
        Strands, Sag, MaxLength, ShotSpeed,
        // bubbles
        Bubbles, BubbleSize, Froth, PopTime,
        // pool
        PoolOn, StackHeight, SpreadSpeed, SinkTime, Coil, EdgeThick, PoolLimit, Lobes,
        // drawing
        ColR, ColG, ColB, Clear, Material, MeshDetail, UvScale,
        // fade burst (0.9.0)
        FadeAfter, FadeTime, FadeThrough,
        // kind of source, rain, puddle (0.10.0)
        Kind, FallIn,
        RainX, RainZ, RainRound, RainRate, RainSize, RainSizeVary, RainSpeed, RainSpread, WindX, WindZ, RainStreak,
        SplashDrops, SplashSpeed, SplashSize, SplashLife, RainStick, WetLife,
        PudX, PudZ, PudRound, PudEdge, PudDetail, WaveSpeed, RippleFade, RippleStrength, IdleWaves, IdleSize, Refraction, RippleHeight,
        // rain trails and strength (0.10.1)
        TrailWidth, TrailAlpha, RainDensity, RainPower,
        // splash pictures and wet patches (0.11.0)
        SprSize, SprAlpha, WetSize, WetPatchLife, WetAlpha,
        // own sizes and looks of each rain part, puddle shapes (0.12.0)
        DropLook, DropStretch, DropAlpha, RainR, RainG, RainB, RainBright, RainLight,
        SprHeight, SprCrown, SprVary, SprR, SprG, SprB, SprBright, SprLight,
        WetVary, WetDark, WetSkinDark, WetShine, WetR, WetG, WetB,
        PudCorner, PudUneven, PudSeed, PudReflect, PudSpec,
        // juice: a fade burst that keeps its shape, drawn juice that wavers (0.13.0)
        FbKeep, FbStrands, FbReach, FbThick, FbVary, FbCrook, FbMiddle, FbOut, FbFall, FbDrops, Quiver, QuiverRate,
        // bubbles that come out of a source, push one another and pop (0.14.0)
        BbCount, BbOver, BbSteady, BbSize, BbVary, BbArea, BbStick, BbSpeed, BbSpread, BbGravity, BbPush, BbTouch, BbLife, BbLifeVary,
        BbFill, BbRim, BbGlint, BbContour,
        // bubbles drawn as the goo is (0.15.0)
        BbGoo,
        // a fade burst flies on, breaks up, and no two are alike (0.17.0)
        FbFly, FbBreak, FbVaried,
        // a puddle with depth, and what splashes out of it (0.18.0)
        PudDepth, PudBottom, PudFoam, PudSplash, PudSplashV, PudSplashSize,
        // a puddle's shape painted by hand (0.20.0)
        PudPaint, PudQueue,
        Count
    }

    internal class ParamDef
    {
        public Pm Id;
        public string Key, Label, Group, Tip;
        public float Default, Min, Max;       // Min, Max: the slider, what is sensible
        public float Least, Most;             // what may be typed: past these something breaks
        public bool Toggle;
    }

    internal static class Params
    {
        public static readonly ParamDef[] All = new ParamDef[(int)Pm.Count];

        private static void D(Pm id, string group, string label, float def, float min, float max, string tip = "", bool toggle = false)
        {
            All[(int)id] = new ParamDef { Id = id, Key = id.ToString(), Label = label, Group = group, Default = def, Min = min, Max = max, Tip = tip, Toggle = toggle };
            Limits(min, max, out All[(int)id].Least, out All[(int)id].Most);
        }

        /// <summary>
        /// 0.13.0: a slider's ends are only what is sensible; its number box takes more. Real limits: nothing that
        /// cannot be below 0 goes there (sizes not to 0 either), and a share (a slider up to 1) stays a share.
        /// </summary>
        public static void Limits(float min, float max, out float least, out float most)
        {
            least = min < 0f ? -1e6f : 0.02f * min;
            most = max == 1f ? 1f : 1e6f;
        }

        private static void Limit(float least, float most, params Pm[] ids)
        {
            foreach (var id in ids) { All[(int)id].Least = least; All[(int)id].Most = most; }
        }

        static Params()
        {
            const string e = "倾倒", s = "喷出", u = "爆射", t = "丝线", k = "附着", w = "两端", b = "气泡", p = "液池", c = "颜色", m = "着色器";

            D(Pm.Emitting, e, "倾倒中", 0, 0, 1, "持续流淌开关", true);
            D(Pm.Speed, e, "速度", 0.2f, 0, 8, "离开源头的速度，m/s。低于 0.6 时胀成滴状，高于则拉成一股绳状");
            D(Pm.Rate, e, "量", 1f, 0.05f, 5, "粘液量，1 = 正常");
            D(Pm.Thickness, e, "粗细", 0.0065f, 0.0015f, 0.03f, "绳状液的半径，m");
            D(Pm.Spread, e, "散布角", 2f, 0, 45, "向两侧散开的度数");
            D(Pm.Scatter, e, "飞散", 0f, 0, 1, "绳状液旁边散落的液滴");
            D(Pm.Lifetime, e, "寿命", 60f, 0.5f, 300, "消失前的秒数");
            D(Pm.StayOn, e, "粘在源上", 1, 0, 1, "丝的一端留在源头上，直到断裂", true);
            D(Pm.OutletWidth, e, "出口宽度", 0.001f, 0.0005f, 0.1f, "慢速倾倒时：流出开口的大小");
            D(Pm.OutletLength, e, "出口长度", 0.001f, 0.0005f, 0.3f, "");
            D(Pm.OutletAngle, e, "出口角度", 0, -180, 180, "");
            D(Pm.Pulse, e, "脉冲", 0, 0, 1, "0 = 平稳，1 = 只以脉冲方式");
            D(Pm.PulseRate, e, "脉冲频率", 1f, 0.1f, 5, "每秒次数");

            D(Pm.Pulses, s, "脉冲数", 3, 1, 20, "每次喷出的脉冲数");
            D(Pm.Interval, s, "间隔", 0.5f, 0.1f, 3, "脉冲之间的秒数");
            D(Pm.RopeTime, s, "脉冲时长", 0.2f, 0.02f, 0.8f, "秒");
            D(Pm.Fade, s, "衰减", 0.2f, 0, 1, "后面的脉冲减弱多少");
            D(Pm.Vary, s, "随机变化", 0.15f, 0, 1, "脉冲之间的随机差异");

            D(Pm.BurstMl, u, "量", 60f, 2, 400, "一次喷出的毫升数");
            D(Pm.BurstSpeed, u, "力度", 2.6f, 0.2f, 12, "尖端飞出的速度，m/s；根部留在源头上");
            D(Pm.BurstSpread, u, "散布角度", 60f, 0, 180, "围绕源轴线的角度：0 = 笔直，180 = 四周全向");
            D(Pm.BurstHold, u, "抱团时长", 0.25f, 0, 1.5f, "Stays joined 为 0 时，保持一整团多久后才裂成丝；否则表示这些丝互相拉扯的时长");
            D(Pm.BurstJoin, u, "保持连片", 0.15f, 0, 1, "无论力度多大，先以整片形态飞出的距离，m，之后才散成丝；尖端先散。0 = 0.4 版之前的效果");
            D(Pm.BurstFingers, u, "分叉数", 14, 3, 40, "裂成的丝数");
            D(Pm.BurstDrops, u, "液滴", 0.1f, 0, 1, "以散落液滴飞出的比例");
            D(Pm.BurstUneven, u, "不均度", 0.5f, 0, 1, "少数会飞得更远");
            D(Pm.BurstDrop, u, "液滴大小", 1f, 0.3f, 3, "");
            D(Pm.BurstTime, u, "持续时间", 0f, 0, 1, "秒；0 = 一次性全部");
            D(Pm.BurstCling, u, "根部粘连", 1f, 0, 1, "根部与源头保持连接多久；1 = 直到自行断裂");

            D(Pm.Gravity, t, "重力", 6f, -2, 12, "向下拉力，m/s²");
            D(Pm.Stretch, t, "拉伸", 0.35f, 0, 1, "丝被拉长的容易程度");
            D(Pm.Snap, t, "断裂", 0.14f, 0.03f, 0.6f, "细到不足粗细的这个比例时断裂");
            D(Pm.Head, t, "液头", 0.8f, 0, 3, "粘液聚成液头的快慢");
            D(Pm.Beads, t, "成珠", 0.6f, 0, 3, "细段缩成珠状的强度");
            D(Pm.AirDrag, t, "空气阻力", 0.4f, 0, 5, "");
            D(Pm.Wobble, t, "摆动", 0.25f, 0, 2, "绳状液离开源头时的弯曲程度");
            D(Pm.Runny, t, "稀薄", 0f, 0, 1, "像水或血一样稀薄而不拉丝：水流碎成液滴，不挂丝，液滴在皮肤上流淌。0 = 粘液");

            D(Pm.Grip, k, "附着", 0.6f, 0, 1, "稀薄粘液保持原位的程度");
            D(Pm.Slide, k, "下滑", 0.8f, 0, 12, "重液头向下流淌的快慢");
            D(Pm.DripSize, k, "滴落大小", 1.15f, 0.4f, 4, "悬在突出处下方时，液头长到多重才滴落");
            D(Pm.Web, k, "丝网", 0.4f, 0, 2, "落点处向外伸出的分支和交叉连接");
            D(Pm.WebReach, k, "丝网伸展", 0.028f, 0.005f, 0.1f, "分支的长度，m");
            D(Pm.Bridge, k, "桥接", 0.6f, 0, 1, "同时碰到的两个表面之间形成的丝");

            D(Pm.LieWidth, k, "塌落宽度", 0.45f, 0, 1, "丝平躺在表面时，绘制粗细不低于粗细的这个比例");
            D(Pm.MeltTime, k, "融化时间", 6f, 0, 60, "丝在平地上躺多久后融进液池，秒；堆积的粘液立即融化");
            D(Pm.WebCells, k, "网格孔", 0f, 0, 2, "浓稠液滴落地处形成的封闭圆孔");
            D(Pm.Smear, k, "涂抹", 0f, 0, 1, "滑落的液滴会留下拖痕并逐渐变小，直到停下");
            D(Pm.StreakLife, k, "拖痕存留", 60f, 0, 300, "拖痕消失前存留的秒数；0 = 直到被清除");

            D(Pm.Strands, w, "股数", 6, 1, 30, "两端之间的丝数");
            D(Pm.Sag, w, "下垂", 0.15f, 0, 2, "");
            D(Pm.MaxLength, w, "断裂长度", 0.5f, 0.05f, 3, "断开时的长度，m");
            D(Pm.ShotSpeed, w, "射出速度", 1.5f, 0, 8, "丝从源头飞向另一端的速度，m/s；0 = 立即出现，同 0.4.3 版之前");

            D(Pm.Bubbles, b, "气泡", 0.4f, 0, 3, "");
            D(Pm.BubbleSize, b, "气泡大小", 1f, 0.3f, 3, "");
            D(Pm.Froth, b, "泡沫层", 0.3f, 0, 2, "液池边缘的小气泡");
            D(Pm.PopTime, b, "破裂时间", 1.1f, 0.2f, 6, "气泡存在的秒数");

            D(Pm.PoolOn, p, "液池", 1, 0, 1, "落在平面上的粘液会堆成液池", true);
            D(Pm.StackHeight, p, "堆高", 0.45f, 0.05f, 1.5f, "堆积多陡之后才开始蔓延");
            D(Pm.SpreadSpeed, p, "蔓延速度", 1f, 0, 6, "");
            D(Pm.SinkTime, p, "沉没时间", 3f, 0.2f, 15, "落下的粘液块融进堆里的秒数");
            D(Pm.Coil, p, "盘绕", 0.6f, 0, 2, "下落的丝落地时盘绕的程度");
            D(Pm.EdgeThick, p, "边缘厚度", 1f, 0.3f, 3, "");
            D(Pm.PoolLimit, p, "液池上限", 400, 40, 900, "此粘液源所有液池中最多的块数");
            D(Pm.Lobes, p, "外溅瓣", 0f, 0, 2, "快速落下的粘液向外飞溅：形成星形而非圆形液池");

            D(Pm.ColR, c, "红", 1f, 0, 1, "");
            D(Pm.ColG, c, "绿", 0.72f, 0, 1, "");
            D(Pm.ColB, c, "蓝", 0.22f, 0, 1, "");
            D(Pm.Clear, c, "透明度", 0.35f, 0, 1, "稀薄粘液的清澈程度");

            D(Pm.Material, m, "使用物品的材质", 0, 0, 1, "用下方所选物品的材质（及着色器）绘制这些粘液", true);
            D(Pm.MeshDetail, m, "网格精度", 1f, 0.3f, 2, "越精细 = 越平滑、越慢");
            D(Pm.UvScale, m, "贴图尺寸", 0.1f, 0.01f, 1, "一张贴图覆盖的米数");
            const string fb = "消散爆射";
            D(Pm.FadeAfter, fb, "多久后消散", 0.3f, 0, 6, "消散爆射的粘液飞出多久后开始消失，秒");
            D(Pm.FadeTime, fb, "消散时间", 0.5f, 0.05f, 6, "完全消失所需秒数：逐渐变得透明");
            D(Pm.FadeThrough, fb, "穿透表面", 1f, 0, 1, "开：不落在任何东西上，直接穿过身体、物品和地板", true);

            // 0.13.0
            D(Pm.FbKeep, fb, "保持形状", 1, 0, 1, "开：喷出的汁丝脱离源后保持原样继续飞散、逐渐碎裂，直至消散（汁液）。关：与「爆射」相同的粘液，会裂成丝和珠并下落", true);
            D(Pm.FbStrands, fb, "股数", 7, 0, 30, "每次爆射的歪斜汁丝数");
            D(Pm.FbReach, fb, "射程", 0.12f, 0.01f, 0.6f, "向外射出的距离，m");
            D(Pm.FbThick, fb, "丝粗", 0.0045f, 0.0005f, 0.02f, "单根丝最粗处的半径（靠近尖端），m；根部很细");
            D(Pm.FbVary, fb, "粗细不均", 0.7f, 0, 1, "丝沿途鼓起变粗又收细成颈的程度，以及各丝之间的差异；0 = 通体一致");
            D(Pm.FbCrook, fb, "弯曲", 0.5f, 0, 1.5f, "丝的弯曲程度；0 = 笔直");
            D(Pm.FbMiddle, fb, "中空角", 0.5f, 0, 0.95f, "围绕轴线的散布角中保持空出的比例（等于往里灌入的部分）");
            D(Pm.FbOut, fb, "射出用时", 0.15f, 0.02f, 1, "丝射到接近最远处所需的秒数");
            D(Pm.FbFall, fb, "下落", 0.05f, 0, 1, "向下受拉的强弱：1 = 1.5 m/s²，与 Gravity 无关；0 = 不下落");
            D(Pm.FbDrops, fb, "圆滴数", 6, 0, 40, "越过丝继续飞出的液滴数");
            D(Pm.FbFly, fb, "继续飞行", 0.6f, 0, 3, "射出后继续飞行的速度，m/s：脱离源后自行前飞并缓慢减速，同时逐渐消散。0 = 原地停下");
            D(Pm.FbBreak, fb, "碎裂", 0.6f, 0, 1, "丝从根部开始裂成短段和液滴。0 = 保持整根，1 = 早早裂成许多短段");
            D(Pm.FbVaried, fb, "每次不同", 0.7f, 0, 1, "每次爆射之间的差异：丝和液滴的数量、大小、偏向，以及哪些丝更长");
            const string ju = "汁液";
            D(Pm.Quiver, ju, "颤动", 0, 0, 4, "画出的汁液和保持形状的爆射向侧面抖动的幅度，mm；0 = 静止");
            D(Pm.QuiverRate, ju, "颤动速度", 2, 0.2f, 8, "每秒摆动次数（会贴合 Timeline 时长，循环无跳变）");

            // 0.14.0
            const string bb = "泡沫", bl = "泡沫外观";
            D(Pm.BbCount, bb, "每按气泡数", 14, 1, 60, "每按一次「气泡」产生多少个");
            D(Pm.BbOver, bb, "冒出时长", 0.4f, 0, 3, "这些气泡陆续冒出的秒数；0 = 一次全出");
            D(Pm.BbSteady, bb, "持续每秒", 0, 0, 60, "不按键也持续冒出的气泡，每秒几个；0 = 不冒。可打关键帧控制泡沫起停");
            D(Pm.BbSize, bb, "气泡大小", 0.005f, 0.001f, 0.04f, "气泡半径（米）");
            D(Pm.BbVary, bb, "大小随机", 0.5f, 0, 1, "气泡大小的差异：许多小的、少数大的。0 = 全相同，0.5 = 气泡大小的 0.5～1.7 倍，1 = 0.25～3 倍");
            D(Pm.BbArea, bb, "区域半径", 0.015f, 0, 0.2f, "在源头周围多大范围内生成，m");
            D(Pm.BbStick, bb, "粘在源上", 1, 0, 1, "开：聚在源头处、跟随源头移动，并互相挤成一簇。关：飞离源头，受重力影响", true);
            D(Pm.BbSpeed, bb, "速度", 0.4f, 0, 4, "离开源头的速度（米/秒）");
            D(Pm.BbSpread, bb, "散布角", 40, 0, 180, "允许偏离源轴线的角度（度）");
            D(Pm.BbGravity, bb, "重力", 0.5f, -3, 10, "向下拉力（米/秒²）：0 = 停在原处漂浮，小于 0 则上浮");
            D(Pm.BbPush, bb, "互相推开", 1, 0, 1, "相碰的气泡互相推开的强度；0 = 彼此穿透");
            D(Pm.BbTouch, bb, "碰到表面", 1, 0, 1, "开：身体、物品和地板（表面页）会挡住它们——飞行的气泡落在哪就停在哪，跟着身体走直到破裂。关：穿过一切", true);
            D(Pm.BbLife, bb, "存在时长", 1.5f, 0.1f, 15, "气泡破裂前的秒数");
            D(Pm.BbLifeVary, bb, "时长差异", 0.5f, 0, 1, "随机地提前或延后多久破裂");
            D(Pm.BbGoo, bl, "使用粘液的着色器", 0, 0, 1, "开：每个气泡都画成这个源粘液的小球，带它的颜色、不透明度、明暗、高光和描边；粘液用物品材质时也用该材质。关：用下方原版气泡外观", true);
            D(Pm.BbFill, bl, "气泡填充", 0.25f, 0, 1, "气泡里含多少源的颜色；0 = 只显示边缘和高光。用粘液着色器时：0 = 一层薄粘液皮、中间透明，1 = 实心球");
            D(Pm.BbRim, bl, "气泡边缘", 0.9f, 0, 1, "气泡边缘的亮线");
            D(Pm.BbGlint, bl, "气泡高光", 1, 0, 1, "气泡上的硬高光");
            D(Pm.BbContour, bl, "气泡轮廓", 0.8f, 0, 1, "气泡外圈的柔和暗线，使其在浅色皮肤上也能看清。颜色取自描边色（外观页）");

            // 0.10.0
            D(Pm.Kind, "类型", "类型", 0, 0, 2, "0 粘液，1 雨/淋浴，2 水洼/浴水");
            D(Pm.FallIn, k, "落入水洼", 1, 0, 1, "掉进水洼源区域的粘液或雨会融入其中并激起波纹", true);
            const string r = "雨", sp = "水花", pd = "水洼", wv = "波纹";
            D(Pm.RainX, r, "区域宽 X", 0.6f, 0.01f, 5, "液滴起始区域的宽度，m（沿物品 X 轴）");
            D(Pm.RainZ, r, "区域深 Z", 0.6f, 0.01f, 5, "该区域的深度，m");
            D(Pm.RainRound, r, "圆形区域", 0, 0, 1, "用圆盘（椭圆）代替矩形", true);
            D(Pm.RainRate, r, "每秒液滴数", 120, 0, 2000, "每秒生成多少液滴");
            D(Pm.RainSize, r, "液滴大小", 0.0012f, 0.0003f, 0.006f, "液滴半径，m");
            D(Pm.RainSizeVary, r, "大小差异", 0.4f, 0, 1, "液滴随机缩小或放大的幅度");
            D(Pm.RainSpeed, r, "初速度", 2f, 0, 12, "离开区域的速度，m/s");
            D(Pm.RainSpread, r, "散布角", 4, 0, 60, "允许偏离源轴线的角度（度）");
            D(Pm.WindX, r, "风 X", 0, -5, 5, "沿世界 X 轴的侧向推力，m/s");
            D(Pm.WindZ, r, "风 Z", 0, -5, 5, "沿世界 Z 轴");
            D(Pm.RainStreak, r, "拖尾长度", 1, 0, 4, "下落液滴在身后画出的细拖尾，长度等于它在多少个 1/30 秒内走过的距离；0 = 无拖尾");
            // 0.10's droplets: no longer used (0.11.0 splashes are pictures); kept so scenes and keys still load
            const string old = "旧水花";
            D(Pm.SplashDrops, old, "水花液滴", 4, 0, 10, "0.11.0 起已弃用");
            D(Pm.SplashSpeed, old, "水花速度", 0.8f, 0, 4, "0.11.0 起已弃用");
            D(Pm.SplashSize, old, "水花液滴大小", 0.45f, 0.1f, 1, "0.11.0 起已弃用");
            D(Pm.SplashLife, sp, "水花时长", 0.3f, 0.05f, 2, "水花播放一次所需的秒数");
            D(Pm.RainStick, sp, "留在表面", 0f, 0, 1, "落地后留下成为粘液并可能流下的液滴比例（0 = 无：只留湿痕）");
            D(Pm.WetLife, sp, "湿滴存留", 3f, 0.2f, 60, "留下的液滴消失前存留的秒数");
            D(Pm.PudX, pd, "尺寸 X", 0.8f, 0.05f, 6, "宽度，m（沿物品 X 轴）");
            D(Pm.PudZ, pd, "尺寸 Z", 0.6f, 0.05f, 6, "深度，m");
            D(Pm.PudRound, pd, "水洼形状", 1, 0, 1, "开：水洼——边缘不规则的圆润椭圆；关：矩形", true);
            D(Pm.PudEdge, pd, "柔和边缘", 0.02f, 0, 0.5f, "边缘渐隐的宽度，m");
            D(Pm.PudDetail, pd, "细节", 128, 32, 256, "沿长边的格数：越多波纹越细、越慢");
            D(Pm.Refraction, pd, "折射", 0.6f, 0, 2, "水下的景物被波纹扭曲的程度");
            D(Pm.WaveSpeed, wv, "波速", 0.35f, 0.05f, 2, "波纹传播速度，m/s。Depth 大于 0 时由深度决定实际波速，此值为相对真实水的快慢倍率：0.35 = 与真实水相同");
            D(Pm.RippleFade, wv, "波纹衰减", 1.5f, 0, 10, "波纹每秒衰减的快慢");
            D(Pm.RippleStrength, wv, "波纹强度", 1f, 0, 5, "身体和液滴搅动水面的强度");
            D(Pm.RippleHeight, wv, "波纹高度", 1f, 0, 5, "波浪绘制高度相对于真实高度的倍数");
            D(Pm.IdleWaves, wv, "静态波纹", 0.3f, 0, 3, "没有东西接触时也有的轻微晃动；0 = 静止");
            D(Pm.IdleSize, wv, "静态波大小", 0.12f, 0.02f, 1, "这些波纹的波长，m");
            // 0.10.1
            D(Pm.TrailWidth, r, "拖尾宽度", 0.7f, 0.1f, 2, "液滴拖尾的宽度，相对于液滴的倍数");
            D(Pm.TrailAlpha, r, "拖尾强度", 0.5f, 0, 1, "拖尾的明显程度");
            const string rp = "雨势";
            D(Pm.RainDensity, rp, "密度", 1, 0, 5, "雨的多少：相对于「每秒液滴数」（雨页）的倍数。可打关键帧让雨渐强或渐弱");
            D(Pm.RainPower, rp, "强度", 1, 0, 4, "下得多猛：相对于「初速度」（雨页）的倍数，同时水花更大");
            // 0.11.0
            D(Pm.SprSize, sp, "水花大小", 3f, 0.5f, 15f, "Drop size 大小的液滴产生的水花宽度，cm（液滴越大水花越大）");
            D(Pm.SprAlpha, sp, "水花强度", 0.8f, 0, 1, "水花的明显程度；0 = 不显示");
            D(Pm.WetSize, sp, "湿痕大小", 1.5f, 0, 10, "液滴落在坚硬表面上留下的湿痕宽度，cm；0 = 无");
            D(Pm.WetPatchLife, sp, "湿痕存留", 2.5f, 0.2f, 20, "湿痕变干所需的秒数");
            D(Pm.WetAlpha, sp, "湿痕强度", 0.5f, 0, 1, "湿痕让所在表面变暗变亮的程度");
            // 0.12.0: what was fixed in 0.11.0 (the defaults are those numbers, so scenes look as they did)
            const string rc = "雨色";
            D(Pm.DropLook, r, "液滴绘制大小", 1.3f, 0.3f, 5, "下落液滴画多大，相对于它的大小（雨页的 Drop size）的倍数");
            D(Pm.DropStretch, r, "液滴拉长", 1, 1, 5, "下落液滴沿下落方向画得比宽度长多少");
            D(Pm.DropAlpha, r, "液滴强度", 0.8f, 0, 1, "下落液滴的明显程度；0 = 只画拖尾");
            D(Pm.RainR, rc, "红", 1, 0, 1, "液滴和拖尾的颜色，乘以源颜色的倍数（白色 = 同源色）");
            D(Pm.RainG, rc, "绿", 1, 0, 1, "");
            D(Pm.RainB, rc, "蓝", 1, 0, 1, "");
            D(Pm.RainBright, rc, "亮度", 1, 0, 3, "液滴和拖尾绘制的亮度");
            D(Pm.RainLight, rc, "场景光照", 1, 0, 1, "场景光对液滴和拖尾的染色程度；0 = 只用自身颜色");
            D(Pm.SprHeight, sp, "水花高度", 1, 0.25f, 4, "水花画多高，相对于通常高度（宽度的一半）的倍数");
            D(Pm.SprCrown, sp, "皇冠大小", 0.85f, 0.2f, 3, "液滴落入水洼或粘液时溅起的皇冠大小，相对于 Splash size 的倍数");
            D(Pm.SprVary, sp, "水花大小差异", 0.2f, 0, 1, "水花随机缩小或放大的幅度");
            D(Pm.SprR, rc, "红", 1, 0, 1, "水花的颜色，乘以源颜色的倍数（白色 = 同源色）");
            D(Pm.SprG, rc, "绿", 1, 0, 1, "");
            D(Pm.SprB, rc, "蓝", 1, 0, 1, "");
            D(Pm.SprBright, rc, "亮度", 1, 0, 3, "水花绘制的亮度");
            D(Pm.SprLight, rc, "场景光照", 1, 0, 1, "场景光对水花的染色程度；0 = 只用自身颜色");
            D(Pm.WetVary, sp, "湿痕大小差异", 0.25f, 0, 1, "湿痕随机缩小或放大的幅度");
            D(Pm.WetDark, rc, "变暗", 0.8f, 0, 1, "湿痕让地板、物品和衣物变暗的程度");
            D(Pm.WetSkinDark, rc, "皮肤变暗", 0.12f, 0, 1, "让裸露皮肤变暗的程度（皮肤沾湿主要是发亮）");
            D(Pm.WetShine, rc, "光泽", 1, 0, 3, "湿痕发亮的程度");
            D(Pm.WetR, rc, "红", 1, 0, 1, "湿痕给所在表面染上的颜色；白色 = 只变暗");
            D(Pm.WetG, rc, "绿", 1, 0, 1, "");
            D(Pm.WetB, rc, "蓝", 1, 0, 1, "");
            D(Pm.PudCorner, pd, "圆角", 0, 0, 1, "矩形四角的圆滑程度：0 = 直角，1 = 短边允许的最圆");
            D(Pm.PudUneven, pd, "不规则边缘", 0.35f, 0, 1, "水洼边缘的不规则程度；0 = 严格椭圆或你画出的形状");
            D(Pm.PudSeed, pd, "轮廓", 0, 0, 99, "哪一种不规则轮廓：每个整数对应一种");
            D(Pm.PudReflect, pd, "倒影", 1, 0, 2, "从侧面看时映出天空的程度");
            D(Pm.PudSpec, pd, "高光", 1, 0, 3, "水面上光源高光的亮度");

            // 0.18.0
            D(Pm.PudDepth, pd, "深度", 0.1f, 0, 1, "水有多深，m。越深波浪越快、越高、持续越久，颜色向深处中心越浓。0 = 一层薄水膜，同旧版水洼");
            D(Pm.PudBottom, pd, "看到真实底部", 0, 0, 1, "开：浴水。水中物体越深越淡。关：平地上的水洼，深度只是画出来的效果", true);
            D(Pm.PudFoam, wv, "泡沫", 0.3f, 0, 1, "高陡波浪上的白沫（仅当 Depth 大于 0）");
            D(Pm.PudSplash, wv, "水花量", 1f, 0, 5, "重击溅起多少水；0 = 无。来自其表面页中的身体和物品，以及快速落入的粘液和雨");
            D(Pm.PudSplashV, wv, "起溅速度", 0.4f, 0.05f, 5, "身体入水速度达到此值，m/s，才会溅起水花。越快溅得越多越高");
            D(Pm.PudSplashSize, wv, "水花液滴大小", 1.6f, 0.3f, 6, "溅起液滴的半径，mm；有些更小，少数更大");
            D(Pm.PudPaint, pd, "手绘形状", 0, 0, 1, "开：形状改为你用画笔画的，而不用椭圆或矩形", true);
            D(Pm.PudQueue, pd, "绘制顺序", 3000, 2501, 5000, "水在半透明物体之间的绘制次序。若物品遮住了它上面的水，就调高此值：工作室的基础形状在 4907 绘制，4908 即可让水盖在它们上面");

            // counts: whole ones, and no more than a frame can bear
            Limit(1, 500, Pm.Pulses);
            Limit(1, 60, Pm.BurstFingers);
            Limit(1, 200, Pm.Strands);
            Limit(40, 5000, Pm.PoolLimit);
            Limit(0, 200, Pm.FbStrands);
            Limit(0, 1000, Pm.FbDrops);
            Limit(0, 30, Pm.FbFly);
            Limit(0, 1, Pm.FbBreak, Pm.FbVaried);
            Limit(1, BubbleSet.Most, Pm.BbCount);
            Limit(0, 2000, Pm.BbSteady);
            Limit(0.0002f, 0.5f, Pm.BbSize);
            Limit(0, 60, Pm.BbOver);
            Limit(0, 180, Pm.BbSpread);
            Limit(0.02f, 3600, Pm.BbLife);
            Limit(0, 20000, Pm.RainRate);
            Limit(0, 20, Pm.RainDensity);
            Limit(32, 256, Pm.PudDetail);
            Limit(0, 20, Pm.PudDepth);
            Limit(2001, 5000, Pm.PudQueue);
            Limit(0, 20, Pm.PudSplash);
            Limit(0.2f, 6, Pm.MeshDetail);
            // angles of a cone
            Limit(0, 180, Pm.BurstSpread, Pm.Spread);
            Limit(0, 80, Pm.RainSpread);
            // seconds, though their sliders end at 1
            Limit(0, 60, Pm.BurstTime);
            Limit(0.02f, 60, Pm.FbOut);
            Limit(0, 10, Pm.FbFall);
            Limit(0, 0.95f, Pm.FbMiddle);
            Limit(0.02f, 10, Pm.UvScale);
            Limit(0, 2, Pm.Kind);
        }

        public static float[] Defaults()
        {
            var v = new float[(int)Pm.Count];
            for (int i = 0; i < v.Length; i++) v[i] = All[i].Default;
            return v;
        }
    }
}
