// Temporary evaluation recorder. It only reads values and writes a CSV; it changes nothing in the app.
// Delete this file (and its .meta) after the performance evaluation.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using PhobiaReliefTherapy.Data;
using PhobiaReliefTherapy.Managers;

namespace PhobiaReliefTherapy.Testing
{
    public class EvalRecorder : MonoBehaviour
    {
        private readonly List<float> frameMs = new List<float>(256);
        private StreamWriter writer;
        private float windowStart;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            var go = new GameObject("EvalRecorder");
            DontDestroyOnLoad(go);
            go.AddComponent<EvalRecorder>();
        }

        private void Start()
        {
            string dir = Path.Combine(Application.persistentDataPath, "eval");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "run_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");
            writer = new StreamWriter(path) { AutoFlush = true };
            writer.WriteLine("time,scene,frames,avg_fps,p95_frame_ms,max_frame_ms,xr_active,xr_device,refresh_hz," +
                             "sensor_source,mock,heart_rate,head_rotation_speed,head_movement_score," +
                             "phobia,stage,therapist_mode,panic_events,highest_panic_score,safety_triggers");
            windowStart = Time.unscaledTime;
            Debug.Log("EvalRecorder: writing " + path);
        }

        private void Update()
        {
            frameMs.Add(Time.unscaledDeltaTime * 1000f);
            float elapsed = Time.unscaledTime - windowStart;
            if (elapsed < 1f || writer == null)
                return;

            frameMs.Sort();
            int n = frameMs.Count;
            float p95 = frameMs[Mathf.Clamp(Mathf.CeilToInt(n * 0.95f) - 1, 0, n - 1)];

            var sensor = SensorManager.Instance;
            var head = HeadMovementTracker.Instance;
            var c = CultureInfo.InvariantCulture;

            writer.WriteLine(string.Join(",",
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                SceneManager.GetActiveScene().name,
                n.ToString(c),
                (n / elapsed).ToString("F1", c),
                p95.ToString("F2", c),
                frameMs[n - 1].ToString("F2", c),
                XRSettings.isDeviceActive ? "1" : "0",
                (XRSettings.loadedDeviceName ?? "").Replace(',', ' '),
                XRDevice.refreshRate.ToString("F0", c),
                sensor != null ? sensor.SensorSourceName.Replace(',', ' ') : "None",
                sensor != null && sensor.UseMockSensor ? "1" : "0",
                (sensor != null ? sensor.CurrentHeartRate : 0).ToString(c),
                (head != null ? head.CurrentRotationSpeed : 0f).ToString("F2", c),
                (head != null ? head.CombinedMovementScore : 0f).ToString("F2", c),
                (UserData.SelectedPhobia ?? "").Replace(',', ' '),
                UserData.CurrentStage.ToString(c),
                UserData.IsTherapistMode ? "1" : "0",
                SessionMetrics.PanicEventCount.ToString(c),
                SessionMetrics.HighestPanicScore.ToString("F1", c),
                SessionMetrics.SafetyTriggerCount.ToString(c)));

            frameMs.Clear();
            windowStart = Time.unscaledTime;
        }

        private void OnDestroy()
        {
            writer?.Dispose();
            writer = null;
        }
    }
}
#endif
