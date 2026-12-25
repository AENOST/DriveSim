// The learner's own car, heard (Kirill, 2026-12-24: "Can you also add car sound?", "and also like blinkers, turning on some
// buttons and stuff like that"). The engine follows the same revs as the rev counter (CarEngine) and the accelerator; road,
// wind, rain and brakes follow the speed; the blinker ticks with its lamps; the stalk, the light switch and the gear
// lever click, and the starter turns when the learner presses the start button. Lower while the teacher speaks. How loud and at what pitch is decided in SimCore (CarSoundMix), tested there.
//
// The clips are CC0 recordings of real cars, or made by us (ASSETS.md says which). Pausing silences all of
// it through AudioListener.pause, as it does the teacher. Traffic makes no sound yet.
//
// Compiled only when the project has the Audio module (DRIVESIM_VOICE, like VoicePlayer).
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed class CarSound : MonoBehaviour
    {
        public TrackRunner Runner;

        static CarSound current;
        /// <summary>A soft click for a button in a menu. Heard while paused too.</summary>
        public static void MenuClick()
        {
#if DRIVESIM_VOICE
            if (current != null && current.menu != null) current.menu.PlayOneShot(current.clipMenu, 0.35f * GameSettings.CarVolume);
#endif
        }

        void OnEnable() { current = this; }
        void OnDisable() { if (current == this) current = null; }

#if DRIVESIM_VOICE
        // ---- how loud against each other, by ear: 1 is as the clip was made
        const float StartLevel = 0.55f, TickLevel = 0.34f, StalkLevel = 0.30f, SwitchLevel = 0.40f, GearLevel = 0.45f;

        const string Made = "DriveSim/Sounds/", Recorded = "DriveSim/CC0/Sounds/";
        readonly CarSoundMix mix = new CarSoundMix(); readonly BlinkerSound relay = new BlinkerSound();

        /// <summary>One view's row of engine recordings. They start together and keep running, so they stay in step.</summary>
        sealed class EngineRow
        {
            public readonly AudioSource[] On = new AudioSource[6], Off = new AudioSource[6];
            bool playing; float quiet;

            public void Set(double[] on, double[] off, double[] pitch, float volume, float dt)
            {
                double sum = 0; for (int i = 0; i < 6; i++) sum += on[i] + off[i];
                quiet = sum * volume > 0.0005 ? 0f : quiet + dt;
                if (quiet > 0.4f) { if (playing) Each(s => s.Stop()); playing = false; return; }
                for (int i = 0; i < 6; i++) { Put(On[i], on[i] * volume, pitch[i]); Put(Off[i], off[i] * volume, pitch[i]); }
                if (playing) return;
                double at = AudioSettings.dspTime + 0.05; Each(s => { s.timeSamples = 0; s.PlayScheduled(at); }); playing = true;
            }

            void Each(System.Action<AudioSource> act) { foreach (var row in new[] { On, Off }) foreach (var s in row) if (s != null) act(s); }
            static void Put(AudioSource s, double volume, double pitch) { if (s == null) return; s.volume = (float)volume; s.pitch = (float)pitch; }
        }

        EngineRow inside, outside;
        AudioSource roadIn, roadOut, wet, wind, rain, brake, squeal, starter, effects, menu;
        AudioClip clipTick, clipTock, clipStalk, clipSwitch, clipGear, clipMenu, clipThud, clipCrashIn, clipCrashOut;
        bool ready, synced, lights, reverse, parked, cranked;

        void Awake()
        {
            inside = Row("in", CarSoundMix.InsideRpm); outside = Row("out", CarSoundMix.OutsideRpm);
            roadIn = Loop(Recorded + "road_in"); rain = Loop(Recorded + "rain"); squeal = Loop(Recorded + "squeal");
            roadOut = Loop(Made + "road_out"); wet = Loop(Made + "wet"); wind = Loop(Made + "wind"); brake = Loop(Made + "brake");
            starter = Source(Recorded + "start", false, 60); effects = Source(null, false, 40); menu = Source(null, false, 40); menu.ignoreListenerPause = true;
            clipTick = Clip(Recorded + "tick"); clipTock = Clip(Recorded + "tock"); clipStalk = Clip(Recorded + "stalk");
            clipSwitch = Clip(Recorded + "switch"); clipGear = Clip(Recorded + "gear"); clipMenu = Clip(Recorded + "menu");
            clipThud = Clip(Recorded + "thud"); clipCrashIn = Clip(Recorded + "crash_in"); clipCrashOut = Clip(Recorded + "crash_out");
            ready = true;
        }

        void Start() { if (Runner != null) Runner.Crashed += Hear; }
        void OnDestroy() { if (Runner != null) Runner.Crashed -= Hear; }
        void Hear(Crash c) { Crash(c.ImpactKmh, c.Hard); }

        EngineRow Row(string view, int[] rpm)
        {
            var row = new EngineRow();
            for (int i = 0; i < rpm.Length; i++)
            {
                string name = Recorded + "engine_" + view + "_" + rpm[i];
                row.On[i] = Source(i == 0 ? name : name + "_on", true, 150);
                if (i > 0) row.Off[i] = Source(name + "_off", true, 150);   // idling is idling: nothing to pull
            }
            return row;
        }

        AudioSource Loop(string clip) { return Source(clip, true, 180); }

        /// <summary>A lower number is more important. The teacher has 128, the default: should a phone run out of voices, the
        /// engine and the road give way first.</summary>
        AudioSource Source(string clip, bool loop, int priority)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false; s.loop = loop; s.priority = priority; s.spatialBlend = 0f; s.dopplerLevel = 0f; s.volume = loop ? 0f : 1f;
            if (clip != null) s.clip = Clip(clip);
            return s;
        }

        static AudioClip Clip(string path)
        {
            var c = Resources.Load<AudioClip>(path);
            if (c == null) Debug.LogWarning("Car sound missing: Resources/" + path);
            return c;
        }

        void Update()
        {
            if (!ready || Runner == null) return;
            var sim = Runner.Sim; var controls = Runner.Controls;
            bool driving = sim != null && !Runner.Waiting && !Runner.Over && !Runner.Introducing && !Runner.Paused;
            float volume = GameSettings.CarVolume;
            var now = new CarSoundInput { Silent = !driving, Inside = GameSettings.View == CameraView.Driver, TeacherTalks = Runner.VoiceSpeaking != null && Runner.VoiceSpeaking() };
            if (sim != null)
            {
                if (driving) CarEngine.Follow(Runner);
                var e = CarEngine.Engine; var ego = sim.Ego;
                bool braking = controls != null && (controls.Current.Brake > 0.05 || controls.InstructorBraking);
                now.Rpm = e.Rpm; now.Load = e.Load; now.Running = e.Running; now.Gear = e.Gear; now.SpeedMps = ego.Speed;
                now.DecelMps2 = braking ? Mathf.Abs((float)ego.Accel) : 0; now.Rain = Runner.Step != null && Runner.Step.Weather == Weather.Rain;
            }
            if (Runner.Paused) return;   // everything stands still, and carries on from there
            mix.Step(now, Time.deltaTime);

            float loud = volume;
            inside.Set(mix.InOn, mix.InOff, mix.InPitch, loud, Time.deltaTime); outside.Set(mix.OutOn, mix.OutOff, mix.OutPitch, loud, Time.deltaTime);
            Play(roadIn, mix.RoadIn * loud, mix.RoadPitch); Play(roadOut, mix.RoadOut * loud, mix.RoadPitch); Play(wet, mix.Wet * loud, 1); Play(wind, mix.Wind * loud, 1);
            Play(rain, mix.RainOn * loud, 1); Play(brake, mix.Brake * loud, 1); Play(squeal, mix.Squeal * loud, 1);

            float fx = (float)mix.Effects * volume;
            if (!driving) { cranked = false; synced = false; if (starter.isPlaying) starter.volume = fx * StartLevel; relay.Step(controls != null ? controls.Indicator : Indicator.Off, Time.time); return; }
            // The start button: once, as the starter motor begins to turn.
            if (Runner.EngineSeconds < 0f) cranked = false;
            else if (!CarEngine.Engine.Running && !cranked) { cranked = true; if (starter.clip != null) starter.Play(); }
            starter.volume = fx * StartLevel;
            if (controls == null) return;
            // The first moment of a drive only notes how the switches stand.
            if (!synced) { synced = true; lights = controls.LightsOn; reverse = controls.Reverse; parked = Runner.CarStep != CarStartStep.Drive; }
            if (controls.LightsOn != lights) { lights = controls.LightsOn; Hit(clipSwitch, fx * SwitchLevel); }
            bool inPark = Runner.CarStep != CarStartStep.Drive;
            if (controls.Reverse != reverse || inPark != parked) { reverse = controls.Reverse; parked = inPark; Hit(clipGear, fx * GearLevel); }
            relay.Step(controls.Indicator, Time.time);
            if (relay.Stalk) Hit(clipStalk, fx * StalkLevel);
            if (relay.Tick) Hit(clipTick, fx * TickLevel); else if (relay.Tock) Hit(clipTock, fx * TickLevel * 0.8f);
        }

        /// <summary>The car hits something: a soft thud for a light touch, the dull crunch of a real crash for a hard one.</summary>
        public void Crash(double impactKmh, bool hard)
        {
            float k = Mathf.Clamp01((float)impactKmh / 50f), volume = GameSettings.CarVolume * (hard ? 0.45f + 0.45f * k : 0.25f + 0.5f * k);
            Hit(!hard ? clipThud : GameSettings.View == CameraView.Driver ? clipCrashIn : clipCrashOut, volume);
        }

        void Hit(AudioClip c, float volume) { if (c != null && volume > 0.001f) effects.PlayOneShot(c, volume); }

        /// <summary>A loop that is not heard does not run.</summary>
        static void Play(AudioSource s, double volume, double pitch)
        {
            s.volume = (float)volume; s.pitch = (float)pitch;
            if (volume > 0.0005) { if (!s.isPlaying) { if (s.clip != null) { s.timeSamples = Random.Range(0, s.clip.samples); s.Play(); } } }
            else if (s.isPlaying) s.Stop();
        }
#endif
    }
}
