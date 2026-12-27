using System;
using HoUrpExtension.CharacterSpecialization;
using HoUrpExtension.PostProcessing;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hollow.HoUnityTools.Playback
{
    // Every binding belongs to this output, never to a scene-global clock. Keep a failed target
    // cached until it changes or the caller explicitly retries, so a bad cue cannot flood the console.
    internal sealed class HoPlaybackBindings : IDisposable
    {
        private struct Lighting
        {
            public HoCharacterLighting Actor;
            public TextAsset File;
            public HoCharacterLightingPlayback Playback;
        }

        private HoPostVolume source;
        private TextAsset file;
        private HoPostPlayback post;
        private Lighting[] lights = Array.Empty<Lighting>();
        internal bool HasPost => post != null && post.IsBound;
        internal int LightingCount { get; private set; }

        private static HoPostVolume Resolve(Volume volume)
        {
            if (!volume || !volume.isActiveAndEnabled) return null;
            var profile = volume.HasInstantiatedProfile() ? volume.profile : volume.sharedProfile;
            return profile && profile.TryGet<HoPostVolume>(out var result) ? result : null;
        }

        internal void Sample(HoCameraPlayback owner, Camera camera, double seconds)
        {
            var next = owner.postTimeline ? Resolve(owner.volume) : null;
            var timeline = owner.postTimeline ? owner.postTimeline : null;
            if (!ReferenceEquals(next, source) || !ReferenceEquals(file, timeline))
            {
                post?.Dispose();
                post = null;
                source = next;
                file = timeline;
                if (source && file)
                {
                    try { post = HoPostTimeline.Parse(file.text).Compile(source).Bind(camera); }
                    catch (Exception ex) { Debug.LogError($"后处理时间表 {file.name} 绑定失败。{ex.Message}", owner); }
                }
            }
            if (HasPost) post.Sample(seconds);

            var entries = owner.actorTracks;
            int count = entries?.Length ?? 0;
            // Release all changed entries first. Reordering A/B must not make B look already owned.
            if (lights.Length != count)
            {
                ReleaseActors();
                lights = count == 0 ? Array.Empty<Lighting>() : new Lighting[count];
            }
            bool changed = false;
            for (int i = 0; i < count; ++i)
            {
                ref var slot = ref lights[i];
                var actor = entries[i].actor ? entries[i].actor : null;
                var cue = entries[i].timeline ? entries[i].timeline : null;
                if (ReferenceEquals(actor, slot.Actor) && ReferenceEquals(cue, slot.File)) continue;
                slot.Playback?.Dispose();
                slot = new Lighting { Actor = actor, File = cue };
                changed = true;
            }

            LightingCount = 0;
            for (int i = 0; i < count; ++i)
            {
                ref var slot = ref lights[i];
                if (!slot.Actor || !slot.File) continue;
                if (changed && slot.Playback == null)
                {
                    try
                    {
                        slot.Playback = HoCharacterLightingPlayback.Bind(camera, slot.Actor,
                            HoPostTimeline.Parse(slot.File.text));
                    }
                    catch (Exception ex)
                    {
                        Debug.LogError($"角色 {slot.Actor.name} 的时间表 {slot.File.name} 绑定失败。{ex.Message}", owner);
                    }
                }
                if (slot.Playback == null || !slot.Playback.IsBound) continue;
                slot.Playback.Sample(seconds);
                ++LightingCount;
            }
        }

        private void ReleaseActors()
        {
            foreach (var slot in lights) slot.Playback?.Dispose();
            lights = Array.Empty<Lighting>();
            LightingCount = 0;
        }

        public void Dispose() => Release();

        internal void Release()
        {
            post?.Dispose();
            post = null;
            source = null;
            file = null;
            ReleaseActors();
        }
    }
}
