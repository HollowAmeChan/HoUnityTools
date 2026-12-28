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
        readonly double length;
        PlayableGraph graph;
        AnimationClipPlayable playable;

        public HoClipSampler(Animator target, AnimationClip clip)
        {
            actor = target;
            culling = actor.cullingMode;
            rootMotion = actor.applyRootMotion;
            // Looping clips wrap exactly at length. Only the group may loop, so hold the
            // last representable sample before that boundary without editing the source asset.
            length = clip.isLooping && clip.length > 0f
                ? BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(clip.length) - 1)
                : clip.length;
            try
            {
                actor.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                actor.applyRootMotion = true;
                graph = PlayableGraph.Create("Ho Motion");
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                playable = AnimationClipPlayable.Create(graph, clip);
                playable.SetApplyFootIK(false);
                playable.SetApplyPlayableIK(false);
                playable.SetSpeed(0);
                AnimationPlayableOutput.Create(graph, "Pose", actor).SetSourcePlayable(playable);
                graph.Play();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Sample(double seconds)
        {
            playable.SetTime(Math.Max(0, Math.Min(seconds, length)));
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
