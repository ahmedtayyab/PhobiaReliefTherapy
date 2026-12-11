namespace PhobiaReliefTherapy.Data
{
    /// <summary>
    /// Static class to persist user data across scenes during the current session.
    /// </summary>
    public static class UserData
    {
        public static string UserId { get; set; } = "";
        public static string Username { get; set; } = "Guest";
        public static string Email { get; set; } = "";
        
        // E.g. "Height", "Darkness", "Crowd"
        public static string SelectedPhobia { get; set; } = "None";
        
        // E.g. "Low", "Medium", "High"
        public static string SelectedDifficulty { get; set; } = "Low";
        
        // Simulated or real baseline heart rate before starting exposure
        public static int BaselineHeartRate { get; set; } = 0;

        // For session tracking
        public static int CurrentStage { get; set; } = 1;

        public static bool IsAdmin { get; set; } = false;
        public static bool AuthenticatedViaCloud { get; set; } = false;
        /// <summary>
        /// Therapist Mode (admin only): the therapist picks the phobia and stage by hand,
        /// the AI never picks or changes the stage, and panic is logged but does not end the session.
        /// </summary>
        public static bool AllowManualStageSelection { get; set; } = false;
        public static bool IsTherapistMode => AllowManualStageSelection;

        /// <summary>Set when panic ended an exposure so the baseline screen can explain why the user is back.</summary>
        public static bool ReturnedToBaselineAfterPanic { get; set; } = false;

        /// <summary>Set when the panic that ended the exposure was Severe, so the baseline screen recommends stopping.</summary>
        public static bool StopRecommendedAfterPanic { get; set; } = false;

        /// <summary>Therapist Mode: reopen the stage picker for SelectedPhobia when the selection scene loads.</summary>
        public static bool ReopenStagePicker { get; set; } = false;
        public static bool SessionWasAborted { get; set; } = false;
        public static string AiStageRecommendation { get; set; } = "";

        public static void ResetSessionState()
        {
            SessionWasAborted = false;
            AiStageRecommendation = "";
            SessionMetrics.Reset();
            LocalSessionStore.ClearOpenSession();
        }
    }
}
