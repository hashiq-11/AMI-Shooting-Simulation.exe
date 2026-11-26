using UnityEngine;

namespace AMIShootingSimulation.Core
{
    /// <summary>
    /// Holds authored empty socket Transforms inside a weapon prefab so designers can
    /// fine-tune attachment placement visually in Prefab Mode.
    /// </summary>
    public class WeaponSockets : MonoBehaviour
    {
        public Transform opticSocket;
        public Transform muzzleSocket;
        public Transform underbarrelSocket;

        [Header("Animated Parts")]
        public Transform slideTransform;
        public Transform triggerTransform;

        public bool SupportsOptic => opticSocket != null;
        public bool SupportsMuzzle => muzzleSocket != null;
        public bool SupportsUnderbarrel => underbarrelSocket != null;

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            if (opticSocket != null)
            {
                Gizmos.color = new Color(0.22f, 0.74f, 0.97f, 0.9f);
                Gizmos.DrawWireSphere(opticSocket.position, 0.012f);
            }
            if (muzzleSocket != null)
            {
                Gizmos.color = new Color(0.96f, 0.62f, 0.04f, 0.9f);
                Gizmos.DrawWireSphere(muzzleSocket.position, 0.012f);
                Gizmos.DrawRay(muzzleSocket.position, muzzleSocket.forward * 0.06f);
            }
            if (underbarrelSocket != null)
            {
                Gizmos.color = new Color(0.20f, 0.83f, 0.60f, 0.9f);
                Gizmos.DrawWireSphere(underbarrelSocket.position, 0.012f);
            }
        }
#endif
    }
}
