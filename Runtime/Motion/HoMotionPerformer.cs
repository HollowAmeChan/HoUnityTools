using System;
using System.Collections.Generic;
using Hollow.HoUnityTools.MmdMotion;
using UnityEngine;

namespace Hollow.HoUnityTools.Choreography
{
    /// <summary>Lifetime of one binding. Changing one part never rebuilds another actor's graph.</summary>
    internal sealed class HoMotionPerformer : IDisposable
    {
        static readonly HashSet<Animator> Claimed = new HashSet<Animator>();
        internal readonly Animator Actor;
        internal readonly HoMotionClip Motion;
        readonly HoClipSampler sampler;
        readonly HoMotionSchedule schedule;
        readonly List<HoMotionCut> cuts;
        readonly HoMotionLayers layers;
        readonly HoVmdActor vmd;
        readonly Transform hips;
        readonly Pose[] rest, referencePose;
        readonly HoVmdAnimation previousBody, previousFace;
        readonly float previousFrameRate;
        readonly Face[] faces;
        readonly bool wasEnabled;

        readonly struct Pose
        {
            readonly Transform bone;
            readonly Vector3 position, scale;
            readonly Quaternion rotation;
            public Pose(Transform t)
            {
                bone = t;
                position = t.localPosition;
                rotation = t.localRotation;
                scale = t.localScale;
            }

            public void Restore()
            {
                if (!bone) return;
                bone.localPosition = position;
                bone.localRotation = rotation;
                bone.localScale = scale;
            }
        }

        readonly struct Face
        {
            readonly SkinnedMeshRenderer skin;
            readonly Mesh mesh;
            readonly float[] values;

            public Face(SkinnedMeshRenderer renderer)
            {
                skin = renderer;
                mesh = skin.sharedMesh;
                values = new float[mesh ? mesh.blendShapeCount : 0];
                for (int i = 0; i < values.Length; ++i) values[i] = skin.GetBlendShapeWeight(i);
            }

            public void Restore()
            {
                if (!skin || !mesh || skin.sharedMesh != mesh) return;
                for (int i = 0; i < values.Length; ++i) skin.SetBlendShapeWeight(i, values[i]);
            }
        }

        internal static void Check(Transform group, HoMotionPlayer.Binding binding, HoChoreography.Part part)
        {
            var motion = part.BaseMotion;
            var actor = binding.actor;
            if (!actor || actor.transform == group || !actor.transform.IsChildOf(group))
                throw new InvalidOperationException($"{binding.slot} 需要编舞组下的独立 Animator。");
            if (!actor.gameObject.activeInHierarchy)
                throw new InvalidOperationException($"{binding.slot} 的角色尚未启用。");
            if ((motion.vmd || motion.clip.humanMotion) && (!actor.avatar || !actor.avatar.isValid || !actor.isHuman))
                throw new InvalidOperationException($"{binding.slot} 需要有效的 Humanoid Avatar。");
            if (motion.clip)
            {
                if (binding.vmd)
                    throw new InvalidOperationException($"{binding.slot} 切换到原生片段后需解除 VMD 适配。");
                if (motion.HasPath && !actor.GetBoneTransform(HumanBodyBones.Hips))
                    throw new InvalidOperationException($"{binding.slot} 缺少可访问的髋骨，请保留骨架层级。");
                foreach (var layer in part.layers)
                    HoMotionLayers.Resolve(actor, layer, motion.clip.humanMotion);
                return;
            }
            var v = binding.vmd;
            if (!v || v is HoVmdSequencePlayer || v.Owner || !v.transform.IsChildOf(group) ||
                v.TargetAnimator != actor || !v.Body || !v.Retargeter ||
                v.Retargeter.TargetSpace != actor.transform || !v.Retargeter.SourceSpace || !v.Retargeter.SourceHips ||
                !v.Retargeter.TargetHips || v.ReferenceRigAsset != motion.referencePmx || (motion.expression && !v.Face))
                throw new InvalidOperationException($"{binding.slot} 需要为此演员和参考 PMX 生成独立 VMD 适配。");
        }

        internal HoMotionPerformer(HoMotionPlayer.Binding binding, HoChoreography.Part part)
        {
            var motion = part.BaseMotion;
            Actor = binding.actor;
            Motion = motion;
            vmd = binding.vmd;
            if (Actor.isHuman) hips = Actor.GetBoneTransform(HumanBodyBones.Hips);
            wasEnabled = Actor.enabled;
            rest = Array.ConvertAll(Actor.GetComponentsInChildren<Transform>(true), t => new Pose(t));
            faces = Array.ConvertAll(Actor.GetComponentsInChildren<SkinnedMeshRenderer>(true), s => new Face(s));
            if (!Claimed.Add(Actor)) throw new InvalidOperationException($"{binding.slot} 的骨架已由另一组编舞驱动。");
            try
            {
                if (vmd)
                {
                    // The VMD solver writes bones itself. Do not let a controller write them again.
                    previousBody = vmd.MotionClip;
                    previousFace = vmd.ExpressionClip;
                    previousFrameRate = vmd.FrameRate;
                    referencePose = Array.ConvertAll(vmd.Retargeter.SourceSpace.GetComponentsInChildren<Transform>(true),
                        t => new Pose(t));
                    Actor.enabled = false;
                    vmd.HoldPlayers();
                    vmd.MotionClip = motion.vmd;
                    vmd.ExpressionClip = motion.expression;
                    vmd.FrameRate = motion.vmdFrameRate;
                    vmd.ApplySources();
                }
                else
                {
                    Actor.enabled = true;
                    if (part.sequence.Count == 0) sampler = new HoClipSampler(Actor, motion.clip);
                    else
                    {
                        cuts = part.sequence;
                        schedule = new HoMotionSchedule(cuts);
                        var inputs = new AnimationClip[cuts.Count];
                        for (int i = 0; i < inputs.Length; ++i) inputs[i] = cuts[i].Clip;
                        sampler = new HoClipSampler(Actor, inputs);
                    }
                    if (part.layers.Count != 0) layers = new HoMotionLayers(Actor, part);
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Sample(double seconds, bool reset)
        {
            if (!Actor || !Actor.gameObject.activeInHierarchy)
                throw new InvalidOperationException("编舞中的角色已移除或停用，请重新选角。");
            Vector2 position;
            if (sampler != null)
            {
                var m = schedule != null ? schedule.At(seconds, true) : new HoMotionSchedule.Mix(0, seconds);
                layers?.BeforeBase();
                sampler.Sample(m.Time, m.First, m.Second, m.Next, m.Blend);
                layers?.Sample(seconds);
                if (!Motion.HasPath) return;
                position = cuts == null ? Motion.PositionAt(m.Time) : cuts[m.First].Position(m.Time);
                if (m.Second >= 0) position = Vector2.Lerp(position, cuts[m.Second].Position(m.Next), m.Blend);
            }
            else
            {
                if (reset) vmd.ResetActor();
                // In edit mode HoVmdMotionPlayer.ApplyAtFrame already solves reference IK.
                vmd.SampleActor(seconds, Application.isPlaying);
                var rig = vmd.Retargeter;
                var point = rig.SourceSpace.InverseTransformPoint(rig.SourceHips.position);
                position = new Vector2(point.x, point.z);
            }

            // Preserve the solved leg lengths, vertical motion and joint rotations.
            // The actor's parent carries its formation offset and the common stage transform.
            Transform space = Actor.transform.parent;
            var local = space.InverseTransformPoint(hips.position);
            hips.position = space.TransformPoint(new Vector3(position.x, local.y, position.y));
        }

        public void Dispose()
        {
            if (!Claimed.Remove(Actor)) return;
            layers?.Dispose();
            sampler?.Dispose();
            if (vmd && referencePose != null)
            {
                foreach (var bone in referencePose) bone.Restore();
                vmd.MotionClip = previousBody;
                vmd.ExpressionClip = previousFace;
                vmd.FrameRate = previousFrameRate;
                vmd.ApplySources();
            }
            if (Actor) Actor.enabled = wasEnabled;
            foreach (var bone in rest) bone.Restore();
            foreach (var face in faces) face.Restore();
        }
    }
}
