using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Unity.VRTemplate
{
    /// <summary>
    /// Controls the steps in the coaching card.
    /// Supports safe modulo wrapping navigation across all active steps.
    /// </summary>
    public class StepManager : MonoBehaviour
    {
        [Serializable]
        public class Step
        {
            [SerializeField]
            public GameObject stepObject;

            [SerializeField]
            public string buttonText;
        }

        [SerializeField]
        public TextMeshProUGUI m_StepButtonTextField;

        [SerializeField]
        public List<Step> m_StepList = new List<Step>();

        public int m_CurrentStepIndex = 0;

        public void Next()
        {
            if (m_StepList == null || m_StepList.Count == 0) return;

            // Safely deactivate current step
            if (m_CurrentStepIndex >= 0 && m_CurrentStepIndex < m_StepList.Count)
            {
                if (m_StepList[m_CurrentStepIndex] != null && m_StepList[m_CurrentStepIndex].stepObject != null)
                {
                    m_StepList[m_CurrentStepIndex].stepObject.SetActive(false);
                }
            }

            // Wrap step index with modulo
            m_CurrentStepIndex = (m_CurrentStepIndex + 1) % m_StepList.Count;

            // Skip any null or unassigned step slots
            int attempts = 0;
            while (attempts < m_StepList.Count && (m_StepList[m_CurrentStepIndex] == null || m_StepList[m_CurrentStepIndex].stepObject == null))
            {
                m_CurrentStepIndex = (m_CurrentStepIndex + 1) % m_StepList.Count;
                attempts++;
            }

            // Activate target step
            if (m_StepList[m_CurrentStepIndex] != null && m_StepList[m_CurrentStepIndex].stepObject != null)
            {
                m_StepList[m_CurrentStepIndex].stepObject.SetActive(true);
                if (m_StepButtonTextField != null)
                {
                    m_StepButtonTextField.text = m_StepList[m_CurrentStepIndex].buttonText;
                }
            }
        }
    }
}
