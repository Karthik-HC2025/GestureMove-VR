using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;

namespace UnityEngine.XR.Hands.Samples.GestureSample
{
    /// <summary>
    /// Extends the standard SnapTurnProvider to expose public methods 
    /// for triggering snap turns via Unity Inspector Events (such as hand gestures).
    /// </summary>
    [AddComponentMenu("XR/Locomotion/Custom Snap Turn Trigger", 13)]
    public class CustomSnapTurnTrigger : SnapTurnProvider
    {
        /// <summary>
        /// Public method to trigger a left snap turn.
        /// </summary>
        public void TurnLeft()
        {
            // StartTurn is protected in SnapTurnProvider, but we can call it from here!
            StartTurn(-turnAmount);
            Debug.Log($"CustomSnapTurnTrigger: Executed Left Snap Turn of {-turnAmount} degrees.");
        }

        /// <summary>
        /// Public method to trigger a right snap turn.
        /// </summary>
        public void TurnRight()
        {
            // StartTurn is protected in SnapTurnProvider, but we can call it from here!
            StartTurn(turnAmount);
            Debug.Log($"CustomSnapTurnTrigger: Executed Right Snap Turn of {turnAmount} degrees.");
        }
    }
}
