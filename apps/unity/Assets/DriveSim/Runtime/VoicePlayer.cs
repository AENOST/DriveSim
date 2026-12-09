// Speaks the instructor's lines from pre-generated clips (ADR-0014). Each line has a key from LessonText.Key,
// and the clip lives at Assets/StreamingAssets/voice/<language>/<key>.ogg. The full list of keys and what each
// one says is packages/sim-contracts/voice/phrases.json - that is the script to generate the audio from.
//
// Compiled only when the project has the Audio and Unity Web Request Audio modules (DRIVESIM_VOICE, set by the
// asmdef's versionDefines), so a project without them still builds - just silently.
//
// A missing clip is not an error: the line is still on screen, and the key is logged once so it is obvious
// which files are still to be made. Voice and text are switched separately (ADR-0014 point 4).
#if DRIVESIM_VOICE
using System.Collections;
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;
using UnityEngine;
using UnityEngine.Networking;

namespace DriveSim.Game
{
    [RequireComponent(typeof(AudioSource))]
    public sealed class VoicePlayer : MonoBehaviour
    {
        public TrackRunner Runner;
        public bool VoiceOn = true;
        [Tooltip("Lines waiting longer than this are dropped: a direction spoken after the junction is worse than none.")]
        public int MaxQueued = 2;

        AudioSource source;
        readonly Queue<string> queue = new Queue<string>();
        readonly HashSet<string> missing = new HashSet<string>();
        readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();
        bool busy;

        void Awake() { source = GetComponent<AudioSource>(); source.playOnAwake = false; }
        void OnEnable() { if (Runner != null) Runner.InstructorSaid += OnSaid; }
        void OnDisable() { if (Runner != null) Runner.InstructorSaid -= OnSaid; }

        void OnSaid(LessonEvent e, string text)
        {
            if (!VoiceOn) return;
            queue.Enqueue(LessonText.Key(e));
            while (queue.Count > MaxQueued) queue.Dequeue();
        }

        void Update()
        {
            if (busy || source.isPlaying || queue.Count == 0) return;
            StartCoroutine(Play(queue.Dequeue()));
        }

        IEnumerator Play(string key)
        {
            busy = true;
            AudioClip clip;
            if (!cache.TryGetValue(key, out clip) && !missing.Contains(key))
            {
                string lang = Runner != null ? Runner.Language : "sv";
                string path = Path.Combine(Application.streamingAssetsPath, "voice", lang, key + ".ogg");
                // Android packs StreamingAssets into the APK, where it is already a URL; everywhere else it is a path.
                string url = path.Contains("://") ? path : "file://" + path;
                using (var req = UnityWebRequestMultimedia.GetAudioClip(url, AudioType.OGGVORBIS))
                {
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success) { clip = DownloadHandlerAudioClip.GetContent(req); cache[key] = clip; }
                    else { missing.Add(key); Debug.Log("Voice: no clip yet for " + key + " (" + lang + ")"); }
                }
            }
            if (clip != null) { source.clip = clip; source.Play(); }
            busy = false;
        }
    }
}
#endif
