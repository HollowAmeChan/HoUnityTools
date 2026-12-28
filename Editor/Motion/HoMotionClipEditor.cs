using System;
using System.IO;
using System.Linq;
using Hollow.HoUnityTools.Choreography;
using UnityEditor;
using UnityEngine;

namespace Hollow.HoUnityTools.Editor.Choreography
{
    [CustomEditor(typeof(HoMotionClip))]
    public sealed class HoMotionClipEditor : UnityEditor.Editor
    {
        Animator reference;
        string message;

        public override void OnInspectorGUI()
        {
            var motion = (HoMotionClip)target;
            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                if (DrawDefaultInspector()) { message = null; reference = null; }
                if (motion.clip && motion.clip.humanMotion)
                {
                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField("水平走位", motion.HasPath ? $"{motion.PathCount} 个采样点" : "跟随动画");
                    var source = reference ? reference : HoMotionBuilder.SourceOf(motion.clip);
                    var model = (GameObject)EditorGUILayout.ObjectField("参考模型", source ? source.gameObject : null, typeof(GameObject), false);
                    if (model != (source ? source.gameObject : null)) reference = model ? model.GetComponent<Animator>() : null;
                    using (new EditorGUI.DisabledScope(!model))
                        if (GUILayout.Button("从源模型采集走位"))
                        {
                            try { HoMotionBuilder.CapturePath(motion, model.GetComponent<Animator>()); message = null; }
                            catch (Exception e) { message = e.Message; }
                        }
                }
                if (serializedObject.FindProperty("path").arraySize > 0 && GUILayout.Button("清除走位"))
                {
                    Undo.RecordObject(motion, "清除走位");
                    motion.ClearPath();
                    EditorUtility.SetDirty(motion);
                }
            }
            if (message != null) EditorGUILayout.HelpBox(message, MessageType.Error);
            try { motion.Validate(); }
            catch (Exception e) { EditorGUILayout.HelpBox(e.Message, MessageType.Info); }
        }

        [MenuItem("HoUnityTools/动作/从所选动画新建编舞")]
        static void CreateFromSelection()
        {
            try
            {
                var sources = Selection.objects.Select(Resolve).Distinct().OrderBy(x => x.name, StringComparer.Ordinal).ToArray();
                if (sources.Length == 0) throw new InvalidOperationException("请在 Project 里选择 FBX、动画片段或动作素材。");
                string path = EditorUtility.SaveFilePanelInProject("新建编舞", "Choreography", "asset", "选择保存位置");
                if (string.IsNullOrEmpty(path)) return;
                Selection.activeObject = CreateDance(sources, path);
            }
            catch (Exception e) { EditorUtility.DisplayDialog("新建编舞", e.Message, "确定"); }
        }

        static UnityEngine.Object Resolve(UnityEngine.Object source)
        {
            if (source is HoMotionClip || source is AnimationClip) return source;
            var path = AssetDatabase.GetAssetPath(source);
            if (source is GameObject && !string.IsNullOrEmpty(path))
            {
                var clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                    .Where(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal)).ToArray();
                if (clips.Length == 1) return clips[0];
            }
            throw new InvalidOperationException($"请展开 {source.name} 选择具体动画片段。VMD 请先建动作素材，配对参考 PMX。");
        }

        public static HoChoreography CreateDance(UnityEngine.Object[] sources, string path)
        {
            if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/", StringComparison.Ordinal) ||
                !path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase) || File.Exists(path))
                throw new ArgumentException("请选择 Assets 下尚未使用的 .asset 路径。", nameof(path));
            var dance = CreateInstance<HoChoreography>();
            foreach (var input in sources)
            {
                var source = Resolve(input);
                var motion = source as HoMotionClip;
                if (!motion)
                {
                    motion = CreateInstance<HoMotionClip>();
                    motion.clip = (AnimationClip)source;
                    var rig = HoMotionBuilder.SourceOf(motion.clip);
                    if (motion.clip.humanMotion && rig) HoMotionBuilder.CapturePath(motion, rig);
                }
                string key = source.name.Trim();
                if (string.IsNullOrEmpty(key)) key = "Actor";
                string id = key;
                for (int i = 2; dance.Find(id) != null; ++i) id = $"{key}_{i}";
                dance.parts.Add(new HoChoreography.Part { slot = id, motion = motion });
            }
            dance.Validate();
            string prefix = path.Substring(0, path.Length - ".asset".Length);
            for (int i = 0; i < dance.parts.Count; ++i)
            {
                var motion = dance.parts[i].motion;
                if (!AssetDatabase.Contains(motion))
                    AssetDatabase.CreateAsset(motion, AssetDatabase.GenerateUniqueAssetPath($"{prefix}_{i + 1:D2}.asset"));
            }
            AssetDatabase.CreateAsset(dance, path);
            AssetDatabase.SaveAssets();
            return dance;
        }
    }

    [CustomEditor(typeof(HoChoreography))]
    public sealed class HoChoreographyEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                DrawDefaultInspector();
                var dance = (HoChoreography)target;
                try { dance.Validate(); }
                catch (Exception e) { EditorGUILayout.HelpBox(e.Message, MessageType.Info); return; }
                foreach (var part in dance.parts)
                    if (part.sequence.Count != 0 || part.layers.Count != 0)
                        EditorGUILayout.LabelField(part.slot, (part.sequence.Count > 0
                            ? $"主轨 {part.sequence.Count} 段（优先于单动作）"
                            : "单动作") + $"，局部 {part.layers.Count} 层");
                if (!GUILayout.Button("在场景中新建编舞组")) return;
                var root = new GameObject(dance.name);
                Undo.RegisterCreatedObjectUndo(root, "新建编舞组");
                var player = Undo.AddComponent<HoMotionPlayer>(root);
                player.choreography = dance;
                HoMotionBuilder.SyncSlots(player);
                Selection.activeGameObject = root;
            }
        }
    }
}
