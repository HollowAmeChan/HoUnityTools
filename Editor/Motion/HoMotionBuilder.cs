using System;
using System.Collections.Generic;
using Hollow.HoUnityTools.Choreography;
using Hollow.HoUnityTools.Editor.MmdMotion;
using Hollow.HoUnityTools.MmdMotion;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Hollow.HoUnityTools.Editor.Choreography
{
    public static class HoMotionBuilder
    {
        // Use only the bind transforms and Avatar, never execute scripts on an imported reference model.
        static void CopySkeleton(Transform source, Transform copy)
        {
            foreach (Transform t in source)
            {
                var child = new GameObject(t.name).transform;
                child.SetParent(copy, false);
                child.localPosition = t.localPosition;
                child.localRotation = t.localRotation;
                child.localScale = t.localScale;
                CopySkeleton(t, child);
            }
        }

        public static Animator SourceOf(AnimationClip clip)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GetAssetPath(clip));
            return model ? model.GetComponent<Animator>() : null;
        }

        public static void CapturePath(HoMotionClip motion, Animator reference)
        {
            if (!motion || !motion.clip || !motion.clip.humanMotion || !reference ||
                !reference.avatar || !reference.avatar.isValid || !reference.avatar.isHuman)
                throw new InvalidOperationException("需要 Humanoid 动画与源模型的有效 Avatar。");
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var model = new GameObject("Motion Reference");
                SceneManager.MoveGameObjectToScene(model, scene);
                CopySkeleton(reference.transform, model.transform);
                var actor = model.AddComponent<Animator>();
                actor.avatar = reference.avatar;
                var hips = actor.GetBoneTransform(HumanBodyBones.Hips);
                if (!hips) throw new InvalidOperationException("找不到参考髋骨，请检查 Avatar 与骨架层级。");
                var clip = motion.clip;
                var points = new Vector2[checked((int)Math.Ceiling(clip.length * clip.frameRate - .001f) + 1)];
                using (var sampler = new HoClipSampler(actor, clip))
                {
                    for (int i = 0; i < points.Length; ++i)
                    {
                        sampler.Sample(i / (double)clip.frameRate);
                        var p = hips.position;
                        points[i] = new Vector2(p.x, p.z);
                    }
                }
                Undo.RecordObject(motion, "采集原始走位");
                motion.SetPath(points, clip.frameRate);
                EditorUtility.SetDirty(motion);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        static void RequireEditable(HoMotionPlayer player)
        {
            if (!player || Application.isPlaying || player.IsBound || EditorUtility.IsPersistent(player) ||
                !player.gameObject.scene.IsValid())
                throw new InvalidOperationException("请在编辑模式下选择场景中的播放器，并先停止采样。");
            if (!player.choreography) throw new InvalidOperationException("请选择编舞。");
            player.choreography.Validate();
        }

        public static void SyncSlots(HoMotionPlayer player)
        {
            RequireEditable(player);
            var slots = new List<HoMotionPlayer.Binding>();
            foreach (var part in player.choreography.parts)
                slots.Add(player.Find(part.slot) ?? new HoMotionPlayer.Binding { slot = part.slot });
            foreach (var old in player.cast)
                if (old != null && (old.actor || old.vmd || old.generated) && !slots.Contains(old))
                    throw new InvalidOperationException($"请先处理未匹配的旧演员槽 {old.slot}，或恢复原槽名。");
            Undo.RecordObject(player, "同步演员槽");
            player.cast = slots;
            EditorUtility.SetDirty(player);
        }

        /// <summary>Instantiate a prefab per part. Replacing a generated instance leaves the source prefab untouched.</summary>
        public static Animator Cast(HoMotionPlayer player, string slot, GameObject prefab)
        {
            RequireEditable(player);
            var part = player.choreography.Find(slot) ?? throw new ArgumentException($"没有演员槽 {slot}。");
            var binding = player.Find(slot) ?? throw new InvalidOperationException("请先同步演员槽。");
            if (!prefab || !PrefabUtility.IsPartOfPrefabAsset(prefab) || prefab.transform.parent || !prefab.GetComponent<Animator>())
                throw new InvalidOperationException("请选择根节点带 Animator 的 FBX 或预制体。");
            if (binding.actor && (!binding.generated || !binding.actor.transform.IsChildOf(binding.generated)))
                throw new InvalidOperationException("此槽由手动绑定的演员占用，请先解除绑定。");
            var old = binding.generated;
            if (old && old.parent != player.transform)
                throw new InvalidOperationException("原演员已移出编舞组，请先核对场景绑定。");

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            const string title = "编舞选角";
            Undo.SetCurrentGroupName(title);
            try
            {
                var root = new GameObject(slot);
                Undo.RegisterCreatedObjectUndo(root, title);
                Undo.SetTransformParent(root.transform, player.transform, title);
                root.transform.localPosition = Vector3.zero;
                root.transform.localRotation = Quaternion.identity;
                root.transform.localScale = Vector3.one;
                var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
                Undo.RegisterCreatedObjectUndo(model, title);
                var actor = model.GetComponent<Animator>();
                var motion = part.BaseMotion;
                HoVmdActor driver = null;
                if (motion.vmd)
                {
                    driver = Undo.AddComponent<HoVmdActor>(root);
                    driver.TargetAnimator = actor;
                    driver.ReferenceRigAsset = motion.referencePmx;
                    driver.MotionClip = motion.vmd;
                    driver.ExpressionClip = motion.expression;
                    driver.FrameRate = motion.FrameRate;
                    HoVmdSequenceBuilder.ConfigureActor(driver);
                }
                var next = new HoMotionPlayer.Binding { slot = slot, actor = actor, vmd = driver, generated = root.transform };
                HoMotionPerformer.Check(player.transform, next, part);
                if (old)
                {
                    root.transform.localPosition = old.localPosition;
                    root.transform.localRotation = old.localRotation;
                    root.transform.localScale = old.localScale;
                    root.transform.SetSiblingIndex(old.GetSiblingIndex());
                    Undo.DestroyObjectImmediate(old.gameObject);
                }
                Undo.RecordObject(player, title);
                player.cast[player.cast.IndexOf(binding)] = next;
                PrefabUtility.RecordPrefabInstancePropertyModifications(player);
                EditorUtility.SetDirty(player);
                Undo.CollapseUndoOperations(group);
                return actor;
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                throw;
            }
        }
    }
}
