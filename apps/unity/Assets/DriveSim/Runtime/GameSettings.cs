// The learner's choices for the driving lesson (ADR-0014): language, voice, text, volume, steering. Saved on this
// device only (PlayerPrefs). Kirill's decision 2026-12-09: device now, account sync later, once the game lives in the
// app and there is something to sync with. Every value read back is checked, so a damaged or hand-edited pref
// falls back to the default instead of breaking the lesson.
using System;
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public static class GameSettings
    {
        const string KLang = "drivesim.lang", KVoice = "drivesim.voice", KText = "drivesim.text",
                     KVolume = "drivesim.volume", KScheme = "drivesim.controls.scheme", KView = "drivesim.camera.view", KMap = "drivesim.minimap",
                     KWeather = "drivesim.look.weather", KEvening = "drivesim.look.evening", KGraphics = "drivesim.look.graphics",
                     KSee = "drivesim.buttons.seethrough", KButtons = "drivesim.buttons.size",
                     KCourse = "drivesim.course.v1", KLesson = "drivesim.course.current", KSteer = "drivesim.instructor.steers";

        /// <summary>Raised after any setting changes, so the runner and the voice can follow at once.</summary>
        public static event Action Changed;

        public static string Language
        {
            get { string v = PlayerPrefs.GetString(KLang, "sv"); return v == "en" ? "en" : "sv"; }
            set { PlayerPrefs.SetString(KLang, value == "en" ? "en" : "sv"); Save(); }
        }

        public static bool Voice { get { return PlayerPrefs.GetInt(KVoice, 1) != 0; } set { PlayerPrefs.SetInt(KVoice, value ? 1 : 0); Save(); } }
        public static bool Text { get { return PlayerPrefs.GetInt(KText, 1) != 0; } set { PlayerPrefs.SetInt(KText, value ? 1 : 0); Save(); } }

        /// <summary>0..1. Stored in steps of 10 % so the menu's minus and plus land on round numbers.</summary>
        public static float Volume
        {
            get { float v = PlayerPrefs.GetFloat(KVolume, 0.8f); return float.IsNaN(v) ? 0.8f : Mathf.Clamp01(v); }
            set { PlayerPrefs.SetFloat(KVolume, Mathf.Round(Mathf.Clamp01(value) * 10f) / 10f); Save(); }
        }

        public static ControlScheme Scheme
        {
            get { int v = PlayerPrefs.GetInt(KScheme, (int)ControlScheme.Buttons); return Enum.IsDefined(typeof(ControlScheme), v) ? (ControlScheme)v : ControlScheme.Buttons; }
            set { PlayerPrefs.SetInt(KScheme, (int)value); Save(); }
        }

        /// <summary>How see-through the buttons on the road are, 0 (solid) to 0.8, in steps of 10 % (2026-12-23). Never quite
        /// invisible: a pedal nobody can see is no pedal.</summary>
        public static float SeeThrough
        {
            get { float v = PlayerPrefs.GetFloat(KSee, 0.2f); return float.IsNaN(v) ? 0.2f : Mathf.Clamp(v, 0f, 0.8f); }
            set { PlayerPrefs.SetFloat(KSee, Mathf.Round(Mathf.Clamp(value, 0f, 0.8f) * 10f) / 10f); Save(); }
        }

        /// <summary>Smaller or larger than the size the screen gives by itself (SimCore HudSize).</summary>
        public static ButtonSize Buttons
        {
            get { int v = PlayerPrefs.GetInt(KButtons, (int)ButtonSize.Normal); return Enum.IsDefined(typeof(ButtonSize), v) ? (ButtonSize)v : ButtonSize.Normal; }
            set { PlayerPrefs.SetInt(KButtons, (int)value); Save(); }
        }
        public static float ButtonScale { get { return Buttons == ButtonSize.Small ? 0.85f : Buttons == ButtonSize.Large ? 1.2f : 1f; } }

        /// <summary>The minimap with the planned route (2026-12-14): on unless the learner turned it off.</summary>
        public static bool Minimap { get { return PlayerPrefs.GetInt(KMap, 1) != 0; } set { PlayerPrefs.SetInt(KMap, value ? 1 : 0); Save(); } }

        /// <summary>The instructor takes the wheel when the car leaves its lane (Kirill, 2026-12-23): on unless switched off.
        /// Works at once, also in the middle of a drive.</summary>
        public static bool InstructorSteers { get { return PlayerPrefs.GetInt(KSteer, 1) != 0; } set { PlayerPrefs.SetInt(KSteer, value ? 1 : 0); Save(); } }

        // How the town looks (2026-12-23). Looks only: the simulation's grip and other drivers do not know about the weather.
        public static Weather Weather
        {
            get { int v = PlayerPrefs.GetInt(KWeather, 0); return Enum.IsDefined(typeof(Weather), v) ? (Weather)v : Weather.Clear; }
            set { PlayerPrefs.SetInt(KWeather, (int)value); Save(); }
        }
        public static bool Evening { get { return PlayerPrefs.GetInt(KEvening, 0) != 0; } set { PlayerPrefs.SetInt(KEvening, value ? 1 : 0); Save(); } }

        /// <summary>How much the graphics card is asked to do. Not chosen yet = medium on a phone, full on a computer.</summary>
        public static GraphicsLevel Graphics
        {
            get { int v = PlayerPrefs.GetInt(KGraphics, -1); return Enum.IsDefined(typeof(GraphicsLevel), v) ? (GraphicsLevel)v : Application.isMobilePlatform ? GraphicsLevel.Medium : GraphicsLevel.Full; }
            set { PlayerPrefs.SetInt(KGraphics, (int)value); Save(); }
        }

        /// <summary>The course record (CourseProgress JSON): best score, passed and attempts per lesson - nothing
        /// else. Which lessons are open is worked out from it each time, never stored (2026-12-14).</summary>
        public static CourseProgress Course
        {
            get { return CourseProgress.Parse(PlayerPrefs.GetString(KCourse, "")); }
            set { PlayerPrefs.SetString(KCourse, value.ToJson()); PlayerPrefs.Save(); }   // no Changed: not a setting
        }

        /// <summary>The lesson the learner last chose, by id. Only a hint: a locked or unknown one is ignored.</summary>
        public static string CurrentLesson { get { return PlayerPrefs.GetString(KLesson, ""); } set { PlayerPrefs.SetString(KLesson, value ?? ""); PlayerPrefs.Save(); } }

        /// <summary>Behind the car or in the driver's seat (2026-12-13). Toggled in the game, remembered here.</summary>
        public static CameraView View
        {
            get { int v = PlayerPrefs.GetInt(KView, (int)CameraView.Chase); return Enum.IsDefined(typeof(CameraView), v) ? (CameraView)v : CameraView.Chase; }
            set { PlayerPrefs.SetInt(KView, (int)value); Save(); }
        }

        static void Save() { PlayerPrefs.Save(); if (Changed != null) Changed(); }
    }

    /// <summary>Saved as numbers: append only.</summary>
    public enum Weather { Clear = 0, Rain = 1, Fog = 2 }
    public enum ButtonSize { Small = 0, Normal = 1, Large = 2 }
    public enum GraphicsLevel { Simple = 0, Medium = 1, Full = 2 }

    /// <summary>Where the camera sits. Saved as a number: append only.</summary>
    public enum CameraView { Chase = 0, Driver = 1 }
}
