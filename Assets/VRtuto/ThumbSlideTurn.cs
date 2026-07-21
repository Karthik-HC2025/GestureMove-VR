using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Hands.Gestures;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

namespace UnityEngine.XR.Hands.Samples.GestureSample
{
    /// <summary>
    /// Custom locomotion provider that allows smooth, continuous turning 
    /// by bending your thumb in the air (bending inward/left turns Left, bending outward/right turns Right)
    /// while holding a vertical hand posture.
    /// </summary>
    public class ThumbSlideTurn : LocomotionProvider
    {
        [Header("Hand Tracking References")]
        [SerializeField]
        [Tooltip("The XRHandTrackingEvents component to receive updated joint data.")]
        private XRHandTrackingEvents m_HandTrackingEvents;

        [SerializeField]
        [Tooltip("Optional static hand shape asset to check (e.g., Fist). Leave empty/null to allow turning with any finger curl state.")]
        private XRHandShape m_HandShape;

        [Header("Turn Settings")]
        [SerializeField]
        [Tooltip("Rotation speed in degrees per second.")]
        private float m_TurnSpeed = 60f;

        [Header("Distance Thresholds (Meters from ThumbTip to MiddleProximal)")]
        [SerializeField]
        [Tooltip("Distance below which the thumb is bent inward (turning left). Default: 0.04f (4.0 cm)")]
        private float m_LeftDistanceThreshold = 0.04f;

        [SerializeField]
        [Tooltip("Distance above which the thumb is bent outward (turning right). Default: 0.062f (6.2 cm)")]
        private float m_RightDistanceThreshold = 0.062f;

        [Header("Pinch Guard (Meters from ThumbTip to IndexIntermediate)")]
        [SerializeField]
        [Tooltip("Distance below which turning is blocked to prevent conflicts during teleport tap. Default: 0.048f (4.8 cm)")]
        private float m_PinchGuardThreshold = 0.048f;

        [SerializeField]
        [Tooltip("Toggle this checkbox if left/right turns are swapped on your headset/rig.")]
        private bool m_ReverseTurnDirections = false;

        [Header("Gesture Debug")]
        [SerializeField]
        private bool m_EnableDebugLogging = true;

        [Header("Gesture Events (Optional)")]
        public UnityEvent OnSlideLeft = new UnityEvent();
        public UnityEvent OnSlideRight = new UnityEvent();

        private XRBodyYawRotation m_Transformation = new XRBodyYawRotation();
        private float m_LastLogTime = 0f;
        private bool m_IsTurning = false;

        protected override void OnEnable()
        {
            base.OnEnable();
            if (m_HandTrackingEvents == null)
            {
                m_HandTrackingEvents = GetComponentInParent<XRHandTrackingEvents>();
            }

            if (m_HandTrackingEvents != null)
            {
                m_HandTrackingEvents.jointsUpdated.AddListener(OnJointsUpdated);
                Debug.Log("ThumbSlideTurn: Thumb-bend listener initialized.");
            }
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (m_HandTrackingEvents != null)
            {
                m_HandTrackingEvents.jointsUpdated.RemoveListener(OnJointsUpdated);
            }
            StopTurning();
        }

        private void OnJointsUpdated(XRHandJointsUpdatedEventArgs args)
        {
            if (!m_HandTrackingEvents.handIsTracked)
            {
                StopTurning();
                return;
            }

            var hand = args.hand;

            // 1. Check if the hand shape matches (if configured)
            if (m_HandShape != null && !m_HandShape.CheckConditions(args))
            {
                StopTurning();
                return;
            }

            // 2. Retrieve tracking joints
            var thumbTip = hand.GetJoint(XRHandJointID.ThumbTip);
            var middleProximal = hand.GetJoint(XRHandJointID.MiddleProximal); // Reference point
            var indexIntermediate = hand.GetJoint(XRHandJointID.IndexIntermediate); // Teleport pinch target

            Pose thumbPose = Pose.identity;
            Pose middleProximalPose = Pose.identity;
            Pose indexIntermediatePose = Pose.identity; // Fallback initialization

            // Some OpenXR versions require indexIntermediate pose to verify pinch guard
            bool hasIndexIntermediate = indexIntermediate.TryGetPose(out indexIntermediatePose);

            if (thumbTip.TryGetPose(out thumbPose) && middleProximal.TryGetPose(out middleProximalPose))
            {
                // Guard against uninitialized joint coordinates defaulting to (0,0,0)
                if (thumbPose.position.sqrMagnitude < 0.0001f || middleProximalPose.position.sqrMagnitude < 0.0001f)
                {
                    StopTurning();
                    return;
                }

                // 3. Pinch Guard: Check distance from ThumbTip to IndexIntermediate
                if (hasIndexIntermediate && indexIntermediatePose.position.sqrMagnitude >= 0.0001f)
                {
                    float indexIntermediateDist = Vector3.Distance(thumbPose.position, indexIntermediatePose.position);
                    if (indexIntermediateDist < m_PinchGuardThreshold)
                    {
                        // User is tapping/pinching to teleport, block all turning!
                        StopTurning();
                        return;
                    }
                }

                // 4. Measure distance from thumb tip to middle finger knuckle
                float middleKnuckleDist = Vector3.Distance(thumbPose.position, middleProximalPose.position);

                // Print the distance every 1 second to help calibrate in Play Mode
                if (m_EnableDebugLogging && Time.time - m_LastLogTime > 1.0f)
                {
                    string state = "Neutral (Neutral)";
                    if (middleKnuckleDist < m_LeftDistanceThreshold) state = "Bend Inward (Turn Left)";
                    else if (middleKnuckleDist > m_RightDistanceThreshold) state = "Bend Outward (Turn Right)";

                    Debug.Log($"[Thumb Turn Debug] Hand: {hand.handedness} | Knuckle Dist: {(middleKnuckleDist * 100f):F1} cm (Left < {(m_LeftDistanceThreshold * 100f):F1} cm, Right > {(m_RightDistanceThreshold * 100f):F1} cm) | State: {state}");
                    m_LastLogTime = Time.time;
                }

                // 5. Evaluate turning based on distance thresholds and hand direction
                bool isRightHand = m_HandTrackingEvents.handedness == Handedness.Right;

                if (middleKnuckleDist < m_LeftDistanceThreshold)
                {
                    // Inward bend (smaller distance) -> turns Left on Right hand, Right on Left hand
                    float direction = isRightHand ? 1f : -1f;
                    if (m_ReverseTurnDirections) direction *= -1f;

                    ExecuteTurn(direction);
                    OnSlideLeft?.Invoke();
                }
                else if (middleKnuckleDist > m_RightDistanceThreshold)
                {
                    // Outward bend (larger distance) -> turns Right on Right hand, Left on Left hand
                    float direction = isRightHand ? -1f : 1f;
                    if (m_ReverseTurnDirections) direction *= -1f;

                    ExecuteTurn(direction);
                    OnSlideRight?.Invoke();
                }
                else
                {
                    StopTurning();
                }
            }
            else
            {
                StopTurning();
            }
        }

        private void ExecuteTurn(float direction)
        {
            TryStartLocomotionImmediately();
            
            if (locomotionState == LocomotionState.Moving)
            {
                m_IsTurning = true;
                // Rotate smoothly based on TurnSpeed and frame rate
                m_Transformation.angleDelta = direction * m_TurnSpeed * Time.deltaTime;
                TryQueueTransformation(m_Transformation);
            }
        }

        private void StopTurning()
        {
            if (m_IsTurning)
            {
                m_IsTurning = false;
                TryEndLocomotion();
            }
        }
    }
}
