using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Hands;

namespace UnityEngine.XR.Hands.Samples.GestureSample
{
    /// <summary>
    /// Implements a virtual hand joystick and swipe gesture detector using Unity XR Hands.
    /// It tracks finger tip (e.g., thumb or index tip) displacement relative to the palm's local coordinate space,
    /// generating joystick values (Vector2) and discrete swipe events (Left/Right/Up/Down).
    /// </summary>
    public class HandJoystickController : MonoBehaviour
    {
        public enum ActivationMode
        {
            AlwaysActive, // Tracks continuously whenever the hand is visible
            ActiveOnPinch, // Starts tracking only when thumb and index finger pinch together
            ActiveOnButtonPress // Custom trigger (can be enabled via external script)
        }

        [Header("References")]
        [SerializeField]
        [Tooltip("The XRHandTrackingEvents component to receive updated joint data.")]
        private XRHandTrackingEvents m_HandTrackingEvents;

        [Header("Tracking Configuration")]
        [SerializeField]
        [Tooltip("Activation style. ActiveOnPinch is highly recommended for virtual joysticks.")]
        private ActivationMode m_ActivationMode = ActivationMode.ActiveOnPinch;

        [SerializeField]
        [Tooltip("The finger to track for deflection relative to the palm. Defaults to Thumb.")]
        private XRHandFingerID m_JoystickFinger = XRHandFingerID.Thumb;

        [SerializeField]
        [Tooltip("Pinch distance threshold in meters. (Only used if ActivationMode is ActiveOnPinch)")]
        private float m_PinchThreshold = 0.025f; // 2.5 cm

        [SerializeField]
        [Tooltip("Release distance threshold in meters to stop pinching.")]
        private float m_ReleaseThreshold = 0.035f; // 3.5 cm

        [Header("Joystick Settings")]
        [SerializeField]
        [Tooltip("Maximum movement distance in meters representing 1.0 on the joystick axis.")]
        private float m_MaxDeflection = 0.04f; // 4 cm deflection for full joystick output

        [SerializeField]
        [Tooltip("Deadzone distance in meters to avoid drift.")]
        private float m_Deadzone = 0.005f; // 5 mm

        [Header("Swipe Detection")]
        [SerializeField]
        [Tooltip("Enable swipe gesture detection (discrete rapid swipes).")]
        private bool m_EnableSwipeDetection = true;

        [SerializeField]
        [Tooltip("Minimum distance in meters to qualify as a swipe.")]
        private float m_SwipeDistanceThreshold = 0.02f; // 2 cm

        [SerializeField]
        [Tooltip("Maximum time in seconds for a swipe gesture to be completed.")]
        private float m_MaxSwipeTime = 0.25f;

        [Header("UI Visualizer Link (Optional)")]
        [SerializeField]
        [Tooltip("Visual indicator for moving Left.")]
        private GameObject m_LeftVisualIndicator;

        [SerializeField]
        [Tooltip("Visual indicator for moving Right.")]
        private GameObject m_RightVisualIndicator;

        [SerializeField]
        [Tooltip("Visual indicator for moving Up/Forward.")]
        private GameObject m_UpVisualIndicator;

        [SerializeField]
        [Tooltip("Visual indicator for moving Down/Backward.")]
        private GameObject m_DownVisualIndicator;

        [Header("Events")]
        public UnityEvent OnJoystickStarted;
        public UnityEvent OnJoystickEnded;
        
        [Tooltip("Fires continuously with joystick X and Y values (-1.0 to 1.0).")]
        public UnityEvent<Vector2> OnJoystickUpdate;

        public UnityEvent OnSwipeLeft;
        public UnityEvent OnSwipeRight;
        public UnityEvent OnSwipeUp;
        public UnityEvent OnSwipeDown;

        // Runtime states
        private bool m_IsActive = false;
        private Vector3 m_NeutralRelativePosition; // The "center" position of the finger when joystick starts
        private Vector2 m_CurrentJoystickValue = Vector2.zero;
        private bool m_IsPinching = false;

        // Swipe tracking data
        private float m_ActivationTime;
        private Vector3 m_StartSwipeRelativePosition;
        private bool m_SwipeTriggered = false;

        public bool IsActive => m_IsActive;
        public Vector2 CurrentJoystickValue => m_CurrentJoystickValue;

        void Awake()
        {
            if (m_HandTrackingEvents == null)
            {
                m_HandTrackingEvents = GetComponentInParent<XRHandTrackingEvents>();
            }

            if (m_HandTrackingEvents == null)
            {
                Debug.LogWarning("HandJoystickController requires an XRHandTrackingEvents component. Please assign it in the Inspector.", this);
            }
        }

        void OnEnable()
        {
            if (m_HandTrackingEvents != null)
            {
                m_HandTrackingEvents.jointsUpdated.AddListener(OnJointsUpdated);
            }
        }

        void OnDisable()
        {
            if (m_HandTrackingEvents != null)
            {
                m_HandTrackingEvents.jointsUpdated.RemoveListener(OnJointsUpdated);
            }
            StopJoystick();
        }

        private void OnJointsUpdated(XRHandJointsUpdatedEventArgs args)
        {
            if (!m_HandTrackingEvents.handIsTracked)
            {
                StopJoystick();
                return;
            }

            var hand = args.hand;

            // 1. Get critical joints
            var palmJoint = hand.GetJoint(XRHandJointID.Palm);
            Pose palmPose = Pose.identity;
            if (!palmJoint.TryGetPose(out palmPose)) return;

            // Get finger tip joint based on configuration
            var tipJointID = GetTipJointID(m_JoystickFinger);
            var tipJoint = hand.GetJoint(tipJointID);
            Pose tipPose = Pose.identity;
            if (!tipJoint.TryGetPose(out tipPose)) return;

            // 2. Determine activation state
            bool shouldBeActive = false;
            
            if (m_ActivationMode == ActivationMode.AlwaysActive)
            {
                shouldBeActive = true;
            }
            else if (m_ActivationMode == ActivationMode.ActiveOnPinch)
            {
                // Measure pinch distance between thumb tip and index tip
                var thumbTip = hand.GetJoint(XRHandJointID.ThumbTip);
                var indexTip = hand.GetJoint(XRHandJointID.IndexTip);

                Pose thumbPose = Pose.identity;
                Pose indexPose = Pose.identity;
                if (thumbTip.TryGetPose(out thumbPose) && indexTip.TryGetPose(out indexPose))
                {
                    float dist = Vector3.Distance(thumbPose.position, indexPose.position);
                    
                    if (!m_IsPinching && dist <= m_PinchThreshold)
                    {
                        m_IsPinching = true;
                    }
                    else if (m_IsPinching && dist > m_ReleaseThreshold)
                    {
                        m_IsPinching = false;
                    }
                }
                else
                {
                    m_IsPinching = false;
                }

                shouldBeActive = m_IsPinching;
            }
            else // ActiveOnButtonPress
            {
                shouldBeActive = m_IsActive;
            }

            // Calculate current relative position of finger tip in palm-local space
            // In Palm space:
            // X-axis: Left/Right (positive X is right in right hand, left in left hand depending on tracking runtime)
            // Y-axis: Height perpendicular to palm
            // Z-axis: Forward pointing along the fingers
            Vector3 currentRelativePos = Quaternion.Inverse(palmPose.rotation) * (tipPose.position - palmPose.position);

            // Handle transition states
            if (shouldBeActive && !m_IsActive)
            {
                StartJoystick(currentRelativePos);
            }
            else if (!shouldBeActive && m_IsActive)
            {
                StopJoystick();
                return;
            }

            if (m_IsActive)
            {
                UpdateJoystickState(currentRelativePos, hand.handedness == Handedness.Left);
            }
        }

        private void StartJoystick(Vector3 initialRelativePos)
        {
            m_IsActive = true;
            m_NeutralRelativePosition = initialRelativePos;
            m_StartSwipeRelativePosition = initialRelativePos;
            m_ActivationTime = Time.time;
            m_SwipeTriggered = false;
            m_CurrentJoystickValue = Vector2.zero;

            OnJoystickStarted?.Invoke();
        }

        private void StopJoystick()
        {
            if (!m_IsActive) return;

            m_IsActive = false;
            m_CurrentJoystickValue = Vector2.zero;
            UpdateVisuals(Vector2.zero);

            OnJoystickEnded?.Invoke();
            OnJoystickUpdate?.Invoke(Vector2.zero);
        }

        private void UpdateJoystickState(Vector3 currentRelativePos, bool isLeftHand)
        {
            // Calculate displacement vector from the starting neutral center
            Vector3 displacement = currentRelativePos - m_NeutralRelativePosition;

            // Map displacement to joystick axes:
            // horizontal (X) = local X displacement
            // vertical (Y) = local Z displacement (finger extension/retraction)
            float rawX = displacement.x;
            float rawY = displacement.z;

            // Mirror X axis for left hand if desired, to ensure consistent swipe direction (e.g. pushing outward is positive)
            if (isLeftHand)
            {
                rawX = -rawX;
            }

            // Calculate magnitude
            float distance = Mathf.Sqrt(rawX * rawX + rawY * rawY);

            if (distance < m_Deadzone)
            {
                m_CurrentJoystickValue = Vector2.zero;
            }
            else
            {
                // Normalize and scale between 0.0 and 1.0 based on m_MaxDeflection
                float targetScale = Mathf.Clamp01((distance - m_Deadzone) / (m_MaxDeflection - m_Deadzone));
                Vector2 dir = new Vector2(rawX, rawY).normalized;
                m_CurrentJoystickValue = dir * targetScale;
            }

            // Fire continuous update event
            OnJoystickUpdate?.Invoke(m_CurrentJoystickValue);

            // Update UI/visual overlays
            UpdateVisuals(m_CurrentJoystickValue);

            // Process swipe gestures
            if (m_EnableSwipeDetection && !m_SwipeTriggered)
            {
                DetectSwipe(currentRelativePos, isLeftHand);
            }
        }

        private void DetectSwipe(Vector3 currentRelativePos, bool isLeftHand)
        {
            float elapsed = Time.time - m_ActivationTime;
            if (elapsed > m_MaxSwipeTime) return;

            Vector3 swipeDisplacement = currentRelativePos - m_StartSwipeRelativePosition;
            float rawX = swipeDisplacement.x;
            float rawY = swipeDisplacement.z;

            if (isLeftHand)
            {
                rawX = -rawX;
            }

            // Check if displacement has passed swipe threshold
            if (Mathf.Abs(rawX) >= m_SwipeDistanceThreshold)
            {
                m_SwipeTriggered = true;
                if (rawX > 0)
                {
                    OnSwipeRight?.Invoke();
                    Debug.Log("Micro Gesture: Swipe Right Detected");
                }
                else
                {
                    OnSwipeLeft?.Invoke();
                    Debug.Log("Micro Gesture: Swipe Left Detected");
                }
            }
            else if (Mathf.Abs(rawY) >= m_SwipeDistanceThreshold)
            {
                m_SwipeTriggered = true;
                if (rawY > 0)
                {
                    OnSwipeUp?.Invoke();
                    Debug.Log("Micro Gesture: Swipe Up Detected");
                }
                else
                {
                    OnSwipeDown?.Invoke();
                    Debug.Log("Micro Gesture: Swipe Down Detected");
                }
            }
        }

        private void UpdateVisuals(Vector2 joystickVal)
        {
            // Activate or deactivate visual arrow overlays based on deflection direction
            const float visualThreshold = 0.25f;

            if (m_LeftVisualIndicator != null)
                m_LeftVisualIndicator.SetActive(joystickVal.x < -visualThreshold);

            if (m_RightVisualIndicator != null)
                m_RightVisualIndicator.SetActive(joystickVal.x > visualThreshold);

            if (m_UpVisualIndicator != null)
                m_UpVisualIndicator.SetActive(joystickVal.y > visualThreshold);

            if (m_DownVisualIndicator != null)
                m_DownVisualIndicator.SetActive(joystickVal.y < -visualThreshold);
        }

        private XRHandJointID GetTipJointID(XRHandFingerID fingerID)
        {
            switch (fingerID)
            {
                case XRHandFingerID.Thumb: return XRHandJointID.ThumbTip;
                case XRHandFingerID.Index: return XRHandJointID.IndexTip;
                case XRHandFingerID.Middle: return XRHandJointID.MiddleTip;
                case XRHandFingerID.Ring: return XRHandJointID.RingTip;
                case XRHandFingerID.Little: return XRHandJointID.LittleTip;
                default: return XRHandJointID.ThumbTip;
            }
        }

        /// <summary>
        /// Helper method to retrieve the correct hand from the running subsystem.
        /// </summary>
        private XRHand GetHand()
        {
            if (m_HandTrackingEvents == null) return default;

            var subsystems = new System.Collections.Generic.List<XRHandSubsystem>();
            SubsystemManager.GetSubsystems(subsystems);
            for (int i = 0; i < subsystems.Count; ++i)
            {
                var subsystem = subsystems[i];
                if (subsystem.running)
                {
                    return m_HandTrackingEvents.handedness == Handedness.Left
                        ? subsystem.leftHand
                        : subsystem.rightHand;
                }
            }
            return default;
        }

        /// <summary>
        /// External method to manually trigger joystick start (for ActiveOnButtonPress mode)
        /// </summary>
        public void SetManualActive(bool active)
        {
            if (m_ActivationMode != ActivationMode.ActiveOnButtonPress) return;

            if (active && !m_IsActive)
            {
                // Find current relative position if possible
                var hand = GetHand();
                Pose palmPose = Pose.identity;
                if (hand.isTracked && hand.GetJoint(XRHandJointID.Palm).TryGetPose(out palmPose))
                {
                    var tipJoint = hand.GetJoint(GetTipJointID(m_JoystickFinger));
                    Pose tipPose = Pose.identity;
                    if (tipJoint.TryGetPose(out tipPose))
                    {
                        Vector3 relPos = Quaternion.Inverse(palmPose.rotation) * (tipPose.position - palmPose.position);
                        StartJoystick(relPos);
                    }
                }
            }
            else if (!active && m_IsActive)
            {
                StopJoystick();
            }
        }
    }
}
