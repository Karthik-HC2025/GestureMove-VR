using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Hands;

namespace UnityEngine.XR.Hands.Samples.GestureSample
{
    /// <summary>
    /// Coordinates all gesture tap and hold actions:
    /// - Single-Tap (Vertical pose): Toggles teleport ray (buffer-delayed to avoid conflicts).
    /// - Double-Tap & Hold (Vertical pose, within 3.0s): Triggers continuous walk locomotion.
    /// - Palm-Down Tap: Snap turns Left.
    /// - Palm-Up Tap: Snap turns Right.
    /// </summary>
    public class PinchTapTeleportController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField]
        [Tooltip("The XRHandTrackingEvents component to receive updated joint data.")]
        private XRHandTrackingEvents m_HandTrackingEvents;

        [SerializeField]
        [Tooltip("The Teleport Interactor (hand) GameObject to turn ON/OFF.")]
        private GameObject m_TeleportRay;

        [Header("Index Middle Joint Gesture Settings")]
        [SerializeField]
        [Tooltip("Distance in meters between thumb tip and index middle joint (Intermediate) to detect a pinch/tap.")]
        private float m_PinchThreshold = 0.05f; // 5.0 cm

        [SerializeField]
        [Tooltip("Distance in meters between thumb tip and index middle joint to release the pinch.")]
        private float m_ReleaseThreshold = 0.065f; // 6.5 cm

        [Header("Wrist Tilt Thresholds (Palm Normal Y-Axis)")]
        [SerializeField]
        [Tooltip("Dot product threshold below which the hand is horizontal palm-down (turning left).")]
        private float m_LeftTurnDotThreshold = -0.5f; // Palm facing down

        [SerializeField]
        [Tooltip("Dot product threshold above which the hand is horizontal palm-up (turning right).")]
        private float m_RightTurnDotThreshold = 0.5f; // Palm facing up

        [SerializeField]
        [Tooltip("Toggle this checkbox if left/right turns are swapped on your headset/rig.")]
        private bool m_ReverseTurnDirections = false;

        [Header("Cooldown & Buffer")]
        [SerializeField]
        [Tooltip("Minimum time in seconds between consecutive taps to prevent rapid double-clicks.")]
        private float m_TapCooldown = 0.25f; // 250 ms cooldown

        [SerializeField]
        [Tooltip("Delay in seconds to wait before executing a single-tap, to see if a second tap is starting.")]
        private float m_SingleTapBufferTime = 0.3f; // 300 ms window to detect double-tap walk

        [SerializeField]
        [Tooltip("Double tap window in seconds for forward walking sequence.")]
        private float m_DoubleTapTimeWindow = 3.0f; // 3.0 seconds

        [SerializeField]
        [Tooltip("Number of consecutive frames a pinch must be held to register.")]
        private int m_DebounceFrames = 3;

        [SerializeField]
        [Tooltip("Number of consecutive frames a release must be held to register.")]
        private int m_ReleaseDebounceFrames = 3; // Reduced to 3 frames for fast double-taps

        [SerializeField]
        [Tooltip("Number of consecutive frames to allow tracking loss before releasing the pinch.")]
        private int m_MaxTrackLossFrames = 10;

        [Header("Unified Events Routing")]
        [Tooltip("Fires on single-tap in vertical state to execute teleportation.")]
        public UnityEvent OnTeleportTriggered;

        [Tooltip("Fires when pinch-and-hold starts in vertical state to start movement.")]
        public UnityEvent OnWalkStarted;

        [Tooltip("Fires when pinch-and-hold is released to stop movement.")]
        public UnityEvent OnWalkStopped;

        [Tooltip("Legacy Walk Event binding for backwards compatibility.")]
        public UnityEvent OnDoubleTapWalkToggle;

        [Tooltip("Fires on single-tap in palm-down state to turn Left.")]
        public UnityEvent OnTurnLeftTriggered;

        [Tooltip("Fires on single-tap in palm-up state to turn Right.")]
        public UnityEvent OnTurnRightTriggered;

        private bool m_IsPinching = false;
        private bool m_RayIsActive = false;
        
        // Debounce counters
        private int m_PinchFrameCount = 0;
        private int m_ReleaseFrameCount = 0;
        private int m_TrackLossFrameCount = 0;
        private bool m_WasHandTrackedLastFrame = false;
        
        // Hold/Press tracking
        private float m_LastTapTime = 0f;
        private float m_LastLogTime = 0f;
        private float m_PressStartTime = 0f;
        private bool m_HoldActionTriggered = false;

        // Double-Tap & Hold walk state machine
        private bool m_HasFirstTapReleased = false;
        private float m_LastReleaseTime = 0f;
        private bool m_IsDoubleTapHoldActive = false;
        private bool m_IsVerticalPoseActive = false;
        private float m_RayActivatedTime = 0f;

        void Awake()
        {
            if (m_HandTrackingEvents == null)
            {
                m_HandTrackingEvents = GetComponentInParent<XRHandTrackingEvents>();
            }
        }

        void Start()
        {
            if (m_TeleportRay != null)
            {
                m_TeleportRay.SetActive(false);
            }

            if (m_HandTrackingEvents == null)
            {
                Debug.LogError("[PinchTapTeleportController] ERROR: Hand Tracking Events reference is NULL!", this);
            }
        }

        void OnEnable()
        {
            if (m_HandTrackingEvents != null)
            {
                m_HandTrackingEvents.jointsUpdated.AddListener(OnJointsUpdated);
            }
            ResetState();
        }

        void OnDisable()
        {
            if (m_HandTrackingEvents != null)
            {
                m_HandTrackingEvents.jointsUpdated.RemoveListener(OnJointsUpdated);
            }
            ResetState();
        }

        public void ResetState()
        {
            CancelScheduledSingleTap();
            if (m_HoldActionTriggered || m_IsDoubleTapHoldActive)
            {
                TriggerStopWalk();
            }

            m_IsPinching = false;
            m_RayIsActive = false;
            m_PinchFrameCount = 0;
            m_ReleaseFrameCount = 0;
            m_TrackLossFrameCount = 0;
            m_WasHandTrackedLastFrame = false;
            m_HoldActionTriggered = false;
            m_HasFirstTapReleased = false;
            m_LastReleaseTime = 0f;
            m_IsDoubleTapHoldActive = false;

            if (m_TeleportRay != null)
            {
                m_TeleportRay.SetActive(false);
            }
        }

        private bool TryGetThumbTipPose(XRHand hand, out Pose pose)
        {
            var tipJoint = hand.GetJoint(XRHandJointID.ThumbTip);
            if (tipJoint.TryGetPose(out pose) && pose.position.sqrMagnitude >= 0.0001f)
            {
                return true;
            }
            return false;
        }

        private bool TryGetIndexMiddleJointPose(XRHand hand, out Pose pose)
        {
            var pipJoint = hand.GetJoint(XRHandJointID.IndexIntermediate);
            if (pipJoint.TryGetPose(out pose) && pose.position.sqrMagnitude >= 0.0001f)
            {
                return true;
            }
            return false;
        }

        private void OnJointsUpdated(XRHandJointsUpdatedEventArgs args)
        {
            if (m_HandTrackingEvents.handIsTracked != m_WasHandTrackedLastFrame)
            {
                m_WasHandTrackedLastFrame = m_HandTrackingEvents.handIsTracked;
            }

            if (!m_HandTrackingEvents.handIsTracked)
            {
                HandleTrackingLoss();
                return;
            }

            var hand = args.hand;
            bool isPinchingNow = m_IsPinching;

            Pose thumbPose = Pose.identity;
            Pose indexIntermediatePose = Pose.identity;

            if (TryGetThumbTipPose(hand, out thumbPose) && TryGetIndexMiddleJointPose(hand, out indexIntermediatePose))
            {
                m_TrackLossFrameCount = 0;

                float distance = Vector3.Distance(thumbPose.position, indexIntermediatePose.position);

                if (!m_IsPinching && distance <= m_PinchThreshold)
                {
                    isPinchingNow = true;
                }
                else if (m_IsPinching && distance < m_ReleaseThreshold)
                {
                    isPinchingNow = true;
                }
                else
                {
                    isPinchingNow = false;
                }

                m_IsVerticalPoseActive = false;
                var palmJoint = hand.GetJoint(XRHandJointID.Palm);
                Pose palmPose;
                if (palmJoint.TryGetPose(out palmPose))
                {
                    Vector3 palmNormal = palmPose.rotation * Vector3.up;
                    float dot = Vector3.Dot(palmNormal.normalized, Vector3.up);
                    m_IsVerticalPoseActive = (dot >= m_LeftTurnDotThreshold && dot <= m_RightTurnDotThreshold);
                }

                // Auto-Deactivate ray on gesture drop or tracking loss
                if (m_RayIsActive && (!m_IsVerticalPoseActive))
                {
                    DeactivateRay();
                }

                // Auto-Deactivate ray on 10s timeout
                if (m_RayIsActive && (Time.time - m_RayActivatedTime >= 10.0f))
                {
                    DeactivateRay();
                }
            }
            else
            {
                HandleTrackingLoss();
                return;
            }

            ProcessPinchState(isPinchingNow);
        }

        private void DeactivateRay()
        {
            if (m_RayIsActive)
            {
                m_RayIsActive = false;
                if (m_TeleportRay != null)
                {
                    m_TeleportRay.SetActive(false);
                }
                Debug.Log("[Locomotion] Teleport ray deactivated.");
            }
        }

        private void TriggerStartWalk()
        {
            Debug.Log("[Locomotion] Vertical Double-Tap Hold -> Walk Started");
            OnWalkStarted?.Invoke();
            OnDoubleTapWalkToggle?.Invoke();

            var moveForward = FindFirstObjectByType<GestureMoveForward>();
            if (moveForward != null)
            {
                moveForward.StartMovement();
            }
        }

        private void TriggerStopWalk()
        {
            Debug.Log("[Locomotion] Walk Stopped");
            OnWalkStopped?.Invoke();

            var moveForward = FindFirstObjectByType<GestureMoveForward>();
            if (moveForward != null)
            {
                moveForward.StopMovement();
            }
        }

        private void HandleTrackingLoss()
        {
            if (m_IsPinching || m_IsDoubleTapHoldActive || m_HoldActionTriggered)
            {
                m_TrackLossFrameCount++;
                if (m_TrackLossFrameCount >= m_MaxTrackLossFrames)
                {
                    ProcessPinchState(false);
                }
            }

            if (m_RayIsActive)
            {
                DeactivateRay();
            }
        }

        private void ProcessPinchState(bool isPinchingNow)
        {
            if (isPinchingNow)
            {
                m_ReleaseFrameCount = 0;
                m_PinchFrameCount++;

                if (m_PinchFrameCount >= m_DebounceFrames && !m_IsPinching)
                {
                    m_IsPinching = true;
                    m_PressStartTime = Time.time;

                    // Cancel pending single tap only if ray is not active
                    if (!m_RayIsActive)
                    {
                        CancelScheduledSingleTap();
                    }

                    if (m_IsVerticalPoseActive && !m_RayIsActive)
                    {
                        if (m_HasFirstTapReleased && (Time.time - m_LastReleaseTime <= m_DoubleTapTimeWindow))
                        {
                            m_IsDoubleTapHoldActive = true;
                            m_HoldActionTriggered = true;
                            m_HasFirstTapReleased = false; // Reset sequence
                            TriggerStartWalk(); // Start walking instantly on the second pinch!
                        }
                        else
                        {
                            m_IsDoubleTapHoldActive = false;
                            m_HoldActionTriggered = false;
                        }
                    }
                    else
                    {
                        // If not vertical, instantly clear double tap sequence to prevent misbehavior
                        m_IsDoubleTapHoldActive = false;
                        m_HoldActionTriggered = false;
                        m_HasFirstTapReleased = false;
                    }
                }
            }
            else
            {
                m_PinchFrameCount = 0;
                m_ReleaseFrameCount++;

                if (m_ReleaseFrameCount >= m_ReleaseDebounceFrames && m_IsPinching)
                {
                    m_IsPinching = false;
                    
                    if (m_HoldActionTriggered || m_IsDoubleTapHoldActive)
                    {
                        m_IsDoubleTapHoldActive = false;
                        m_HoldActionTriggered = false;
                        TriggerStopWalk();
                        m_HasFirstTapReleased = false; // Reset sequence
                    }
                    else
                    {
                        if (m_RayIsActive)
                        {
                            // Instant execution for the second tap (Teleport) - no 0.3s delay!
                            ExecuteScheduledSingleTap();
                            m_HasFirstTapReleased = false;
                        }
                        else
                        {
                            if (m_IsVerticalPoseActive)
                            {
                                m_LastReleaseTime = Time.time;
                                m_HasFirstTapReleased = true;
                                ScheduleSingleTap();
                            }
                            else
                            {
                                // If released outside vertical pose (e.g. Snap Turns), do not flag as walk sequence
                                m_HasFirstTapReleased = false;
                                ExecuteScheduledSingleTap();
                            }
                        }
                    }
                }
            }
        }

        private void ScheduleSingleTap()
        {
            CancelScheduledSingleTap();
            Invoke("ExecuteScheduledSingleTap", m_SingleTapBufferTime);
        }

        private void CancelScheduledSingleTap()
        {
            CancelInvoke("ExecuteScheduledSingleTap");
        }

        private void ExecuteScheduledSingleTap()
        {
            if (Time.time - m_LastTapTime >= m_TapCooldown)
            {
                RouteTapEvent();
                m_LastTapTime = Time.time;
            }
        }

        private void RouteTapEvent()
        {
            var subsystems = new System.Collections.Generic.List<XRHandSubsystem>();
            SubsystemManager.GetSubsystems(subsystems);
            
            XRHandSubsystem runningSubsystem = null;
            for (int i = 0; i < subsystems.Count; ++i)
            {
                if (subsystems[i].running)
                {
                    runningSubsystem = subsystems[i];
                    break;
                }
            }

            if (runningSubsystem == null || m_HandTrackingEvents == null) return;

            XRHand hand = m_HandTrackingEvents.handedness == Handedness.Left
                ? runningSubsystem.leftHand
                : runningSubsystem.rightHand;

            if (!hand.isTracked) return;

            var palmJoint = hand.GetJoint(XRHandJointID.Palm);
            Pose palmPose = Pose.identity;

            if (palmJoint.TryGetPose(out palmPose))
            {
                Vector3 palmNormal = palmPose.rotation * Vector3.up;
                float dot = Vector3.Dot(palmNormal.normalized, Vector3.up);

                if (dot < m_LeftTurnDotThreshold)
                {
                    if (m_ReverseTurnDirections)
                    {
                        OnTurnRightTriggered?.Invoke();
                    }
                    else
                    {
                        OnTurnLeftTriggered?.Invoke();
                    }
                }
                else if (dot > m_RightTurnDotThreshold)
                {
                    if (m_ReverseTurnDirections)
                    {
                        OnTurnLeftTriggered?.Invoke();
                    }
                    else
                    {
                        OnTurnRightTriggered?.Invoke();
                    }
                }
                else
                {
                    ExecuteTeleportRayToggle();
                }
            }
        }

        private void ExecuteTeleportRayToggle()
        {
            if (!m_RayIsActive)
            {
                m_RayIsActive = true;
                m_RayActivatedTime = Time.time;
                if (m_TeleportRay != null)
                {
                    m_TeleportRay.SetActive(true);
                }
                Debug.Log("[Locomotion] Teleport ray enabled.");
            }
            else
            {
                m_RayIsActive = false;
                if (m_TeleportRay != null)
                {
                    m_TeleportRay.SetActive(false);
                }
                OnTeleportTriggered?.Invoke();
                Debug.Log("[Locomotion] Teleport executed.");
            }
        }
    }
}
