using System;
using Hollow.HoUnityTools.MmdMotion;
using HoUrpExtension.CameraOutput;
using HoUrpExtension.CharacterSpecialization;
using UnityEngine;
using UnityEngine.Rendering;
using ImportedCamera = Hollow.HoUnityTools.HoCamera.HoCamera;

namespace Hollow.HoUnityTools.Playback
{
    /// <summary>One owner per output camera. All rendering calls stay in the optional assembly.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Camera)), DefaultExecutionOrder(32750)]
    [AddComponentMenu("HoUnityTools/Ho Camera Playback")]
    public sealed class HoCameraPlayback : MonoBehaviour
    {
        [Serializable]
        public struct ActorTrack
        {
            [InspectorName("角色受光")] public HoCharacterLighting actor;
            [InspectorName("时间表")] public TextAsset timeline;
        }

        [InspectorName("外部脚本提交")] public bool manual;
        [InspectorName("序列播放器"), Tooltip("留空时跟随本机上的 VMD 相机或 HoCamera。")]
        public HoVmdSequencePlayer sequence;
        [InspectorName("自动识别 VMD 切镜")] public bool detectCuts = true;
        [InspectorName("额外切点（源帧）")] public int[] cutFrames = Array.Empty<int>();
        [InspectorName("脚本源帧率"), Min(1)] public float sourceFrameRate = 30;
        [InspectorName("后处理 Volume")] public Volume volume;
        [InspectorName("后处理时间表")] public TextAsset postTimeline;
        [InspectorName("角色受光时间表")] public ActorTrack[] actorTracks = Array.Empty<ActorTrack>();

        private Camera output;
        private HoVmdCameraPlayer vmd;
        private ImportedCamera imported;
        private HoShotHistory history;
        private UnityEngine.Object previousSource, previousTrack;
        private double previousFrame;
        private int overrideFrame = -1;
        private HoShotTransition shot;
        private readonly HoPlaybackBindings bindings = new HoPlaybackBindings();

        public HoPlaybackTime SampledTime => history.Previous;
        public bool HasSample => history.HasSample;
        public bool HasPostBinding => bindings.HasPost;
        public int LightingBindings => bindings.LightingCount;

        private void Reset()
        {
            var player = GetComponentInParent<HoVmdSequencePlayer>();
            if (player && player.CameraPlayer && player.CameraPlayer.TargetCamera == GetComponent<Camera>()) sequence = player;
        }

        private void OnEnable()
        {
            output = GetComponent<Camera>();
            vmd = GetComponent<HoVmdCameraPlayer>();
            imported = GetComponent<ImportedCamera>();
            history = default;
            overrideFrame = -1;
        }

        private void OnDisable()
        {
            bindings.Release();
            history = default;
            previousSource = previousTrack = null;
        }

        /// <summary>Override the VMD decision for this Unity frame, after selecting the final shot.</summary>
        public void OverrideShot(HoShotTransition transition)
        {
            overrideFrame = Time.frameCount;
            shot = transition;
        }

        /// <summary>Recompile edited TextAssets or retry after another binding owner released the camera.</summary>
        public void RefreshBindings() => bindings.Release();

#if UNITY_EDITOR
        /// <summary>Hold the same cues across an asynchronous edit-mode still capture. Dispose on success or cancellation.</summary>
        public IDisposable Preview(HoPlaybackTime time)
        {
            if (Application.isPlaying) throw new InvalidOperationException("Use the playback clock in Play Mode.");
            if (!enabled || !gameObject.activeInHierarchy) return null;
            var preview = new HoPlaybackBindings();
            try
            {
                var camera = GetComponent<Camera>();
                HoCameraHistory.Cut(camera);
                preview.Sample(this, camera, time.VisibleSeconds);
                return preview;
            }
            catch
            {
                preview.Dispose();
                throw;
            }
        }
#endif

        private void LateUpdate()
        {
            if (manual) return;
            var transition = overrideFrame == Time.frameCount ? shot : HoShotTransition.Automatic;
            if (sequence && sequence.isActiveAndEnabled)
            {
                var time = sequence.SampledTime;
                var track = sequence.CameraPlayer;
                if (track && track.TargetCamera != output) track = null;
                Present(time, transition, sequence, track ? track.Animation : null, track,
                    (float)(time.VisibleSeconds * sequence.FrameRate));
            }
            else if (!sequence && vmd && vmd.isActiveAndEnabled && vmd.Animation && vmd.HasAppliedFrame)
            {
                Present(new HoPlaybackTime(vmd.LastAppliedFrame / (double)vmd.FrameRate),
                    transition, vmd, vmd.Animation, vmd, vmd.LastAppliedFrame);
            }
            else if (!sequence && imported && imported.isActiveAndEnabled && imported.Asset && imported.HasAppliedFrame)
            {
                var frame = imported.LastAppliedFrame;
                Present(new HoPlaybackTime((frame - imported.Asset.StartFrame) / (double)imported.Asset.FrameRate),
                    transition, imported, imported.Asset, null, frame);
            }
            else if (history.HasSample)
            {
                bindings.Release();
                history = default;
                previousSource = previousTrack = null;
            }
        }

        /// <summary>External director mode. Submit once after posing the scene and before rendering the output.</summary>
        public void Submit(HoPlaybackTime time, HoShotTransition transition = HoShotTransition.Automatic)
        {
            if (!manual) throw new InvalidOperationException("Select external control before calling Submit.");
            if (!isActiveAndEnabled) return;
            Present(time, transition, this, null, null, time.VisibleSeconds * sourceFrameRate);
        }

        private void Present(HoPlaybackTime time, HoShotTransition transition, UnityEngine.Object source,
            UnityEngine.Object track, HoVmdCameraPlayer cameraTrack, double frame)
        {
            bool changed = previousSource != source ||
                           (transition == HoShotTransition.Automatic && previousTrack != track);
            bool crossing = false;
            if (transition == HoShotTransition.Automatic && history.HasSample && !changed && frame > previousFrame)
            {
                crossing = detectCuts && cameraTrack && cameraTrack.CrossedCut(previousFrame, frame);
                if (!crossing && cutFrames != null)
                    foreach (int cut in cutFrames)
                        if (previousFrame < cut && cut <= frame) { crossing = true; break; }
            }

            if (history.Advance(time, changed ? HoShotTransition.Cut : transition, crossing))
                HoCameraHistory.Cut(output);
            previousSource = source;
            previousTrack = track;
            previousFrame = frame;
            bindings.Sample(this, output, time.VisibleSeconds);
        }
    }
}
