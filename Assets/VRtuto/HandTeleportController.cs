using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Hands.Gestures;

namespace UnityEngine.XR.Hands.Samples.GestureSample
{
    /// <summary>
    /// Dedicated Teleportation Controller:
    /// - Evaluates Palm-UP gesture (or PalmUpPinchPose asset).
    /// - 1st Pinch Tap: Activates Teleportation Ray, projecting straight in Camera Gaze direction.
    /// - 2nd Pinch Tap: Executes Teleportation and deactivates ray.
    /// </summary>
    public class HandTeleportController : MonoBehaviour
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

        [Header("Pinch Thresholds")]
        [SerializeField]
        [Tooltip("Distance in meters between thumb tip and index tip to detect a pinch/tap.")]
        private float m_PinchThreshold = 0.05f; // 5.0 cm

        [SerializeField]
        [Tooltip("Distance in meters to release the pinch.")]
        private float m_ReleaseThreshold = 0.065f; // 6.5 cm

        [Header("Cooldown & Debounce")]
        [SerializeField]
        [Tooltip("Minimum time in seconds between consecutive taps.")]
        private float m_TapCooldown = 0.25f;

        [SerializeField]
        [Tooltip("Number of consecutive frames a pinch must be held to register.")]
        private int m_DebounceFrames = 2;

        [SerializeField]
        [Tooltip("Number of consecutive frames a release must be held to register.")]
        private int m_ReleaseDebounceFrames = 3;

        [Header("Teleport Events")]
        [Tooltip("Fires on the second tap to execute teleportation.")]
        public UnityEvent OnTeleportTriggered;

        private bool m_IsPinching = false;
        private bool m_RayIsActive = false;
        private int m_PinchFrameCount = 0;
        private int m_ReleaseFrameCount = 0;
        private float m_LastTapTime = 0f;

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
            m_IsPinching = false;
            m_RayIsActive = false;
            m_PinchFrameCount = 0;
            m_ReleaseFrameCount = 0;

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
            if (!m_HandTrackingEvents.handIsTracked)
            {
                if (m_IsPinching) ResetState();
                return;
            }

            m_CurrentHand = args.hand;

            Pose thumbPose = Pose.identity;
            Pose indexTipPose = Pose.identity;

            if (TryGetThumbTipPose(m_CurrentHand, out thumbPose) && TryGetIndexTipPose(m_CurrentHand, out indexTipPose))
            {
                float distance = Vector3.Distance(thumbPose.position, indexTipPose.position);

                bool isPinchingNow = false;
                if (!m_IsPinching && distance <= m_PinchThreshold)
                {
                    isPinchingNow = true;
                }
                else if (m_IsPinching && distance < m_ReleaseThreshold)
                {
                    isPinchingNow = true;
                }

                ProcessPinchState(isPinchingNow, args);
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
                }
            }
            else
            {
                m_PinchFrameCount = 0;
                m_ReleaseFrameCount++;

                if (m_ReleaseFrameCount >= m_ReleaseDebounceFrames && m_IsPinching)
                {
                    m_IsPinching = false;
                    OnTapRelease(args);
                }
            }
        }

        private void OnTapRelease(XRHandJointsUpdatedEventArgs args)
        {
            if (Time.time - m_LastTapTime < m_TapCooldown) return;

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

                if (poseMatches || dot > 0.35f)
                {
                    m_LastTapTime = Time.time;
                    ExecuteTeleportRayToggle();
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
                Debug.Log("[HandTeleportController] Teleport Ray Enabled.");
            }
            else
            {
                m_RayIsActive = false;
                if (m_TeleportRay != null)
                {
                    m_TeleportRay.SetActive(false);
                }
                OnTeleportTriggered?.Invoke();
                Debug.Log("[HandTeleportController] Teleport Executed.");
            }
        }

        void Update()
        {
            if (m_RayIsActive && m_TeleportRay != null)
            {
                var cam = Camera.main;
                if (cam != null)
                {
                    Vector3 gazeDir = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
                    if (gazeDir.sqrMagnitude > 0.001f)
                    {
                        m_TeleportRay.transform.rotation = Quaternion.LookRotation(gazeDir, Vector3.up);
                    }
                }
            }
        }
    }
}
