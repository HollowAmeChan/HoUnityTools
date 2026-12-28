using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hollow.HoUnityTools.Choreography
{
    /// <summary>Source and show times are in seconds. Both intervals exclude the end.</summary>
    [Serializable]
    public abstract class HoMotionSection
    {
        // Frame times computed as start + duration and frame / fps may differ by a few ulps.
        internal const double TimeTolerance = 1e-9;

        public double start, from;
        public double to = -1, speed = 1;
        public abstract AnimationClip Clip { get; }
        public double SourceEnd => to == -1 ? Length(Clip) : to;
        public double End => start + (SourceEnd - from) / speed;

        internal static double Length(AnimationClip clip)
        {
            double frames = (double)clip.length * clip.frameRate;
            double rounded = Math.Round(frames);
            return (1 + (Math.Abs(frames - rounded) < .001 ? rounded : frames)) / clip.frameRate;
        }

        internal double TimeAt(double seconds)
        {
            // A hold across a gap uses the last included source sample, never the next shot.
            double limit = Math.Max(from, SourceEnd - 1d / Clip.frameRate);
            return Math.Min(limit, from + Math.Max(0, seconds - start) * speed);
        }

        internal static void Validate<T>(List<T> sections, bool human, string label) where T : HoMotionSection
        {
            if (sections == null || sections.Count == 0)
                throw new InvalidOperationException(label + " 缺少片段。");
            for (int i = 0; i < sections.Count; ++i)
            {
                var s = sections[i];
                var clip = s?.Clip;
                string id = $"{label} 第 {i + 1} 段";
                if (!clip || clip.legacy || clip.humanMotion != human ||
                    !float.IsFinite(clip.frameRate) || clip.frameRate <= 0)
                    throw new InvalidOperationException(id + " 需要和基础动作同类的原生动画。");
                if (!double.IsFinite(s.start) || !double.IsFinite(s.from) || !double.IsFinite(s.speed) ||
                    s.start < 0 || s.from < 0 || s.speed <= 0 || !(s.SourceEnd > s.from) ||
                    s.SourceEnd > Length(clip) + 1e-5 || !double.IsFinite(s.End) ||
                    s.End > int.MaxValue || s.End <= s.start + TimeTolerance)
                    throw new InvalidOperationException(id + " 的入点、截取区间或速度无效。");
                if (i > 0 && (s.start <= sections[i - 1].start + TimeTolerance ||
                              s.End <= sections[i - 1].End + TimeTolerance))
                    throw new InvalidOperationException(id + " 需按起止时间递增排列，嵌套片段请分轨。");
                if (i > 1 && s.start + TimeTolerance < sections[i - 2].End)
                    throw new InvalidOperationException(id + " 在同一轨道与两段同时重叠，请分轨。");
            }
        }
    }

    /// <summary>Full-body sequence. Only this track can replace travel and legs.</summary>
    [Serializable]
    public sealed class HoMotionCut : HoMotionSection
    {
        public HoMotionClip motion;
        public Vector2 offsetXZ;
        public override AnimationClip Clip => motion ? motion.clip : null;
        internal Vector2 Position(double seconds) => motion.PositionAt(seconds) + offsetXZ;
    }

    [Serializable]
    public sealed class HoMotionStrip : HoMotionSection
    {
        public AnimationClip clip;
        public double fadeIn, fadeOut;
        [Range(0, 1)] public float strength = 1;
        public AnimationClip reference;
        public double referenceTime = -1;
        public override AnimationClip Clip => clip;

        /// <summary>Use the original take at the same source time as the edited take.</summary>
        public HoMotionStrip RelativeTo(AnimationClip original)
        {
            reference = original;
            referenceTime = -1;
            return this;
        }

        /// <summary>Use a fixed pose from this take or from another clip.</summary>
        public HoMotionStrip RelativeTo(double seconds, AnimationClip original = null)
        {
            reference = original;
            referenceTime = seconds;
            return this;
        }

        internal float Weight(double seconds)
        {
            double amount = 1;
            if (fadeIn > 0) amount = Math.Min(amount, (seconds - start) / fadeIn);
            if (fadeOut > 0) amount = Math.Min(amount, (End - seconds) / fadeOut);
            return strength * Mathf.SmoothStep(0, 1, (float)amount);
        }

        internal void ValidateReference(bool additive, string label)
        {
            if (!double.IsFinite(fadeIn) || !double.IsFinite(fadeOut) ||
                fadeIn < 0 || fadeOut < 0 || fadeIn + fadeOut > End - start + 1e-8 ||
                !HoMotionLayer.ValidWeight(strength))
                throw new InvalidOperationException(label + " 片段强度或淡入淡出时间无效。");
            if (!additive)
            {
                if (reference || referenceTime != -1)
                    throw new InvalidOperationException(label + " 覆盖层不使用参考姿势。");
                return;
            }
            var basis = reference ? reference : clip;
            if (basis.legacy || basis.humanMotion != clip.humanMotion ||
                !float.IsFinite(basis.frameRate) || basis.frameRate <= 0 ||
                (referenceTime == -1 ? !reference || SourceEnd > Length(basis) + 1e-5 :
                    !double.IsFinite(referenceTime) || referenceTime < 0 || referenceTime >= Length(basis)))
                throw new InvalidOperationException(label + " 叠加层需要足够长的同类原片或有效的参考姿势时间。");
        }
    }

    [Flags]
    public enum HoMotionMask
    {
        None = 0,
        Torso = 1, Head = 2,
        LeftArm = 4, RightArm = 8,
        LeftWrist = 16, RightWrist = 32,
        LeftFingers = 64, RightFingers = 128,
        Arms = LeftArm | RightArm,
        Wrists = LeftWrist | RightWrist,
        Fingers = LeftFingers | RightFingers,
        UpperBody = Torso | Head | Arms | Wrists | Fingers
    }

    public enum HoMotionBlend { Override, Additive }

    [Serializable]
    public sealed class HoMotionLayer
    {
        [Serializable]
        public struct BoneWeight
        {
            public HumanBodyBones bone;
            public string path;
            [Range(0, 1)] public float weight;
        }

        public string name;
        public bool muted;
        [Range(0, 1)] public float strength = 1;
        public HoMotionMask mask;
        public HoMotionBlend blend;
        public List<BoneWeight> weights = new List<BoneWeight>();
        public List<HoMotionStrip> strips = new List<HoMotionStrip>();

        public HoMotionStrip Add(AnimationClip clip, double at, double from = 0, double to = -1,
            double speed = 1, double fadeIn = 0, double fadeOut = 0)
        {
            var strip = new HoMotionStrip { clip = clip, start = at, from = from, to = to,
                speed = speed, fadeIn = fadeIn, fadeOut = fadeOut };
            strips.Add(strip);
            return strip;
        }

        public void SetWeight(HumanBodyBones bone, float weight) =>
            SetWeight(new BoneWeight { bone = bone, weight = weight });

        public void SetWeight(string path, float weight) =>
            SetWeight(new BoneWeight { path = path, bone = HumanBodyBones.LastBone, weight = weight });

        void SetWeight(BoneWeight entry)
        {
            for (int i = 0; i < weights.Count; ++i)
                if (weights[i].bone == entry.bone && string.Equals(weights[i].path ?? "", entry.path ?? "", StringComparison.Ordinal))
                { weights[i] = entry; return; }
            weights.Add(entry);
        }

        internal static bool ValidWeight(float w) => w >= 0 && w <= 1;

        internal void Validate(bool human, string label)
        {
            if (!ValidWeight(strength) || (blend != HoMotionBlend.Override && blend != HoMotionBlend.Additive) ||
                (mask & ~HoMotionMask.UpperBody) != 0 || (!human && mask != HoMotionMask.None) ||
                weights == null || (mask == HoMotionMask.None && weights.Count == 0))
                throw new InvalidOperationException(label + " 混合方式、权重或遮罩无效。Generic 请显式指定骨骼路径。");
            foreach (var item in weights)
            {
                if (!ValidWeight(item.weight) || (human ?
                    !string.IsNullOrEmpty(item.path) || Region(item.bone) == HoMotionMask.None :
                    string.IsNullOrWhiteSpace(item.path) || item.path.StartsWith("/") || item.path.EndsWith("/") ||
                    item.path.Contains("//") || Array.Exists(item.path.Split('/'), s => s == "." || s == "..")))
                    throw new InvalidOperationException(label + " 需要有效的上身骨骼或 Generic 相对路径，权重限 0 到 1。");
            }
            HoMotionSection.Validate(strips, human, label);
            foreach (var s in strips) s.ValidateReference(blend == HoMotionBlend.Additive, label);
        }

        internal static HoMotionMask Region(HumanBodyBones bone)
        {
            if (bone >= HumanBodyBones.LeftThumbProximal && bone <= HumanBodyBones.LeftLittleDistal)
                return HoMotionMask.LeftFingers;
            if (bone >= HumanBodyBones.RightThumbProximal && bone <= HumanBodyBones.RightLittleDistal)
                return HoMotionMask.RightFingers;
            switch (bone)
            {
                case HumanBodyBones.Head:
                case HumanBodyBones.Neck: return HoMotionMask.Head;
                case HumanBodyBones.Spine:
                case HumanBodyBones.Chest:
                case HumanBodyBones.UpperChest: return HoMotionMask.Torso;
                case HumanBodyBones.LeftShoulder:
                case HumanBodyBones.LeftUpperArm:
                case HumanBodyBones.LeftLowerArm: return HoMotionMask.LeftArm;
                case HumanBodyBones.RightShoulder:
                case HumanBodyBones.RightUpperArm:
                case HumanBodyBones.RightLowerArm: return HoMotionMask.RightArm;
                case HumanBodyBones.LeftHand: return HoMotionMask.LeftWrist;
                case HumanBodyBones.RightHand: return HoMotionMask.RightWrist;
                default: return HoMotionMask.None;
            }
        }
    }
}
