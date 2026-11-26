using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace AMIShootingSimulation.Core
{
    /// <summary>
    /// Handles mouse-click firing via the Unity Input System, computes 3D trajectories,
    /// renders live bullet trails, and forwards shot data to SessionManager.
    /// </summary>
    public class ShooterController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Camera shooterCamera;
        [SerializeField] private Transform firingOrigin;
        [SerializeField] private TargetController targetController;
        [SerializeField] private SessionManager sessionManager;
        [SerializeField] private WeaponController weaponController;
        [SerializeField] private WeaponArmoryController weaponArmoryController;
        [SerializeField] private ShootingVfxController vfxController;
        [SerializeField] private ShootingAudioController audioController;
        [SerializeField] private UIDocument hudDocument;

        [Header("Ballistics & Visuals")]
        [SerializeField] private LineRenderer tracerPrefab;
        [SerializeField] private float maxRayDistance = 120f;
        [SerializeField] private float liveTracerDuration = 0.45f;
        [SerializeField] private float tracerWidth = 0.018f;
        [SerializeField] private LayerMask hitMask = ~0;

        private readonly List<LineRenderer> _activeTracers = new List<LineRenderer>();

        private void Awake()
        {
            if (shooterCamera == null) shooterCamera = Camera.main;
        }

        private void Update()
        {
            if (sessionManager == null || !sessionManager.CanFire())
            {
                return;
            }

            var mouse = Mouse.current;
            if (mouse == null) return;

            if (mouse.leftButton.wasPressedThisFrame)
            {
                Vector2 mousePos = mouse.position.ReadValue();
                if (IsPointerOverUi(mousePos))
                {
                    return;
                }

                FireAtScreenPosition(mousePos);
            }
        }

        private bool IsPointerOverUi(Vector2 mouseScreenPos)
        {
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                return true;
            }

            if (hudDocument != null && hudDocument.rootVisualElement != null && hudDocument.rootVisualElement.panel != null)
            {
                var panel = hudDocument.rootVisualElement.panel;
                Vector2 panelPos = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(mouseScreenPos.x, Screen.height - mouseScreenPos.y));
                if (panel.Pick(panelPos) != null)
                {
                    return true;
                }
            }

            return false;
        }

        public void FireAtScreenPosition(Vector2 mouseScreenPos)
        {
            if (shooterCamera == null || sessionManager == null || !sessionManager.CanFire())
            {
                return;
            }

            Ray ray = shooterCamera.ScreenPointToRay(mouseScreenPos);
            Transform activeMuzzle = weaponController != null ? weaponController.MuzzlePoint : firingOrigin;
            Vector3 muzzlePos = activeMuzzle != null
                ? activeMuzzle.position
                : shooterCamera.transform.position + shooterCamera.transform.right * 0.15f - shooterCamera.transform.up * 0.12f;
            Vector3 muzzleRight = activeMuzzle != null ? activeMuzzle.right : shooterCamera.transform.right;

            Vector3 impactPoint;
            Vector3 impactNormal = Vector3.back;
            bool hitTargetCollider = false;
            Vector2 localXY = Vector2.zero;
            float radialDistance = 0f;
            bool isHit = false;
            string zoneName = "Miss (Off-Target)";
            int points = 0;

            if (Physics.Raycast(ray, out RaycastHit hitInfo, maxRayDistance, hitMask))
            {
                impactPoint = hitInfo.point;
                impactNormal = hitInfo.normal;

                if (targetController != null &&
                    (hitInfo.collider.gameObject == targetController.gameObject ||
                     hitInfo.collider.transform.IsChildOf(targetController.transform)))
                {
                    hitTargetCollider = true;
                    targetController.EvaluateWorldHit(
                        impactPoint,
                        out localXY,
                        out radialDistance,
                        out isHit,
                        out zoneName,
                        out points);
                }
            }
            else
            {
                impactPoint = ray.origin + ray.direction * maxRayDistance;
            }

            // Build trajectory path (with a slight midpoint sample for clean trail representation)
            Vector3 midPoint = Vector3.Lerp(muzzlePos, impactPoint, 0.5f);
            var trajectory = new List<Vector3> { muzzlePos, midPoint, impactPoint };

            var shot = sessionManager.RecordShot(
                mouseScreenPos,
                muzzlePos,
                impactPoint,
                trajectory,
                hitTargetCollider,
                localXY,
                radialDistance,
                isHit,
                zoneName,
                points);

            if (shot != null)
            {
                bool isSuppressed = weaponArmoryController != null && weaponArmoryController.IsSuppressed;
                SpawnLiveTracer(trajectory, isHit);
                weaponController?.TriggerFireAnimation();
                if (audioController != null)
                {
                    if (isSuppressed) audioController.PlaySuppressedGunshot();
                    else audioController.PlayGunshot();
                    audioController.PlayImpact(isHit, points);
                }
                if (vfxController != null)
                {
                    vfxController.PlayMuzzleFlash(muzzlePos, (impactPoint - muzzlePos).normalized, muzzleRight, isSuppressed);
                    vfxController.PlayImpactEffect(impactPoint, impactNormal, isHit, points);
                }
                if (hitTargetCollider && targetController != null)
                {
                    targetController.SpawnImpactMarker(impactPoint, shot.shotOrder, isHit);
                }
            }
        }

        private void SpawnLiveTracer(List<Vector3> points, bool isHit)
        {
            if (tracerPrefab == null || points == null || points.Count < 2) return;

            LineRenderer lr = Instantiate(tracerPrefab);
            lr.name = "LiveBulletTracer";
            lr.positionCount = points.Count;
            lr.SetPositions(points.ToArray());
            lr.startWidth = tracerWidth;
            lr.endWidth = tracerWidth * 0.4f;
            lr.useWorldSpace = true;

            Color c = isHit ? new Color(1f, 0.85f, 0.2f, 0.95f) : new Color(0.8f, 0.85f, 0.95f, 0.75f);
            lr.startColor = c;
            lr.endColor = new Color(c.r, c.g, c.b, 0.15f);

            _activeTracers.Add(lr);
            StartCoroutine(FadeAndDestroyTracer(lr, liveTracerDuration));
        }

        private IEnumerator FadeAndDestroyTracer(LineRenderer lr, float duration)
        {
            float elapsed = 0f;
            Color startColor = lr.startColor;
            Color endColor = lr.endColor;

            while (elapsed < duration && lr != null)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float alpha = 1f - t;
                lr.startColor = new Color(startColor.r, startColor.g, startColor.b, startColor.a * alpha);
                lr.endColor = new Color(endColor.r, endColor.g, endColor.b, endColor.a * alpha);
                yield return null;
            }

            if (lr != null)
            {
                _activeTracers.Remove(lr);
                Destroy(lr.gameObject);
            }
        }

        public void ClearLiveTracers()
        {
            StopAllCoroutines();
            for (int i = 0; i < _activeTracers.Count; i++)
            {
                if (_activeTracers[i] != null)
                {
                    Destroy(_activeTracers[i].gameObject);
                }
            }
            _activeTracers.Clear();
        }
    }
}
