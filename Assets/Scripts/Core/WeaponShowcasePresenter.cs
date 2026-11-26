using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace AMIShootingSimulation.Core
{
    /// <summary>
    /// Handles 3D weapon showcase orbit drag, auto-return to default angle,
    /// UI hit-testing, and smooth transform transitions between showcase and firing stance.
    /// </summary>
    public sealed class WeaponShowcasePresenter
    {
        private readonly WeaponController _weaponController;
        private readonly UIDocument _hudDocument;
        private readonly Vector3 _showcasePosition;
        private readonly float _showcaseScale;
        private readonly Vector3 _stancePosition;
        private readonly float _stanceScale;
        private readonly float _defaultPitch;
        private readonly float _defaultYaw;
        private readonly float _dragSensitivity;
        private readonly float _returnDelaySeconds;
        private readonly float _returnSmoothSpeed;
        private readonly float _transitionSpeed;

        private float _pitch;
        private float _yaw;
        private bool _isDragging;
        private float _timeSinceLastDrag;
        private bool _inShowcase = true;

        public WeaponShowcasePresenter(
            WeaponController weaponController,
            UIDocument hudDocument,
            Vector3 showcasePosition,
            float showcaseScale,
            Vector3 stancePosition,
            float stanceScale,
            float defaultPitch,
            float defaultYaw,
            float dragSensitivity,
            float returnDelaySeconds,
            float returnSmoothSpeed,
            float transitionSpeed)
        {
            _weaponController = weaponController;
            _hudDocument = hudDocument;
            _showcasePosition = showcasePosition;
            _showcaseScale = showcaseScale;
            _stancePosition = stancePosition;
            _stanceScale = stanceScale;
            _defaultPitch = defaultPitch;
            _defaultYaw = defaultYaw;
            _dragSensitivity = dragSensitivity;
            _returnDelaySeconds = returnDelaySeconds;
            _returnSmoothSpeed = returnSmoothSpeed;
            _transitionSpeed = transitionSpeed;

            _pitch = defaultPitch;
            _yaw = defaultYaw;
        }

        public void SetShowcaseState(bool showcase, bool instant)
        {
            _inShowcase = showcase;
            if (_weaponController == null) return;

            _weaponController.SetShowcaseMode(showcase);
            if (showcase)
            {
                _pitch = _defaultPitch;
                _yaw = _defaultYaw;
                if (instant)
                {
                    _weaponController.transform.position = _showcasePosition;
                    _weaponController.transform.localScale = Vector3.one * _showcaseScale;
                    _weaponController.transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
                }
            }
            else
            {
                _weaponController.SetBaseLocalPosition(_stancePosition);
                if (instant)
                {
                    _weaponController.transform.position = _stancePosition;
                    _weaponController.transform.localScale = Vector3.one * _stanceScale;
                    _weaponController.transform.rotation = Quaternion.identity;
                }
            }
        }

        public void ResetRotation()
        {
            _pitch = _defaultPitch;
            _yaw = _defaultYaw;
            _timeSinceLastDrag = _returnDelaySeconds;
        }

        public void Tick(float deltaTime)
        {
            if (_weaponController == null) return;

            if (_inShowcase)
            {
                HandleDragAndAutoReturn(deltaTime);
                float posT = 1f - Mathf.Exp(-_transitionSpeed * deltaTime);
                _weaponController.transform.position = Vector3.Lerp(_weaponController.transform.position, _showcasePosition, posT);
                _weaponController.transform.localScale = Vector3.Lerp(_weaponController.transform.localScale, Vector3.one * _showcaseScale, posT);
                _weaponController.transform.rotation = Quaternion.Slerp(
                    _weaponController.transform.rotation,
                    Quaternion.Euler(_pitch, _yaw, 0f),
                    1f - Mathf.Exp(-14f * deltaTime));
            }
            else
            {
                float posT = 1f - Mathf.Exp(-_transitionSpeed * deltaTime);
                _weaponController.transform.localScale = Vector3.Lerp(_weaponController.transform.localScale, Vector3.one * _stanceScale, posT);
            }
        }

        private void HandleDragAndAutoReturn(float deltaTime)
        {
            var mouse = Mouse.current;
            if (mouse == null) return;

            if (mouse.leftButton.wasPressedThisFrame)
            {
                Vector2 pos = mouse.position.ReadValue();
                if (!IsPointerOverUi(pos))
                {
                    _isDragging = true;
                }
            }

            if (mouse.leftButton.wasReleasedThisFrame)
            {
                _isDragging = false;
                _timeSinceLastDrag = 0f;
            }

            if (_isDragging && mouse.leftButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                _yaw -= delta.x * _dragSensitivity;
                _pitch = Mathf.Clamp(_pitch - delta.y * _dragSensitivity, -38f, 38f);
                _timeSinceLastDrag = 0f;
            }
            else
            {
                _timeSinceLastDrag += deltaTime;
                if (_timeSinceLastDrag >= _returnDelaySeconds)
                {
                    float t = 1f - Mathf.Exp(-_returnSmoothSpeed * deltaTime);
                    _pitch = Mathf.LerpAngle(_pitch, _defaultPitch, t);
                    _yaw = Mathf.LerpAngle(_yaw, _defaultYaw, t);
                }
            }
        }

        private bool IsPointerOverUi(Vector2 mouseScreenPos)
        {
            if (_hudDocument != null && _hudDocument.rootVisualElement != null && _hudDocument.rootVisualElement.panel != null)
            {
                var panel = _hudDocument.rootVisualElement.panel;
                Vector2 panelPos = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(mouseScreenPos.x, Screen.height - mouseScreenPos.y));
                if (panel.Pick(panelPos) != null)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
