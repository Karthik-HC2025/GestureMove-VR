using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Hands;

namespace UnityEngine.XR.Hands.Samples.GestureSample
{
    /// <summary>
    /// Coordinates all tap actions on the index middle joint:
    /// - Hand Vertical (Thumbs-Up): Pinch & Hold (1.0s) to walk (stops immediately on release). Single-Tap toggles teleport ray.
    /// - Hand Palm-Down (Horizontal): Single-Tap snap turns Left.
    /// - Hand Palm-Up (Horizontal): Single-Tap snap turns Right.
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

        [Header("Cooldown & Debounce")]
        [SerializeField]
        [Tooltip("Minimum time in seconds between consecutive taps to prevent rapid double-clicks.")]
        private float m_TapCooldown = 0.25f; // 250 ms cooldown

        [SerializeField]
        [Tooltip("Number of consecutive frames a pinch must be held to register (filters out jitter).")]
        private int m_DebounceFrames = 3;

        [SerializeField]
        [Tooltip("Number of consecutive frames a release must be held to register (filters out jitter).")]
        private int m_ReleaseDebounceFrames = 10;

        [SerializeField]
        [Tooltip("Number of consecutive frames to allow tracking loss before releasing the pinch.")]
        private int m_MaxTrackLossFrames = 10;

        [SerializeField]
        [Tooltip("Time in seconds of continuous holding to trigger the walk movement.")]
        private float m_HoldDurationThreshold = 1.0f; // 1.0 second hold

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
        private bool m_HasReleasedOnce = false;
        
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
                Debug.LogError("[PinchTapTeleportController] ERROR: Hand Tracking Events reference is NULL! You MUST assign it in the Inspector for this script to work.", this);
            }
            else if (!m_HandTrackingEvents.gameObject.activeInHierarchy)
            {
                Debug.LogError($"[PinchTapTeleportController] ERROR: Hand Tracking Events GameObject '{m_HandTrackingEvents.gameObject.name}' is DISABLED in the Hierarchy! Please enable it.", this);
            }
            else
            {
                Debug.Log($"[PinchTapTeleportController] Successfully initialized and listening to events on '{m_HandTrackingEvents.gameObject.name}'.");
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
            if (m_HoldActionTriggered)
            {
                TriggerStopWalk();
            }

            m_IsPinching = false;
            m_RayIsActive = false;
            m_HasReleasedOnce = false;
            m_PinchFrameCount = 0;
            m_ReleaseFrameCount = 0;
            m_TrackLossFrameCount = 0;
            m_WasHandTrackedLastFrame = false;
            m_HoldActionTriggered = false;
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

            var distalJoint = hand.GetJoint(XRHandJointID.ThumbDistal);
            if (distalJoint.TryGetPose(out pose) && pose.position.sqrMagnitude >= 0.0001f)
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

            var dipJoint = hand.GetJoint(XRHandJointID.IndexDistal);
            if (dipJoint.TryGetPose(out pose) && pose.position.sqrMagnitude >= 0.0001f)
            {
                return true;
            }

            var mcpJoint = hand.GetJoint(XRHandJointID.IndexProximal);
            if (mcpJoint.TryGetPose(out pose) && pose.position.sqrMagnitude >= 0.0001f)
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
                Debug.Log($"[PinchTapTeleportController] Hand Tracked State Changed: {m_WasHandTrackedLastFrame}");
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

                if (Time.time - m_LastLogTime > 1.0f)
                {
                    Debug.Log($"[Tap Sensor Debug] Dist: {(distance * 100f):F1} cm | Target: {(m_PinchThreshold * 100f):F1} cm | Release Target: {(m_ReleaseThreshold * 100f):F1} cm");
                    m_LastLogTime = Time.time;
                }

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

                bool isVertical = false;
                var palmJoint = hand.GetJoint(XRHandJointID.Palm);
                Pose palmPose;
                if (palmJoint.TryGetPose(out palmPose))
                {
                    Vector3 palmNormal = palmPose.rotation * Vector3.up;
                    float dot = Vector3.Dot(palmNormal.normalized, Vector3.up);
                    isVertical = (dot >= m_LeftTurnDotThreshold && dot <= m_RightTurnDotThreshold);
                }

                // Check for hold threshold to start walking
                if (m_IsPinching && isVertical && !m_HoldActionTriggered)
                {
                    if (Time.time - m_PressStartTime >= m_HoldDurationThreshold)
                    {
                        m_HoldActionTriggered = true;
                        TriggerStartWalk();
                    }
                }
            }
            else
            {
                HandleTrackingLoss();
                return;
            }

            ProcessPinchState(isPinchingNow);
        }

        private void TriggerStartWalk()
        {
            Debug.Log("Pinch Hold Event: Vertical hold threshold reached -> Walk Started");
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
            Debug.Log("Pinch Hold Event: Pinch released -> Walk Stopped");
            OnWalkStopped?.Invoke();

            var moveForward = FindFirstObjectByType<GestureMoveForward>();
            if (moveForward != null)
            {
                moveForward.StopMovement();
            }
        }

        private void HandleTrackingLoss()
        {
            if (m_IsPinching || m_HoldActionTriggered)
            {
                m_TrackLossFrameCount++;
                if (m_TrackLossFrameCount >= m_MaxTrackLossFrames)
                {
                    ProcessPinchState(false);
                }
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
                    m_HoldActionTriggered = false;
                    Debug.Log("Pinch Gesture Started.");
                }
            }
            else
            {
                m_PinchFrameCount = 0;
                m_ReleaseFrameCount++;

                if (m_ReleaseFrameCount >= m_ReleaseDebounceFrames && m_IsPinching)
                {
                    m_IsPinching = false;
                    
                    if (m_HoldActionTriggered)
                    {
                        m_HoldActionTriggered = false;
                        TriggerStopWalk();
                    }
                    else
                    {
                        float holdDuration = Time.time - m_PressStartTime;
                        if (m_HasReleasedOnce && holdDuration < m_HoldDurationThreshold)
                        {
                            OnTapRelease();
                        }
                    }
                    
                    m_HasReleasedOnce = true;
                    Debug.Log("Pinch Gesture Released.");
                }
                else if (m_ReleaseFrameCount >= m_ReleaseDebounceFrames && !m_IsPinching && !m_HasReleasedOnce)
                {
                    m_HasReleasedOnce = true;
                }
            }
        }

        private void OnTapRelease()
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
                        Debug.Log("Pinch Tap Event: Hand Palm-Down -> Turn Right (Reversed)");
                        OnTurnRightTriggered?.Invoke();
                    }
                    else
                    {
                        Debug.Log("Pinch Tap Event: Hand Palm-Down -> Turn Left");
                        OnTurnLeftTriggered?.Invoke();
                    }
                }
                else if (dot > m_RightTurnDotThreshold)
                {
                    if (m_ReverseTurnDirections)
                    {
                        Debug.Log("Pinch Tap Event: Hand Palm-Up -> Turn Left (Reversed)");
                        OnTurnLeftTriggered?.Invoke();
                    }
                    else
                    {
                        Debug.Log("Pinch Tap Event: Hand Palm-Up -> Turn Right");
                        OnTurnRightTriggered?.Invoke();
                    }
                }
                else
                {
                    Debug.Log("Pinch Tap Event: Hand Vertical Single-Tap -> Teleport");
                    ExecuteTeleportRayToggle();
                }
            }
        }

        private void ExecuteTeleportRayToggle()
        {
            if (!m_RayIsActive)
            {
                m_RayIsActive = true;
                if (m_TeleportRay != null)
                {
                    m_TeleportRay.SetActive(true);
                }
                Debug.Log("Teleport ray enabled.");
            }
            else
            {
                m_RayIsActive = false;
                if (m_TeleportRay != null)
                {
                    m_TeleportRay.SetActive(false);
                }
                OnTeleportTriggered?.Invoke();
                Debug.Log("Teleport executed.");
            }
        }
    }
}
