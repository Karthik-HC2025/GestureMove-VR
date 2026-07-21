using UnityEngine;
using System.Collections.Generic;

namespace UnityEngine.XR.Hands.Samples.GestureSample
{
    /// <summary>
    /// Animates a 3D hand model procedurally to demonstrate gestures.
    /// Dynamically applies a transparent holographic material.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class GhostHandVisualizer : MonoBehaviour
    {
        public enum HandAnimMode
        {
            None,
            TeleportTap,
            WalkHold,
            ThumbTurn
        }

        [Header("Animation Mode")]
        public HandAnimMode AnimMode = HandAnimMode.None;

        [Header("Glow Color")]
        public Color HologramColor = new Color(0f, 0.85f, 1f, 0.25f); // Transparent Neon Cyan

        // Bone caching
        private Transform[] m_ThumbBones = new Transform[3];
        private Transform[] m_IndexBones = new Transform[3];
        private Dictionary<Transform, Quaternion> m_DefaultRotations = new Dictionary<Transform, Quaternion>();

        private float m_AnimTime = 0f;

        void Start()
        {
            // 1. Locate bones recursively
            CacheBones();

            // 2. Configure Holographic Material
            ApplyHologramMaterial();

            // Disable Animator component to prevent it from overriding procedural bone rotations
            Animator animator = GetComponent<Animator>();
            if (animator != null) animator.enabled = false;
        }

        private void CacheBones()
        {
            // Recursively search and cache joint transforms by keywords
            m_ThumbBones[0] = FindBoneRecursive(transform, "thumb", "1");
            if (m_ThumbBones[0] == null) m_ThumbBones[0] = FindBoneRecursive(transform, "thumb", "proximal");
            
            m_ThumbBones[1] = FindBoneRecursive(transform, "thumb", "2");
            if (m_ThumbBones[1] == null) m_ThumbBones[1] = FindBoneRecursive(transform, "thumb", "distal");

            m_IndexBones[0] = FindBoneRecursive(transform, "index", "1");
            if (m_IndexBones[0] == null) m_IndexBones[0] = FindBoneRecursive(transform, "index", "proximal");

            m_IndexBones[1] = FindBoneRecursive(transform, "index", "2");
            if (m_IndexBones[1] == null) m_IndexBones[1] = FindBoneRecursive(transform, "index", "intermediate");

            m_IndexBones[2] = FindBoneRecursive(transform, "index", "3");
            if (m_IndexBones[2] == null) m_IndexBones[2] = FindBoneRecursive(transform, "index", "distal");

            // Cache default rotations
            CacheRotationsRecursive(transform);
            
            Debug.Log($"[GhostHandVisualizer] Bone cache completed. Thumb: {m_ThumbBones[0] != null}, Index: {m_IndexBones[0] != null}");
        }

        private Transform FindBoneRecursive(Transform current, string keyword1, string keyword2)
        {
            string nameLower = current.name.ToLower();
            if (nameLower.Contains(keyword1) && nameLower.Contains(keyword2))
            {
                return current;
            }

            for (int i = 0; i < current.childCount; i++)
            {
                Transform found = FindBoneRecursive(current.GetChild(i), keyword1, keyword2);
                if (found != null) return found;
            }
            return null;
        }

        private void CacheRotationsRecursive(Transform current)
        {
            if (!m_DefaultRotations.ContainsKey(current))
            {
                m_DefaultRotations.Add(current, current.localRotation);
            }
            for (int i = 0; i < current.childCount; i++)
            {
                CacheRotationsRecursive(current.GetChild(i));
            }
        }

        private void ApplyHologramMaterial()
        {
            // Find all renderers including inactive/disabled ones (as tracking visualizers start disabled)
            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            
            // Use Sprites/Default for 100% reliable unlit transparency in both URP and Legacy pipelines
            Shader holoShader = Shader.Find("Sprites/Default");
            if (holoShader == null)
            {
                holoShader = Shader.Find("Unlit/Color");
            }

            foreach (var r in renderers)
            {
                // Force-enable the renderer so it becomes visible
                r.enabled = true;

                // Disable skinned mesh offscreen culling, ensuring procedural poses are always rendered
                if (r is SkinnedMeshRenderer skinned)
                {
                    skinned.updateWhenOffscreen = true;
                }

                Material holoMat = new Material(holoShader);
                
                // Assign transparent cyan color
                holoMat.color = HologramColor;

                r.material = holoMat;
            }
        }

        void Update()
        {
            m_AnimTime += Time.deltaTime;
            ResetToDefaultPose();

            switch (AnimMode)
            {
                case HandAnimMode.TeleportTap:
                    AnimateTeleportTap();
                    break;
                case HandAnimMode.WalkHold:
                    AnimateWalkHold();
                    break;
                case HandAnimMode.ThumbTurn:
                    AnimateThumbTurn();
                    break;
            }
        }

        private void ResetToDefaultPose()
        {
            foreach (var kvp in m_DefaultRotations)
            {
                if (kvp.Key != null)
                {
                    kvp.Key.localRotation = kvp.Value;
                }
            }
        }

        private void AnimateTeleportTap()
        {
            // Repeat index-finger pinch-release tap cycle every 1.2s
            float t = (m_AnimTime % 1.2f) / 1.2f; 
            float pinchFactor = 0f;

            if (t < 0.4f)
            {
                // 1. Pinching inward (Index bends to meet thumb)
                pinchFactor = Mathf.SmoothStep(0f, 1f, t / 0.4f);
            }
            else if (t < 0.6f)
            {
                // 2. Hold pinch briefly
                pinchFactor = 1f;
            }
            else if (t < 1.0f)
            {
                // 3. Releasing outward back to flat hand
                pinchFactor = Mathf.SmoothStep(1f, 0f, (t - 0.6f) / 0.4f);
            }

            // Apply bending rotations (around local X-axis) to the index finger bones
            float bendAngle = pinchFactor * 55f; // Max curl angle
            ApplyFingerBend(m_IndexBones, bendAngle);
            
            // Subtle bend to the thumb to meet the index finger
            float thumbBendAngle = pinchFactor * 20f;
            ApplyFingerBend(m_ThumbBones, thumbBendAngle);
        }

        private void AnimateWalkHold()
        {
            // Repeat pinch-and-hold forward walking walk loop cycle every 3s
            float t = (m_AnimTime % 3.0f) / 3.0f;
            float pinchFactor = 0f;

            if (t < 0.15f)
            {
                // 1. Initial quick pinch
                pinchFactor = Mathf.SmoothStep(0f, 1f, t / 0.15f);
            }
            else if (t < 0.85f)
            {
                // 2. LONG hold walking posture
                pinchFactor = 1f;
            }
            else
            {
                // 3. Quick release
                pinchFactor = Mathf.SmoothStep(1f, 0f, (t - 0.85f) / 0.15f);
            }

            float bendAngle = pinchFactor * 55f;
            ApplyFingerBend(m_IndexBones, bendAngle);

            float thumbBendAngle = pinchFactor * 20f;
            ApplyFingerBend(m_ThumbBones, thumbBendAngle);
        }

        private void AnimateThumbTurn()
        {
            // Repeat left-then-right thumb snap turning gesture cycle every 4.0s
            float t = (m_AnimTime % 4.0f) / 4.0f;
            float bendFactor = 0f;

            if (t < 0.25f)
            {
                // 1. Bend thumb inward (Turn Left)
                bendFactor = Mathf.SmoothStep(0f, 1f, t / 0.25f);
            }
            else if (t < 0.45f)
            {
                // 2. Hold Left turn
                bendFactor = 1f;
            }
            else if (t < 0.70f)
            {
                // 3. Return to neutral
                bendFactor = Mathf.SmoothStep(1f, 0f, (t - 0.45f) / 0.25f);
            }
            else if (t < 0.75f)
            {
                // 4. Neutral pause
                bendFactor = 0f;
            }
            else if (t < 0.90f)
            {
                // 5. Bend thumb outward (Turn Right) - represented as negative/outward bend
                bendFactor = Mathf.SmoothStep(0f, -0.6f, (t - 0.75f) / 0.15f);
            }
            else
            {
                // 6. Return back to neutral
                bendFactor = Mathf.SmoothStep(-0.6f, 0f, (t - 0.90f) / 0.10f);
            }

            // Apply bending rotations specifically to the thumb bone joints
            if (m_ThumbBones[0] != null)
            {
                // Rotate local Z/Y axis for thumb abduction/adduction sweep
                m_ThumbBones[0].localRotation *= Quaternion.Euler(0f, bendFactor * -30f, bendFactor * 15f);
            }
            if (m_ThumbBones[1] != null)
            {
                m_ThumbBones[1].localRotation *= Quaternion.Euler(bendFactor * 20f, 0f, 0f);
            }
        }

        private void ApplyFingerBend(Transform[] bones, float angle)
        {
            foreach (Transform bone in bones)
            {
                if (bone != null)
                {
                    // standard curl rotation revolves around local X axis
                    bone.localRotation *= Quaternion.Euler(angle, 0f, 0f);
                }
            }
        }
    }
}
