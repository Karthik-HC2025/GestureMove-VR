using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Hands.Gestures;

namespace UnityEngine.XR.Hands.Samples.GestureSample
{
    /// <summary>
    /// Detects when a specific hand shape (e.g., Little And Middle Curl) is formed 
    /// AND the hand is rotated vertically (like a handshake or holding a cup).
    /// </summary>
    public class VerticalFistDetector : MonoBehaviour
    {
        [Header("References")]
        [SerializeField]
        [Tooltip("The XRHandTrackingEvents component to receive updated joint data.")]
        private XRHandTrackingEvents m_HandTrackingEvents;

        [SerializeField]
        [Tooltip("The static hand shape asset to check (e.g., Little And Middle Curl).")]
        private XRHandShape m_HandShape;

        [Header("Orientation Settings")]
        [SerializeField]
        [Range(10f, 60f)]
        [Tooltip("Allowed deviation from a vertical orientation in degrees.")]
        private float m_AngleToleranceDegrees = 35f;

        [Header("Events")]
        [Tooltip("Fires when the hand matches the shape and is held vertically.")]
        public UnityEvent OnVerticalFistStarted;

        [Tooltip("Fires when the gesture stops or the hand rotates away from vertical.")]
        public UnityEvent OnVerticalFistEnded;

        private bool m_WasDetected = false;

        void Awake()
        {
            if (m_HandTrackingEvents == null)
            {
                m_HandTrackingEvents = GetComponentInParent<XRHandTrackingEvents>();
            }

            if (m_HandTrackingEvents == null)
            {
                Debug.LogWarning("VerticalFistDetector requires an XRHandTrackingEvents component in parent.", this);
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
            
            if (m_WasDetected)
            {
                m_WasDetected = false;
                OnVerticalFistEnded?.Invoke();
            }
        }

        private void OnJointsUpdated(XRHandJointsUpdatedEventArgs args)
        {
            if (!m_HandTrackingEvents.handIsTracked)
            {
                if (m_WasDetected)
                {
                    m_WasDetected = false;
                    OnVerticalFistEnded?.Invoke();
                }
                return;
            }

            // 1. Check if the hand shape matches (e.g. Little And Middle Curl)
            bool shapeMatched = m_HandShape != null && m_HandShape.CheckConditions(args);

            // 2. Check if the hand is rotated vertically (perpendicular to World Up)
            bool orientationMatched = false;
            var palmJoint = args.hand.GetJoint(XRHandJointID.Palm);
            Pose palmPose = Pose.identity;

            if (palmJoint.TryGetPose(out palmPose))
            {
                // Vector pointing straight out of the back of the hand/palm
                Vector3 palmNormal = palmPose.rotation * Vector3.up;

                // Dot product of palmNormal and Vector3.up (world vertical)
                // If hand is flat: Dot is close to 1.0 or -1.0
                // If hand is vertical: Dot is close to 0.0
                float dot = Vector3.Dot(palmNormal.normalized, Vector3.up);

                // Check if the absolute dot product is small enough (meaning it is close to perpendicular)
                float limit = Mathf.Sin(m_AngleToleranceDegrees * Mathf.Deg2Rad);
                orientationMatched = Mathf.Abs(dot) < limit;
            }

            // Both conditions must be met
            bool detected = shapeMatched && orientationMatched;

            if (detected && !m_WasDetected)
            {
                m_WasDetected = true;
                OnVerticalFistStarted?.Invoke();
                Debug.Log("Gesture Success: Shape + Vertical Orientation Detected!");
            }
            else if (!detected && m_WasDetected)
            {
                m_WasDetected = false;
                OnVerticalFistEnded?.Invoke();
                Debug.Log("Gesture Ended: Shape or Vertical Orientation lost.");
            }
        }
    }
}
