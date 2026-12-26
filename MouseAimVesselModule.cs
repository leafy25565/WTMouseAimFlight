using UnityEngine;

namespace WTMouseAimFlight
{
    /// <summary>
    /// BDArmory looks for a component with exactly this name and these two private fields so that turrets,
    /// helmet sights and the fire button work with mouse aim.
    /// It is a plain MonoBehaviour on purpose, NOT a KSP VesselModule: a VesselModule would be written into the
    /// craft's save data, which Luna Multiplayer sends to every player, including those without this mod.
    /// </summary>
    public class MouseAimVesselModule : MonoBehaviour
    {
#pragma warning disable 0414
        private bool mouseAimActive;
        private Vector3 targetPosition = Vector3.forward;
#pragma warning restore 0414

        public void Set(bool active, Vector3 aimDirection)
        {
            mouseAimActive = active;
            targetPosition = aimDirection * 5000f;
        }
    }
}
