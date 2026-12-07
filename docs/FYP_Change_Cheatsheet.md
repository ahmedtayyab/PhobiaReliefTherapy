# FYP live-change cheatsheet

All paths are under `Assets/Scripts/`. Line numbers are for branch `fyp-final-changes` and may drift by a few lines, so search for the quoted text instead if a line looks off.
After any edit: save, wait for Unity to recompile (spinner bottom-right), then press Play. Nothing needs rebuilding in the Editor.

---

## 0. Sensor mode (VR / Polar vs desktop simulation)

| Want | Do |
|---|---|
| Real Polar + VR (default now) | Nothing. `SensorManager.cs` `DesktopSimulation` defaults to OFF. |
| Desktop simulation (no Polar) | In Play mode, "Editor vitals" panel → **Switch to desktop simulation**. Remembered in `PlayerPrefs` key `prt_editor_desktop_simulation`. |
| Back to real Polar | Panel → **Switch to real Polar (UDP)**, then run `python tools/polar_hr_bridge.py`. |
| Force simulation always | `SensorManager.cs`: change `GetInt(DesktopSimPrefKey, 0)` to `GetInt(DesktopSimPrefKey, 1)`. |

Simulation only exists in the Unity Editor. Built apps (Quest / Windows) always use the real sensor path.

Simulation keys: `+` / `-` BPM, `P` panic, `C` calm, `J` head jerk, `F1` skip timer, `F8` collapse panel.

---

## 1. Change the time of a stage / session

**Exposure length (all stages)** - `Data/SessionTiming.cs`
```csharp
public static float ExposureSeconds => 120f;   // change 120f
public static float BaselineSeconds => 60f;     // baseline length
public static float SafeRoomCountdownSeconds => 5f;
```

**Different time per stage** - replace the one line in `Data/SessionTiming.cs`:
```csharp
public static float ExposureSeconds
{
    get
    {
        switch (UserData.CurrentStage)
        {
            case 1: return 60f;    // Beginner
            case 2: return 120f;   // Intermediate
            default: return 180f;  // Advanced
        }
    }
}
```
No extra `using` is needed (same namespace). The three scene managers read it once at start (`HeightManager.cs` ~508, `CrowdManager.cs` ~520, `DarknessManager.cs` ~550: `float remaining = SessionTiming.ExposureSeconds;`), so switching stage mid-session keeps the original timer.

**Different time per phobia** - same property, switch on `UserData.SelectedPhobia` ("Height" / "Crowd" / "Darkness").

---

## 2. Baseline requirements (how the AI picks the stage)

`Therapy/ExposureStageAdvisor.cs`, lines ~16-24:
```csharp
bool lowMovement = headMovementScore <= 16f;        // head-movement limit for stage 3
bool moderateMovement = headMovementScore <= 28f;   // head-movement limit for stage 2

if (baselineHeartRate <= HeartRateBleConstants.StageAdvancedMaxBpm && lowMovement) aiStage = 3;
else if (baselineHeartRate <= HeartRateBleConstants.StageIntermediateMaxBpm && moderateMovement) aiStage = 2;
else aiStage = 1;
```
BPM limits live in `Managers/HeartRate/HeartRateBleConstants.cs`:
```csharp
public const int StageAdvancedMaxBpm = 200;      // baseline HR must be <= this for Stage 3
public const int StageIntermediateMaxBpm = 170;  // baseline HR must be <= this for Stage 2
```
**Heads up:** 200 / 170 are far above a resting heart rate, so only head movement decides the stage today. For a realistic rule use e.g. `StageAdvancedMaxBpm = 75`, `StageIntermediateMaxBpm = 90` (anything above 90 resting -> Stage 1).

Baseline head-movement floor used by panic maths: `Therapy/PanicDetectionService.cs` `Math.Max(15f, SessionMetrics.BaselineHeadMovementScore)` (line ~76).

---

## 3. "Only one stage" / a particular stage number

**Force every session to stage N (AI mode)** - `Therapy/ExposureStageAdvisor.cs`, right after the `if/else if/else` that sets `aiStage`:
```csharp
aiStage = 2;   // always Stage 2 (1 = Beginner, 2 = Intermediate, 3 = Advanced)
```

**Block the next-stage button / cap the highest stage** - `Therapy/AdaptiveExposureController.cs`, add a constant and use it in the two places that say `UserData.CurrentStage < 3` / `>= 3`:
```csharp
private const int MaxStage = 2;   // highest stage allowed
// ShowNextStageSuggestion():  if (nextStageButton == null || UserData.CurrentStage >= MaxStage) return;
// AcceptNextStage():          if (returningToBaseline || UserData.CurrentStage >= MaxStage) return;
// OnEvaluation():             ... && UserData.CurrentStage < MaxStage) ShowNextStageSuggestion();
```

**Turn the next-stage suggestion off completely** - `AdaptiveExposureController.cs`, first line of `ShowNextStageSuggestion()`: add `return;`.

**Therapist Mode only offers some stages** - `Therapy/PhobiaSelectionManager.cs`, after the three stage buttons are created (~line 150), e.g. hide Advanced:
```csharp
advanced.gameObject.SetActive(false);
```
and in `AdaptiveExposureController.cs` `BuildTherapistPanel`, change `for (int stage = 1; stage <= 3; stage++)` to `<= 2`.

---

## 4. Panic: what counts, how fast, what happens

**All in these files**

| Setting | File | Line / text | Now |
|---|---|---|---|
| Panic score that counts as panic | `Therapy/ExposureSessionMonitor.cs` | `evaluation.PanicScore >= 10f` (2 places, ~128 and ~136) | 10 |
| Same threshold in classification | `Therapy/PanicDetectionService.cs` | `panicScore < 10f` (~53) and `< 18f` (~58) | 10 / 18 |
| Same threshold for "calm" | `Therapy/AdaptiveExposureController.cs` | `evaluation.PanicScore < 10f` (~232) | 10 |
| Seconds in a row before leaving | `Therapy/ExposureSessionMonitor.cs` | `PanicConfirmSeconds = 2f` (~26) | 2 s |
| Grace period at start of exposure | `Therapy/ExposureSessionMonitor.cs` | `SafetyGraceSeconds = 20f` (~25) | 20 s |
| Delay + message before baseline | `Therapy/AdaptiveExposureController.cs` | `PanicReturnDelaySeconds = 2.5f` (~22) | 2.5 s |
| Seconds calm before suggestion button | `Therapy/AdaptiveExposureController.cs` | `CalmSecondsBeforeSuggestion = 20f` (~21) | 20 s |

If asked for a *single* panic threshold, add this to `PanicDetectionService.cs` and replace every `10f` above with it:
```csharp
public const float PanicScoreThreshold = 10f;
```

**Where panic sends the user**
- Baseline screen (current): `TherapySessionHelper.ReturnToBaselineAfterPanic()`
- Safe Room instead: in `Therapy/AdaptiveExposureController.cs` `ReturnAfterDelay()` replace the last line with `TherapySessionHelper.AbortToSafeRoom(true);` (do the same in the three `OnSafetyTriggered` methods in `HeightManager.cs`, `CrowdManager.cs`, `DarknessManager.cs`).
- Just lower the stage again (old behaviour): `TherapySessionHelper.SetLiveStage(Mathf.Max(1, UserData.CurrentStage - 1));` inside `HandlePanic`.

**Only react to severe panic (not mild)** - `ExposureSessionMonitor.cs`, change the two `evaluation.PanicScore >= 10f` that feed `consecutivePanicSeconds` (~136) to `>= 18f`.

**Turn automatic panic return off** - `ExposureSessionMonitor.cs`: the condition already has `!UserData.IsTherapistMode &&`; to disable for everyone, replace that with `false &&`.

---

## 5. Stress / panic formulas

`Therapy/PanicDetectionService.cs`
```csharp
// line ~35 - weights (must add to 1.0)
float panicScore = (deltaHr * 0.5f) + (hmScore * 0.3f) + (tsScore * 0.2f);

// line ~80 - head movement score (0-100): excess over baseline, scaled by 45
return Math.Min(100f, excess / baseline * 45f);

// line ~88 - time-spent score: ramps 0 -> 100 over 15 s of sustained stress
if (consecutiveStressSeconds < 15f) return Math.Min(100f, consecutiveStressSeconds / 15f * 100f);

// lines 12-14 - jumps straight to Safe-Room level / minimum panic
DeltaHrHighPriorityThreshold = 32f;  DeltaHrImmediateEvaluateThreshold = 36f;  SafeRoomScoreThreshold = 22f;
// line ~67 - severe panic also needs HR >= 20 BPM above baseline
evaluation.TriggerSafetyMechanism = panicScore >= SafeRoomScoreThreshold && deltaHr >= 20f;
```
`deltaHr = current BPM - baseline BPM`. `ExposureSessionMonitor.cs` line ~120 decides when the "sustained stress" timer runs:
```csharp
if (deltaHr > 16f || movementScore > movementFloor * 2.4f) consecutiveStressSeconds += 1f;
```
Example "make HR matter more": `(deltaHr * 0.7f) + (hmScore * 0.2f) + (tsScore * 0.1f)`.

---

## 6. Other likely run-time requests

| Ask | File | Change |
|---|---|---|
| Simulated panic / mild anxiety strength | `Managers/HeartRate/HeartRateBleConstants.cs` | `PanicDeltaBpm = 32`, `MildAnxietyDeltaBpm = 18`, `InjectStepBpm = 8` |
| Allowed BPM range | same file | `TherapyMinBpm = 40`, `TherapyMaxBpm = 180`, `DeviceMin/MaxBpm = 30/220` |
| Brightness per stage (skybox) | `Therapy/TherapySessionHelper.cs` ~118 | `1.0f` / `1.15f` / `1.35f` in `GetSkyboxExposureForDifficulty()` |
| Graph refresh speed | `UI/SessionVitalsOverlay.cs` ~20 | `SampleInterval = 0.25f` |
| Next-stage button text / position / size | `AdaptiveExposureController.cs` `BuildNextStageButton()` / `ShowNextStageSuggestion()` | `sizeDelta`, `anchoredPosition`, the `"Calm - try Stage {next}  >"` string |
| Therapist panel layout / labels | `AdaptiveExposureController.cs` `BuildTherapistPanel()` | `sizeDelta = (560,120)`, button labels |
| Pre-session instructions text | `Therapy/PhobiaCatalog.cs` `PreSessionInstructions()` | edit the string |
| Phobia descriptions | `Therapy/PhobiaCatalog.cs` `Description()` | edit the strings |
| Stage names (Beginner / Intermediate / Advanced) | `Therapy/PhobiaCatalog.cs` `ToDifficultyLabel()` and `PhobiaSelectionManager.cs` button labels | edit the strings |
| Emergency button label / position | `Therapy/TherapySessionHelper.cs` `CreateEmergencyStopButton()` | `"Emergency  |  A / X"`, `anchorMin/Max` |
| Therapist Mode name on admin hub | `Admin/AdminDashboardManager.cs` | `"Therapist Mode (manual stages)"` |
| Skip button (editor only) | `Testing/EditorTherapySimulator.cs` | `KeyCode.F1` |
| Admin / seed accounts | `Data/LocalAccountStore.cs` ~289 | `admin@phobia.local` seed |
| Stage images | `Resources/height_image{1,2,3}.jpeg`, `crowd_image{1,2,3}.jpeg` (loaded in each manager's `Load*TextureForStage`) | replace the file, same name |

---

## 7. Where things happen (for explaining the flow)

1. Dashboard -> **Start New Session** -> `PhobiaSelectionManager` (phobia) -> `BaselineManager` (measure HR + head movement)
2. `ExposureStageAdvisor.AssignStageFromBaseline()` picks the stage (AI mode) or keeps the therapist's choice (Therapist Mode)
3. `SafeRoomManager` countdown -> `HeightManager` / `CrowdManager` / `DarknessManager`
4. `ExposureSessionMonitor` samples HR + head movement every 1 s -> `PanicDetectionService.Evaluate()` -> `AdaptiveExposureController`
5. Calm: suggestion button. Panic: `TherapySessionHelper.ReturnToBaselineAfterPanic()` -> `BaselineScene`.
6. Finish: `FeedbackScene`, session saved by `LocalSessionStore.PersistFromCurrentMetrics()`; graphs come from `SessionVitalsOverlay` and the admin analytics.
