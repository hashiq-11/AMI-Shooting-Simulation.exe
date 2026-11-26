using UnityEngine;
using UnityEngine.InputSystem;

namespace AMIShootingSimulation.Core
{
    /// <summary>
    /// Controls the 3D pistol model: smooth cursor aiming, subtle idle sway,
    /// spring-damped recoil kick, slide blowback, and trigger pull animation.
    /// </summary>
    public class WeaponController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Camera shooterCamera;
        [SerializeField] private Transform muzzlePoint;
        [SerializeField] private Transform slideTransform;
        [SerializeField] private Transform triggerTransform;
        [SerializeField] private SessionManager sessionManager;
        [SerializeField] private LineRenderer laserLine;

        [Header("Aiming")]
        [SerializeField] private float aimDistance = 15f;
        [SerializeField] private float aimSmoothSpeed = 18f;
        [SerializeField] private float idleSwayAmplitude = 0.004f;
        [SerializeField] private float idleSwayFrequency = 1.6f;

        [Header("Recoil & Blowback")]
        [SerializeField] private float kickbackDistance = 0.055f;
        [SerializeField] private float muzzleRiseDegrees = 9.5f;
        [SerializeField] private float recoilRecoverySpeed = 14f;
        [SerializeField] private float slideBlowbackDistance = 0.042f;
        [SerializeField] private float slideReturnSpeed = 22f;
        [SerializeField] private float triggerPullAngle = 24f;

        public Transform MuzzlePoint => muzzlePoint != null ? muzzlePoint : transform;
        public bool ShowcaseMode => _showcaseMode;

        private Vector3 _baseLocalPos;
        private Vector3 _recoilOffset;
        private Vector3 _recoilEuler;
        private float _slideOffset;
        private Vector3 _slideBaseLocalPos;
        private float _triggerAngle;
        private Quaternion _triggerBaseLocalRot;

        private bool _showcaseMode;
        private float _recoilMultiplier = 1f;
        private float _swayMultiplier = 1f;
        private bool _laserEnabled;
        private bool _flashlightEnabled;
        private Light _flashlight;

        private void Awake()
        {
            if (shooterCamera == null) shooterCamera = Camera.main;
            _baseLocalPos = transform.localPosition;

            if (slideTransform != null)
                _slideBaseLocalPos = slideTransform.localPosition;
            if (triggerTransform != null)
                _triggerBaseLocalRot = triggerTransform.localRotation;

            if (laserLine == null)
            {
                var existingLaser = transform.Find("WeaponLaserSight");
                if (existingLaser != null) laserLine = existingLaser.GetComponent<LineRenderer>();
            }
            if (laserLine != null) laserLine.enabled = false;
        }

        private void Update()
        {
            if (!_showcaseMode)
            {
                UpdateAimAndSway();
            }

            UpdateRecoilAndParts();
            UpdateLaserSight();
        }

        public void SetShowcaseMode(bool enabled)
        {
            _showcaseMode = enabled;
            if (enabled)
            {
                _recoilOffset = Vector3.zero;
                _recoilEuler = Vector3.zero;
                _slideOffset = 0f;
                _triggerAngle = 0f;
            }
            UpdateLaserSight();
        }

        public void SetBaseLocalPosition(Vector3 localPos)
        {
            _baseLocalPos = localPos;
        }

        public void SetAttachedFlashlight(Light flashlight)
        {
            _flashlight = flashlight;
            UpdateLaserSight();
        }

        public void SetLoadoutModifiers(float recoilMultiplier, float swayMultiplier, bool laserEnabled, bool flashlightEnabled = false)
        {
            _recoilMultiplier = Mathf.Clamp(recoilMultiplier, 0.25f, 2f);
            _swayMultiplier = Mathf.Clamp(swayMultiplier, 0.2f, 2f);
            _laserEnabled = laserEnabled;
            _flashlightEnabled = flashlightEnabled;
            UpdateLaserSight();
        }

        public void SetWeaponParts(Transform slide, Transform trigger)
        {
            slideTransform = slide;
            triggerTransform = trigger;
            _slideOffset = 0f;
            _triggerAngle = 0f;

            if (slideTransform != null)
                _slideBaseLocalPos = slideTransform.localPosition;
            if (triggerTransform != null)
                _triggerBaseLocalRot = triggerTransform.localRotation;
        }

        public void TriggerFireAnimation()
        {
            _recoilOffset += new Vector3(0f, 0.008f, -kickbackDistance) * _recoilMultiplier;
            _recoilEuler += new Vector3(-muzzleRiseDegrees, Random.Range(-1.2f, 1.2f), Random.Range(-1.5f, 1.5f)) * _recoilMultiplier;
            _slideOffset = -slideBlowbackDistance;
            _triggerAngle = triggerPullAngle;
        }

        private void UpdateAimAndSway()
        {
            Vector3 targetPoint = transform.position + Vector3.forward * aimDistance;

            if (shooterCamera != null && Mouse.current != null &&
                (sessionManager == null || sessionManager.CurrentState == SessionState.Active || sessionManager.CurrentState == SessionState.Ready))
            {
                Vector2 mousePos = Mouse.current.position.ReadValue();
                Ray ray = shooterCamera.ScreenPointToRay(mousePos);
                if (Physics.Raycast(ray, out RaycastHit hit, 100f))
                {
                    targetPoint = hit.point;
                }
                else
                {
                    targetPoint = ray.origin + ray.direction * aimDistance;
                }
            }

            Transform aimRef = MuzzlePoint;
            Vector3 dir = (targetPoint - aimRef.position).normalized;
            if (dir.sqrMagnitude > 0.001f)
            {
                Quaternion aimRot = Quaternion.LookRotation(dir, Vector3.up);
                Quaternion finalRot = aimRot * Quaternion.Euler(_recoilEuler);
                transform.rotation = Quaternion.Slerp(transform.rotation, finalRot, 1f - Mathf.Exp(-aimSmoothSpeed * Time.deltaTime));
            }

            float swayAmp = idleSwayAmplitude * _swayMultiplier;
            float swayY = Mathf.Sin(Time.time * idleSwayFrequency) * swayAmp;
            float swayX = Mathf.Cos(Time.time * idleSwayFrequency * 0.7f) * (swayAmp * 0.6f);
            transform.localPosition = _baseLocalPos + _recoilOffset + new Vector3(swayX, swayY, 0f);
        }

        private void UpdateLaserSight()
        {
            bool isSessionActive = sessionManager == null || sessionManager.CurrentState == SessionState.Active;
            if (_flashlight != null)
            {
                _flashlight.enabled = _flashlightEnabled && (_showcaseMode || isSessionActive);
            }

            if (laserLine == null) return;

            bool shouldShow = _laserEnabled && !_showcaseMode && isSessionActive;
            laserLine.enabled = shouldShow;
            if (!shouldShow) return;

            Transform origin = MuzzlePoint;
            Vector3 startPos = origin.position;
            Vector3 endPos = startPos + origin.forward * 50f;

            if (shooterCamera != null && Mouse.current != null)
            {
                Ray mouseRay = shooterCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
                if (Physics.Raycast(mouseRay, out RaycastHit mouseHit, 100f))
                {
                    endPos = mouseHit.point;
                }
                else
                {
                    endPos = mouseRay.origin + mouseRay.direction * 50f;
                }
            }
            else if (Physics.Raycast(startPos, origin.forward, out RaycastHit hit, 100f))
            {
                endPos = hit.point;
            }

            laserLine.SetPosition(0, startPos);
            laserLine.SetPosition(1, endPos);
        }

        private void UpdateRecoilAndParts()
        {
            float recLerp = 1f - Mathf.Exp(-recoilRecoverySpeed * Time.deltaTime);
            _recoilOffset = Vector3.Lerp(_recoilOffset, Vector3.zero, recLerp);
            _recoilEuler = Vector3.Lerp(_recoilEuler, Vector3.zero, recLerp);

            float slideLerp = 1f - Mathf.Exp(-slideReturnSpeed * Time.deltaTime);
            _slideOffset = Mathf.Lerp(_slideOffset, 0f, slideLerp);
            _triggerAngle = Mathf.Lerp(_triggerAngle, 0f, slideLerp);

            if (slideTransform != null)
            {
                slideTransform.localPosition = _slideBaseLocalPos + new Vector3(0f, 0f, _slideOffset);
            }

            if (triggerTransform != null)
            {
                triggerTransform.localRotation = _triggerBaseLocalRot * Quaternion.Euler(_triggerAngle, 0f, 0f);
            }
        }
    }
}
