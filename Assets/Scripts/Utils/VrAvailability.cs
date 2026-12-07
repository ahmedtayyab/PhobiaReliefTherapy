using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace PhobiaReliefTherapy
{
    /// <summary>
    /// True when Meta Quest Link (or another OpenXR headset) is actually presenting.
    /// XRSettings.isDeviceActive stays false for the first frames of a Link session.
    /// </summary>
    public static class VrAvailability
    {
        private static readonly List<XRDisplaySubsystem> Displays = new List<XRDisplaySubsystem>();

        public static bool IsHeadsetPresent()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return true;
#else
            if (XRSettings.isDeviceActive)
                return true;

            Displays.Clear();
            SubsystemManager.GetSubsystems(Displays);
            for (int i = 0; i < Displays.Count; i++)
            {
                XRDisplaySubsystem display = Displays[i];
                if (display != null && display.running)
                    return true;
            }

            return false;
#endif
        }
    }
}
