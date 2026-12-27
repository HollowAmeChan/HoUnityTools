using System.Collections.Generic;
using UnityEngine;

namespace Hollow.HoUnityTools.MmdMotion
{
    /// <summary>One performer. The sequence drives all performers before applying the shot.</summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("HoUnityTools/MMD/VMD Actor")]
    public class HoVmdActor : MonoBehaviour
    {
        [SerializeField, InspectorName("角色（主 Humanoid）")] private Animator targetAnimator;
        [SerializeField, InspectorName("参考 PMX（尺寸与静止姿态）")] private Object referenceRigAsset;
        [SerializeField, InspectorName("动作 VMD")] private HoVmdAnimation motionClip;
        [SerializeField, InspectorName("表情 VMD")] private HoVmdAnimation expressionClip;
        [SerializeField, InspectorName("动作播放器")] private HoVmdMotionPlayer body;
        [SerializeField, InspectorName("表情播放器")] private HoVmdMotionPlayer face;
        [SerializeField, InspectorName("角色适配")] private HoVmdHumanoidRetargeter retargeter;
        [SerializeField, Min(1), InspectorName("VMD 帧率")] private float frameRate = 30;
        [SerializeField, Min(0), InspectorName("首帧姿态过渡（秒）")]
        [Tooltip("从开始播放时的角色骨骼姿态平滑进入动作首帧，让衣物物理逐步适应。过渡不占用动作和 BGM 时间；0 保留原行为。")]
        private float initialPoseTransitionSeconds;
        [SerializeField, Min(0), InspectorName("预热（秒）")] private float preroll = 1;
        private float lastSampleTime = -1;
        private struct PreparationBone
        {
            public Transform target;
            public Vector3 localPosition;
            public Quaternion localRotation;
        }
        private readonly List<PreparationBone> preparationPose = new List<PreparationBone>();
        private bool preparationPoseCaptured;

        internal HoVmdSequencePlayer Owner { get; set; }
        public Animator TargetAnimator { get => targetAnimator; set => targetAnimator = value; }
        public Object ReferenceRigAsset { get => referenceRigAsset; set => referenceRigAsset = value; }
        public HoVmdAnimation MotionClip { get => motionClip; set => motionClip = value; }
        public HoVmdAnimation ExpressionClip { get => expressionClip; set => expressionClip = value; }
        public HoVmdMotionPlayer Body { get => body; set => body = value; }
        public HoVmdMotionPlayer Face { get => face; set => face = value; }
        public HoVmdHumanoidRetargeter Retargeter { get => retargeter; set => retargeter = value; }
        public float FrameRate { get => frameRate; set => frameRate = Mathf.Max(1, value); }
        public float Preroll { get => preroll; set => preroll = Mathf.Max(0, value); }
        public float InitialPoseTransitionSeconds
        {
            get => initialPoseTransitionSeconds;
            set => initialPoseTransitionSeconds = Mathf.Max(0, value);
        }
        internal float LeadIn => InitialPoseTransitionSeconds + Preroll;

        internal float MotionDuration
        {
            get
            {
                if ((!body || !body.Animation) && (!face || !face.Animation)) return 0;
                return (System.Math.Max(body ? body.EndFrame : 0, face ? face.EndFrame : 0) + 1f) / frameRate;
            }
        }

        public virtual void ApplySources()
        {
            if (body != null) body.Animation = motionClip;
            if (face != null) face.Animation = expressionClip;
            ResetActor();
        }

        internal void HoldPlayers()
        {
            if (body != null) body.Playing = false;
            if (face != null) face.Playing = false;
        }

        internal void ResetActor()
        {
            ResetPreparationPose();
            if (lastSampleTime >= 0) ResetIk();
            lastSampleTime = -1;
        }

        private void ResetIk()
        {
            if (body != null) body.ResetIkHistory();
            if (retargeter != null)
                foreach (var foot in retargeter.Feet)
                    if (foot.targetIk != null) foot.targetIk.ResetTemporalState();
        }

        internal void SampleActor(double time, bool solveIk)
        {
            HoldPlayers();
            float seconds = time > 0 ? (float)time : 0;
            if (lastSampleTime >= 0 && (seconds < lastSampleTime || Mathf.Abs(seconds - lastSampleTime) > .1f))
                ResetIk();
            lastSampleTime = seconds;
            if (time < 0 && initialPoseTransitionSeconds > 0 && !preparationPoseCaptured)
                CapturePreparationPose();
            float frame = time > 0 ? (float)(time * frameRate) : 0;
            if (body != null)
            {
                body.ApplyAtFrame(frame);
                if (solveIk) body.SolveIkNow();
            }
            if (face != null) face.ApplyAtFrame(frame);
            if (retargeter != null) retargeter.ApplyPose();
            if (time >= 0 || InitialPoseTransitionSeconds <= 0) return;
            float elapsedSeconds = LeadIn + (float)time;
            float progress = Mathf.Clamp01(elapsedSeconds / InitialPoseTransitionSeconds);
            if (progress >= 1) return;
            float weight = progress * progress * (3 - 2 * progress);
            // Blend the solved target pose in local space. Blending IK controls
            // alone would still teleport the Humanoid, or trigger another solve.
            foreach (PreparationBone pose in preparationPose)
            {
                if (pose.target == null) continue;
                pose.target.localPosition = Vector3.Lerp(pose.localPosition, pose.target.localPosition, weight);
                pose.target.localRotation = Quaternion.Slerp(pose.localRotation, pose.target.localRotation, weight);
            }
        }

        private void CapturePreparationPose()
        {
            preparationPose.Clear();
            var seen = new HashSet<Transform>();
            if (retargeter != null)
            {
                foreach (var bone in retargeter.Bones) Add(bone.target);
                Add(retargeter.TargetHips);
            }
            else if (targetAnimator != null && targetAnimator.isHuman)
            {
                for (int i = 0; i < (int)HumanBodyBones.LastBone; ++i)
                    Add(targetAnimator.GetBoneTransform((HumanBodyBones)i));
            }
            preparationPoseCaptured = true;

            void Add(Transform target)
            {
                if (target == null || !seen.Add(target)) return;
                preparationPose.Add(new PreparationBone
                {
                    target = target, localPosition = target.localPosition, localRotation = target.localRotation
                });
            }
        }

        private void ResetPreparationPose()
        {
            preparationPose.Clear();
            preparationPoseCaptured = false;
        }

    }
}
