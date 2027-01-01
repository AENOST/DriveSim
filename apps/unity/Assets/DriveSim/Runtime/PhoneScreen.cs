// The phone's own screen while driving: how many pictures a second to aim for, and that it must not go dark. It also counts
// the pictures really drawn, for the settings card: no phone has been measured yet (2027-01-01).
using UnityEngine;

namespace DriveSim.Game
{
    public sealed class PhoneScreen : MonoBehaviour
    {
        public TrackRunner Runner;

        /// <summary>Pictures a second over the latest ten seconds of driving, and the longest wait between two. 0 = not driven that long yet.</summary>
        public static float PerSecond { get; private set; }
        public static float LongestMs { get; private set; }

        const float Window = 10f;
        float time, longest; int pictures;

        // Unity holds a phone at 30 pictures a second unless told otherwise. A computer follows its screen (vSync).
        void OnEnable() { PerSecond = LongestMs = 0f; if (Application.isMobilePlatform) Application.targetFrameRate = 60; }
        void OnDisable() { if (Application.isMobilePlatform) Screen.sleepTimeout = SleepTimeout.SystemSetting; }

        void Update()
        {
            bool driving = Runner != null && !Runner.Loading && !Runner.Waiting && !Runner.Paused && !Runner.Over;
            // Tilting to steer, or only holding the gas, is no touch to the phone: it would dim in the middle of a drive.
            if (Application.isMobilePlatform)
            {
                int want = driving ? SleepTimeout.NeverSleep : SleepTimeout.SystemSetting;
                if (Screen.sleepTimeout != want) Screen.sleepTimeout = want;
            }
            if (!driving) { time = longest = 0f; pictures = 0; return; }
            float d = Time.unscaledDeltaTime;
            time += d; pictures++; if (d > longest) longest = d;
            if (time < Window) return;
            PerSecond = pictures / time; LongestMs = longest * 1000f;
            time = longest = 0f; pictures = 0;
        }
    }
}
