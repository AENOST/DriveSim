// Speaks the instructor's lines from pre-generated clips (ADR-0014). Each line has a key from LessonText.Key, and its
// clip is an MP3 at Assets/DriveSim/Voice/Resources/voice/<language>/<key>.mp3, made by scripts/generate-voice.js
// from packages/sim-contracts/voice/phrases.json. Unity imports them as AudioClips and compresses them per platform.
//
// Compiled only when the project has the Audio module (DRIVESIM_VOICE, set by the asmdef's versionDefines), so a
// project without it still builds - just silently.
//
// A missing clip is not an error: the line is still on screen, and the key is logged once so it is obvious which
// files are still to be made. Voice and text are switched separately (ADR-0014 point 4).
#if DRIVESIM_VOICE
using System.Collections.Generic;
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    [RequireComponent(typeof(AudioSource))]
    public sealed class VoicePlayer : MonoBehaviour
    {
        public TrackRunner Runner;
        [Tooltip("Follows GameSettings.Voice; the learner switches it in the pause menu.")]
        public bool VoiceOn = true;
        [Tooltip("Lines waiting longer than this are dropped: a direction spoken after the junction is worse than none.")]
        public int MaxQueued = 2;

        AudioSource source;
        readonly Queue<string> queue = new Queue<string>();
        readonly HashSet<string> missing = new HashSet<string>();

        void Awake() { source = GetComponent<AudioSource>(); source.playOnAwake = false; Apply(); }
        void OnEnable()
        {
            GameSettings.Changed += Apply;
            if (Runner != null) { Runner.InstructorSaid += OnSaid; Runner.Restarted += Clear; }
        }
        void OnDisable()
        {
            GameSettings.Changed -= Apply;
            if (Runner != null) { Runner.InstructorSaid -= OnSaid; Runner.Restarted -= Clear; }
        }

        void Apply()
        {
            VoiceOn = GameSettings.Voice;
            if (source != null) source.volume = GameSettings.Volume;
            if (!VoiceOn) Clear();   // switched off mid-sentence: stop now, not after the line
        }

        void Clear() { queue.Clear(); if (source != null && source.isPlaying) source.Stop(); }

        void OnSaid(LessonEvent e, string text)
        {
            if (!VoiceOn) return;
            queue.Enqueue(LessonText.Key(e));
            while (queue.Count > MaxQueued) queue.Dequeue();
        }

        void Update()
        {
            if (source.isPlaying || queue.Count == 0) return;
            string key = queue.Dequeue();
            string lang = Runner != null ? Runner.Language : "sv";
            var clip = Resources.Load<AudioClip>("voice/" + lang + "/" + key);
            if (clip == null)
            {
                if (missing.Add(lang + "/" + key)) Debug.Log("Voice: no clip yet for " + key + " (" + lang + ") - run scripts/generate-voice.js");
                return;
            }
            source.clip = clip;
            source.Play();
        }
    }
}
#endif
