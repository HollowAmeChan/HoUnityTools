using System;
using System.Collections;
using System.Collections.Generic;
using Hollow.HoUnityTools.Choreography;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Hollow.HoUnityTools.Tests
{
    public class MotionTrackTests
    {
        readonly List<Object> assets = new List<Object>();
        HoMotionPlayer player;
        HoChoreography.Part part;
        Animator actor;
        HoMotionClip dance, wave, bow;
        Transform hand, leg;
        static readonly Quaternion Idle = Quaternion.Euler(9, 27, 3);
        static readonly Quaternion Raised = Quaternion.Euler(60, 0, 0);
        static readonly Quaternion Low = Quaternion.Euler(-40, 0, 0);

        static Transform Child(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        T Asset<T>(T asset) where T : Object { assets.Add(asset); return asset; }

        Animator Model(string name)
        {
            var a = Child(player.transform, name).gameObject.AddComponent<Animator>();
            Child(Child(a.transform, "Arm"), "Hand");
            Child(a.transform, "Foot");
            return a;
        }

        HoMotionClip Take(float x, Quaternion? rotation, Quaternion? last = null)
        {
            var take = Asset(ScriptableObject.CreateInstance<HoMotionClip>());
            var clip = take.clip = Asset(new AnimationClip { frameRate = 30 });
            clip.SetCurve("Foot", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0, x, 3, x + 3));
            if (rotation.HasValue)
            {
                var q = rotation.Value;
                var end = last ?? q;
                for (int i = 0; i < 4; ++i)
                    clip.SetCurve("Arm/Hand", typeof(Transform), "localRotation." + "xyzw"[i],
                        AnimationCurve.Linear(0, q[i], 3, end[i]));
                clip.EnsureQuaternionContinuity();
            }
            return take;
        }

        [SetUp]
        public void SetUp()
        {
            player = new GameObject("Choreography").AddComponent<HoMotionPlayer>();
            player.externallyDriven = true;
            player.choreography = Asset(ScriptableObject.CreateInstance<HoChoreography>());
            dance = Take(0, Idle);
            wave = Take(10, Raised);
            bow = Take(20, Low);
            part = player.choreography.Add("solo", dance);
            actor = Model("Actor");
            hand = actor.transform.Find("Arm/Hand");
            leg = actor.transform.Find("Foot");
            player.Bind("solo", actor);
        }

        [TearDown]
        public void TearDown()
        {
            player.Stop();
            Object.DestroyImmediate(player.gameObject);
            foreach (var item in assets) Object.DestroyImmediate(item);
            assets.Clear();
        }

        HoMotionLayer Layer(HoMotionBlend blend = HoMotionBlend.Override)
        {
            var l = part.Layer("Gesture", HoMotionMask.None, blend);
            l.SetWeight("Arm/Hand", 1);
            return l;
        }

        void Pose(Quaternion expected)
        {
            Assert.That(Quaternion.Angle(expected, hand.localRotation), Is.LessThan(.06f),
                $"expected {expected.eulerAngles} at {player.SampledTime.Seconds}, got {hand.localEulerAngles}");
        }

        [Test]
        public void SequenceUsesTrimSpeedAbsoluteTimeAndHoldsGaps()
        {
            part.motion = null;
            part.Cut(dance, at: .5, from: 1, to: 2, speed: 2);
            part.Cut(wave, at: 2, from: .5, to: 1.5, speed: .5);
            void At(double t, float expected)
            {
                player.Seek(t);
                Assert.AreEqual(expected, leg.localPosition.x, .0001f);
            }
            At(-.5, 1);
            Assert.AreEqual(4, player.Duration);
            At(.75, 1.5f);
            At(1.3, 2 - 1f / 30);
            At(2, 10.5f);
            At(2.5, 10.75f);
            At(4, 11.5f - 1f / 30);
            At(.75, 1.5f);
        }

        [Test]
        public void AdjacentCutsAndStripsMeetOnAnExactOutputFrame()
        {
            // The sum 3/30 + 6/30 rounds just above 9/30.
            part.Cut(dance, 3d / 30, to: 6d / 30);
            part.Cut(wave, 9d / 30);
            Layer().Add(bow.clip, 3d / 30, to: 6d / 30);
            player.SetExternalFrame(8, 30); Pose(Low);
            player.SetExternalFrame(9, 30); Pose(Raised);
            Assert.AreEqual(10, leg.localPosition.x, .0001f);
            player.Seek(.3 - .00001); Pose(Low);
            player.SetExternalFrame(18, 60); Pose(Raised);
        }

        [Test]
        public void CrossfadeMixesTravelAndSupportsRepeatedUseOfOneClip()
        {
            part.Cut(dance, 0, 0, 2);
            part.Cut(wave, 1, 0, 2);
            part.Cut(wave, 2, 0, 2);
            player.Seek(1.5);
            Assert.AreEqual(6, leg.localPosition.x, .0001f);
            Pose(Quaternion.Slerp(Idle, Raised, .5f));
            player.Seek(2.5);
            Assert.AreEqual(11, leg.localPosition.x, .0001f);
            player.Seek(.1);
            Assert.AreEqual(.1f, leg.localPosition.x, .0001f);
            player.Seek(3.5);
            Assert.AreEqual(11.5f, leg.localPosition.x, .0001f);
            player.Seek(1.5);
            Assert.AreEqual(6, leg.localPosition.x, .0001f);
        }

        [Test]
        public void OneLayerCrossfadesOnlyInsideItsHalfOpenWindow()
        {
            var l = Layer();
            l.Add(wave.clip, .25, 0, 1);
            l.Add(bow.clip, .75, 0, 1);
            player.Seek(.24); Pose(Idle);
            player.Seek(.25); Pose(Raised);
            player.Seek(1); Pose(Quaternion.Slerp(Raised, Low, .5f));
            Assert.AreEqual(1, leg.localPosition.x, .0001f);
            player.Seek(1.25); Pose(Low);
            player.Seek(1.75); Pose(Idle);
            player.Seek(1); Pose(Quaternion.Slerp(Raised, Low, .5f));
        }

        [Test]
        public void LayerFadeStrengthAndJointWeightAreIndependent()
        {
            var l = Layer();
            l.strength = .5f;
            l.SetWeight("Arm/Hand", .5f);
            Assert.AreEqual(1, l.weights.Count);
            l.Add(wave.clip, .5, 0, 2, fadeIn: .5, fadeOut: .5).strength = .5f;
            player.Seek(.5); Pose(Idle);
            player.Seek(.75); Pose(Quaternion.Slerp(Idle, Raised, .0625f));
            player.Seek(1); Pose(Quaternion.Slerp(Idle, Raised, .125f));
            player.Seek(2.25); Pose(Quaternion.Slerp(Idle, Raised, .0625f));
            player.Seek(2.5); Pose(Idle);
        }

        [Test]
        public void HigherLayerUsesLowerResultAndMuteRestoresDance()
        {
            var first = Layer();
            first.Add(wave.clip, 0);
            var second = Layer();
            second.Add(bow.clip, 0);
            second.strength = .5f;
            player.Seek(1); Pose(Quaternion.Slerp(Raised, Low, .5f));
            second.muted = true;
            player.Seek(1); Pose(Raised);
            first.muted = true;
            player.Seek(1); Pose(Idle);
            player.Stop();
            first.muted = second.muted = false;
            part.layers.Reverse();
            player.Seek(1); Pose(Raised);
        }

        [Test]
        public void InitiallyMutedLayerCanBeAuditionedWithoutChangingTheClock()
        {
            var track = Layer();
            track.muted = true;
            var strip = track.Add(wave.clip, 2, 0, 2);
            player.Seek(3.5); Pose(Idle);
            Assert.AreEqual(4, player.Duration);
            track.muted = false;
            player.SetExternalFrame(105, 30); Pose(Raised);
            strip.strength = .5f;
            player.Seek(3.5); Pose(Quaternion.Slerp(Idle, Raised, .5f));
            track.muted = true;
            player.Seek(3.5); Pose(Idle);
            Assert.AreEqual(4, player.Duration);
        }

        [Test]
        public void RelativeTakeUsesLocalRightMultiplicationAfterRetiming()
        {
            var basis = Take(8, Quaternion.Euler(0, 20, 5), Quaternion.Euler(0, 50, 5));
            var shifted = Take(9, Raised, Low);
            part.motion = basis;
            player.Seek(1.5);
            var reference = hand.localRotation;
            player.Stop();
            part.motion = shifted;
            player.Seek(1.5);
            var target = hand.localRotation;
            player.Stop();
            part.motion = dance;
            var l = Layer(HoMotionBlend.Additive);
            l.Add(shifted.clip, .25, .5, 2.5, speed: 2).RelativeTo(basis.clip);
            l.strength = .5f;
            var delta = Quaternion.Inverse(reference) * target;
            player.Seek(.75);
            Pose(Idle * Quaternion.Slerp(Quaternion.identity, delta, .5f));
            Assert.AreEqual(.75f, leg.localPosition.x, .0001f);
            player.Seek(1.25); Pose(Idle);
        }

        [Test]
        public void FixedReferenceAndTwoAdditiveLayersRespectRotationOrder()
        {
            var one = Layer(HoMotionBlend.Additive);
            var two = Layer(HoMotionBlend.Additive);
            one.Add(wave.clip, 0).RelativeTo(0, dance.clip);
            two.Add(bow.clip, 0).RelativeTo(0, dance.clip);
            player.Seek(1);
            Pose(Raised * Quaternion.Inverse(Idle) * Low);
            player.Stop();
            part.layers.Clear();
            var moving = Take(0, Raised, Low);
            Layer(HoMotionBlend.Additive).Add(moving.clip, 0).RelativeTo(0);
            player.Seek(0); Pose(Idle);
            player.Seek(3); Pose(Idle * Quaternion.Inverse(Raised) * Low);
        }

        [Test]
        public void OverlappingAdditiveStripsRetainTheirOwnReferenceAndWeight()
        {
            var l = Layer(HoMotionBlend.Additive);
            l.Add(wave.clip, 0, 0, 2).RelativeTo(0, dance.clip);
            l.Add(bow.clip, 1, 0, 2).RelativeTo(wave.clip).strength = .5f;
            var deltaA = Quaternion.Inverse(Idle) * Raised;
            var deltaB = Quaternion.Inverse(Raised) * Low;
            var mid = Quaternion.Slerp(deltaA, deltaB, 1f / 3);
            player.Seek(1.5); Pose(Idle * Quaternion.Slerp(Quaternion.identity, mid, .75f));
            player.Seek(2.5); Pose(Idle * Quaternion.Slerp(Quaternion.identity, deltaB, .5f));
            player.Seek(.5); Pose(Raised);
            player.Seek(1.5); Pose(Idle * Quaternion.Slerp(Quaternion.identity, mid, .75f));
        }

        [Test]
        public void UnkeyedGenericJointDoesNotAccumulateOrStickAfterAnOverlay()
        {
            part.motion = Take(0, null);
            hand.localRotation = Idle;
            Layer(HoMotionBlend.Additive).Add(wave.clip, 0, 0, 1).RelativeTo(0, dance.clip);
            for (int i = 0; i < 4; ++i) { player.Seek(.5); Pose(Raised); }
            player.Seek(1); Pose(Idle);
        }

        [Test]
        public void InvalidEditsFailBeforeTheFirstSample()
        {
            var l = Layer(HoMotionBlend.Additive);
            var s = l.Add(wave.clip, 0);
            Assert.Throws<InvalidOperationException>(player.Validate);
            s.RelativeTo(dance.clip);
            s.speed = double.NaN;
            Assert.Throws<InvalidOperationException>(player.Validate);
            s.speed = 1;
            s.fadeOut = 10;
            Assert.Throws<InvalidOperationException>(player.Validate);
            s.fadeOut = 0;
            l.SetWeight("Missing/Path", .5f);
            Assert.Throws<InvalidOperationException>(player.Validate);
            part.layers.Clear();
            part.Cut(dance, 0, 0, 2);
            part.Cut(wave, .5, 0, 2);
            part.Cut(bow, 1, 0, 2);
            Assert.Throws<InvalidOperationException>(() => player.Seek(.5));
            Assert.IsFalse(player.IsBound);
            Assert.AreEqual(0, leg.localPosition.x);
        }

        [Test]
        public void UnusableMaskAndInvalidXZAlignmentAreRejected()
        {
            var l = part.Layer("Fingers", HoMotionMask.RightFingers);
            l.Add(bow.clip, .5);
            Assert.Throws<InvalidOperationException>(player.Validate);
            l.mask = HoMotionMask.None;
            l.SetWeight("../Hand", 1);
            Assert.Throws<InvalidOperationException>(player.Validate);
            part.layers.Clear();
            part.Cut(dance, 0);
            Assert.Throws<InvalidOperationException>(() => part.Cut(wave, 3, matchXZ: true));
            Assert.AreEqual(1, part.sequence.Count);
        }

        [Test]
        public void LaterOverlayCanExtendTheGroupAndSwapOnlyItsActor()
        {
            Layer().Add(wave.clip, 4, .5, 2.5);
            player.Seek(5);
            Assert.AreEqual(6, player.Duration);
            Pose(Raised);
            var next = Model("Other");
            player.Bind("solo", next);
            Pose(Quaternion.identity);
            hand = next.transform.Find("Arm/Hand");
            Pose(Raised);
            player.Stop();
            Pose(Quaternion.identity);
        }

        [UnityTest]
        public IEnumerator SamplingHoldsAcrossGameFramesAndReleasesHiddenReaders()
        {
            int before = CountReaders();
            Layer().Add(wave.clip, 0);
            Layer().Add(bow.clip, 1);
            player.Seek(.5);
            Assert.AreEqual(before + 1, CountReaders());
            yield return null;
            yield return null;
            Pose(Raised);
            player.enabled = false;
            yield return null;
            Assert.AreEqual(before, CountReaders());
            Pose(Quaternion.identity);
        }

        static int CountReaders()
        {
            int count = 0;
            foreach (var a in Resources.FindObjectsOfTypeAll<Animator>())
                if (a && a.gameObject.name == "Ho Motion Pose") ++count;
            return count;
        }
    }
}
