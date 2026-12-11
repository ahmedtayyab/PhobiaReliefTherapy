using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Unity.XR.CoreUtils;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace PhobiaReliefTherapy.VR
{
    /// <summary>
    /// Dynamically constructs a native XR Interaction Toolkit VR rig (XR Origin, controllers,
    /// laser pointers, and XR UI event systems) at runtime to support physical controller input.
    /// </summary>
    public static class VRRigBuilder
    {
        public static void BuildVRRig(Camera mainCamera, Canvas uiCanvas)
        {
            if (mainCamera == null) return;

            XROrigin existingOrigin = Object.FindObjectOfType<XROrigin>();
            if (existingOrigin != null)
            {
                var interactors = Object.FindObjectsOfType<UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor>();
                bool cameraMissing = existingOrigin.Camera == null;
                if (!cameraMissing && interactors != null && interactors.Length >= 2)
                {
                    RepairOrigin(existingOrigin, mainCamera);
                    if (uiCanvas != null)
                        VrWorldMenu.EnsureVrRaycaster(uiCanvas);
                    EnsureXrEventSystem();
                    return;
                }

                Object.Destroy(existingOrigin.gameObject);
            }

            Debug.Log("[VRRigBuilder] Dynamically building native XR Interaction Rig...");

            // 1. Create XR Interaction Manager
            XRInteractionManager interactionManager = Object.FindObjectOfType<XRInteractionManager>();
            if (interactionManager == null)
            {
                GameObject managerGO = new GameObject("XR Interaction Manager", typeof(XRInteractionManager));
                interactionManager = managerGO.GetComponent<XRInteractionManager>();
            }

            // 2. Create XR Origin Root while inactive so tracking is configured before OnEnable.
            GameObject originGO = new GameObject("XR Origin");
            originGO.SetActive(false);
            XROrigin origin = originGO.AddComponent<XROrigin>();

            // Align the VR Rig to the camera's X and Z position, but place it on the floor (Y = 0)
            float initialCameraHeight = mainCamera.transform.position.y;
            originGO.transform.position = new Vector3(mainCamera.transform.position.x, 0f, mainCamera.transform.position.z);
            originGO.transform.rotation = Quaternion.Euler(0f, mainCamera.transform.rotation.eulerAngles.y, 0f);

            // Create Camera Offset parent
            GameObject offsetGO = new GameObject("Camera Offset");
            offsetGO.transform.SetParent(originGO.transform, false);
            origin.CameraFloorOffsetObject = offsetGO;

            // Reparent Main Camera relative to the VR Rig
            EnsureTrackedPose(mainCamera);
            mainCamera.transform.SetParent(offsetGO.transform, false);
            // Position the camera at its initial height relative to the floor offset object
            mainCamera.transform.localPosition = new Vector3(0f, initialCameraHeight, 0f);
            mainCamera.transform.localRotation = Quaternion.identity;
            origin.Camera = mainCamera;

            // Set default Camera Y Offset for non-tracked/Device-based fallback environments
            origin.CameraYOffset = initialCameraHeight;
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
            originGO.SetActive(true);

            // 3. Create Left and Right Hand Controllers with Raycast Visuals and Comfort Offset
            CreateController(offsetGO.transform, "Left Hand Controller",  XRNode.LeftHand,  interactionManager, mainCamera);
            CreateController(offsetGO.transform, "Right Hand Controller", XRNode.RightHand, interactionManager, mainCamera);

            // 4. Configure Canvas for tracked controller raycasting
            if (uiCanvas != null)
                VrWorldMenu.EnsureVrRaycaster(uiCanvas);

            EnsureXrEventSystem();
        }

        private static void RepairOrigin(XROrigin origin, Camera mainCamera)
        {
            if (origin == null || mainCamera == null)
                return;

            if (origin.CameraFloorOffsetObject == null)
            {
                var offsetGO = new GameObject("Camera Offset");
                offsetGO.transform.SetParent(origin.transform, false);
                origin.CameraFloorOffsetObject = offsetGO;
                if (mainCamera.transform.parent != offsetGO.transform)
                    mainCamera.transform.SetParent(offsetGO.transform, true);
            }

            EnsureTrackedPose(mainCamera);
            origin.Camera = mainCamera;
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
            if (origin.CameraYOffset < 0.2f)
                origin.CameraYOffset = Mathf.Max(1.3f, mainCamera.transform.localPosition.y);
        }

        private static void EnsureTrackedPose(Camera mainCamera)
        {
            var legacyTrackedPoseDriver = mainCamera.gameObject.GetComponent<UnityEngine.SpatialTracking.TrackedPoseDriver>();
            if (legacyTrackedPoseDriver != null)
                Object.DestroyImmediate(legacyTrackedPoseDriver);

            var trackedPoseDriver = mainCamera.gameObject.GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
            if (trackedPoseDriver == null)
                trackedPoseDriver = mainCamera.gameObject.AddComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();

            trackedPoseDriver.trackingType = UnityEngine.InputSystem.XR.TrackedPoseDriver.TrackingType.RotationAndPosition;
            if (trackedPoseDriver.positionInput.action == null)
            {
                var positionAction = new UnityEngine.InputSystem.InputAction("Position", binding: "<XRHMD>/centerEyePosition");
                positionAction.Enable();
                trackedPoseDriver.positionInput = new UnityEngine.InputSystem.InputActionProperty(positionAction);
            }

            if (trackedPoseDriver.rotationInput.action == null)
            {
                var rotationAction = new UnityEngine.InputSystem.InputAction("Rotation", binding: "<XRHMD>/centerEyeRotation");
                rotationAction.Enable();
                trackedPoseDriver.rotationInput = new UnityEngine.InputSystem.InputActionProperty(rotationAction);
            }
        }

        private static void EnsureXrEventSystem()
        {
            EventSystem eventSystem = Object.FindObjectOfType<EventSystem>();
            if (eventSystem == null)
                return;

            var oldInputModule = eventSystem.GetComponent<BaseInputModule>();
            if (oldInputModule != null && oldInputModule is not XRUIInputModule)
                Object.Destroy(oldInputModule);

            if (eventSystem.GetComponent<XRUIInputModule>() == null)
                eventSystem.gameObject.AddComponent<XRUIInputModule>();
        }

        private static void CreateController(Transform parent, string name, XRNode node,
                                             XRInteractionManager interactionManager, Camera mainCamera)
        {
            // Build inactive and activate at the end: XRInteractorLineVisual looks up the ray interactor
            // once in Awake, so every component must exist before any Awake/OnEnable runs.
            GameObject controllerGO = new GameObject(name);
            controllerGO.SetActive(false);
            controllerGO.AddComponent<XRController>();
            controllerGO.AddComponent<UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor>();
            controllerGO.AddComponent<LineRenderer>();
            controllerGO.AddComponent<UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals.XRInteractorLineVisual>();
            controllerGO.transform.SetParent(parent, false);

            // Configure Device-Based Controller tracking
            XRController controller = controllerGO.GetComponent<XRController>();
            controller.controllerNode = node;

            // ── Ray Origin ────────────────────────────────────────────────────────
            // Parent the Ray Origin directly to the controller so aiming is controller-driven.
            // We apply a comfort pointing angle (15 degrees pitch down) so the user does not have
            // to bend their hand or wrist down to aim at the UI panel.
            GameObject rayOriginGO = new GameObject("Ray Origin");
            rayOriginGO.transform.SetParent(controllerGO.transform, false);
            rayOriginGO.transform.localPosition = new Vector3(0f, -0.02f, 0.05f); // slightly forward/down from grip anchor
            rayOriginGO.transform.localRotation = Quaternion.Euler(15f, 0f, 0f);

            UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor rayInteractor = controllerGO.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor>();
            rayInteractor.interactionManager  = interactionManager;
            rayInteractor.rayOriginTransform  = rayOriginGO.transform;
            rayInteractor.attachTransform     = rayOriginGO.transform;
            rayInteractor.lineType = UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor.LineType.StraightLine;
            rayInteractor.maxRaycastDistance = 10f;
            rayInteractor.enableUIInteraction = true;
            var triggerProp = typeof(UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor).GetProperty("raycastTriggerInteraction");
            if (triggerProp != null && triggerProp.CanWrite)
                triggerProp.SetValue(rayInteractor, QueryTriggerInteraction.Collide);

            // ── Line Renderer (laser visual) ──────────────────────────────────────
            LineRenderer lineRenderer = controllerGO.GetComponent<LineRenderer>();
            lineRenderer.startWidth    = 0.005f;
            lineRenderer.endWidth      = 0.001f;
            lineRenderer.useWorldSpace = true;

            Shader defaultShader = Shader.Find("Sprites/Default")
                                ?? Shader.Find("Legacy Shaders/Particles/Alpha Blended Premultiply");
            if (defaultShader != null)
                lineRenderer.material = new Material(defaultShader);

            // Configure visual line colors directly
            lineRenderer.startColor = new Color(0f, 0.9f, 1f, 0.8f);
            lineRenderer.endColor   = new Color(0f, 0.9f, 1f, 0.1f);
            lineRenderer.enabled = false;

            // ── Configure XR Interactor Line Visual ──────────────────────────────
            // XRInteractorLineVisual overrides the LineRenderer colors and widths at runtime,
            // so we must configure its gradient directly in code.
            UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals.XRInteractorLineVisual lineVisual = controllerGO.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals.XRInteractorLineVisual>();
            if (lineVisual != null)
            {
                Gradient laserGradient = new Gradient();
                laserGradient.SetKeys(
                    new GradientColorKey[] { 
                        new GradientColorKey(new Color(0f, 0.9f, 1f), 0f), 
                        new GradientColorKey(new Color(0f, 0.9f, 1f), 1f) 
                    },
                    new GradientAlphaKey[] { 
                        new GradientAlphaKey(0.8f, 0f), 
                        new GradientAlphaKey(0.1f, 1f) 
                    }
                );

                lineVisual.validColorGradient = laserGradient;
                lineVisual.invalidColorGradient = laserGradient;
                lineVisual.lineWidth = 0.005f;
                lineVisual.enabled = false;
            }

            var gate = controllerGO.AddComponent<ControllerLaserGate>();
            gate.node = node;
            gate.line = lineRenderer;
            gate.visual = lineVisual;

            controllerGO.SetActive(true);
        }

        /// <summary>
        /// Untracked controllers sit inside the headset and draw a line through the view.
        /// The laser only appears once that hand is actually tracking.
        /// </summary>
        private sealed class ControllerLaserGate : MonoBehaviour
        {
            public XRNode node;
            public LineRenderer line;
            public Behaviour visual;

            private void LateUpdate()
            {
                bool tracked = false;
                InputDevice device = InputDevices.GetDeviceAtXRNode(node);
                if (device.isValid && device.TryGetFeatureValue(CommonUsages.isTracked, out bool isTracked))
                    tracked = isTracked;

                if (line != null && line.enabled != tracked)
                    line.enabled = tracked;
                if (visual != null && visual.enabled != tracked)
                    visual.enabled = tracked;
            }
        }
    }
}
