using System;
using System.Collections.Generic;
using Hollow.HoUnityTools.MmdMotion;
using Hollow.HoUnityTools.Playback;
using UnityEngine;

namespace Hollow.HoUnityTools.Choreography
{
    /// <summary>A movable group of dancers. A host may drive it synchronously with an absolute clock.</summary>
    [AddComponentMenu("HoUnityTools/Motion/编舞播放器")]
    [DisallowMultipleComponent, DefaultExecutionOrder(-100)]
    public sealed class HoMotionPlayer : MonoBehaviour
    {
        [Serializable]
        public sealed class Binding
        {
            [InspectorName("演员槽")] public string slot;
            [InspectorName("场景演员")] public Animator actor;
            [InspectorName("独立 VMD 适配")] public HoVmdActor vmd;
            [SerializeField, HideInInspector] internal Transform generated;
        }

        [InspectorName("编舞")] public HoChoreography choreography;
        [InspectorName("选角")] public List<Binding> cast = new List<Binding>();
        [InspectorName("自动播放")] public bool playOnEnable = true;
        [InspectorName("循环")] public bool loop;
        [InspectorName("外部时钟")] public bool externallyDriven;
        readonly Dictionary<string, HoMotionPerformer> performers = new Dictionary<string, HoMotionPerformer>();
        bool firstFrame;
        uint revision;

        public bool Playing { get; private set; }
        public bool IsBound => performers.Count > 0;
        public double Duration { get; private set; }
        public HoPlaybackTime SampledTime { get; private set; }
        public event Action<HoPlaybackTime> Sampled;

        public Binding Find(string slot)
        {
            foreach (var item in cast)
                if (item != null && item.slot == slot) return item;
            return null;
        }

        public Transform Bone(string slot, HumanBodyBones bone)
        {
            var actor = Find(slot)?.actor;
            return actor && actor.isHuman && bone >= 0 && bone < HumanBodyBones.LastBone
                ? actor.GetBoneTransform(bone) : null;
        }

        public void Validate()
        {
            if (!choreography) throw new InvalidOperationException("请选择编舞。");
            choreography.Validate();
            if (cast == null || cast.Count != choreography.parts.Count)
                throw new InvalidOperationException("选角和编舞槽数不一致，请同步演员槽。");

            foreach (var part in choreography.parts)
            {
                var binding = Find(part.slot);
                if (binding == null) throw new InvalidOperationException($"尚未绑定演员槽 {part.slot}。");
                CheckActor(binding, part.motion);
            }
        }

        void CheckActor(Binding binding, HoMotionClip motion)
        {
            HoMotionPerformer.Check(transform, binding, motion);
            var actor = binding.actor.transform;
            foreach (var other in cast)
            {
                if (other == null || other.slot == binding.slot || !other.actor) continue;
                var target = other.actor.transform;
                if (target.IsChildOf(actor) || actor.IsChildOf(target))
                    throw new InvalidOperationException($"演员槽 {binding.slot} 与 {other.slot} 共用或嵌套骨架。");
            }
        }

        void Prepare()
        {
            if (!isActiveAndEnabled) throw new InvalidOperationException("请先启用编舞播放器。");
            if (IsBound) return;
            Validate();
            Duration = 0;
            try
            {
                foreach (var part in choreography.parts)
                {
                    performers.Add(part.slot, new HoMotionPerformer(Find(part.slot), part.motion));
                    Duration = Math.Max(Duration, part.motion.Duration);
                }
            }
            catch
            {
                Stop();
                throw;
            }
        }

        /// <summary>Replace a single cast member. Model visibility and instantiation belong to the caller.</summary>
        public void Bind(string slot, Animator actor, HoVmdActor vmd = null)
        {
            if (!choreography) throw new InvalidOperationException("请选择编舞。");
            choreography.Validate();
            var part = choreography.Find(slot) ?? throw new ArgumentException($"没有演员槽 {slot}。", nameof(slot));
            var binding = Find(slot);
            if (binding != null && binding.actor == actor && binding.vmd == vmd && actor) return;
            var candidate = new Binding { slot = slot, actor = actor, vmd = vmd };
            CheckActor(candidate, part.motion);
            if (!IsBound)
            {
                if (binding == null) cast.Add(candidate);
                else cast[cast.IndexOf(binding)] = candidate;
                return;
            }

            // Do not release the outgoing graph until the incoming pose has been sampled successfully.
            var previous = performers[slot];
            HoMotionPerformer next = null;
            try
            {
                next = new HoMotionPerformer(candidate, part.motion);
                next.Sample(SampledTime.Seconds, true);
            }
            catch
            {
                next?.Dispose();
                throw;
            }
            previous.Dispose();
            performers[slot] = next;
            cast[cast.IndexOf(binding)] = candidate;
        }

        /// <summary>Put this dedicated group's origin at a stage marker, preserving all local part offsets.</summary>
        public void Mount(Transform marker)
        {
            if (marker && (marker.IsChildOf(transform) || !marker.gameObject.scene.IsValid()))
                throw new ArgumentException("舞台原点应为编舞组外的场景节点。", nameof(marker));
            transform.SetParent(marker, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;
        }

        public void Play()
        {
            Prepare();
            if (SampledTime.Seconds >= Duration) Seek(0);
            Playing = true;
        }

        public void Pause() => Playing = false;

        public void Stop()
        {
            Playing = false;
            firstFrame = true;
            foreach (var actor in performers.Values) actor.Dispose();
            performers.Clear();
            SampledTime = new HoPlaybackTime(0, ++revision);
        }

        public void Seek(double seconds) => Evaluate(new HoPlaybackTime(seconds, ++revision));
        public void Evaluate(double seconds) => Evaluate(new HoPlaybackTime(seconds, revision));
        public void SetExternalFrame(long frame, int fpsNumerator, int fpsDenominator = 1) =>
            Evaluate(HoPlaybackTime.ToSeconds(frame, fpsNumerator, fpsDenominator));

        public void Evaluate(HoPlaybackTime time)
        {
            Prepare();
            bool reset = time.Revision != SampledTime.Revision || time.Seconds < SampledTime.Seconds;
            try
            {
                foreach (var actor in performers.Values) actor.Sample(time.Seconds, reset);
            }
            catch
            {
                Stop();
                throw;
            }
            revision = time.Revision;
            SampledTime = time;
            firstFrame = false;
            Sampled?.Invoke(time);
        }

        void OnEnable()
        {
            firstFrame = true;
            Playing = playOnEnable && !externallyDriven;
        }

        void LateUpdate()
        {
            if (externallyDriven || !Playing) return;
            try
            {
                Prepare();
                double seconds = SampledTime.Seconds + (firstFrame ? 0 : Time.deltaTime);
                if (seconds >= Duration)
                {
                    if (loop) { Seek(seconds % Duration); return; }
                    seconds = Duration;
                    Playing = false;
                }
                Evaluate(seconds);
            }
            catch (Exception e)
            {
                Stop();
                Debug.LogException(e, this);
            }
        }

        void OnDisable() => Stop();
    }
}
