using System;
using System.Collections;
using System.Collections.Generic;
using Hollow.HoUnityTools.MmdMotion;
using Hollow.HoUnityTools.Playback;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Hollow.HoUnityTools.Tests
{
    public sealed class PlaybackTests
    {
        private readonly List<Object> objects = new List<Object>();

        T Keep<T>(T asset) where T : Object { objects.Add(asset); return asset; }
        GameObject Node() => Keep(new GameObject("Playback test"));
        HoVmdAnimation Clip() => Keep(ScriptableObject.CreateInstance<HoVmdAnimation>());

        [TearDown] public void Clean()
        {
            foreach (var value in objects) if (value) Object.DestroyImmediate(value);
            objects.Clear();
        }

        Transform AddPose(HoVmdActor actor, int fps, float y)
        {
            actor.FrameRate = fps;
            var body = Node().AddComponent<HoVmdMotionPlayer>();
            var bone = Node().transform;
            body.BoneBindings.Add(new HoVmdMotionPlayer.BoneBinding { vmdName = "arm", target = bone });
            var motion = Clip();
            motion.boneFrames.Add(new HoVmdBoneFrame { frame = 0, boneName = "arm", rotation = Quaternion.identity });
            motion.boneFrames.Add(new HoVmdBoneFrame { frame = (uint)fps, boneName = "arm",
                position = Vector3.up * y, rotation = Quaternion.identity });
            actor.MotionClip = motion;
            actor.Body = body;
            actor.ApplySources();
            body.RebuildBindings();
            return bone;
        }

        [Test] public void CastSharesAnInstantButKeepsSeparatePosesAndRates()
        {
            var s = Node().AddComponent<HoVmdSequencePlayer>();
            var other = Node().AddComponent<HoVmdActor>();
            var a = AddPose(s, 30, 1);
            var b = AddPose(other, 60, 3);
            s.AddActor(other);
            s.Evaluate(1);
            Assert.AreEqual(2, s.ActorCount);
            Assert.AreSame(s, s.GetActor(0));
            Assert.That(a.localPosition.y, Is.EqualTo(.08f).Within(.00001f));
            Assert.That(b.localPosition.y, Is.EqualTo(.24f).Within(.00001f));
            s.Evaluate(0);
            Assert.AreEqual(Vector3.zero, a.localPosition);
            Assert.AreEqual(Vector3.zero, b.localPosition);
            other.enabled = false;
            s.Evaluate(1);
            Assert.AreEqual(Vector3.zero, b.localPosition);
            Assert.IsTrue(s.RemoveActor(other));
            other.enabled = true;
            s.Evaluate(1);
            Assert.AreEqual(Vector3.zero, b.localPosition);
        }

        [Test] public void RejectsSelfNestedDuplicateAndSharedRigs()
        {
            var s = Node().AddComponent<HoVmdSequencePlayer>();
            var next = Node().AddComponent<HoVmdSequencePlayer>();
            var actor = Node().AddComponent<HoVmdActor>();
            var duplicate = Node().AddComponent<HoVmdActor>();
            actor.Body = Node().AddComponent<HoVmdMotionPlayer>();
            duplicate.Body = actor.Body;
            Assert.Throws<ArgumentNullException>(() => s.AddActor(null));
            Assert.Throws<InvalidOperationException>(() => s.AddActor(s));
            Assert.Throws<InvalidOperationException>(() => s.AddActor(next));
            s.AddActor(actor);
            Assert.Throws<InvalidOperationException>(() => s.AddActor(actor));
            Assert.Throws<InvalidOperationException>(() => s.AddActor(duplicate));
            Assert.Throws<InvalidOperationException>(() => next.AddActor(actor));
            s.enabled = false;
            next.AddActor(actor);
            Assert.AreEqual(2, next.ActorCount);
        }

        [Test] public void LongestPreparationAndNegativeTimeDoNotMoveTheShot()
        {
            var s = Node().AddComponent<HoVmdSequencePlayer>();
            var a = Node().AddComponent<HoVmdActor>();
            a.InitialPoseTransitionSeconds = 2;
            a.Preroll = .5f;
            s.AddActor(a);
            Assert.AreEqual(2.5f, s.PreparationDuration);
            s.SamplePreparation(.25f);
            Assert.AreEqual(0, s.CurrentTime);
            Assert.AreEqual(-2.25, s.SampledTime.Seconds);
            Assert.AreEqual(0, s.SampledTime.VisibleSeconds);
            s.Evaluate(0);
            Assert.IsFalse(s.SampledTime.Preparing);
        }

        [UnityTest] public IEnumerator ExternalRecordingUsesAbsoluteTimeForAllActors()
        {
            var s = Node().AddComponent<HoVmdSequencePlayer>();
            var a = Node().AddComponent<HoVmdActor>();
            var first = AddPose(s, 30, 1);
            var second = AddPose(a, 24, 2);
            s.AddActor(a);
            s.ExternallyDriven = true;
            s.SetExternalFrame(-60, 60);
            yield return null;
            Assert.AreEqual(-1, s.SampledTime.Seconds);
            s.SetExternalFrame(60, 60);
            yield return null;
            Assert.AreEqual(1, s.SampledTime.Seconds);
            Assert.IsFalse(s.Body.Playing || a.Body.Playing);
            Assert.That(first.localPosition.y, Is.EqualTo(.08f).Within(.00001f));
            Assert.That(second.localPosition.y, Is.EqualTo(.16f).Within(.00001f));
            s.SetExternalFrame(928, 60);
            yield return null;
            Assert.AreEqual(464d / 30d, s.SampledTime.Seconds);
            var last = s.SampledTime.Revision;
            s.Seek(15.48);
            yield return null;
            Assert.AreNotEqual(last, s.SampledTime.Revision);
            Assert.AreEqual(15.48, s.SampledTime.Seconds);
        }

        [TestCase(24, 1, 372)]
        [TestCase(30, 1, 464)]
        [TestCase(60, 1, 928)]
        [TestCase(30000, 1001, 464)]
        public void DetectsSkippedCutsOnceAtOutputRate(int fps, int den, int first)
        {
            var cam = Node().AddComponent<HoVmdCameraPlayer>();
            var clip = Clip();
            foreach (uint n in new uint[] { 469, 463, 455, 464 })
                clip.cameraFrames.Add(new HoVmdCameraFrame { frame = n, distance = n < 464 ? -20 : -10, viewAngle = 40 });
            cam.Animation = clip;
            double Frame(int n) => HoPlaybackTime.ToSeconds(n, fps, den) * 30;
            Assert.IsTrue(cam.CrossedCut(Frame(first - 1), Frame(first)));
            Assert.IsFalse(cam.CrossedCut(Frame(first), Frame(first + 1)));
            Assert.IsFalse(cam.CrossedCut(Frame(first), Frame(first)));
            Assert.IsTrue(cam.CrossedCut(450, 490));
            cam.snapAdjacentFrames = false;
            Assert.IsFalse(cam.CrossedCut(450, 490));
        }

        [Test] public void DenseKeysIdenticalPosesAndReplacedTrack()
        {
            var cam = Node().AddComponent<HoVmdCameraPlayer>();
            var clip = Clip();
            foreach (uint n in new uint[] { 0, 1, 2, 9, 10, 20, 21 })
                clip.cameraFrames.Add(new HoVmdCameraFrame { frame = n, distance = n == 10 ? 9 : n, viewAngle = 40 });
            cam.Animation = clip;
            Assert.IsFalse(cam.CrossedCut(0, 20));
            Assert.IsTrue(cam.CrossedCut(20, 21));
            cam.ApplyAtFrame(20.5f);
            Assert.AreEqual(20.5f, cam.LastAppliedFrame);
            Assert.That(cam.TargetCamera.transform.position.z, Is.EqualTo(-1.6f).Within(.0001f));
            cam.ApplyAtFrame(21);
            Assert.That(cam.TargetCamera.transform.position.z, Is.EqualTo(-1.68f).Within(.0001f));
            cam.Animation = Clip();
            Assert.IsFalse(cam.CrossedCut(0, 22));
        }

        [Test] public void DirectorCanHoldAHiddenCutButCannotPreventSeekReset()
        {
            var history = new HoShotHistory();
            bool Apply(double s, HoShotTransition mode = HoShotTransition.Automatic, bool cut = false, uint revision = 0) =>
                history.Advance(new HoPlaybackTime(s, revision), mode, cut);
            Assert.IsTrue(Apply(-1));
            Assert.IsFalse(Apply(0));
            Assert.IsTrue(Apply(1, HoShotTransition.Cut, true));
            Assert.IsFalse(Apply(1, cut: true));
            Assert.IsFalse(Apply(2, HoShotTransition.Continuous, true));
            Assert.IsTrue(Apply(3, HoShotTransition.Cut));
            Assert.IsTrue(Apply(.5, HoShotTransition.Continuous));
            Assert.IsTrue(Apply(.5, revision: 1));
            Assert.IsFalse(Apply(.5, revision: 1));
        }

        [Test] public void MotionDurationUsesEveryActiveTrackAndInvalidatesOnClipChange()
        {
            var sequence = Node().AddComponent<HoVmdSequencePlayer>();
            var actor = Node().AddComponent<HoVmdActor>();
            var voice = Node().AddComponent<HoVmdMotionPlayer>();
            actor.FrameRate = 24;
            actor.Face = voice;
            var expression = Clip();
            expression.morphFrames.Add(new HoVmdMorphFrame { frame = 71, morphName = "mouth" });
            expression.morphFrames.Add(new HoVmdMorphFrame { frame = 0, morphName = "eye" });
            actor.ExpressionClip = expression;
            actor.ApplySources();
            sequence.AddActor(actor);
            Assert.AreEqual(3f, sequence.Duration);
            voice.RebuildBindings();
            Assert.AreEqual(3f, sequence.Duration);
            var shorter = Clip();
            shorter.showIkFrames.Add(new HoVmdShowIkFrame { frame = 23 });
            actor.ExpressionClip = shorter;
            actor.ApplySources();
            Assert.AreEqual(1f, sequence.Duration);
            voice.RebuildBindings();
            Assert.AreEqual(1f, sequence.Duration);
            actor.enabled = false;
            Assert.AreEqual(0f, sequence.Duration);
        }

        [UnityTest] public IEnumerator PausedCastDoesNotLetChildrenRunTheirOwnClock()
        {
            var sequence = Node().AddComponent<HoVmdSequencePlayer>();
            var actor = Node().AddComponent<HoVmdActor>();
            AddPose(actor, 24, 1);
            sequence.AddActor(actor);
            var camera = Node().AddComponent<HoVmdCameraPlayer>();
            sequence.CameraPlayer = camera;
            sequence.Playing = false;
            actor.Body.enabled = camera.enabled = false;
            actor.Body.enabled = camera.enabled = true;
            yield return null;
            Assert.IsFalse(actor.Body.Playing);
            Assert.IsFalse(camera.Playing);
            Assert.AreEqual(0d, sequence.SampledTime.Seconds);
        }

        [Test] public void InvalidTimeNeverEntersSampling()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new HoPlaybackTime(double.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => new HoPlaybackTime(double.PositiveInfinity));
            Assert.Throws<ArgumentOutOfRangeException>(() => HoPlaybackTime.ToSeconds(1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => HoPlaybackTime.ToSeconds(1, 30, 0));
        }
    }
}
