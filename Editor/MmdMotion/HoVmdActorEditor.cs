using System;
using Hollow.HoUnityTools.MmdMotion;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Hollow.HoUnityTools.Editor.MmdMotion
{
    [CustomEditor(typeof(HoVmdActor))]
    public sealed class HoVmdActorEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var actor = (HoVmdActor)target;
            EditorGUILayout.HelpBox("跟随序列的时间。每个角色使用独立的模型、动作和表情。主相机与音乐由序列管理。", MessageType.Info);
            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                DrawDefaultInspector();
                if (GUILayout.Button(actor.Body ? "重新生成角色适配" : "生成角色适配"))
                {
                    try
                    {
                        Undo.RegisterFullObjectHierarchyUndo(actor.gameObject, "生成角色适配");
                        if (actor.TargetAnimator)
                            Undo.RegisterFullObjectHierarchyUndo(actor.TargetAnimator.gameObject, "生成角色适配");
                        HoVmdSequenceBuilder.ConfigureActor(actor);
                        EditorSceneManager.MarkSceneDirty(actor.gameObject.scene);
                    }
                    catch (Exception ex) { Debug.LogError(ex.Message, actor); }
                }
                using (new EditorGUI.DisabledScope(!actor.Body))
                {
                    if (GUILayout.Button("更新动作与表情（保留适配）"))
                    {
                        Undo.RegisterFullObjectHierarchyUndo(actor.gameObject, "更新动作与表情");
                        actor.ApplySources();
                        EditorSceneManager.MarkSceneDirty(actor.gameObject.scene);
                    }
                }
            }
        }
    }
}
