using UnityEngine;
using UnityEngine.UI;
using TMPro;
using PhobiaReliefTherapy.Data;
using PhobiaReliefTherapy.Managers;
using PhobiaReliefTherapy.Theme;

namespace PhobiaReliefTherapy.Therapy
{
    /// <summary>
    /// Shared Phase 2 helpers for exposure scenes - emergency stop, session completion routing.
    /// </summary>
    public static class TherapySessionHelper
    {
        /// <summary>
        /// Puts the exposure camera back only while it still belongs to the scene that is closing.
        /// Camera.main during unload can already be the next scene, and writing to it twists the headset view.
        /// </summary>
        public static void RestoreSceneCamera(GameObject owner, Quaternion originalRotation, CameraClearFlags originalClearFlags)
        {
            Camera camera = Camera.main;
            if (camera == null || owner == null || camera.gameObject.scene != owner.scene)
                return;

            camera.transform.localRotation = originalRotation;
            camera.clearFlags = originalClearFlags;
        }

        public static void BeginExposureSession(System.Action<PanicDetectionService.PanicEvaluation> onSafetyTriggered = null)
        {
            LocalSessionStore.ClearOpenSession();
            ExposureSessionMonitor.EnsureInstanceExists();
            ExposureSessionMonitor.Instance.StartMonitoring(onSafetyTriggered);
        }

        public static void AbortToSafeRoom(bool aborted)
        {
            ExposureSessionMonitor.EnsureInstanceExists();
            if (ExposureSessionMonitor.Instance != null)
                ExposureSessionMonitor.Instance.StopMonitoring(aborted);

            UserData.SessionWasAborted = aborted;
            TryPersistSession();
            SceneLoader.Instance.LoadScene("SafeRoomScene");
        }

        public static void CompleteExposureSession(bool aborted)
        {
            ExposureSessionMonitor.EnsureInstanceExists();
            if (ExposureSessionMonitor.Instance != null)
                ExposureSessionMonitor.Instance.StopMonitoring(aborted);

            UserData.SessionWasAborted = aborted;
            TryPersistSession();
            SceneLoader.Instance.LoadScene("FeedbackScene");
        }

        /// <summary>
        /// Panic during exposure: save the session as aborted and send the user back to the
        /// baseline screen to recalibrate. Replaces the old "AI lowers the stage" behaviour.
        /// </summary>
        public static void ReturnToBaselineAfterPanic(bool stopRecommended = false)
        {
            ExposureSessionMonitor.EnsureInstanceExists();
            if (ExposureSessionMonitor.Instance != null)
                ExposureSessionMonitor.Instance.StopMonitoring(true);

            UserData.SessionWasAborted = true;
            TryPersistSession();

            // Fresh state for the next attempt; the aborted session is already saved above.
            UserData.ResetSessionState();
            UserData.ReturnedToBaselineAfterPanic = true;
            UserData.StopRecommendedAfterPanic = stopRecommended;
            SceneLoader.Instance.LoadScene("BaselineScene");
        }

        /// <summary>
        /// Therapist Mode: end the current exposure (saved as completed early) and open another scene,
        /// e.g. the phobia selection screen.
        /// </summary>
        public static void EndSessionAndLoad(string sceneName)
        {
            ExposureSessionMonitor.EnsureInstanceExists();
            if (ExposureSessionMonitor.Instance != null)
                ExposureSessionMonitor.Instance.StopMonitoring(true);

            UserData.SessionWasAborted = true;
            TryPersistSession();
            UserData.ResetSessionState();
            SceneLoader.Instance.LoadScene(sceneName);
        }

        /// <summary>
        /// Switch the live exposure to another stage (1-3) without leaving the scene.
        /// Used by the "next stage" suggestion button and the Therapist Mode stage buttons.
        /// </summary>
        public static void SetLiveStage(int stage)
        {
            stage = Mathf.Clamp(stage, 1, 3);
            UserData.CurrentStage = stage;
            UserData.SelectedDifficulty = PhobiaCatalog.DifficultyFromStage(stage);
            ApplyDifficultyToSkyboxMaterial(RenderSettings.skybox);
            AdaptiveExposureController.RaiseStageChanged(stage);
        }

        private static void TryPersistSession()
        {
            try
            {
                LocalSessionStore.PersistFromCurrentMetrics();
            }
            catch (System.Exception ex)
            {
                Debug.LogError("Session persist failed: " + ex.Message);
            }
        }

        public static int GetAssignedExposureStage()
        {
            return Mathf.Clamp(UserData.CurrentStage, 1, 3);
        }

        public static int GetStageCountForDifficulty()
        {
            // One stage per session; the user (or therapist) may switch it live.
            return 1;
        }

        public static float GetSkyboxExposureForDifficulty()
        {
            switch (UserData.SelectedDifficulty)
            {
                case "Medium":
                    return 1.15f;
                case "High":
                    return 1.35f;
                default:
                    return 1.0f;
            }
        }

        public static void ApplyDifficultyToSkyboxMaterial(Material skyboxMat)
        {
            if (skyboxMat == null)
                return;

            skyboxMat.SetFloat("_Exposure", GetSkyboxExposureForDifficulty());
        }

        public static Button CreateEmergencyStopButton(Transform panelParent)
        {
            if (panelParent == null)
            {
                var canvas = Object.FindObjectOfType<Canvas>();
                if (canvas != null)
                    panelParent = canvas.transform;
            }

            if (panelParent == null)
                return null;

            var existing = panelParent.Find("EmergencyStopButton");
            if (existing != null)
                return existing.GetComponent<Button>();

            var buttonGO = new GameObject("EmergencyStopButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            buttonGO.transform.SetParent(panelParent, false);

            var rect = buttonGO.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.12f);
            rect.anchorMax = new Vector2(0.5f, 0.12f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(260f, 52f);
            rect.anchoredPosition = Vector2.zero;

            var ignoreLayout = buttonGO.AddComponent<UnityEngine.UI.LayoutElement>();
            ignoreLayout.ignoreLayout = true;

            var theme = buttonGO.AddComponent<ThemeableUI>();
            theme.elementType = UIElementType.SecondaryButton;

            var textGO = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            textGO.transform.SetParent(buttonGO.transform, false);
            var textRect = textGO.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;

            var tmp = textGO.GetComponent<TextMeshProUGUI>();
            tmp.text = "Emergency  |  A / X";
            tmp.alignment = TextAlignmentOptions.Center;

            var textTheme = textGO.AddComponent<ThemeableUI>();
            textTheme.elementType = UIElementType.ButtonText;
            theme.ApplyTheme();
            textTheme.ApplyTheme();

            return buttonGO.GetComponent<Button>();
        }

        public static void WireEmergencyStop(Button emergencyButton, System.Action onTriggered)
        {
            if (emergencyButton == null)
                return;

            emergencyButton.onClick.RemoveAllListeners();
            emergencyButton.onClick.AddListener(() =>
            {
                SessionMetrics.SafetyTriggerCount++;
                onTriggered?.Invoke();
            });
        }
    }
}
