using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Hollow.HoUnityTools.Choreography
{
    /// <summary>Manual, absolute clip sampling. The same path is used to record formation coordinates.</summary>
    internal sealed class HoClipSampler : IDisposable
    {
        readonly Animator actor;
        readonly AnimatorCullingMode culling;
        readonly bool rootMotion;
        readonly AnimationClipPlayable[] inputs;
        readonly double[] limits;
        readonly Vector3 origin;
        readonly Quaternion facing;
        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        int previous = -1, outgoing = -1;

        public HoClipSampler(Animator target, params AnimationClip[] clips)
        {
            actor = target;
            culling = actor.cullingMode;
            rootMotion = actor.applyRootMotion;
            origin = actor.transform.localPosition;
            facing = actor.transform.localRotation;
            inputs = new AnimationClipPlayable[clips.Length];
            limits = new double[clips.Length];
            try
            {
                actor.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                actor.applyRootMotion = true;
                graph = PlayableGraph.Create("Ho Motion");
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                if (clips.Length > 1) mixer = AnimationMixerPlayable.Create(graph, clips.Length);
                for (int i = 0; i < clips.Length; ++i)
                {
                    var clip = clips[i];
                    // Keep looping imports on their final pose. Only the group may loop.
                    limits[i] = clip.isLooping && clip.length > 0f
                        ? BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(clip.length) - 1)
                        : clip.length;
                    var input = inputs[i] = AnimationClipPlayable.Create(graph, clip);
                    input.SetApplyFootIK(false);
                    input.SetApplyPlayableIK(false);
                    input.SetSpeed(0);
                    if (clips.Length > 1) mixer.ConnectInput(i, input, 0, 0);
                }
                var output = AnimationPlayableOutput.Create(graph, "Pose", actor);
                if (clips.Length > 1) output.SetSourcePlayable(mixer);
                else output.SetSourcePlayable(inputs[0]);
                graph.Play();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Sample(double seconds, int first = 0, int second = -1, double next = 0, float mix = 0)
        {
            if (inputs.Length > 1)
            {
                // Unity mixes root deltas, including the last time of an inactive input.
                // Evaluate every participating delta from the same origin in one graph pass.
                actor.transform.SetLocalPositionAndRotation(origin, facing);
                inputs[first].SetTime(0);
                if (previous >= 0 && previous != first && previous != second) mixer.SetInputWeight(previous, 0);
                if (outgoing >= 0 && outgoing != first && outgoing != second) mixer.SetInputWeight(outgoing, 0);
                mixer.SetInputWeight(first, 1 - mix);
                if (second >= 0)
                {
                    inputs[second].SetTime(0);
                    inputs[second].SetTime(Math.Max(0, Math.Min(next, limits[second])));
                    mixer.SetInputWeight(second, mix);
                }
                previous = first;
                outgoing = second;
            }
            inputs[first].SetTime(Math.Max(0, Math.Min(seconds, limits[first])));
            graph.Evaluate(0);
        }

        public void Dispose()
        {
            if (graph.IsValid()) graph.Destroy();
            if (!actor) return;
            actor.applyRootMotion = rootMotion;
            actor.cullingMode = culling;
        }
    }
}
