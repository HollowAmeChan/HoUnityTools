using Hollow.HoUnityTools.Editor.MmdMotion;
using Hollow.HoUnityTools.MmdMotion;
using UnityEditor;
using UnityEngine;

namespace Hollow.HoUnityTools.Playback
{
    [InitializeOnLoad, CustomEditor(typeof(HoCameraPlayback))]
    public sealed class HoCameraPlaybackEditor : UnityEditor.Editor
    {
        static HoCameraPlaybackEditor() => HoVmdSequenceBuilder.CameraCreated += Attach;

        private static void Attach(HoVmdSequencePlayer sequence)
        {
            var camera = sequence.CameraPlayer.TargetCamera;
            var component = camera.GetComponent<HoCameraPlayback>();
            if (!component) component = Undo.AddComponent<HoCameraPlayback>(camera.gameObject);
            component.sequence = sequence;
            EditorUtility.SetDirty(component);
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var component = (HoCameraPlayback)target;
            SerializedProperty Field(string key) => serializedObject.FindProperty(key);
            void Draw(string key) => EditorGUILayout.PropertyField(Field(key), true);

            Draw("manual");
            if (Field("manual").boolValue)
                Draw("sourceFrameRate");
            else
            {
                Draw("sequence");
                Draw("detectCuts");
            }
            Draw("cutFrames");
            EditorGUILayout.Space();
            Draw("volume");
            Draw("postTimeline");
            if (Field("postTimeline").objectReferenceValue && !Field("volume").objectReferenceValue)
                EditorGUILayout.HelpBox("请选择包含 Ho 后处理的 Volume。", MessageType.Warning);
            Draw("actorTracks");
            serializedObject.ApplyModifiedProperties();

            if (Application.isPlaying)
            {
                EditorGUILayout.LabelField("时间", component.HasSample ? $"{component.SampledTime.Seconds:F3} 秒" : "等待采样");
                EditorGUILayout.LabelField("后处理绑定", component.HasPostBinding ? "已绑定" : "无");
                EditorGUILayout.LabelField("角色灯绑定", component.LightingBindings.ToString());
                if (GUILayout.Button("重新读取时间表")) component.RefreshBindings();
            }
        }
    }
}
