using UnityEngine;

namespace PhobiaReliefTherapy.Data
{
    /// <summary>
    /// SRS live demo: 60s baseline / 120s exposure, Polar H10 required.
    /// </summary>
    public static class SessionTiming
    {
        /// <summary>
        /// False = live Polar UDP + SRS timers. True = mock vitals and short laptop timers.
        /// </summary>
        public static bool LaptopPlaytest => false;

        public static bool SkipRequested { get; set; }

        public static float BaselineSeconds => 60f;
        public static float ExposureSeconds => 120f;
        public static float SafeRoomCountdownSeconds => 5f;

        /// <summary>Set when the user accepts the AI's next-stage suggestion: the exposure timer starts over.</summary>
        public static bool RestartRequested { get; set; }

        public static void RequestTimerRestart()
        {
            RestartRequested = true;
        }

        public static bool ConsumeRestart()
        {
            if (!RestartRequested)
                return false;

            RestartRequested = false;
            return true;
        }

        public static bool ConsumeSkip()
        {
            if (!SkipRequested)
                return false;

            SkipRequested = false;
            return true;
        }
    }
}
