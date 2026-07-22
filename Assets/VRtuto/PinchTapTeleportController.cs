using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Hands.Gestures;

namespace UnityEngine.XR.Hands.Samples.GestureSample
{
    /// <summary>
    /// Locomotion Controller:
    /// - Hand Palm-UP (PalmUpPinchPose): 1st tap turns Teleport Ray ON; 2nd tap executes Teleport & turns ray OFF.
    /// - Hand Vertical (Thumbs-UP): Pinch & Hold (1.0s) to walk forward (stops immediately on release).
    /// - Hand Palm-DOWN: Single-tap snap turns Left.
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

        [SerializeField]
        [Tooltip("The Palm UP Hand Pose asset for Teleportation.")]
        private ScriptableObject m_PalmUpPoseAsset;

        [Header("Pinch Settings")]
        [SerializeField]
        [Tooltip("Distance in meters between thumb tip and index tip to detect a pinch/tap.")]
        private float m_PinchThreshold = 0.035f; // 3.5 cm

        [SerializeField]
        [Tooltip("Distance in meters to release the pinch.")]
        private float m_ReleaseThreshold = 0.05f; // 5.0 cm

        [Header("Wrist Tilt Thresholds (Palm Normal Y-Axis)")]
        [SerializeField]
        [Tooltip("Dot product threshold below which the hand is palm-down.")]
        private float m_LeftTurnDotThreshold = -0.4f; // Palm facing down

        [SerializeField]
        [Tooltip("Dot product threshold above which the hand is palm-up.")]
        private float m_RightTurnDotThreshold = 0.4f; // Palm facing up

        [Header("Cooldown & Debounce")]
        [SerializeField]
        [Tooltip("Minimum time in seconds between consecutive taps to prevent rapid double-clicks.")]
        private float m_TapCooldown = 0.25f; // 250 ms cooldown

        [SerializeField]
        [Tooltip("Number of consecutive frames a pinch must be held to register.")]
        private int m_DebounceFrames = 2;

        [SerializeField]
        [Tooltip("Number of consecutive frames a release must be held to register.")]
        private int m_ReleaseDebounceFrames = 3;

        [SerializeField]
        [Tooltip("Number of consecutive frames to allow tracking loss before releasing.")]
        private int m_MaxTrackLossFrames = 10;

        [SerializeField]
        [Tooltip("Time in seconds of continuous holding to trigger the walk movement.")]
        private float m_HoldDurationThreshold = 1.0f; // 1.0 second hold for walk

        [Header("Unified Events Routing")]
        [Tooltip("Fires on single-tap in Palm-UP state to execute teleportation.")]
        public UnityEvent OnTeleportTriggered;

        [Tooltip("Fires when pinch-and-hold starts in vertical state to start movement.")]
        public UnityEvent OnWalkStarted;

        [Tooltip("Fires when pinch-and-hold is released to stop movement.")]
        public UnityEvent OnWalkStopped;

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

        // ScriptableObject Pose reference cast
        private XRHandPose m_HandPose;
        private XRHand m_CurrentHand;

        void Awake()
        {
            if (m_HandTrackingEvents == null)
            {
                m_HandTrackingEvents = GetComponentInParent<XRHandTrackingEvents>();
            }

            CachePoseAsset();
        }

        void OnValidate()
        {
            CachePoseAsset();
        }

        private void CachePoseAsset()
        {
            if (m_PalmUpPoseAsset != null)
            {
                m_HandPose = m_PalmUpPoseAsset as XRHandPose;
            }
        }

        void Start()
        {
            if (m_TeleportRay != null)
            {
                m_TeleportRay.SetActive(false);
            }

            CachePoseAsset();

            if (m_HandTrackingEvents == null)
            {
                Debug.LogError("[PinchTapTeleportController] ERROR: Hand Tracking Events reference is NULL!", this);
            }
            else
            {
                Debug.Log($"[PinchTapTeleportController] Initialized and listening on '{m_HandTrackingEvents.gameObject.name}'.");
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

        private bool TryGetIndexTipPose(XRHand hand, out Pose pose)
        {
            var tipJoint = hand.GetJoint(XRHandJointID.IndexTip);
            if (tipJoint.TryGetPose(out pose) && pose.position.sqrMagnitude >= 0.0001f)
            {
                return true;
            }

            var interJoint = hand.GetJoint(XRHandJointID.IndexIntermediate);
            if (interJoint.TryGetPose(out pose) && pose.position.sqrMagnitude >= 0.0001f)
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

            m_CurrentHand = args.hand;
            bool isPinchingNow = m_IsPinching;

            Pose thumbPose = Pose.identity;
            Pose indexTipPose = Pose.identity;

            if (TryGetThumbTipPose(m_CurrentHand, out thumbPose) && TryGetIndexTipPose(m_CurrentHand, out indexTipPose))
            {
                m_TrackLossFrameCount = 0;

                float distance = Vector3.Distance(thumbPose.position, indexTipPose.position);

                if (Time.time - m_LastLogTime > 1.0f)
                {
                    Debug.Log($"[Pinch Sensor Debug] Dist: {(distance * 100f):F1} cm | Target: {(m_PinchThreshold * 100f):F1} cm");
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
                var palmJoint = m_CurrentHand.GetJoint(XRHandJointID.Palm);
                Pose palmPose;
                if (palmJoint.TryGetPose(out palmPose))
                {
                    Vector3 palmNormal = palmPose.rotation * Vector3.up;
                    float dot = Vector3.Dot(palmNormal.normalized, Vector3.up);
                    isVertical = (dot >= m_LeftTurnDotThreshold && dot <= m_RightTurnDotThreshold);
                }

                // Check for hold threshold to start walking in vertical pose ONLY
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

            ProcessPinchState(isPinchingNow, args);
        }

        private void TriggerStartWalk()
        {
            Debug.Log("[Locomotion] Vertical Pinch Hold -> Walk Started");
            OnWalkStarted?.Invoke();

            var moveForward = FindFirstObjectByType<GestureMoveForward>();
            if (moveForward != null)
            {
                moveForward.StartMovement();
            }
        }

        private void TriggerStopWalk()
        {
            Debug.Log("[Locomotion] Vertical Pinch Released -> Walk Stopped");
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
                    ProcessPinchState(false, default);
                }
            }
        }

        private void ProcessPinchState(bool isPinchingNow, XRHandJointsUpdatedEventArgs args)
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
                    Debug.Log("[Gesture] Pinch Started.");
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
                        if (holdDuration < m_HoldDurationThreshold)
                        {
                            OnTapRelease(args);
                        }
                    }
                    
                    Debug.Log("[Gesture] Pinch Released.");
                }
            }
        }

        private void OnTapRelease(XRHandJointsUpdatedEventArgs args)
        {
            if (Time.time - m_LastTapTime >= m_TapCooldown)
            {
                RouteTapEvent(args);
                m_LastTapTime = Time.time;
            }
        }

        private void RouteTapEvent(XRHandJointsUpdatedEventArgs args)
        {
            if (!m_CurrentHand.isTracked) return;

            var palmJoint = m_CurrentHand.GetJoint(XRHandJointID.Palm);
            Pose palmPose = Pose.identity;

            if (palmJoint.TryGetPose(out palmPose))
            {
                Vector3 palmNormal = palmPose.rotation * Vector3.up;
                float dot = Vector3.Dot(palmNormal.normalized, Vector3.up);

                bool poseMatches = false;
                if (m_HandPose != null && args.subsystem != null)
                {
                    poseMatches = m_HandPose.CheckConditions(args);
                }

                if (poseMatches || dot > m_RightTurnDotThreshold)
                {
                    // Palm-UP Pose: Trigger Teleportation
                    Debug.Log("[Gesture] Palm-UP Pinch Tap -> Teleport Ray Toggle");
                    ExecuteTeleportRayToggle();
                }
                else if (dot < m_LeftTurnDotThreshold)
                {
                    // Palm-DOWN Pose: Trigger Snap Turn Left
                    Debug.Log("[Gesture] Palm-DOWN Pinch Tap -> Turn Left");
                    OnTurnLeftTriggered?.Invoke();
                }
            }
            else
            {
                ExecuteTeleportRayToggle();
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
