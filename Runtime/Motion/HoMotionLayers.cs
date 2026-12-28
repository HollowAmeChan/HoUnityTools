using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Hollow.HoUnityTools.Choreography
{
    /// <summary>Read poses on the same Avatar as the actor. Only selected local rotations can reach the stage.</summary>
    internal sealed class HoMotionLayers : IDisposable
    {
        sealed class Layer
        {
            readonly HoMotionLayer settings;
            readonly HoMotionSchedule schedule;
            readonly Transform[] targets, sources;
            readonly float[] weights;
            readonly Quaternion[] first, second;
            readonly int[] clips, references;

            public Layer(HoMotionLayer layer, Dictionary<Transform, float> bones,
                Dictionary<Transform, Transform> copies, List<AnimationClip> inputs)
            {
                settings = layer;
                schedule = new HoMotionSchedule(layer.strips);
                targets = new Transform[bones.Count];
                sources = new Transform[bones.Count];
                weights = new float[bones.Count];
                first = new Quaternion[bones.Count];
                second = new Quaternion[bones.Count];
                int index = 0;
                foreach (var bone in bones)
                {
                    targets[index] = bone.Key;
                    sources[index] = copies[bone.Key];
                    weights[index++] = bone.Value;
                }
                clips = new int[layer.strips.Count];
                references = new int[clips.Length];
                for (int i = 0; i < clips.Length; ++i)
                {
                    var s = layer.strips[i];
                    clips[i] = Port(inputs, s.clip);
                    references[i] = s.reference ? Port(inputs, s.reference) : clips[i];
                }
            }

            static int Port(List<AnimationClip> inputs, AnimationClip clip)
            {
                int port = inputs.IndexOf(clip);
                if (port >= 0) return port;
                inputs.Add(clip);
                return inputs.Count - 1;
            }

            void Read(HoClipSampler sampler, int index, double time, Quaternion[] result)
            {
                bool additive = settings.blend == HoMotionBlend.Additive;
                if (additive)
                {
                    double fixedTime = settings.strips[index].referenceTime;
                    sampler.Sample(fixedTime < 0 ? time : fixedTime, references[index]);
                    for (int i = 0; i < sources.Length; ++i) result[i] = sources[i].localRotation;
                }
                sampler.Sample(time, clips[index]);
                for (int i = 0; i < sources.Length; ++i)
                {
                    Quaternion pose = sources[i].localRotation;
                    result[i] = additive ? Quaternion.Inverse(result[i]) * pose : pose;
                }
            }

            public void Apply(HoClipSampler sampler, double seconds)
            {
                if (settings.muted || settings.strength <= 0) return;
                var mix = schedule.At(seconds, false);
                if (mix.First < 0) return;
                float a = (1 - mix.Blend) * settings.strips[mix.First].Weight(seconds);
                float b = mix.Second < 0 ? 0 : mix.Blend * settings.strips[mix.Second].Weight(seconds);
                float sum = a + b;
                if (sum <= 0) return;
                if (a > 0) Read(sampler, mix.First, mix.Time, first);
                if (b > 0) Read(sampler, mix.Second, mix.Next, second);
                for (int i = 0; i < targets.Length; ++i)
                {
                    float w = weights[i] * sum * settings.strength;
                    if (w <= 0) continue;
                    var pose = b <= 0 ? first[i] : a <= 0 ? second[i] : Quaternion.Slerp(first[i], second[i], b / sum);
                    var original = targets[i].localRotation;
                    if (settings.blend == HoMotionBlend.Additive) pose = original * pose;
                    targets[i].localRotation = Quaternion.Slerp(original, pose, w);
                }
            }
        }

        readonly GameObject rig;
        readonly HoClipSampler sampler;
        readonly List<Layer> layers = new List<Layer>();
        readonly Dictionary<Transform, Quaternion> unanimated;

        internal static Dictionary<Transform, float> Resolve(Animator actor, HoMotionLayer layer, bool human)
        {
            var bones = new Dictionary<Transform, float>();
            if (human)
            {
                for (int i = 0; i < (int)HumanBodyBones.LastBone; ++i)
                {
                    var id = (HumanBodyBones)i;
                    if ((HoMotionLayer.Region(id) & layer.mask) == 0) continue;
                    var bone = actor.GetBoneTransform(id);
                    if (bone) bones[bone] = 1;
                }
            }
            foreach (var entry in layer.weights)
            {
                Transform bone = human ? actor.GetBoneTransform(entry.bone) : actor.transform.Find(entry.path);
                if (!bone || bone == actor.transform)
                {
                    if (entry.weight == 0) continue;
                    throw new InvalidOperationException($"{layer.name} 找不到骨骼 {(human ? entry.bone.ToString() : entry.path)}。");
                }
                bones[bone] = entry.weight;
            }
            if (bones.Count == 0) throw new InvalidOperationException($"{layer.name} 的遮罩在 {actor.name} 上没有匹配骨骼。");
            return bones;
        }

        // Keep one transform-only rig per layered actor. Never instantiate costumes, physics or scripts.
        static Transform CopyBranch(Transform source, Dictionary<Transform, Transform> copies)
        {
            if (copies.TryGetValue(source, out var result)) return result;
            var parent = CopyBranch(source.parent, copies);
            var node = new GameObject(source.name) { hideFlags = HideFlags.HideAndDontSave };
            node.transform.SetParent(parent, false);
            node.transform.localPosition = source.localPosition;
            node.transform.localRotation = source.localRotation;
            node.transform.localScale = source.localScale;
            copies.Add(source, node.transform);
            return node.transform;
        }

        public HoMotionLayers(Animator actor, HoChoreography.Part part)
        {
            bool human = part.BaseMotion.clip.humanMotion;
            rig = new GameObject("Ho Motion Pose") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                if (actor.gameObject.scene != rig.scene)
                    SceneManager.MoveGameObjectToScene(rig, actor.gameObject.scene);
                var copies = new Dictionary<Transform, Transform> { [actor.transform] = rig.transform };
                if (human)
                    for (int i = 0; i < (int)HumanBodyBones.LastBone; ++i)
                    {
                        var bone = actor.GetBoneTransform((HumanBodyBones)i);
                        if (bone) CopyBranch(bone, copies);
                    }
                var inputs = new List<AnimationClip>();
                if (!human) unanimated = new Dictionary<Transform, Quaternion>();
                foreach (var layer in part.layers)
                {
                    var bones = Resolve(actor, layer, human);
                    foreach (var target in bones.Keys)
                    {
                        CopyBranch(target, copies);
                        if (!human) unanimated[target] = target.localRotation;
                    }
                    layers.Add(new Layer(layer, bones, copies, inputs));
                }
                var reader = rig.AddComponent<Animator>();
                if (human) reader.avatar = actor.avatar;
                reader.fireEvents = false;
                sampler = new HoClipSampler(reader, inputs.ToArray());
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // A Generic base clip can omit an entire joint. Start it at the bound pose instead
        // of feeding the last frame's overlay back into this frame's additive rotation.
        internal void BeforeBase()
        {
            if (unanimated == null) return;
            foreach (var joint in unanimated) joint.Key.localRotation = joint.Value;
        }

        internal void Sample(double seconds)
        {
            foreach (var layer in layers) layer.Apply(sampler, seconds);
        }

        public void Dispose()
        {
            sampler?.Dispose();
            if (!rig) return;
            rig.SetActive(false);
            if (Application.isPlaying) UnityEngine.Object.Destroy(rig);
            else UnityEngine.Object.DestroyImmediate(rig);
        }
    }
}
