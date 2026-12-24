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
        // Waiting lines and their LessonText.Priority. A newer line drops waiting ones that matter no more than it,
        // and cuts off the one being spoken if that one matters no more either - so a new direction is heard now,
        // not after "Bra." or after the direction it replaces (Kirill, 2026-12-09).
        readonly List<KeyValuePair<string, int>> queue = new List<KeyValuePair<string, int>>();
        int playingPriority = -1;
        readonly HashSet<string> missing = new HashSet<string>();

        void Awake() { source = GetComponent<AudioSource>(); source.playOnAwake = false; Apply(); }
        void OnEnable()
        {
            GameSettings.Changed += Apply;
            if (Runner != null) { Runner.InstructorSaid += OnSaid; Runner.Restarted += Clear; Runner.VoiceSpeaking = Speaking; Runner.VoiceHas = Has; }
        }
        void OnDisable()
        {
            GameSettings.Changed -= Apply;
            if (Runner != null) { Runner.InstructorSaid -= OnSaid; Runner.Restarted -= Clear; Runner.VoiceSpeaking = null; Runner.VoiceHas = null; }
        }

        void Apply()
        {
            VoiceOn = GameSettings.Voice;
            if (source != null) source.volume = GameSettings.Volume;
            if (!VoiceOn) Clear();   // switched off mid-sentence: stop now, not after the line
        }

        bool Speaking() { return VoiceOn && (source.isPlaying || queue.Count > 0); }
        bool Has(string key) { return VoiceOn && Clip(key) != null; }
        AudioClip Clip(string key) { return Resources.Load<AudioClip>("voice/" + (Runner != null ? Runner.Language : "sv") + "/" + key); }

        void Clear() { queue.Clear(); if (source != null && source.isPlaying) source.Stop(); }

        void OnSaid(LessonEvent e, string text)
        {
            if (!VoiceOn) return;
            int p = LessonText.Priority(e);
            queue.RemoveAll(q => q.Value <= p);
            queue.Add(new KeyValuePair<string, int>(LessonText.Key(e), p));
            while (queue.Count > MaxQueued) queue.RemoveAt(0);
            if (source.isPlaying && p >= playingPriority) source.Stop();
        }

        void OnDestroy() { DriverCockpit.TeacherTalks = false; }

        void Update()
        {
            DriverCockpit.TeacherTalks = source.isPlaying;   // the one in the passenger seat moves with it
            if (source.isPlaying || queue.Count == 0) return;
            string key = queue[0].Key; playingPriority = queue[0].Value; queue.RemoveAt(0);
            string lang = Runner != null ? Runner.Language : "sv";
            var clip = Clip(key);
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
