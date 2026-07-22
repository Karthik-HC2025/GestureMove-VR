using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Hands;

namespace UnityEngine.XR.Hands.Samples.GestureSample
{
    /// <summary>
    /// Dedicated Snap Turn Controller:
    /// - Hand Palm-DOWN: Single-tap snap turns Left.
    /// - Hand Palm-UP Horizontal: Single-tap snap turns Right.
    /// </summary>
    public class HandSnapTurnController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField]
        [Tooltip("The XRHandTrackingEvents component to receive updated joint data.")]
        private XRHandTrackingEvents m_HandTrackingEvents;

        [Header("Pinch Settings")]
        [SerializeField]
        [Tooltip("Distance in meters between thumb tip and index tip to detect a pinch/tap.")]
        private float m_PinchThreshold = 0.05f; // 5.0 cm

        [SerializeField]
        [Tooltip("Distance in meters to release the pinch.")]
        private float m_ReleaseThreshold = 0.065f; // 6.5 cm

        [Header("Wrist Tilt Thresholds")]
        [SerializeField]
        [Tooltip("Dot product threshold below which hand is palm-down.")]
        private float m_LeftTurnDotThreshold = -0.4f;

        [SerializeField]
        [Tooltip("Dot product threshold above which hand is palm-up horizontal.")]
        private float m_RightTurnDotThreshold = 0.4f;

        [Header("Cooldown")]
        [SerializeField]
        private float m_TapCooldown = 0.25f;

        [Header("Turn Events")]
        public UnityEvent OnTurnLeftTriggered;
        public UnityEvent OnTurnRightTriggered;

        private bool m_IsPinching = false;
        private int m_PinchFrameCount = 0;
        private int m_ReleaseFrameCount = 0;
        private float m_LastTapTime = 0f;

        private XRHand m_CurrentHand;

        void Awake()
        {
            if (m_HandTrackingEvents == null)
            {
                m_HandTrackingEvents = GetComponentInParent<XRHandTrackingEvents>();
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
        }

        private bool TryGetThumbTipPose(XRHand hand, out Pose pose)
        {
            var tipJoint = hand.GetJoint(XRHandJointID.ThumbTip);
            return tipJoint.TryGetPose(out pose) && pose.position.sqrMagnitude >= 0.0001f;
        }

        private bool TryGetIndexTipPose(XRHand hand, out Pose pose)
        {
            var tipJoint = hand.GetJoint(XRHandJointID.IndexTip);
            if (tipJoint.TryGetPose(out pose) && pose.position.sqrMagnitude >= 0.0001f) return true;
            var interJoint = hand.GetJoint(XRHandJointID.IndexIntermediate);
            return interJoint.TryGetPose(out pose) && pose.position.sqrMagnitude >= 0.0001f;
        }

        private void OnJointsUpdated(XRHandJointsUpdatedEventArgs args)
        {
            if (!m_HandTrackingEvents.handIsTracked) return;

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

                ProcessPinchState(isPinchingNow);
            }
        }

        private void ProcessPinchState(bool isPinchingNow)
        {
            if (isPinchingNow)
            {
                m_ReleaseFrameCount = 0;
                m_PinchFrameCount++;

                if (m_PinchFrameCount >= 2 && !m_IsPinching)
                {
                    m_IsPinching = true;
                }
            }
            else
            {
                m_PinchFrameCount = 0;
                m_ReleaseFrameCount++;

                if (m_ReleaseFrameCount >= 3 && m_IsPinching)
                {
                    m_IsPinching = false;
                    OnTapRelease();
                }
            }
        }

        private void OnTapRelease()
        {
            if (Time.time - m_LastTapTime < m_TapCooldown) return;

            var palmJoint = m_CurrentHand.GetJoint(XRHandJointID.Palm);
            Pose palmPose = Pose.identity;

            if (palmJoint.TryGetPose(out palmPose))
            {
                Vector3 palmNormal = palmPose.rotation * Vector3.up;
                float dot = Vector3.Dot(palmNormal.normalized, Vector3.up);

                if (dot < m_LeftTurnDotThreshold)
                {
                    m_LastTapTime = Time.time;
                    Debug.Log("[HandSnapTurnController] Palm-DOWN Pinch Tap -> Snap Turn Left");
                    OnTurnLeftTriggered?.Invoke();
                }
                else if (dot > m_RightTurnDotThreshold)
                {
                    m_LastTapTime = Time.time;
                    Debug.Log("[HandSnapTurnController] Palm-UP Horizontal Pinch Tap -> Snap Turn Right");
                    OnTurnRightTriggered?.Invoke();
                }
            }
        }
    }
}
