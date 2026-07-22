using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using Unity.XR.CoreUtils;
using System.IO;

namespace UnityEngine.XR.Hands.Samples.GestureSample
{
    /// <summary>
    /// Dedicated Forward Walk Locomotion Provider:
    /// - Requires Thumbs-UP pose + Double-Tap and Hold within 3.0 seconds to start walking.
    /// - Moves player forward in gaze direction with camera bobbing and footsteps.wav audio.
    /// - Instantly stops movement and cuts off audio on release.
    /// </summary>
    [AddComponentMenu("XR/Locomotion/Gesture Move Forward", 12)]
    [ExecuteAlways]
    public class GestureMoveForward : LocomotionProvider
    {
        [Header("Hand Tracking Gesture Integration")]
        [SerializeField]
        [Tooltip("The XRHandTrackingEvents component to receive updated joint data.")]
        private XRHandTrackingEvents m_HandTrackingEvents;

        [SerializeField]
        [Tooltip("Double tap detection window in seconds (standard: 3.0s).")]
        private float m_DoubleTapTimeWindow = 3.0f;

        [SerializeField]
        [Tooltip("Pinch distance threshold in meters.")]
        private float m_PinchThreshold = 0.05f; // 5.0 cm

        [SerializeField]
        [Tooltip("Pinch release threshold in meters.")]
        private float m_ReleaseThreshold = 0.065f; // 6.5 cm

        [Header("Movement Settings")]
        [SerializeField]
        private float m_MoveSpeed = 1.5f;

        [Header("Ground Constraints")]
        [SerializeField]
        private bool m_BypassGroundCheck = true;

        [SerializeField]
        private LayerMask m_GroundLayer = ~0;

        [SerializeField]
        private float m_EdgeBufferDistance = 0.1f;

        [Header("Comfort Camera Bobbing")]
        [SerializeField]
        private float m_BobbingAmount = 0.038f;

        [SerializeField]
        private float m_BobbingSpeed = 8.5f;

        [Header("Footstep Audio Settings")]
        [SerializeField]
        private bool m_PlayFootstepSounds = true;

        [SerializeField]
        private AudioClip m_FootstepClip;

        [SerializeField]
        [Range(0f, 1f)]
        private float m_FootstepVolume = 0.6f;

        [SerializeField]
        [Range(0.1f, 2.0f)]
        private float m_FootstepPitch = 1.0f;

        [SerializeField]
        private float m_FootstepCooldown = 0.4f;

        [Header("Required References")]
        [SerializeField]
        private CharacterController m_CharacterController;

        [SerializeField]
        private Transform m_CameraOffset;

        [SerializeField]
        private Transform m_MainCamera;

        [Header("Walk Events")]
        public UnityEvent OnWalkStarted;
        public UnityEvent OnWalkStopped;

        private bool m_IsMoving = false;
        private float m_BobbingTimer = 0f;
        private Vector3 m_OriginalOffsetPos;
        private bool m_HasSavedOriginalPos = false;

        private AudioSource m_AudioSource;
        private float m_PreviousBobbingSin = 0f;
        private float m_LastFootstepTime = 0f;
        private float m_VerticalVelocity = 0f;
        private const float k_Gravity = -9.81f;

        // Double-Tap and Hold State Machine
        private bool m_IsPinching = false;
        private bool m_HasFirstTapReleased = false;
        private float m_LastReleaseTime = 0f;
        private bool m_IsDoubleTapHoldActive = false;

        protected override void Awake()
        {
            base.Awake();

            if (m_HandTrackingEvents == null)
            {
                m_HandTrackingEvents = FindFirstObjectByType<XRHandTrackingEvents>();
            }

            if (m_CharacterController == null)
            {
                m_CharacterController = FindFirstObjectByType<CharacterController>();
            }

            if (m_MainCamera == null)
            {
                var cam = Camera.main;
                if (cam != null) m_MainCamera = cam.transform;
            }

            if (m_CameraOffset == null && m_MainCamera != null)
            {
                m_CameraOffset = m_MainCamera.parent;
            }

            EnsureAudioSource();
        }

        void Start()
        {
            if (m_CameraOffset != null)
            {
                m_OriginalOffsetPos = m_CameraOffset.localPosition;
                m_HasSavedOriginalPos = true;
            }

            var xrOrigin = GetComponentInParent<XROrigin>();
            if (xrOrigin == null) xrOrigin = FindFirstObjectByType<XROrigin>();

            if (xrOrigin != null)
            {
                xrOrigin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
                m_OriginalOffsetPos.y = 0f;
                if (m_CameraOffset != null)
                {
                    m_CameraOffset.localPosition = new Vector3(m_CameraOffset.localPosition.x, 0f, m_CameraOffset.localPosition.z);
                }
            }

            EnsureAudioSource();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (m_HandTrackingEvents != null)
            {
                m_HandTrackingEvents.jointsUpdated.AddListener(OnJointsUpdated);
            }
            ResetDoubleTapState();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (m_HandTrackingEvents != null)
            {
                m_HandTrackingEvents.jointsUpdated.RemoveListener(OnJointsUpdated);
            }
            StopMovement();
            ResetDoubleTapState();
        }

        void OnValidate()
        {
            EnsureAudioSource();
        }

        private void ResetDoubleTapState()
        {
            m_IsPinching = false;
            m_HasFirstTapReleased = false;
            m_LastReleaseTime = 0f;
            m_IsDoubleTapHoldActive = false;
        }

        private void EnsureAudioSource()
        {
            if (m_AudioSource == null)
            {
                m_AudioSource = GetComponent<AudioSource>();
                if (m_AudioSource == null)
                {
                    m_AudioSource = gameObject.AddComponent<AudioSource>();
                }
                m_AudioSource.playOnAwake = false;
                m_AudioSource.spatialBlend = 0f;
            }

#if UNITY_EDITOR
            if (m_FootstepClip == null)
            {
                string footstepsPath = "Assets/VRtuto/Audio/footsteps.wav";
                string footstepsMp3 = "Assets/VRtuto/Audio/footsteps.mp3";

                m_FootstepClip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(footstepsPath);
                if (m_FootstepClip == null)
                {
                    m_FootstepClip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(footstepsMp3);
                }

                if (m_FootstepClip == null)
                {
                    string dir = Path.Combine(Application.dataPath, "VRtuto/Audio");
                    if (Directory.Exists(dir))
                    {
                        var files = Directory.GetFiles(dir, "*footstep*");
                        foreach (var f in files)
                        {
                            if (!f.EndsWith(".meta") && !f.Contains("FormalShoeFootstep"))
                            {
                                string rel = "Assets" + f.Substring(Application.dataPath.Length).Replace('\\', '/');
                                m_FootstepClip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(rel);
                                if (m_FootstepClip != null) break;
                            }
                        }
                    }
                }
            }
#endif
        }

        private void OnJointsUpdated(XRHandJointsUpdatedEventArgs args)
        {
            if (!m_HandTrackingEvents.handIsTracked)
            {
                if (m_IsMoving) StopMovement();
                ResetDoubleTapState();
                return;
            }

            var hand = args.hand;
            var thumbJoint = hand.GetJoint(XRHandJointID.ThumbTip);
            var indexJoint = hand.GetJoint(XRHandJointID.IndexTip);

            if (thumbJoint.TryGetPose(out Pose thumbPose) && indexJoint.TryGetPose(out Pose indexPose))
            {
                float distance = Vector3.Distance(thumbPose.position, indexPose.position);

                bool isPinchingNow = false;
                if (!m_IsPinching && distance <= m_PinchThreshold)
                {
                    isPinchingNow = true;
                }
                else if (m_IsPinching && distance < m_ReleaseThreshold)
                {
                    isPinchingNow = true;
                }

                bool isVertical = false;
                var palmJoint = hand.GetJoint(XRHandJointID.Palm);
                if (palmJoint.TryGetPose(out Pose palmPose))
                {
                    Vector3 palmNormal = palmPose.rotation * Vector3.up;
                    float dot = Vector3.Dot(palmNormal.normalized, Vector3.up);
                    isVertical = (dot >= -0.5f && dot <= 0.5f);
                }

                if (isPinchingNow && !m_IsPinching)
                {
                    // Pinch began
                    m_IsPinching = true;

                    if (isVertical)
                    {
                        if (m_HasFirstTapReleased && (Time.time - m_LastReleaseTime <= m_DoubleTapTimeWindow))
                        {
                            // Success: Double-tap detected, and now holding
                            m_IsDoubleTapHoldActive = true;
                            StartMovement();
                        }
                    }
                }
                else if (!isPinchingNow && m_IsPinching)
                {
                    // Pinch released
                    m_IsPinching = false;

                    if (m_IsDoubleTapHoldActive)
                    {
                        m_IsDoubleTapHoldActive = false;
                        StopMovement();
                        m_HasFirstTapReleased = false; // Reset sequence
                    }
                    else
                    {
                        if (isVertical)
                        {
                            m_HasFirstTapReleased = true;
                            m_LastReleaseTime = Time.time;
                        }
                        else
                        {
                            m_HasFirstTapReleased = false;
                        }
                    }
                }

                // If vertical orientation is lost during a walk, stop walking immediately
                if (m_IsDoubleTapHoldActive && !isVertical)
                {
                    m_IsDoubleTapHoldActive = false;
                    StopMovement();
                    ResetDoubleTapState();
                }
            }
        }

        private void TriggerFootstepSound()
        {
            if (!m_PlayFootstepSounds) return;
            if (Time.time - m_LastFootstepTime < m_FootstepCooldown) return;

            EnsureAudioSource();

            if (m_AudioSource != null && m_FootstepClip != null)
            {
                m_LastFootstepTime = Time.time;
                m_AudioSource.pitch = m_FootstepPitch * Random.Range(0.96f, 1.04f);
                m_AudioSource.PlayOneShot(m_FootstepClip, m_FootstepVolume);
            }
        }

        public void StartMovement()
        {
            if (m_CharacterController == null || m_MainCamera == null) return;
            m_IsMoving = true;
            m_BobbingTimer = 0f;
            m_PreviousBobbingSin = 0f;
            m_LastFootstepTime = 0f;
            OnWalkStarted?.Invoke();
            Debug.Log("[GestureMoveForward] Forward Walk Started via Thumbs-Up Double-Tap & Hold.");
        }

        public void StopMovement()
        {
            if (m_IsMoving)
            {
                m_IsMoving = false;
                if (m_AudioSource != null) m_AudioSource.Stop();
                TryEndLocomotion();
                OnWalkStopped?.Invoke();
                Debug.Log("[GestureMoveForward] Forward Walk Stopped.");
            }
            else
            {
                if (m_AudioSource != null) m_AudioSource.Stop();
            }
        }

        protected void Update()
        {
            if (!Application.isPlaying) return;
            if (m_CharacterController == null) return;

            if (m_CharacterController.isGrounded)
            {
                m_VerticalVelocity = -2.0f;
            }
            else
            {
                m_VerticalVelocity += k_Gravity * Time.deltaTime;
            }

            if (m_IsMoving)
            {
                TryStartLocomotionImmediately();

                Vector3 moveDir = Vector3.ProjectOnPlane(m_MainCamera.forward, Vector3.up).normalized;
                float lookaheadDistance = m_CharacterController.radius + m_EdgeBufferDistance;
                Vector3 checkOrigin = transform.position + moveDir * lookaheadDistance + Vector3.up * 0.2f;
                
                bool isGroundAhead = Physics.Raycast(checkOrigin, Vector3.down, out RaycastHit hit, 0.5f, m_GroundLayer);

                if (m_BypassGroundCheck || isGroundAhead)
                {
                    Vector3 velocity = moveDir * m_MoveSpeed;
                    velocity.y = m_VerticalVelocity;

                    m_CharacterController.Move(velocity * Time.deltaTime);

                    if (m_CameraOffset != null && m_HasSavedOriginalPos)
                    {
                        m_BobbingTimer += Time.deltaTime * m_BobbingSpeed;
                        float currentSin = Mathf.Sin(m_BobbingTimer);
                        float yOffset = currentSin * m_BobbingAmount;
                        m_CameraOffset.localPosition = new Vector3(
                            m_OriginalOffsetPos.x, 
                            m_OriginalOffsetPos.y + yOffset, 
                            m_OriginalOffsetPos.z
                        );

                        if (m_PreviousBobbingSin >= -0.7f && currentSin < -0.7f)
                        {
                            TriggerFootstepSound();
                        }
                        m_PreviousBobbingSin = currentSin;
                    }
                }
                else
                {
                    m_CharacterController.Move(new Vector3(0f, m_VerticalVelocity, 0f) * Time.deltaTime);
                }
            }
            else
            {
                if (!m_CharacterController.isGrounded)
                {
                    m_CharacterController.Move(new Vector3(0f, m_VerticalVelocity, 0f) * Time.deltaTime);
                }

                if (m_AudioSource != null && m_AudioSource.isPlaying)
                {
                    m_AudioSource.Stop();
                }
            }
        }
    }
}
