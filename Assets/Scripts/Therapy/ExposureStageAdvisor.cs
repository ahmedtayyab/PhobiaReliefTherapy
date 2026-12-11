using UnityEngine;
using PhobiaReliefTherapy.Data;
using PhobiaReliefTherapy.Managers.HeartRate;

namespace PhobiaReliefTherapy.Therapy
{
    /// <summary>
    /// Computes baseline readiness from vitals (SRS §3.2.7 / UC-08). Self-guided sessions always
    /// start at Stage 1; Therapist Mode keeps the therapist's chosen stage.
    /// Live Polar rest is typically 70-95 BPM; stage gates use that range, not a low-70s lab rest.
    /// </summary>
    public static class ExposureStageAdvisor
    {
        public static void AssignStageFromBaseline(int baselineHeartRate, float headMovementScore)
        {
            int aiStage;
            bool lowMovement = headMovementScore <= 16f;
            bool moderateMovement = headMovementScore <= 28f;

            if (baselineHeartRate <= HeartRateBleConstants.StageAdvancedMaxBpm && lowMovement)
                aiStage = 3;
            else if (baselineHeartRate <= HeartRateBleConstants.StageIntermediateMaxBpm && moderateMovement)
                aiStage = 2;
            else
                aiStage = 1;

            if (UserData.IsTherapistMode)
            {
                // Therapist Mode: keep exactly the stage the therapist picked; baseline is only
                // recorded so the live stress graph has a reference heart rate.
                int chosen = Mathf.Clamp(PhobiaCatalog.StageFromDifficulty(UserData.SelectedDifficulty), 1, 3);
                UserData.CurrentStage = chosen;
                UserData.SelectedDifficulty = PhobiaCatalog.DifficultyFromStage(chosen);
                UserData.AiStageRecommendation =
                    $"Therapist Mode: Stage {chosen} ({PhobiaCatalog.ToDifficultyLabel(UserData.SelectedDifficulty)}), chosen manually. " +
                    $"AI would have suggested Stage {aiStage}.";
            }
            else
            {
                // Self-guided: always start at Stage 1. The baseline readiness level is still
                // computed and reported, but never used to skip stages.
                UserData.CurrentStage = 1;
                UserData.SelectedDifficulty = PhobiaCatalog.DifficultyFromStage(1);
                UserData.AiStageRecommendation =
                    $"Starting at Stage 1 (Beginner). Baseline readiness: Stage {aiStage}. " +
                    "Stay calm to be offered the next stage.";
            }

            Debug.Log($"ExposureStageAdvisor: Stage {UserData.CurrentStage} ({UserData.SelectedDifficulty}) - {UserData.AiStageRecommendation}");
        }
    }
}
