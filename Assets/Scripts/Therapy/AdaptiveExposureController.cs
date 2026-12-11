using UnityEngine;
using UnityEngine.UI;
using TMPro;
using PhobiaReliefTherapy.Data;
using PhobiaReliefTherapy.UI;
using PhobiaReliefTherapy.Theme;

namespace PhobiaReliefTherapy.Therapy
{
    /// <summary>
    /// Live AI overlay during exposure (UC-08 / UC-10 / §3.2.7).
    /// - Panic (any level) returns the user to the baseline screen; the AI never lowers the stage itself.
    /// - Sustained comfortable calm (score &lt; 10, dHR &lt; 18) shows a "next stage" button; the user decides.
    /// - Calm score with dHR 18-31 (close to the 32 BPM threshold) recommends repeating the stage.
    /// - Therapist Mode replaces both with a small manual stage / phobia menu.
    /// </summary>
    public class AdaptiveExposureController : MonoBehaviour
    {
        public static AdaptiveExposureController Instance { get; private set; }
        public static event System.Action<int> StageChanged;

        private const float CalmSecondsBeforeSuggestion = 20f;
        private const float PanicReturnDelaySeconds = 2.5f;
        private const float HideAfterUncomfortableSeconds = 5f;
        private float notComfortableSeconds;

        private TextMeshProUGUI recText;
        private CanvasGroup recGroup;
        private Button nextStageButton;
        private TextMeshProUGUI nextStageLabel;
        private GameObject therapistPanel;
        private float calmSeconds;
        private bool inRepeatZone;
        private bool returningToBaseline;
        private Coroutine fadeRoutine;

        public static void EnsureInstanceExists()
        {
            if (Instance == null)
                new GameObject("AdaptiveExposureController").AddComponent<AdaptiveExposureController>();
        }

        public static void RaiseStageChanged(int stage)
        {
            StageChanged?.Invoke(stage);
        }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
            }
        }

        private void OnEnable()
        {
            ExposureSessionMonitor.EvaluationReady += OnEvaluation;
        }

        private void OnDisable()
        {
            ExposureSessionMonitor.EvaluationReady -= OnEvaluation;
        }

        public void BeginSessionOverlay()
        {
            returningToBaseline = false;
            calmSeconds = 0f;
            notComfortableSeconds = 0f;
            inRepeatZone = false;
            BuildHud();
        }

        public void EndSessionOverlay()
        {
            if (recText != null)
                Destroy(recText.gameObject);
            if (nextStageButton != null)
                Destroy(nextStageButton.gameObject);
            if (therapistPanel != null)
                Destroy(therapistPanel);
            recText = null;
            recGroup = null;
            nextStageButton = null;
            nextStageLabel = null;
            therapistPanel = null;
        }

        private void BuildHud()
        {
            EndSessionOverlay();
            var canvas = ClinicalUIFactory.EnsureOverlayCanvas();
            Transform root = ClinicalUIFactory.OverlayRoot(canvas);

            recText = ClinicalUIFactory.CreateText("AiRecText", root, "", 22, TextAlignmentOptions.Center, UIElementType.HeadingText);
            ClinicalUIFactory.Anchor(recText.rectTransform, new Vector2(0.22f, 0.86f), new Vector2(0.78f, 0.96f));
            IgnoreLayout(recText.gameObject);
            recGroup = recText.gameObject.AddComponent<CanvasGroup>();
            recGroup.alpha = 0f;
            recGroup.blocksRaycasts = false;
            recText.raycastTarget = false;

            if (UserData.IsTherapistMode)
                BuildTherapistPanel(root);
            else
                BuildNextStageButton(root);
        }

        // ---------- AI mode: next-stage suggestion ----------

        private void BuildNextStageButton(Transform root)
        {
            nextStageButton = ClinicalUIFactory.CreateButton("NextStageSuggestion", root, "Ready for next stage", true);
            var rect = nextStageButton.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 0f);
            rect.pivot = new Vector2(0f, 0f);
            rect.sizeDelta = new Vector2(330f, 60f);
            rect.anchoredPosition = new Vector2(40f, 40f);
            IgnoreLayout(nextStageButton.gameObject);

            nextStageLabel = nextStageButton.GetComponentInChildren<TextMeshProUGUI>();
            if (nextStageLabel != null)
                nextStageLabel.fontSizeMax = 20f;

            nextStageButton.onClick.AddListener(AcceptNextStage);
            nextStageButton.gameObject.SetActive(false);
        }

        private void ShowNextStageSuggestion()
        {
            if (nextStageButton == null || UserData.CurrentStage >= 3)
                return;

            int next = UserData.CurrentStage + 1;
            if (nextStageLabel != null)
                nextStageLabel.text = $"Calm - try Stage {next}  >";

            if (!nextStageButton.gameObject.activeSelf)
            {
                nextStageButton.gameObject.SetActive(true);
                UserData.AiStageRecommendation = $"AI suggests advancing to Stage {next}.";
                SessionMetrics.LastAiRecommendation = $"Suggest advance to Stage {next}";
            }
        }

        private void HideNextStageSuggestion()
        {
            if (nextStageButton != null && nextStageButton.gameObject.activeSelf)
                nextStageButton.gameObject.SetActive(false);
        }

        private void AcceptNextStage()
        {
            if (returningToBaseline || UserData.CurrentStage >= 3)
                return;

            int next = UserData.CurrentStage + 1;
            HideNextStageSuggestion();
            calmSeconds = 0f;
            TherapySessionHelper.SetLiveStage(next);
            SessionTiming.RequestTimerRestart();
            SessionMetrics.LastAiRecommendation = $"User advanced to Stage {next}";
            ShowMessage($"Stage {next} started.");
        }

        // ---------- Therapist Mode: manual stage / phobia menu ----------

        private void BuildTherapistPanel(Transform root)
        {
            therapistPanel = new GameObject("TherapistModePanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            therapistPanel.transform.SetParent(root, false);
            IgnoreLayout(therapistPanel);
            var rect = therapistPanel.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 0f);
            rect.pivot = new Vector2(0f, 0f);
            rect.sizeDelta = new Vector2(560f, 120f);
            rect.anchoredPosition = new Vector2(30f, 30f);
            therapistPanel.GetComponent<Image>().color = new Color(0.05f, 0.05f, 0.07f, 0.55f);

            var title = ClinicalUIFactory.CreateText("TherapistModeTitle", therapistPanel.transform,
                "Therapist Mode", 16, TextAlignmentOptions.Left);
            ClinicalUIFactory.Anchor(title.rectTransform, new Vector2(0.03f, 0.66f), new Vector2(0.97f, 0.96f));
            title.raycastTarget = false;

            for (int stage = 1; stage <= 3; stage++)
            {
                int captured = stage;
                var btn = ClinicalUIFactory.CreateButton($"TherapistStage{stage}", therapistPanel.transform, $"Stage {stage}", false);
                float x0 = 0.02f + (stage - 1) * 0.215f;
                ClinicalUIFactory.Anchor(btn.GetComponent<RectTransform>(), new Vector2(x0, 0.08f), new Vector2(x0 + 0.2f, 0.62f));
                SetLabelSize(btn, 17f);
                btn.onClick.AddListener(() => SelectTherapistStage(captured));
            }

            var phobias = ClinicalUIFactory.CreateButton("TherapistChangePhobia", therapistPanel.transform, "Change phobia", false);
            ClinicalUIFactory.Anchor(phobias.GetComponent<RectTransform>(), new Vector2(0.67f, 0.08f), new Vector2(0.98f, 0.62f));
            SetLabelSize(phobias, 17f);
            phobias.onClick.AddListener(() =>
            {
                if (returningToBaseline)
                    return;
                returningToBaseline = true;
                EndSessionOverlay();
                TherapySessionHelper.EndSessionAndLoad("PhobiaSelectionScene");
            });
        }

        private void SelectTherapistStage(int stage)
        {
            if (returningToBaseline || stage == UserData.CurrentStage)
                return;

            TherapySessionHelper.SetLiveStage(stage);
            SessionMetrics.LastAiRecommendation = $"Therapist set Stage {stage}";
            ShowMessage($"Stage {stage}");
        }

        // ---------- Live evaluation ----------

        private void OnEvaluation(PanicDetectionService.PanicEvaluation evaluation)
        {
            if (returningToBaseline)
                return;

            if (UserData.IsTherapistMode)
            {
                // Measured and logged (graphs + session record), but no automatic action.
                return;
            }

            UserData.AiStageRecommendation = evaluation.AiRecommendation;

            if (PanicDetectionService.IsComfortable(evaluation))
            {
                inRepeatZone = false;
                notComfortableSeconds = 0f;
                calmSeconds += 1f;
                if (calmSeconds >= CalmSecondsBeforeSuggestion && UserData.CurrentStage < 3)
                    ShowNextStageSuggestion();
                return;
            }

            // Not comfortable. If the button is already showing, keep it through a brief dip
            // (one noisy sensor second) and only withdraw it after sustained discomfort.
            notComfortableSeconds += 1f;
            bool buttonShowing = nextStageButton != null && nextStageButton.gameObject.activeSelf;
            if (!buttonShowing || notComfortableSeconds >= HideAfterUncomfortableSeconds)
            {
                calmSeconds = 0f;
                HideNextStageSuggestion();
            }

            if (PanicDetectionService.IsNearThreshold(evaluation))
            {
                // Calm score but HR close to the safety threshold: recommend repeating this stage.
                UserData.AiStageRecommendation = "Repeat Level";
                SessionMetrics.LastAiRecommendation = $"Repeat Stage {UserData.CurrentStage}";
                if (!inRepeatZone)
                    ShowMessage($"Heart rate is close to your limit - stay on Stage {UserData.CurrentStage} and repeat it.");
                inRepeatZone = true;
                return;
            }

            inRepeatZone = false;
        }

        /// <summary>Called by ExposureSessionMonitor once panic is confirmed (AI mode only).</summary>
        public void HandlePanic(PanicDetectionService.PanicEvaluation evaluation)
        {
            if (returningToBaseline)
                return;

            returningToBaseline = true;
            HideNextStageSuggestion();

            // Severe panic keeps the existing "Stop" recommendation in the saved session.
            bool severe = evaluation.Classification == "Severe Panic";
            if (severe)
            {
                SessionMetrics.LastAiRecommendation = "Stop / Safe Room - severe panic, returned to baseline";
                ShowMessage("Stress is very high. Taking you back to baseline - we recommend stopping for today.", false);
            }
            else
            {
                SessionMetrics.LastAiRecommendation = "Panic detected - return to baseline";
                ShowMessage("Stress is high. Taking you back to baseline to recalibrate.", false);
            }
            StartCoroutine(ReturnAfterDelay(severe));
        }

        private System.Collections.IEnumerator ReturnAfterDelay(bool stopRecommended)
        {
            yield return new WaitForSeconds(PanicReturnDelaySeconds);
            EndSessionOverlay();
            TherapySessionHelper.ReturnToBaselineAfterPanic(stopRecommended);
        }

        // ---------- helpers ----------

        private void ShowMessage(string message, bool fade = true)
        {
            if (recText == null)
                return;

            recText.text = message;
            recGroup.alpha = 1f;
            if (fadeRoutine != null)
                StopCoroutine(fadeRoutine);
            fadeRoutine = fade ? StartCoroutine(FadeMessage()) : null;
        }

        private System.Collections.IEnumerator FadeMessage()
        {
            yield return new WaitForSeconds(3.5f);
            float t = 0f;
            while (t < 1f && recGroup != null)
            {
                t += Time.deltaTime;
                recGroup.alpha = 1f - t;
                yield return null;
            }
            fadeRoutine = null;
        }

        private static void SetLabelSize(Button button, float size)
        {
            var label = button.GetComponentInChildren<TextMeshProUGUI>();
            if (label != null)
                label.fontSizeMax = size;
        }

        private static void IgnoreLayout(GameObject go)
        {
            var layout = go.GetComponent<LayoutElement>();
            if (layout == null)
                layout = go.AddComponent<LayoutElement>();
            layout.ignoreLayout = true;
        }
    }
}
