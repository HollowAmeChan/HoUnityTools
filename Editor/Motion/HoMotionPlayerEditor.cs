using System;
using System.Collections.Generic;
using Hollow.HoUnityTools.Choreography;
using UnityEditor;
using UnityEngine;

namespace Hollow.HoUnityTools.Editor.Choreography
{
    [CustomEditor(typeof(HoMotionPlayer))]
    public sealed class HoMotionPlayerEditor : UnityEditor.Editor
    {
        readonly Dictionary<string, GameObject> choices = new Dictionary<string, GameObject>();
        Transform marker;
        string error;

        public override bool RequiresConstantRepaint() => Application.isPlaying && ((HoMotionPlayer)target).Playing;

        public override void OnInspectorGUI()
        {
            var player = (HoMotionPlayer)target;
            serializedObject.Update();
            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty("choreography"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("playOnEnable"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("loop"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("externallyDriven"));
                if (serializedObject.ApplyModifiedProperties()) error = null;
                if (!player.choreography) return;
                if (GUILayout.Button("同步演员槽")) Run(() => HoMotionBuilder.SyncSlots(player));
                if (player.cast.Count != 0)
                {
                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField("选角", EditorStyles.boldLabel);
                    EditorGUILayout.HelpBox("拖入带 Animator 的 FBX 或预制体。换人会替换该槽生成的实例和适配，保留槽位偏移，可撤销。", MessageType.Info);
                }
                foreach (var slot in player.cast)
                {
                    if (slot == null || string.IsNullOrEmpty(slot.slot)) continue;
                    choices.TryGetValue(slot.slot, out var prefab);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        var label = new GUIContent(slot.slot, slot.actor ? slot.actor.name : "尚未选角");
                        var current = slot.actor ? PrefabUtility.GetCorrespondingObjectFromSource(slot.actor.gameObject) : null;
                        var picked = (GameObject)EditorGUILayout.ObjectField(label, prefab ? prefab : current, typeof(GameObject), false);
                        choices[slot.slot] = picked;
                        using (new EditorGUI.DisabledScope(!picked))
                            if (GUILayout.Button(slot.actor ? "替换" : "绑定", GUILayout.Width(56)))
                            {
                                Run(() => HoMotionBuilder.Cast(player, slot.slot, picked));
                                GUIUtility.ExitGUI();
                            }
                    }
                }
                serializedObject.Update();
                EditorGUILayout.PropertyField(serializedObject.FindProperty("cast"), new GUIContent("场景绑定"), true);
                serializedObject.ApplyModifiedProperties();

                EditorGUILayout.Space();
                marker = (Transform)EditorGUILayout.ObjectField("舞台原点", marker ? marker : player.transform.parent,
                    typeof(Transform), true);
                using (new EditorGUI.DisabledScope(!marker || EditorUtility.IsPersistent(player)))
                    if (GUILayout.Button("整组移到舞台原点")) Run(() =>
                    {
                        if (!marker.gameObject.scene.IsValid() || marker.IsChildOf(player.transform))
                            throw new InvalidOperationException("请选择编舞组外的场景原点。");
                        Undo.SetTransformParent(player.transform, marker, "移动编舞组");
                        Undo.RecordObject(player.transform, "对齐舞台原点");
                        player.Mount(marker);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(player.transform);
                    });
            }
            if (Application.isPlaying && !player.externallyDriven)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(player.Playing ? "暂停" : "播放"))
                        Run(() => { if (player.Playing) player.Pause(); else player.Play(); });
                    if (GUILayout.Button("停止并还原")) Run(player.Stop);
                }
                if (player.IsBound)
                {
                    EditorGUI.BeginChangeCheck();
                    float time = EditorGUILayout.Slider("时间（秒）", (float)player.SampledTime.Seconds, 0, (float)player.Duration);
                    if (EditorGUI.EndChangeCheck()) Run(() => player.Seek(time));
                }
            }

            if (error != null) EditorGUILayout.HelpBox(error, MessageType.Error);
            if (Application.isPlaying || !player.choreography) return;
            try
            {
                player.Validate();
                foreach (var part in player.choreography.parts)
                    if (part.BaseMotion.clip && part.BaseMotion.clip.humanMotion && !part.BaseMotion.HasPath)
                        EditorGUILayout.HelpBox($"{part.slot} 沿用动画位移。换身高后如需保持原队形，请在动作素材采集走位。", MessageType.Warning);
            }
            catch (Exception e) { EditorGUILayout.HelpBox(e.Message, MessageType.Info); }
        }

        void Run(Action action)
        {
            try { action(); error = null; }
            catch (Exception e) { error = e.Message; }
        }
    }
}
