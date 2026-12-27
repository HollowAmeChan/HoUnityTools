using System;
using System.Collections.Generic;
using Hollow.HoUnityTools.Playback;
using UnityEngine;
using Hollow.HoUnityTools.PlaySpeed;

namespace Hollow.HoUnityTools.MmdMotion
{
    /// <summary>Scaled game time drives body, expressions, camera and audio. Supports deterministic offline sampling.</summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(29000)]
    [AddComponentMenu("HoUnityTools/MMD/VMD Sequence Player")]
    public sealed class HoVmdSequencePlayer : HoVmdActor
    {
        [SerializeField, InspectorName("其他角色")] private List<HoVmdActor> additionalActors = new List<HoVmdActor>();
        [SerializeField, InspectorName("镜头 VMD")] private HoVmdAnimation cameraClip;
        [SerializeField, InspectorName("BGM")] private AudioClip soundtrack;
        [SerializeField, InspectorName("BGM 时间偏移（秒）")]
        [Tooltip("正值延后音乐，负值提前音乐。动作、表情和运镜的时间不变。")]
        private float soundtrackTimeOffset;
        [SerializeField, InspectorName("镜头播放器")] private HoVmdCameraPlayer cameraPlayer;
        [SerializeField, InspectorName("音乐")] private AudioSource music;
        [SerializeField, Min(0), InspectorName("时长（秒，0 为自动）")] private float duration;
        [SerializeField, InspectorName("运行时播放")] private bool playOnEnable = true;
        [SerializeField, InspectorName("循环")] private bool loop;
        [SerializeField, Min(0), InspectorName("当前时间（秒）")] private float currentTime;
        [SerializeField, InspectorName("正在播放")] private bool playing;
        private float preparationRemaining;
        private bool audioStarted;
        private bool audioPaused;
        private float appliedSoundtrackTimeOffset;
        private AudioSource controlledMusic;
        private float originalMusicPitch;
        // AudioSource cannot follow the panel's full 0..100 range. Outside its
        // positive pitch range, keep sampling the animation and pause the audio.
        private const float MaxAudioPitch = 3f;
        private const float AudioSyncTolerance = .1f;
        private double externalSeconds;
        private double clock;
        private uint revision;
        private bool castReady;
        public HoPlaybackTime SampledTime { get; private set; }

        private bool externallyDriven;
        public bool ExternallyDriven
        {
            get => externallyDriven;
            set
            {
                if (externallyDriven == value) return;
                externallyDriven = value;
                ResetCast();
                if (value) HoPlaySpeedControl.Release(this);
                else RequestPlaybackSpeed();
            }
        }
        public float ExternalTime { get => (float)externalSeconds; set => ExternalSeconds = value; }
        public double ExternalSeconds
        {
            get => externalSeconds;
            set => externalSeconds = new HoPlaybackTime(value).Seconds;
        }
        public void SetExternalFrame(long frame, int fpsNumerator, int fpsDenominator = 1) =>
            ExternalSeconds = HoPlaybackTime.ToSeconds(frame, fpsNumerator, fpsDenominator);

        public HoVmdAnimation CameraClip { get => cameraClip; set => cameraClip = value; }
        public AudioClip Soundtrack { get => soundtrack; set => soundtrack = value; }
        public float SoundtrackTimeOffset { get => soundtrackTimeOffset; set => soundtrackTimeOffset = value; }
        public HoVmdCameraPlayer CameraPlayer { get => cameraPlayer; set => cameraPlayer = value; }
        public AudioSource Music
        {
            get => music;
            set
            {
                if (music == value) return;
                ReleaseMusic();
                music = value;
            }
        }
        public int ActorCount => 1 + additionalActors.Count;
        public IEnumerable<HoVmdActor> Actors
        {
            get
            {
                yield return this;
                foreach (var actor in additionalActors)
                    if (actor && !(actor is HoVmdSequencePlayer)) yield return actor;
            }
        }

        public HoVmdActor GetActor(int index) => index == 0 ? this : additionalActors[index - 1];

        public void AddActor(HoVmdActor actor)
        {
            if (!actor) throw new ArgumentNullException(nameof(actor));
            if (!CanAdd(actor, ActorCount))
                throw new InvalidOperationException("An actor must belong to one sequence and own its own rig.");
            additionalActors.Add(actor);
            if (castReady) Attach(actor);
        }

        public bool RemoveActor(HoVmdActor actor)
        {
            if (!additionalActors.Remove(actor)) return false;
            if (actor && actor.Owner == this) actor.Owner = null;
            return true;
        }

        bool CanAdd(HoVmdActor actor, int before)
        {
            if (actor is HoVmdSequencePlayer || (actor.Owner && actor.Owner != this)) return false;
            for (int i = 0; i < before; ++i)
            {
                var other = GetActor(i);
                if (!other) continue;
                if (actor == other || (actor.TargetAnimator && actor.TargetAnimator == other.TargetAnimator) ||
                    (actor.Body && (actor.Body == other.Body || actor.Body == other.Face)) ||
                    (actor.Face && (actor.Face == other.Body || actor.Face == other.Face)) ||
                    (actor.Retargeter && actor.Retargeter == other.Retargeter)) return false;
            }
            return true;
        }

        void Attach(HoVmdActor actor)
        {
            actor.Owner = this;
            actor.ResetActor();
            actor.HoldPlayers();
        }

        void ResetCast()
        {
            for (int i = 0; i < ActorCount; ++i)
            {
                var actor = GetActor(i);
                if (actor && (i == 0 || actor.Owner == this)) actor.ResetActor();
            }
        }

        public float PreparationDuration
        {
            get
            {
                float longest = LeadIn;
                foreach (var actor in additionalActors)
                    if (actor && actor.isActiveAndEnabled) longest = Mathf.Max(longest, actor.LeadIn);
                return longest;
            }
        }
        public float CurrentTime => currentTime;
        public bool Playing
        {
            get => playing;
            set
            {
                bool wasPlaying = playing;
                playing = value;
                if (!value)
                {
                    PauseMusic();
                    HoPlaySpeedControl.Release(this);
                }
                else if (!wasPlaying) RequestPlaybackSpeed();
            }
        }
        public float Duration
        {
            get
            {
                if (duration > 0) return duration;
                if (music != null && music.clip != null) return music.clip.length + Mathf.Max(0, soundtrackTimeOffset);
                float longest = MotionDuration;
                foreach (var actor in additionalActors)
                    if (actor && actor.isActiveAndEnabled) longest = Mathf.Max(longest, actor.MotionDuration);
                return longest;
            }
            set => duration = Mathf.Max(0, value);
        }

        private void OnEnable()
        {
            for (int i = 1; i < ActorCount; ++i)
            {
                var actor = GetActor(i);
                if (actor && !CanAdd(actor, i))
                {
                    Debug.LogError("其他角色重复、共用骨架或已由其他序列管理。请检查角色列表。", this);
                    enabled = false;
                    return;
                }
            }
            castReady = true;
            for (int i = 0; i < ActorCount; ++i)
                if (GetActor(i)) Attach(GetActor(i));
            playing = playOnEnable;
            preparationRemaining = PreparationDuration;
            clock = currentTime;
            ++revision;
            SampledTime = new HoPlaybackTime(clock, revision);
            audioStarted = false;
            audioPaused = false;
            if (cameraPlayer != null) cameraPlayer.Playing = false;
            RequestPlaybackSpeed();
        }

        private void RequestPlaybackSpeed()
        {
            if (Application.isPlaying && isActiveAndEnabled && playing && !ExternallyDriven)
                HoPlaySpeedControl.SetOverride(this, 1f, lockPanel: true);
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying) return;
            if (ExternallyDriven)
            {
                ReleaseMusic();
                Evaluate(externalSeconds);
                return;
            }
            if (!playing)
            {
                // A child player can be re-enabled while this sequence is paused.
                // Its own play-on-enable flag must never advance the paused show.
                HoldPlayers();
                foreach (var actor in additionalActors)
                    if (actor && actor.Owner == this) actor.HoldPlayers();
                if (cameraPlayer) cameraPlayer.Playing = false;
                PauseMusic();
                return;
            }
            if (preparationRemaining > 0)
            {
                Evaluate(-preparationRemaining);
                preparationRemaining -= Time.deltaTime;
                return;
            }
            // AudioSource.time advances independently of Time.timeScale. Using it
            // as the master clock cancels slow motion (and even timeScale = 0)
            // whenever a soundtrack is present. Audio follows the scaled clock.
            double nextTime = clock + Time.deltaTime;
            float end = Duration;
            if (end > 0 && nextTime >= end)
            {
                if (loop)
                {
                    nextTime %= end;
                    ++revision;
                }
                else { nextTime = end; Playing = false; }
            }
            Evaluate(nextTime);
            if (playing) UpdateMusic();
            else PauseMusic();
        }

        private void UpdateMusic()
        {
            if (controlledMusic != music)
            {
                ReleaseMusic();
                if (music != null)
                {
                    controlledMusic = music;
                    originalMusicPitch = music.pitch;
                }
            }
            if (music == null || music.clip == null) return;

            float speed = Time.timeScale;
            float audioTime = currentTime - soundtrackTimeOffset;
            if (speed <= 0 || speed > MaxAudioPitch || audioTime < 0 || audioTime >= music.clip.length)
            {
                PauseMusic();
                return;
            }

            music.pitch = speed;
            if (!audioStarted)
            {
                music.time = audioTime;
                music.Play();
                audioStarted = true;
            }
            else if (audioPaused)
            {
                music.time = audioTime;
                music.UnPause();
                if (!music.isPlaying) music.Play();
            }
            else if (!music.isPlaying)
            {
                // A loop can wrap after the AudioSource has reached its end.
                music.time = audioTime;
                music.Play();
            }
            else if (!Mathf.Approximately(appliedSoundtrackTimeOffset, soundtrackTimeOffset) ||
                     Mathf.Abs(music.time - audioTime) > AudioSyncTolerance)
            {
                music.time = audioTime;
            }
            appliedSoundtrackTimeOffset = soundtrackTimeOffset;
            audioPaused = false;
        }

        private void PauseMusic()
        {
            if (controlledMusic == null || !audioStarted || audioPaused) return;
            controlledMusic.Pause();
            audioPaused = true;
        }

        private void ReleaseMusic()
        {
            if (controlledMusic != null)
            {
                controlledMusic.Stop();
                controlledMusic.pitch = originalMusicPitch;
                controlledMusic = null;
            }
            audioStarted = false;
            audioPaused = false;
        }

        public void Sample(float seconds) => Evaluate(Math.Max(0, seconds));
        public void SamplePreparation(float elapsedSeconds) => Evaluate(Math.Min(0, elapsedSeconds - PreparationDuration));

        /// <summary>Call for a deliberate seek, including a short forward jump. Normal frame steps use Evaluate.</summary>
        public void Seek(double seconds)
        {
            ExternalSeconds = seconds;
            ++revision;
            preparationRemaining = (float)Math.Max(0, -seconds);
            ResetCast();
            Evaluate(seconds);
        }

        // Apply every pose once, then resolve the camera against the finished cast.
        public void Evaluate(double seconds) => Evaluate(seconds, Application.isPlaying);

        public void Evaluate(double seconds, bool solveIk)
        {
            var stamp = new HoPlaybackTime(seconds, revision);
            clock = stamp.VisibleSeconds;
            currentTime = (float)clock;
            SampleActor(seconds, solveIk);
            foreach (var actor in additionalActors)
                if (actor && actor.isActiveAndEnabled && (castReady ? actor.Owner == this : !(actor is HoVmdSequencePlayer)))
                    actor.SampleActor(seconds, solveIk);
            if (cameraPlayer)
            {
                cameraPlayer.Playing = false;
                cameraPlayer.ApplyAtFrame((float)(clock * FrameRate));
            }
            SampledTime = stamp;
        }

        public void Restart()
        {
            currentTime = 0;
            clock = 0;
            ++revision;
            preparationRemaining = PreparationDuration;
            ResetCast();
            audioStarted = false;
            audioPaused = false;
            playing = true;
            RequestPlaybackSpeed();
            if (music != null) music.Stop();
        }

        public override void ApplySources()
        {
            base.ApplySources();
            foreach (var actor in additionalActors)
                if (actor && !(actor is HoVmdSequencePlayer)) actor.ApplySources();
            ++revision;
            if (cameraPlayer != null) cameraPlayer.Animation = cameraClip;
            if (music != null) music.clip = soundtrack;
        }

        private void OnDisable()
        {
            ResetCast();
            castReady = false;
            for (int i = 0; i < ActorCount; ++i)
            {
                var actor = GetActor(i);
                if (actor && actor.Owner == this) actor.Owner = null;
            }
            HoPlaySpeedControl.Release(this);
            ReleaseMusic();
            if (music != null) music.Stop();
        }
    }
}
