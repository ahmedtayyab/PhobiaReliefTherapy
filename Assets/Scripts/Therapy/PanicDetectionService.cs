using System;
using PhobiaReliefTherapy.Data;
using PhobiaReliefTherapy.Managers.HeartRate;

namespace PhobiaReliefTherapy.Therapy
{
    /// <summary>
    /// SRS §3.2.5 / UC-10 panic score and AI-style recommendations.
    /// Uses the documented weighted formula and classification thresholds.
    /// </summary>
    public static class PanicDetectionService
    {
        public const float DeltaHrHighPriorityThreshold = 32f;
        public const float DeltaHrImmediateEvaluateThreshold = 36f;
        public const float SafeRoomScoreThreshold = 22f;

        /// <summary>Below this heart-rate rise the score is capped at Calm, whatever the head movement.</summary>
        public const float PanicMinDeltaHr = 10f;
        /// <summary>Below this rise the score is capped at Panic Detected (never Severe).</summary>
        public const float SeverePanicMinDeltaHr = 20f;
        private const float CalmScoreCeiling = 9.9f;
        private const float PanicBandScoreCeiling = 17.9f;

        /// <summary>
        /// Self-guided HR safety threshold: a rise of this much over baseline returns the user to
        /// baseline, alongside the Panic Score rule. Same value as PanicDeltaBpm (32).
        /// </summary>
        public const float SafetyDeltaHrThreshold = HeartRateBleConstants.PanicDeltaBpm;

        /// <summary>
        /// Lower edge of the "close to threshold" band (MildAnxietyDeltaBpm, 18). Calm readings with
        /// dHR in [18, 32) recommend repeating the stage instead of offering the next one.
        /// </summary>
        public const float RepeatZoneDeltaHr = HeartRateBleConstants.MildAnxietyDeltaBpm;

        public static bool ExceedsHrSafetyThreshold(float deltaHr)
        {
            return deltaHr >= SafetyDeltaHrThreshold;
        }

        /// <summary>
        /// Single definition of "under stress" used by BOTH the session monitor (decisions) and the
        /// live graphs, so the graph can never show a different panic score than the app acts on.
        /// </summary>
        public static bool IsStressSample(float deltaHr, float movementScore)
        {
            float movementFloor = Math.Max(15f, SessionMetrics.BaselineHeadMovementScore);
            return deltaHr > 16f || movementScore > movementFloor * 2.4f;
        }

        /// <summary>Calm and comfortably below the HR threshold: counts toward the next-stage offer.</summary>
        public static bool IsComfortable(PanicEvaluation evaluation)
        {
            return evaluation.PanicScore < 10f && evaluation.DeltaHeartRate < RepeatZoneDeltaHr;
        }

        /// <summary>Calm score, but HR is close to the safety threshold: recommend repeating the stage.</summary>
        public static bool IsNearThreshold(PanicEvaluation evaluation)
        {
            return evaluation.PanicScore < 10f
                   && evaluation.DeltaHeartRate >= RepeatZoneDeltaHr
                   && !ExceedsHrSafetyThreshold(evaluation.DeltaHeartRate);
        }

        public struct PanicEvaluation
        {
            public float DeltaHeartRate;
            public float HeadMovementScore;
            public float TimeSpentScore;
            public float PanicScore;
            public string Classification;
            public string AiRecommendation;
            public bool TriggerSafetyMechanism;
        }

        public static PanicEvaluation Evaluate(int currentHeartRate, float headMovementScore, float consecutiveStressSeconds)
        {
            float baselineHr = Math.Max(1, UserData.BaselineHeartRate);
            float deltaHr = currentHeartRate - baselineHr;

            float hmScore = ComputeHeadMovementScore(headMovementScore);
            float tsScore = ComputeTimeSpentScore(consecutiveStressSeconds, deltaHr);

            float panicScore = (deltaHr * 0.5f) + (hmScore * 0.3f) + (tsScore * 0.2f);
            if (panicScore < 0f)
                panicScore = 0f;

            if (deltaHr > DeltaHrImmediateEvaluateThreshold)
                panicScore = Math.Max(panicScore, SafeRoomScoreThreshold);

            if (deltaHr > DeltaHrHighPriorityThreshold && panicScore < 10f)
                panicScore = Math.Max(panicScore, 10f);

            // Head movement and stress time are not evidence of panic on their own: looking around
            // a VR scene can max them out with a normal heart rate. Heart rate must corroborate.
            if (deltaHr < PanicMinDeltaHr)
                panicScore = Math.Min(panicScore, CalmScoreCeiling);
            else if (deltaHr < SeverePanicMinDeltaHr)
                panicScore = Math.Min(panicScore, PanicBandScoreCeiling);

            var evaluation = new PanicEvaluation
            {
                DeltaHeartRate = deltaHr,
                HeadMovementScore = hmScore,
                TimeSpentScore = tsScore,
                PanicScore = panicScore
            };

            if (panicScore < 10f)
            {
                evaluation.Classification = "Calm Stress";
                evaluation.AiRecommendation = "Continue Exposure";
            }
            else if (panicScore < 18f)
            {
                evaluation.Classification = "Panic Detected";
                evaluation.AiRecommendation = "Repeat Level";
            }
            else
            {
                evaluation.Classification = "Severe Panic";
                evaluation.AiRecommendation = "Stop / Safe Room";
                evaluation.TriggerSafetyMechanism = panicScore >= SafeRoomScoreThreshold && deltaHr >= 20f;
            }

            return evaluation;
        }

        private static float ComputeHeadMovementScore(float currentMovement)
        {
            float baseline = Math.Max(15f, SessionMetrics.BaselineHeadMovementScore);
            float excess = currentMovement - baseline;
            if (excess <= 0f)
                return 0f;

            return Math.Min(100f, excess / baseline * 45f);
        }

        private static float ComputeTimeSpentScore(float consecutiveStressSeconds, float deltaHr)
        {
            if (consecutiveStressSeconds <= 0f || deltaHr <= 5f)
                return 0f;

            if (consecutiveStressSeconds < 15f)
                return Math.Min(100f, consecutiveStressSeconds / 15f * 100f);

            return 100f;
        }

        public static PanicEventRecord ToRecord(PanicEvaluation evaluation)
        {
            return new PanicEventRecord
            {
                Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                DeltaHeartRate = evaluation.DeltaHeartRate,
                HeadMovementScore = evaluation.HeadMovementScore,
                TimeSpentScore = evaluation.TimeSpentScore,
                PanicScore = evaluation.PanicScore,
                Classification = evaluation.Classification,
                AiRecommendation = evaluation.AiRecommendation
            };
        }
    }
}
