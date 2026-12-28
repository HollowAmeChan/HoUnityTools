#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using Hollow.HoUnityTools.Choreography;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Bone = UnityEngine.HumanBodyBones;
using Object = UnityEngine.Object;

namespace Hollow.HoUnityTools.Tests
{
    // Build both the avatar and the muscle clips locally. These tests need no imported models.
    public class HumanMotionTrackTests
    {
        HoMotionPlayer player;
        HoChoreography.Part part;
        Animator actor;
        HoMotionClip a, b;
        readonly List<Object> assets = new List<Object>();

        T Keep<T>(T value) where T : Object { assets.Add(value); return value; }

        Animator MakeActor()
        {
            var root = new GameObject("Dancer");
            root.transform.SetParent(player.transform, false);
            var human = new List<HumanBone>();
            Transform Joint(Transform parent, Bone id, float x, float y, float z = 0)
            {
                var t = new GameObject(id.ToString()).transform;
                t.SetParent(parent, false);
                t.localPosition = new Vector3(x, y, z);
                human.Add(new HumanBone { boneName = t.name, humanName = HumanTrait.BoneName[(int)id],
                    limit = new HumanLimit { useDefaultValues = true } });
                return t;
            }
            var hips = Joint(root.transform, Bone.Hips, 0, 1);
            var spine = Joint(hips, Bone.Spine, 0, .15f);
            var chest = Joint(spine, Bone.Chest, 0, .25f);
            Joint(chest, Bone.Head, 0, .3f);
            foreach (int side in new[] { -1, 1 })
            {
                bool left = side < 0;
                var arm = Joint(chest, left ? Bone.LeftUpperArm : Bone.RightUpperArm, side * .2f, .12f);
                var forearm = Joint(arm, left ? Bone.LeftLowerArm : Bone.RightLowerArm, side * .3f, 0);
                Joint(forearm, left ? Bone.LeftHand : Bone.RightHand, side * .25f, 0);
                var leg = Joint(hips, left ? Bone.LeftUpperLeg : Bone.RightUpperLeg, side * .1f, 0);
                var shin = Joint(leg, left ? Bone.LeftLowerLeg : Bone.RightLowerLeg, 0, -.45f, .02f);
                Joint(shin, left ? Bone.LeftFoot : Bone.RightFoot, 0, -.45f, -.02f);
            }
            var skeleton = root.GetComponentsInChildren<Transform>().Select(t => new SkeletonBone
                { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale });
            var avatar = Keep(AvatarBuilder.BuildHumanAvatar(root,
                new HumanDescription { human = human.ToArray(), skeleton = skeleton.ToArray() }));
            Assert.IsTrue(avatar.isValid && avatar.isHuman);
            var animator = root.AddComponent<Animator>();
            animator.avatar = avatar;
            return animator;
        }

        HoMotionClip Take(float sign)
        {
            var take = Keep(ScriptableObject.CreateInstance<HoMotionClip>());
            var clip = take.clip = Keep(new AnimationClip { frameRate = 30 });
            void Curve(string name, float first, float last) =>
                clip.SetCurve("", typeof(Animator), name, AnimationCurve.Linear(0, first, 3, last));
            var turn = Quaternion.Euler(0, 100 * sign, 0);
            for (int i = 0; i < 4; ++i) Curve("RootQ." + "xyzw"[i], Quaternion.identity[i], turn[i]);
            Curve("RootT.x", 0, sign);
            Curve("RootT.y", 1, 1);
            Curve("RootT.z", 0, 1);
            Curve("Right Hand Down-Up", .3f * sign, .6f * sign);
            Curve("Left Hand In-Out", -.4f * sign, -.3f * sign);
            Curve("Right Upper Leg Front-Back", .4f * sign, 0);
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.keepOriginalOrientation = settings.keepOriginalPositionXZ = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            Assert.IsTrue(clip.humanMotion);
            return take;
        }

        [SetUp]
        public void SetUp()
        {
            player = new GameObject("Group").AddComponent<HoMotionPlayer>();
            player.externallyDriven = true;
            player.choreography = Keep(ScriptableObject.CreateInstance<HoChoreography>());
            actor = MakeActor();
            a = Take(1);
            b = Take(-1);
            part = player.choreography.Add("solo", a);
            player.Bind("solo", actor);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(player.gameObject);
            foreach (var item in assets) Object.DestroyImmediate(item);
            assets.Clear();
        }

        [Test]
        public void SeekingIntoDifferentOverlapsDoesNotIntegratePreviousRootDeltas()
        {
            part.Cut(a, 0, to: 2.5);
            part.Cut(b, 1.5, to: 2.5);
            part.Cut(a, 3, to: 3);
            var foot = actor.GetBoneTransform(Bone.RightFoot);
            var positions = new Vector3[181];
            for (int f = 0; f < positions.Length; ++f)
            {
                player.SetExternalFrame(f, 30);
                positions[f] = foot.position;
            }
            Assert.Greater(Vector3.Distance(positions[0], positions[180]), .25f);
            foreach (int f in new[] { 104, 58, 0, 61, 179, 108, 60, 61, 0, 104 })
            {
                player.Seek(f / 30d);
                Assert.Less(Vector3.Distance(positions[f], foot.position), .0001f, $"frame {f}");
            }
        }

        [TestCase(HoMotionBlend.Override)]
        [TestCase(HoMotionBlend.Additive)]
        public void OnlyTheSelectedHumanWristChanges(HoMotionBlend blend)
        {
            var right = actor.GetBoneTransform(Bone.RightHand);
            var left = actor.GetBoneTransform(Bone.LeftHand);
            var foot = actor.GetBoneTransform(Bone.RightFoot);
            part.motion = b;
            player.Seek(1);
            var goal = right.localRotation;
            player.Stop();
            part.motion = a;
            var layer = part.Layer("Wrist", HoMotionMask.RightWrist, blend);
            var strip = layer.Add(b.clip, 0);
            if (blend == HoMotionBlend.Additive) strip.RelativeTo(a.clip);
            layer.SetWeight(Bone.RightHand, .5f);
            layer.muted = true;
            player.Seek(1);
            var original = right.localRotation;
            var other = left.localRotation;
            var fixedFoot = foot.position;
            Assert.Greater(Quaternion.Angle(original, goal), 5);
            layer.muted = false;
            player.Seek(1);
            Assert.Less(Quaternion.Angle(Quaternion.Slerp(original, goal, .5f), right.localRotation), .06f);
            Assert.Less(Quaternion.Angle(other, left.localRotation), .06f);
            Assert.Less(Vector3.Distance(fixedFoot, foot.position), .0001f);
            player.Stop();
            layer.SetWeight(Bone.Hips, 1);
            Assert.Throws<System.InvalidOperationException>(player.Validate);
        }

        [Test]
        public void MatchXZAlignsTravelAtOverlapStartAndRetainsTheSecondPath()
        {
            a.SetPath(new[] { Vector2.zero, Vector2.right, 2 * Vector2.right, 3 * Vector2.right }, 1);
            b.SetPath(new[] { 5 * Vector2.up, 6 * Vector2.up, 7 * Vector2.up, 8 * Vector2.up }, 1);
            part.Cut(a, 0, to: 3);
            var next = part.Cut(b, 2, from: 1, to: 3, matchXZ: true);
            Assert.AreEqual(new Vector2(2, -6), next.offsetXZ);
            var hips = actor.GetBoneTransform(Bone.Hips);
            player.Seek(2.5);
            Assert.AreEqual(2.25f, hips.position.x, .0001f);
            Assert.AreEqual(.25f, hips.position.z, .0001f);
            player.Seek(3.5);
            Assert.AreEqual(2f, hips.position.x, .0001f);
            Assert.AreEqual(1.5f, hips.position.z, .0001f);
        }
    }
}
#endif
