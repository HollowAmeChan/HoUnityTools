using System;
using Hollow.HoUnityTools.MmdMotion;
using UnityEngine;

namespace Hollow.HoUnityTools.Choreography
{
    /// <summary>One reusable take. Horizontal travel is expressed in metres in the source formation.</summary>
    [CreateAssetMenu(menuName = "HoUnityTools/Motion/动作素材", fileName = "Motion")]
    public sealed class HoMotionClip : ScriptableObject
    {
        [InspectorName("动画片段")] public AnimationClip clip;
        [InspectorName("动作 VMD")] public HoVmdAnimation vmd;
        [InspectorName("表情 VMD")] public HoVmdAnimation expression;
        [InspectorName("配套参考 PMX")] public UnityEngine.Object referencePmx;
        [Min(1), InspectorName("VMD 帧率")] public float vmdFrameRate = 30;

        [SerializeField, HideInInspector] private AnimationClip pathSource;
        [SerializeField, HideInInspector] private Vector2[] path = Array.Empty<Vector2>();
        [SerializeField, HideInInspector] private float pathRate;

        public bool HasPath => clip && pathSource == clip && path != null && path.Length != 0 && pathRate > 0;
        public int PathCount => HasPath ? path.Length : 0;
        public float FrameRate => clip ? clip.frameRate : vmdFrameRate;

        // Called when binding. Reading the last VMD key scans a potentially large file.
        public double Duration
        {
            get
            {
                if (clip) return clip.length + 1d / clip.frameRate;
                if (!vmd) return 0;
                uint last = Math.Max(vmd.LastBoneFrame, vmd.LastShowIkFrame);
                if (expression) last = Math.Max(last, Math.Max(expression.LastBoneFrame, expression.LastMorphFrame));
                return (last + 1d) / vmdFrameRate;
            }
        }

        public void Validate()
        {
            if ((clip != null) == (vmd != null))
                throw new InvalidOperationException($"{name} 请选择一个动画片段或一份 VMD 动作。");
            if (!float.IsFinite(FrameRate) || FrameRate <= 0 || (vmd && FrameRate < 1))
                throw new InvalidOperationException($"{name} 的帧率无效。");
            if (vmd && !referencePmx)
                throw new InvalidOperationException($"{name} 缺少配套参考 PMX。");
            if (clip && (clip.legacy || expression || referencePmx))
                throw new InvalidOperationException($"{name} 请使用非 Legacy 动画，清空 VMD 专用设置。");
            if (clip && path != null && path.Length != 0 && !HasPath)
                throw new InvalidOperationException($"{name} 动画已更换，请重新采集走位或清除旧走位。");
        }

        /// <summary>Positions are X,Z in the common source space, including the initial offset.</summary>
        public void SetPath(Vector2[] samples, float fps)
        {
            if (!clip || !clip.humanMotion)
                throw new InvalidOperationException("需要 Humanoid 动画来定位髋部。");
            if (!float.IsFinite(fps) || fps <= 0) throw new ArgumentOutOfRangeException(nameof(fps));
            if (samples == null || samples.Length == 0 || samples.Length - 1 < clip.length * fps - .01f)
                throw new ArgumentException("走位采样应包含首帧并覆盖整个动画。", nameof(samples));
            foreach (var point in samples)
                if (!float.IsFinite(point.x) || !float.IsFinite(point.y))
                    throw new ArgumentException("走位包含无效坐标。", nameof(samples));
            pathSource = clip;
            pathRate = fps;
            path = (Vector2[])samples.Clone();
        }

        public void ClearPath()
        {
            pathSource = null;
            pathRate = 0;
            path = Array.Empty<Vector2>();
        }

        public Vector2 PositionAt(double seconds)
        {
            if (!HasPath) throw new InvalidOperationException("尚未采集走位。");
            if (!double.IsFinite(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
            double frame = Math.Min(path.Length - 1, Math.Max(0, seconds * pathRate));
            int lo = (int)frame;
            return Vector2.LerpUnclamped(path[lo], path[Math.Min(lo + 1, path.Length - 1)], (float)(frame - lo));
        }
    }
}
