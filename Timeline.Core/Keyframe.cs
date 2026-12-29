using UnityEngine;

namespace Timeline
{
    public class Keyframe
    {
        public object value;
        public readonly Interpolable parent;
        public AnimationCurve curve;
        // 烘焙标记: 由循环组「烘焙」生成的帧, bakedTag 记录来源组别名 (g{id})
        public bool baked;
        public string bakedTag;

        public Keyframe(object value, Interpolable parent, AnimationCurve curve)
        {
            this.value = value;
            this.parent = parent;
            this.curve = curve;
        }

        public Keyframe(Keyframe other)
        {
            value = other.value;
            parent = other.parent;
            curve = new AnimationCurve(other.curve.keys);
            baked = other.baked;
            bakedTag = other.bakedTag;
        }
    }
}
