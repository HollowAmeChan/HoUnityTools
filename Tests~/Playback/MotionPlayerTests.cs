using System;
using System.Collections;
using Hollow.HoUnityTools.Choreography;
using Hollow.HoUnityTools.MmdMotion;
using Hollow.HoUnityTools.Playback;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Hollow.HoUnityTools.Tests
{
    public class MotionPlayerTests
    {
        HoMotionPlayer player;
        HoChoreography dance;
        HoMotionClip take;
        AnimationClip clip;
        Animator a, b;

        Animator Actor(string name)
        {
            var actor = new GameObject(name).AddComponent<Animator>();
            actor.transform.SetParent(player.transform, false);
            new GameObject("Marker").transform.SetParent(actor.transform, false);
            return actor;
        }

        [SetUp]
        public void SetUp()
        {
            clip = new AnimationClip { frameRate = 30 };
            clip.SetCurve("Marker", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0, 0, 1, 2));
            take = ScriptableObject.CreateInstance<HoMotionClip>();
            take.clip = clip;
            dance = ScriptableObject.CreateInstance<HoChoreography>();
            player = new GameObject("Dancers").AddComponent<HoMotionPlayer>();
            player.externallyDriven = true;
            player.choreography = dance;
            a = Actor("Same name");
            b = Actor("Same name");
            dance.parts.Add(new HoChoreography.Part { slot = "a", motion = take });
            dance.parts.Add(new HoChoreography.Part { slot = "b", motion = take });
            player.cast.Add(new HoMotionPlayer.Binding { slot = "b", actor = b });
            player.cast.Add(new HoMotionPlayer.Binding { slot = "a", actor = a });
        }

        [TearDown]
        public void TearDown()
        {
            player.Stop();
            Object.DestroyImmediate(player.gameObject);
            Object.DestroyImmediate(dance);
            Object.DestroyImmediate(take);
            Object.DestroyImmediate(clip);
        }

        static float X(Animator actor) => actor.transform.Find("Marker").localPosition.x;

        [Test]
        public void SlotIdentityDoesNotDependOnCastOrderOrObjectName()
        {
            player.Validate();
            Assert.That(player.Find("a").actor, Is.SameAs(a));
            Assert.That(player.Find("b").actor, Is.SameAs(b));
            dance.parts.Reverse();
            player.Validate();
            Assert.That(player.Find("a").actor, Is.SameAs(a));
            Assert.IsNull(player.Bone("absent", HumanBodyBones.Head));
        }

        [Test]
        public void ScriptCanAssembleAnEmptyCastInAnyOrder()
        {
            player.cast.Clear();
            player.Bind("b", b);
            Assert.Throws<InvalidOperationException>(player.Validate);
            Assert.Throws<InvalidOperationException>(() => player.Bind("a", b));
            Assert.Throws<ArgumentException>(() => player.Bind("other", a));
            Assert.AreEqual(1, player.cast.Count);
            player.Bind("a", a);
            player.Seek(.5);
            Assert.AreEqual(1f, X(a), .0001f);
            Assert.AreEqual(1f, X(b), .0001f);
        }

        [UnityTest]
        public IEnumerator SoloCanPauseRewindAndReplayUsingTheSamePlayer()
        {
            player.Stop();
            player.externallyDriven = false;
            dance.parts.RemoveAt(1);
            player.cast.Clear();
            player.Bind("a", a);
            player.Play();
            yield return null;
            player.Pause();
            player.Seek(.25);
            yield return null;
            yield return null;
            Assert.AreEqual(.25, player.SampledTime.Seconds);
            Assert.AreEqual(.5f, X(a), .0001f);
            Assert.AreEqual(0f, X(b));
            player.Seek(player.Duration);
            Assert.AreEqual(2f, X(a), .0001f);
            player.Play();
            Assert.IsTrue(player.Playing);
            Assert.AreEqual(0d, player.SampledTime.Seconds);
            Assert.AreEqual(0f, X(a), .0001f);
            player.Stop();
            Assert.IsFalse(player.IsBound);
        }

        [Test]
        public void DuplicateAndOrphanSlotsFailBeforeAnyActorMoves()
        {
            dance.parts[1].slot = "a";
            Assert.Throws<InvalidOperationException>(() => player.Evaluate(.5));
            dance.parts[1].slot = " b";
            Assert.Throws<InvalidOperationException>(player.Validate);
            dance.parts[1].slot = "c";
            Assert.Throws<InvalidOperationException>(player.Validate);
            Assert.IsFalse(player.IsBound);
            Assert.AreEqual(0, X(a));
        }

        [Test]
        public void RejectsSharedNestedAndOutOfGroupActors()
        {
            player.Find("a").actor = b;
            Assert.Throws<InvalidOperationException>(player.Validate);
            player.Find("a").actor = a;
            b.transform.SetParent(a.transform);
            Assert.Throws<InvalidOperationException>(player.Validate);
            b.transform.SetParent(null);
            try { Assert.Throws<InvalidOperationException>(player.Validate); }
            finally { b.transform.SetParent(player.transform); }
            Assert.Throws<ArgumentException>(() => player.Mount(b.transform));
        }

        [Test]
        public void TwoSourcesOrMissingReferenceAreErrors()
        {
            var motion = ScriptableObject.CreateInstance<HoVmdAnimation>();
            try
            {
                take.vmd = motion;
                Assert.Throws<InvalidOperationException>(take.Validate);
                take.clip = null;
                Assert.Throws<InvalidOperationException>(take.Validate);
                take.referencePmx = motion;
                take.vmdFrameRate = float.NaN;
                Assert.Throws<InvalidOperationException>(take.Validate);
                take.vmdFrameRate = 30;
                Assert.Throws<InvalidOperationException>(player.Validate);
            }
            finally { Object.DestroyImmediate(motion); }
        }

        [Test]
        public void ExternalStampIsReportedOnceAfterAllActors()
        {
            int calls = 0;
            player.Sampled += time =>
            {
                ++calls;
                Assert.AreEqual(time.Seconds, player.SampledTime.Seconds);
                Assert.AreEqual(X(a), X(b), .0001f);
            };
            player.Evaluate(new HoPlaybackTime(-1, 7));
            Assert.IsTrue(player.SampledTime.Preparing);
            Assert.AreEqual(0, X(b), .0001f);
            player.SetExternalFrame(12, 24);
            Assert.AreEqual(1, X(a), .0001f);
            player.Seek(.125);
            Assert.AreEqual(8, player.SampledTime.Revision);
            Assert.AreEqual(.25f, X(a), .0001f);
            player.SetExternalFrame(12, 30000, 1001);
            Assert.AreEqual(.4004, player.SampledTime.Seconds, 1e-9);
            Assert.AreEqual(4, calls);
        }

        [Test]
        public void RecastKeepsOtherActorsAndRollsBackBadAssignments()
        {
            player.Seek(.25);
            var replacement = Actor("Understudy");
            var other = player.Find("b");
            Assert.Throws<InvalidOperationException>(() => player.Bind("a", b));
            Assert.AreSame(a, player.Find("a").actor);
            player.Bind("a", replacement);
            Assert.AreEqual(.5f, X(replacement), .0001f);
            Assert.AreEqual(0, X(a), .0001f);
            Assert.AreSame(b, other.actor);
            Assert.AreEqual(.5f, X(b), .0001f);
            player.Seek(.75);
            Assert.AreEqual(1.5f, X(replacement), .0001f);
            Assert.AreEqual(0, X(a), .0001f);
        }

        [Test]
        public void ReleaseRestoresPoseAndAnimatorSettings()
        {
            a.applyRootMotion = false;
            a.cullingMode = AnimatorCullingMode.CullCompletely;
            a.enabled = false;
            a.transform.Find("Marker").localPosition = Vector3.right * 5;
            player.Seek(.45);
            Assert.AreEqual(.9f, X(a), .0001f);
            player.enabled = false;
            Assert.Throws<InvalidOperationException>(() => player.Play());
            Assert.Throws<InvalidOperationException>(() => player.Seek(.8));
            Assert.IsFalse(player.Playing);
            Assert.IsFalse(player.IsBound);
            Assert.IsFalse(a.enabled);
            Assert.IsFalse(a.applyRootMotion);
            Assert.AreEqual(AnimatorCullingMode.CullCompletely, a.cullingMode);
            Assert.AreEqual(5f, X(a), .0001f);
        }

        [Test]
        public void ShortTrackHoldsFinalPoseUntilTheLongestTrackEnds()
        {
            var shortClip = new AnimationClip { frameRate = 30 };
            var shortTake = ScriptableObject.CreateInstance<HoMotionClip>();
            try
            {
                shortClip.SetCurve("Marker", typeof(Transform), "localPosition.x",
                    AnimationCurve.Linear(0, 0, .5f, 3));
#if UNITY_EDITOR
                var settings = UnityEditor.AnimationUtility.GetAnimationClipSettings(shortClip);
                settings.loopTime = true;
                UnityEditor.AnimationUtility.SetAnimationClipSettings(shortClip, settings);
#endif
                shortTake.clip = shortClip;
                dance.parts[0].motion = shortTake;
                player.Seek(.25);
                Assert.AreEqual(1.5f, X(a), .0001f);
                player.Seek(.5);
                Assert.AreEqual(3f, X(a), .0001f);
                player.Seek(.75);
                Assert.AreEqual(3f, X(a), .0001f);
                Assert.AreEqual(1.5f, X(b), .0001f);
                Assert.AreEqual(1 + 1d / 30, player.Duration, .00001);
            }
            finally
            {
                player.Stop();
                Object.DestroyImmediate(shortTake);
                Object.DestroyImmediate(shortClip);
            }
        }

        [Test]
        public void FailedAcquisitionDoesNotStealAnotherPlayersClaim()
        {
            var group = new GameObject("Parent");
            player.transform.SetParent(group.transform);
            var other = group.AddComponent<HoMotionPlayer>();
            try
            {
                other.choreography = dance;
                other.Bind("a", a);
                other.Bind("b", b);
                player.Seek(.25);
                Assert.Throws<InvalidOperationException>(() => other.Seek(.9));
                Assert.That(X(a), Is.EqualTo(.5f).Within(.0001f));
                player.Stop();
                other.Seek(.9);
                Assert.That(X(a), Is.EqualTo(1.8f).Within(.0001f));
            }
            finally
            {
                other.Stop();
                player.transform.SetParent(null);
                Object.DestroyImmediate(group);
            }
        }

        [UnityTest]
        public IEnumerator ExternalClockDoesNotAdvanceOnItsOwn()
        {
            player.SetExternalFrame(15, 60);
            yield return null;
            yield return null;
            Assert.AreEqual(.25, player.SampledTime.Seconds);
            Assert.AreEqual(.5f, X(b), .0001f);
        }
    }
}
