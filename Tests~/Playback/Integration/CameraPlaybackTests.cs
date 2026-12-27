using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Hollow.HoUnityTools.MmdMotion;
using Hollow.HoUnityTools.Playback;
using HoUrpExtension.CameraOutput;
using HoUrpExtension.CharacterSpecialization;
using HoUrpExtension.PostProcessing;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using ImportedCamera = Hollow.HoUnityTools.HoCamera.HoCamera;

namespace Hollow.HoUnityTools.Tests
{
    public sealed class CameraPlaybackTests
    {
        private readonly List<Object> objects = new List<Object>();
        private T Keep<T>(T item) where T : Object { objects.Add(item); return item; }
        private GameObject Node() => Keep(new GameObject("Camera playback test"));
        private Camera Camera()
        {
            var camera = Node().AddComponent<Camera>();
            camera.enabled = false;
            return camera;
        }

        [TearDown] public void Clean()
        {
            foreach (var obj in objects) if (obj) Object.DestroyImmediate(obj);
            objects.Clear();
        }

        TextAsset Track(string id, string effect) => Keep(new TextAsset(JsonUtility.ToJson(new HoPostTimeline
        {
            tracks = new[] { new HoPostTimeline.Track
            {
                id = "cue", layerId = id, effect = effect, field = "intensity",
                clips = new[] { new HoPostTimeline.Clip { id = "one", start = 0, end = 90, value = new[] { .75f } } }
            } }
        })));

        HoPostVolume Profile(HoCameraPlayback sync)
        {
            var volume = Node().AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = Keep(ScriptableObject.CreateInstance<VolumeProfile>());
            var post = Keep(volume.sharedProfile.Add<HoPostVolume>());
            post.Enable.Override(true);
            var layer = HoPostLayer.Create(HoPostEffect.Glow);
            post.layers.value.Add(layer);
            sync.volume = volume;
            sync.postTimeline = Track(layer.Id, "Glow");
            return post;
        }

        [Test] public void OnlyTheBoundCameraResetsAndCrossingsAreCoalesced()
        {
            var camera = Camera();
            var other = Camera();
            var sync = camera.gameObject.AddComponent<HoCameraPlayback>();
            sync.manual = true;
            sync.cutFrames = new[] { 30, 32, 75 };
            sync.Submit(new HoPlaybackTime(-1));
            uint start = HoCameraHistory.Version(camera);
            sync.Submit(new HoPlaybackTime(0));
            sync.Submit(new HoPlaybackTime(.98));
            Assert.AreEqual(start, HoCameraHistory.Version(camera));
            sync.Submit(new HoPlaybackTime(1.1));
            sync.Submit(new HoPlaybackTime(1.1));
            sync.Submit(new HoPlaybackTime(3), HoShotTransition.Continuous);
            Assert.AreEqual(start + 1, HoCameraHistory.Version(camera));
            sync.Submit(new HoPlaybackTime(3.01), HoShotTransition.Cut);
            sync.Submit(new HoPlaybackTime(.5));
            Assert.AreEqual(start + 3, HoCameraHistory.Version(camera));
            Assert.AreEqual(0, HoCameraHistory.Version(other));
        }

        [Test] public void TwoActorsReorderAndReleaseWithoutMutatingProfile()
        {
            var camera = Camera();
            var sync = camera.gameObject.AddComponent<HoCameraPlayback>();
            sync.manual = true;
            var post = Profile(sync);
            var original = JsonUtility.ToJson(post);
            var a = Node().AddComponent<HoCharacterLighting>();
            var b = Node().AddComponent<HoCharacterLighting>();
            var track = Track(HoCharacterLighting.KeyId, "CharacterLight");
            sync.actorTracks = new[] {
                new HoCameraPlayback.ActorTrack { actor = a, timeline = track },
                new HoCameraPlayback.ActorTrack { actor = b, timeline = track }
            };
            sync.Submit(new HoPlaybackTime(0));
            Assert.IsTrue(sync.HasPostBinding);
            Assert.AreEqual(2, sync.LightingBindings);
            Array.Reverse(sync.actorTracks);
            sync.Submit(new HoPlaybackTime(1));
            Assert.AreEqual(2, sync.LightingBindings);
            Assert.AreEqual(original, JsonUtility.ToJson(post));
            using var other = HoPostTimeline.Parse(sync.postTimeline.text).Compile(post).Bind(Camera());
            Assert.Throws<InvalidOperationException>(() => HoCharacterLightingPlayback.Bind(camera, a, HoPostTimeline.Parse(track.text)));
            var instance = sync.volume.profile;
            Assert.IsTrue(instance.TryGet<HoPostVolume>(out var copy));
            Assert.AreNotSame(post, copy);
            sync.Submit(new HoPlaybackTime(.5));
            Assert.IsTrue(sync.HasPostBinding);
            sync.enabled = false;
            Assert.IsFalse(sync.HasPostBinding);
            Assert.AreEqual(0, sync.LightingBindings);
            using var own = HoPostTimeline.Parse(sync.postTimeline.text).Compile(post).Bind(camera);
            using var left = HoCharacterLightingPlayback.Bind(camera, a, HoPostTimeline.Parse(track.text));
            using var right = HoCharacterLightingPlayback.Bind(camera, b, HoPostTimeline.Parse(track.text));
            Assert.IsTrue(other.IsBound && own.IsBound && left.IsBound && right.IsBound);
        }

        [Test] public void ConflictDoesNotStealTheOriginalTimeline()
        {
            var camera = Camera();
            var sync = camera.gameObject.AddComponent<HoCameraPlayback>();
            sync.manual = true;
            var post = Profile(sync);
            var first = HoPostTimeline.Parse(sync.postTimeline.text).Compile(post).Bind(camera);
            LogAssert.Expect(LogType.Error, new Regex("后处理时间表.*绑定失败"));
            sync.Submit(new HoPlaybackTime(0));
            sync.Submit(new HoPlaybackTime(1));
            Assert.IsTrue(first.IsBound && !sync.HasPostBinding);
            first.Dispose();
            sync.RefreshBindings();
            sync.Submit(new HoPlaybackTime(1));
            Assert.IsTrue(sync.HasPostBinding);
            sync.postTimeline = null;
            sync.Submit(new HoPlaybackTime(2));
            Assert.IsFalse(sync.HasPostBinding);
        }

        [UnityTest] public IEnumerator DirectorOverridesTheVmdAndDisabledOwnerReleases()
        {
            var s = Node().AddComponent<HoVmdSequencePlayer>();
            s.ExternallyDriven = true;
            var camera = Camera();
            var track = camera.gameObject.AddComponent<HoVmdCameraPlayer>();
            s.CameraPlayer = track;
            track.Animation = Keep(ScriptableObject.CreateInstance<HoVmdAnimation>());
            foreach (uint f in new uint[] { 4, 5, 11, 12, 39 })
                track.Animation.cameraFrames.Add(new HoVmdCameraFrame { frame = f, distance = -f, viewAngle = 40 });
            var sync = camera.gameObject.AddComponent<HoCameraPlayback>();
            sync.sequence = s;
            Profile(sync);
            s.SetExternalFrame(4, 30);
            yield return null;
            uint first = HoCameraHistory.Version(camera);
            s.SetExternalFrame(5, 30);
            sync.OverrideShot(HoShotTransition.Continuous);
            yield return null;
            Assert.AreEqual(first, HoCameraHistory.Version(camera));
            s.SetExternalFrame(13, 30);
            yield return null;
            Assert.AreEqual(first + 1, HoCameraHistory.Version(camera));
            s.SetExternalFrame(14, 30);
            sync.OverrideShot(HoShotTransition.Cut);
            yield return null;
            Assert.AreEqual(first + 2, HoCameraHistory.Version(camera));
            Assert.IsTrue(sync.HasPostBinding);
            s.enabled = false;
            yield return null;
            Assert.IsFalse(sync.HasPostBinding);
        }

        [UnityTest] public IEnumerator HiddenClipReplacementDoesNotResetTheVisibleDirector()
        {
            var sequence = Node().AddComponent<HoVmdSequencePlayer>();
            sequence.ExternallyDriven = true;
            var camera = Camera();
            var player = camera.gameObject.AddComponent<HoVmdCameraPlayer>();
            var sync = camera.gameObject.AddComponent<HoCameraPlayback>();
            sync.sequence = sequence;
            sequence.CameraPlayer = player;
            player.Animation = Keep(ScriptableObject.CreateInstance<HoVmdAnimation>());
            yield return null;
            uint initial = HoCameraHistory.Version(camera);
            player.Animation = Keep(ScriptableObject.CreateInstance<HoVmdAnimation>());
            sync.OverrideShot(HoShotTransition.Continuous);
            yield return null;
            Assert.AreEqual(initial, HoCameraHistory.Version(camera));
            sequence.Seek(1);
            sync.OverrideShot(HoShotTransition.Continuous);
            yield return null;
            Assert.AreEqual(initial + 1, HoCameraHistory.Version(camera));
            yield return null;
            Assert.AreEqual(initial + 1, HoCameraHistory.Version(camera));
        }

        [Test] public void InvalidatingAnActorTrackDoesNotReleaseAnotherCamera()
        {
            var actor = Node().AddComponent<HoCharacterLighting>();
            var first = Camera().gameObject.AddComponent<HoCameraPlayback>();
            var second = Camera().gameObject.AddComponent<HoCameraPlayback>();
            first.manual = second.manual = true;
            var file = Track(HoCharacterLighting.KeyId, "CharacterLight");
            var track = new HoCameraPlayback.ActorTrack { actor = actor, timeline = file };
            first.actorTracks = new[] { track };
            second.actorTracks = new[] { track };
            first.Submit(new HoPlaybackTime(.1));
            second.Submit(new HoPlaybackTime(2));
            first.actorTracks = Array.Empty<HoCameraPlayback.ActorTrack>();
            first.Submit(new HoPlaybackTime(.2));
            Assert.AreEqual(0, first.LightingBindings);
            Assert.AreEqual(1, second.LightingBindings);
            using var released = HoCharacterLightingPlayback.Bind(first.GetComponent<Camera>(), actor, HoPostTimeline.Parse(file.text));
            Assert.Throws<InvalidOperationException>(() =>
                HoCharacterLightingPlayback.Bind(second.GetComponent<Camera>(), actor, HoPostTimeline.Parse(file.text)));
            Object.DestroyImmediate(file);
            second.Submit(new HoPlaybackTime(2.5));
            Assert.AreEqual(0, second.LightingBindings);
            using var reclaimed = HoCharacterLightingPlayback.Bind(second.GetComponent<Camera>(), actor,
                HoPostTimeline.Parse(Track(HoCharacterLighting.KeyId, "CharacterLight").text));
        }

        [UnityTest] public IEnumerator StandaloneClocksUseThePoseThatWasActuallyApplied()
        {
            var camera = Camera();
            var track = camera.gameObject.AddComponent<HoVmdCameraPlayer>();
            track.FrameRate = 30;
            track.Animation = Keep(ScriptableObject.CreateInstance<HoVmdAnimation>());
            track.Animation.cameraFrames.Add(new HoVmdCameraFrame { frame = 120, distance = -3, viewAngle = 40 });
            track.CurrentFrame = 30;
            var a = camera.gameObject.AddComponent<HoCameraPlayback>();
            var imported = Camera().gameObject.AddComponent<ImportedCamera>();
            var file = Keep(ScriptableObject.CreateInstance<HoCamera.HoCameraAsset>());
            file.SetData("Shot", 24, 100, 300, default, new List<HoCamera.HoCameraFrame> {
                new HoCamera.HoCameraFrame { frame = 100, rotation = Quaternion.identity, fieldOfView = 42 }
            }, null);
            imported.Asset = file;
            imported.CurrentFrame = 124;
            imported.Play = true;
            var b = imported.gameObject.AddComponent<HoCameraPlayback>();
            yield return null;
            // The coroutine resumes between Update (HoCamera) and LateUpdate (VMD and sync).
            double importedPose = (imported.LastAppliedFrame - 100) / 24d;
            yield return null;
            Assert.AreEqual(track.LastAppliedFrame / 30d, a.SampledTime.Seconds);
            Assert.AreEqual(importedPose, b.SampledTime.Seconds);
            Assert.Greater(track.CurrentFrame, track.LastAppliedFrame);
            Assert.Greater(imported.CurrentFrame, imported.LastAppliedFrame);
            track.Playing = false;
            track.Animation = Keep(ScriptableObject.CreateInstance<HoVmdAnimation>());
            imported.Play = false;
            imported.Asset = Keep(ScriptableObject.CreateInstance<HoCamera.HoCameraAsset>());
            yield return null;
            Assert.IsFalse(a.HasSample || b.HasSample, "A new asset cannot inherit the old clock.");
        }
    }
}
