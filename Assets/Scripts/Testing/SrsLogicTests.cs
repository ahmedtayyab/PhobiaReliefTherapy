using UnityEngine;
using PhobiaReliefTherapy.Data;
using PhobiaReliefTherapy.Therapy;

namespace PhobiaReliefTherapy.Testing
{
    /// <summary>
    /// Headless checks for SRS formulas and account rules. Runs in the Editor without a headset.
    /// Menu: Tools / PRT / Run SRS Logic Tests
    /// </summary>
    public static class SrsLogicTests
    {
#if UNITY_EDITOR
        [UnityEditor.MenuItem("Tools/PRT/Run SRS Logic Tests")]
        public static void RunFromMenu()
        {
            string report = RunAll();
            Debug.Log(report);
            UnityEditor.EditorUtility.DisplayDialog("SRS Logic Tests", report, "OK");
        }
#endif

        public static string RunAll()
        {
            int passed = 0;
            int failed = 0;
            var log = new System.Text.StringBuilder();

            void Check(string name, bool ok, string detail = "")
            {
                if (ok)
                {
                    passed++;
                    log.AppendLine("PASS  " + name);
                }
                else
                {
                    failed++;
                    log.AppendLine("FAIL  " + name + "  " + detail);
                }
            }

            UserData.BaselineHeartRate = 75;
            SessionMetrics.Reset();
            SessionMetrics.BaselineHeadMovementScore = 10f;

            var calm = PanicDetectionService.Evaluate(76, 10f, 0f);
            Check("UC-10 calm stress < 10", calm.PanicScore < 10f && calm.Classification == "Calm Stress",
                $"score={calm.PanicScore:F2} class={calm.Classification}");

            var panic = PanicDetectionService.Evaluate(110, 80f, 12f);
            Check("UC-10 panic band 10-18 or higher", panic.PanicScore >= 10f,
                $"score={panic.PanicScore:F2} class={panic.Classification}");

            var severe = PanicDetectionService.Evaluate(116, 10f, 0f);
            Check("UC-10 dHR > 36 with a real rise can force Safe Room", severe.PanicScore >= 18f && severe.TriggerSafetyMechanism,
                $"score={severe.PanicScore:F2} rec={severe.AiRecommendation}");

            UserData.SelectedDifficulty = "High";
            ExposureStageAdvisor.AssignStageFromBaseline(95, 40f);
            Check("UC-08 self-guided starts Stage 1 on elevated baseline", UserData.CurrentStage == 1,
                $"stage={UserData.CurrentStage}");

            UserData.SelectedDifficulty = "High";
            ExposureStageAdvisor.AssignStageFromBaseline(70, 2f);
            Check("UC-08 self-guided starts Stage 1 on calm baseline", UserData.CurrentStage == 1 &&
                UserData.AiStageRecommendation.Contains("readiness: Stage 3"),
                $"stage={UserData.CurrentStage} rec={UserData.AiStageRecommendation}");

            UserData.SelectedDifficulty = "High";
            ExposureStageAdvisor.AssignStageFromBaseline(88, 6f);
            Check("UC-08 self-guided never skips to Advanced", UserData.CurrentStage == 1,
                $"stage={UserData.CurrentStage}");

            Check("UC-03 height description exists", PhobiaCatalog.Description("Height").Contains("balcony"));
            Check("UC-04/05/06 difficulty mapping",
                PhobiaCatalog.StageFromDifficulty("Low") == 1 &&
                PhobiaCatalog.StageFromDifficulty("Medium") == 2 &&
                PhobiaCatalog.StageFromDifficulty("High") == 3);

            LocalAccountStore.EnsureSeedAccounts();
            var admin = LocalAccountStore.TryLogin("admin@phobia.local", "admin123", out string adminErr);
            Check("UC-01 admin login", admin != null && admin.IsAdmin, adminErr);

            var user = LocalAccountStore.TryLogin("user@phobia.local", "user1234", out string userErr);
            Check("UC-01 user login", user != null && !user.IsAdmin, userErr);

            var bad = LocalAccountStore.TryLogin("user@phobia.local", "wrongpass", out string badErr);
            Check("UC-01 invalid password rejected", bad == null && !string.IsNullOrEmpty(badErr));

            string dupError;
            LocalAccountStore.Register("demo_user", "user@phobia.local", "user1234", false, out dupError);
            Check("UC-02 duplicate email rejected", dupError == "Email already registered.");

            string unique = "test-" + System.Guid.NewGuid().ToString("N").Substring(0, 8) + "@phobia.local";
            var temp = LocalAccountStore.Register("temp_user", unique, "temp1234", false, out string regErr);
            Check("UC-02 register new user", temp != null, regErr);
            if (admin != null && temp != null)
            {
                bool suspended = LocalAccountStore.SetStatus(admin.Id, temp.Id, LocalAccountStore.SuspendedStatus, out string susErr);
                Check("UC-13 suspend account", suspended, susErr);
                var blocked = LocalAccountStore.TryLogin(unique, "temp1234", out string blockedErr);
                Check("UC-13 suspended user cannot login", blocked == null, blockedErr);
                LocalAccountStore.DeleteAccount(admin.Id, temp.Id, out _);
            }

            Check("UC-03 height scene", PhobiaCatalog.ExposureSceneName("Height") == "HeightScene");
            Check("UC-03 darkness scene", PhobiaCatalog.ExposureSceneName("Darkness") == "DarknessScene");
            Check("UC-03 crowd scene", PhobiaCatalog.ExposureSceneName("Crowd") == "CrowdScene");
            Check("UC-03 unknown phobia has no scene", string.IsNullOrEmpty(PhobiaCatalog.ExposureSceneName("None")));
            Check("UC-03 acrophobia alias maps to Height", PhobiaCatalog.Normalize("Acrophobia") == "Height");
            Check("UC-03 nyctophobia alias maps to Darkness", PhobiaCatalog.Normalize("Nyctophobia") == "Darkness");
            Check("UC-03 ochlophobia alias maps to Crowd", PhobiaCatalog.Normalize("Ochlophobia") == "Crowd");
            Check("UC-04 difficulty labels round-trip",
                PhobiaCatalog.FromDifficultyLabel("Beginner") == "Low" &&
                PhobiaCatalog.FromDifficultyLabel("Intermediate") == "Medium" &&
                PhobiaCatalog.FromDifficultyLabel("Advanced") == "High" &&
                PhobiaCatalog.ToDifficultyLabel("Low") == "Beginner");

            bool therapist = UserData.AllowManualStageSelection;
            UserData.AllowManualStageSelection = true;
            UserData.SelectedDifficulty = "Low";
            ExposureStageAdvisor.AssignStageFromBaseline(70, 2f);
            Check("UC-08 therapist mode keeps the chosen stage", UserData.CurrentStage == 1,
                $"stage={UserData.CurrentStage}");
            UserData.AllowManualStageSelection = therapist;

            UserData.BaselineHeartRate = 75;
            SessionMetrics.BaselineHeadMovementScore = 15f;
            var calmEdge = PanicDetectionService.Evaluate(94, 15f, 0f);
            Check("UC-10 calm boundary score 9.5", calmEdge.PanicScore < 10f && calmEdge.Classification == "Calm Stress",
                $"score={calmEdge.PanicScore:F2}");
            var panicBand = PanicDetectionService.Evaluate(110, 15f, 0f);
            Check("UC-10 panic band score 17.5", panicBand.Classification == "Panic Detected" && !panicBand.TriggerSafetyMechanism,
                $"score={panicBand.PanicScore:F2} class={panicBand.Classification}");
            Check("UC-10 dHR 19 calm score is near threshold (repeat stage)",
                PanicDetectionService.IsNearThreshold(calmEdge) && !PanicDetectionService.IsComfortable(calmEdge),
                $"dHR={calmEdge.DeltaHeartRate:F0} score={calmEdge.PanicScore:F2}");
            var comfortable = PanicDetectionService.Evaluate(85, 15f, 0f);
            Check("UC-10 dHR 10 calm is comfortable (next stage can be offered)",
                PanicDetectionService.IsComfortable(comfortable) && !PanicDetectionService.IsNearThreshold(comfortable),
                $"dHR={comfortable.DeltaHeartRate:F0} score={comfortable.PanicScore:F2}");
            Check("UC-10 HR safety threshold is dHR >= 32",
                PanicDetectionService.ExceedsHrSafetyThreshold(32f) && !PanicDetectionService.ExceedsHrSafetyThreshold(31f));

            var headOnly = PanicDetectionService.Evaluate(78, 200f, 30f);
            Check("UC-10 head movement alone (dHR 3) stays calm", headOnly.PanicScore < 10f && headOnly.Classification == "Calm Stress",
                $"score={headOnly.PanicScore:F2} class={headOnly.Classification}");
            var headModerateHr = PanicDetectionService.Evaluate(90, 200f, 30f);
            Check("UC-10 head movement + dHR 15 is at most Panic Detected, not Severe",
                headModerateHr.PanicScore >= 10f && headModerateHr.PanicScore < 18f && headModerateHr.Classification == "Panic Detected",
                $"score={headModerateHr.PanicScore:F2} class={headModerateHr.Classification}");

            var below = PanicDetectionService.Evaluate(40, 15f, 0f);
            Check("UC-10 below baseline stays calm", below.PanicScore == 0f && below.Classification == "Calm Stress",
                $"score={below.PanicScore:F2}");

            var unknown = LocalAccountStore.TryLogin("missing-person@phobia.local", "user1234", out string missingErr);
            Check("UC-01 unknown email rejected", unknown == null && missingErr == "No account found for that email.", missingErr);

            if (admin != null)
            {
                bool selfDelete = LocalAccountStore.DeleteAccount(admin.Id, admin.Id, out string selfErr);
                Check("UC-13 admin cannot delete own account", !selfDelete && selfErr == "You cannot delete your own account.", selfErr);

                string pwEmail = "pw-" + System.Guid.NewGuid().ToString("N").Substring(0, 8) + "@phobia.local";
                var pwUser = LocalAccountStore.Register("pw_user", pwEmail, "temp1234", false, out string pwReg);
                bool shortRejected = pwUser != null && !LocalAccountStore.ChangePassword(pwUser.Id, "short", out string shortErr)
                    && shortErr == "Password must be at least 8 characters.";
                Check("UC-02 short password rejected", shortRejected, pwReg);
                if (pwUser != null)
                    LocalAccountStore.DeleteAccount(admin.Id, pwUser.Id, out _);
            }

            SessionTiming.SkipRequested = false;
            bool idle = !SessionTiming.ConsumeSkip();
            SessionTiming.SkipRequested = true;
            bool once = SessionTiming.ConsumeSkip() && !SessionTiming.ConsumeSkip();
            Check("session skip fires only once", idle && once);
            Check("live session timers",
                !SessionTiming.LaptopPlaytest &&
                SessionTiming.BaselineSeconds == 60f &&
                SessionTiming.ExposureSeconds == 120f &&
                SessionTiming.SafeRoomCountdownSeconds == 5f);

            log.Insert(0, $"SRS logic tests: {passed} passed, {failed} failed\n\n");
            return log.ToString();
        }
    }
}
