using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using Unity.XR.CoreUtils;
using System.IO;

namespace UnityEngine.XR.Hands.Samples.GestureSample
{
    /// <summary>
    /// Locomotion provider that automatically moves the player forward in their gaze direction.
    /// Includes enhanced comfort camera bobbing and auto-detects user footstep audio clips.
    /// Immediately stops footstep audio playback when walking stops.
    /// </summary>
    [AddComponentMenu("XR/Locomotion/Gesture Move Forward", 12)]
    [ExecuteAlways]
    public class GestureMoveForward : LocomotionProvider
    {
        [Header("Movement Settings")]
        [SerializeField]
        [Tooltip("Walking speed in meters per second.")]
        private float m_MoveSpeed = 1.5f;

        [Header("Ground Constraints")]
        [SerializeField]
        [Tooltip("If enabled, bypasses the ground edge check so you can walk anywhere (even in the air or off platforms).")]
        private bool m_BypassGroundCheck = true;

        [SerializeField]
        [Tooltip("Layer mask representing walkable ground. Set to 'Everything' by default.")]
        private LayerMask m_GroundLayer = ~0;

        [SerializeField]
        [Tooltip("Buffer distance beyond character radius to check for floor presence.")]
        private float m_EdgeBufferDistance = 0.1f;

        [Header("Comfort Camera Bobbing")]
        [SerializeField]
        [Tooltip("How much the camera moves up and down (in meters). Default: 0.038m (3.8 cm).")]
        private float m_BobbingAmount = 0.038f; // 3.8 cm

        [SerializeField]
        [Tooltip("Speed of the walking cadence bobbing.")]
        private float m_BobbingSpeed = 8.5f;

        [Header("Footstep Audio Settings")]
        [SerializeField]
        [Tooltip("Enable or disable footstep audio during walking.")]
        private bool m_PlayFootstepSounds = true;

        [SerializeField]
        [Tooltip("Selected footstep audio clip.")]
        private AudioClip m_FootstepClip;

        [SerializeField]
        [Range(0f, 1f)]
        [Tooltip("Volume of footstep sounds.")]
        private float m_FootstepVolume = 0.6f;

        [SerializeField]
        [Range(0.1f, 2.0f)]
        [Tooltip("Pitch / playback speed scale of footstep sounds.")]
        private float m_FootstepPitch = 1.0f;

        [SerializeField]
        [Tooltip("Minimum time in seconds between consecutive footstep triggers.")]
        private float m_FootstepCooldown = 0.4f;

        [Header("Required References")]
        [SerializeField]
        [Tooltip("The Character Controller component on your XR Origin.")]
        private CharacterController m_CharacterController;

        [SerializeField]
        [Tooltip("The Camera Offset transform (parent of Main Camera) to apply bobbing onto.")]
        private Transform m_CameraOffset;

        [SerializeField]
        [Tooltip("The Main Camera transform to read gaze direction.")]
        private Transform m_MainCamera;

        private bool m_IsMoving = false;
        private float m_BobbingTimer = 0f;
        private Vector3 m_OriginalOffsetPos;
        private bool m_HasSavedOriginalPos = false;

        // Audio state
        private AudioSource m_AudioSource;
        private float m_PreviousBobbingSin = 0f;
        private float m_LastFootstepTime = 0f;

        // Gravity physics state
        private float m_VerticalVelocity = 0f;
        private const float k_Gravity = -9.81f;
        private float m_LastEdgeLogTime = 0f;

        protected override void Awake()
        {
            base.Awake();

            if (m_CharacterController == null)
            {
                m_CharacterController = FindFirstObjectByType<CharacterController>();
            }

            if (m_MainCamera == null)
            {
                var cam = Camera.main;
                if (cam != null)
                {
                    m_MainCamera = cam.transform;
                }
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
            else
            {
                Debug.LogWarning("GestureMoveForward: Camera Offset reference is missing. Head bobbing will be disabled.", this);
            }

            var xrOrigin = GetComponentInParent<XROrigin>();
            if (xrOrigin == null)
            {
                xrOrigin = FindFirstObjectByType<XROrigin>();
            }

            if (xrOrigin != null)
            {
                xrOrigin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
                Debug.Log("[GestureMoveForward] Calibrated XR Origin Tracking Origin Mode to Floor to align player on the ground.");
                
                m_OriginalOffsetPos.y = 0f;
                if (m_CameraOffset != null)
                {
                    m_CameraOffset.localPosition = new Vector3(m_CameraOffset.localPosition.x, 0f, m_CameraOffset.localPosition.z);
                }
            }

            EnsureAudioSource();
        }

        void OnValidate()
        {
            EnsureAudioSource();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            StopMovement();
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
                m_AudioSource.spatialBlend = 0f; // 2D stereo audio for clean VR playback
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
                                if (m_FootstepClip != null)
                                {
                                    Debug.Log($"[GestureMoveForward] Auto-detected user footstep audio clip: {rel}");
                                    break;
                                }
                            }
                        }
                    }
                }

                if (m_FootstepClip == null)
                {
                    string fallbackPath = "Assets/VRtuto/Audio/FormalShoeFootstep.wav";
                    m_FootstepClip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(fallbackPath);
                }
            }
#endif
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

        public void ToggleMovement()
        {
            if (m_IsMoving)
            {
                StopMovement();
            }
            else
            {
                StartMovement();
            }
        }

        public void StartMovement()
        {
            if (m_CharacterController == null || m_MainCamera == null)
            {
                Debug.LogError("GestureMoveForward: Missing Character Controller or Main Camera references!", this);
                return;
            }

            m_IsMoving = true;
            m_BobbingTimer = 0f;
            m_PreviousBobbingSin = 0f;
            m_LastFootstepTime = 0f;
            Debug.Log("Locomotion: Gesture Walking Started.");
        }

        public void StopMovement()
        {
            if (m_IsMoving)
            {
                m_IsMoving = false;
                if (m_AudioSource != null)
                {
                    m_AudioSource.Stop();
                }
                TryEndLocomotion();
                Debug.Log("Locomotion: Gesture Walking Stopped.");
            }
            else
            {
                if (m_AudioSource != null)
                {
                    m_AudioSource.Stop();
                }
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
                    if (Time.time - m_LastEdgeLogTime > 2.0f)
                    {
                        Debug.LogWarning($"[GestureMoveForward] Movement blocked! Ground check failed (no walkable floor detected ahead). checkOrigin: {checkOrigin}. Set 'Bypass Ground Check' to true in inspector to disable this safety constraint.", this);
                        m_LastEdgeLogTime = Time.time;
                    }

                    m_CharacterController.Move(new Vector3(0f, m_VerticalVelocity, 0f) * Time.deltaTime);

                    if (m_CameraOffset != null && m_HasSavedOriginalPos && m_CameraOffset.localPosition != m_OriginalOffsetPos)
                    {
                        m_CameraOffset.localPosition = Vector3.MoveTowards(
                            m_CameraOffset.localPosition, 
                            m_OriginalOffsetPos, 
                            Time.deltaTime * 0.2f
                        );
                    }
                }
            }
            else
            {
                if (!m_CharacterController.isGrounded)
                {
                    m_CharacterController.Move(new Vector3(0f, m_VerticalVelocity, 0f) * Time.deltaTime);
                }

                if (m_CameraOffset != null && m_HasSavedOriginalPos && m_CameraOffset.localPosition != m_OriginalOffsetPos)
                {
                    m_CameraOffset.localPosition = Vector3.MoveTowards(
                        m_CameraOffset.localPosition, 
                        m_OriginalOffsetPos, 
                        Time.deltaTime * 0.2f
                    );
                }

                if (m_AudioSource != null && m_AudioSource.isPlaying)
                {
                    m_AudioSource.Stop();
                }
            }
        }
    }
}
