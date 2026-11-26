using AMIShootingSimulation.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace AMIShootingSimulation.UI
{
    /// <summary>
    /// Presents the Ready-state Armory overlay: flanking pistol switcher arrows,
    /// bottom summary pill, and 3D socket-anchored attachment buttons.
    /// </summary>
    public sealed class ArmoryOverlayPresenter
    {
        private readonly SessionManager _sessionManager;
        private readonly WeaponArmoryController _weaponArmoryController;
        private readonly UIDocument _uiDocument;

        private VisualElement _armoryLoadoutBar;
        private Button _pistolPrevButton;
        private Button _pistolNextButton;
        private Button _resetViewButton;
        private Label _pistolValueLabel;
        private Button _opticCycleButton;
        private Label _opticValueLabel;
        private Button _muzzleCycleButton;
        private Label _muzzleValueLabel;
        private Button _tacticalCycleButton;
        private Label _tacticalValueLabel;
        private Label _armorySummaryLabel;

        private Camera _cachedCamera;
        private bool _eventsBound;

        public ArmoryOverlayPresenter(
            SessionManager sessionManager,
            WeaponArmoryController weaponArmoryController,
            UIDocument uiDocument)
        {
            _sessionManager = sessionManager;
            _weaponArmoryController = weaponArmoryController;
            _uiDocument = uiDocument;
        }

        public void Bind(VisualElement root)
        {
            _armoryLoadoutBar = root.Q<VisualElement>("ArmoryLoadoutBar");
            _pistolPrevButton = root.Q<Button>("PistolPrevButton");
            _pistolNextButton = root.Q<Button>("PistolNextButton");
            _resetViewButton = root.Q<Button>("ResetViewButton");
            _pistolValueLabel = root.Q<Label>("PistolValueLabel");
            _opticCycleButton = root.Q<Button>("OpticCycleButton");
            _opticValueLabel = root.Q<Label>("OpticValueLabel");
            _muzzleCycleButton = root.Q<Button>("MuzzleCycleButton");
            _muzzleValueLabel = root.Q<Label>("MuzzleValueLabel");
            _tacticalCycleButton = root.Q<Button>("TacticalCycleButton");
            _tacticalValueLabel = root.Q<Label>("TacticalValueLabel");
            _armorySummaryLabel = root.Q<Label>("ArmorySummaryLabel");

            if (_eventsBound) return;
            _eventsBound = true;

            if (_pistolPrevButton != null) _pistolPrevButton.clicked += () => _weaponArmoryController?.CyclePistol(-1);
            if (_pistolNextButton != null) _pistolNextButton.clicked += () => _weaponArmoryController?.CyclePistol(1);
            if (_resetViewButton != null) _resetViewButton.clicked += () => _weaponArmoryController?.ResetShowcaseRotation();
            if (_opticCycleButton != null) _opticCycleButton.clicked += () => _weaponArmoryController?.CycleOptic();
            if (_muzzleCycleButton != null) _muzzleCycleButton.clicked += () => _weaponArmoryController?.CycleMuzzle();
            if (_tacticalCycleButton != null) _tacticalCycleButton.clicked += () => _weaponArmoryController?.CycleTactical();
        }

        public void Refresh()
        {
            bool isReady = _sessionManager == null || _sessionManager.CurrentState == SessionState.Ready;
            if (isReady) UpdateGunAnchoredButtons();
            UiVisibilityHelper.SetVisible(_armoryLoadoutBar, isReady);

            if (_weaponArmoryController == null) return;

            if (_pistolValueLabel != null) _pistolValueLabel.text = _weaponArmoryController.CurrentPistolName;
            if (_opticValueLabel != null) _opticValueLabel.text = _weaponArmoryController.CurrentOpticName;
            if (_muzzleValueLabel != null) _muzzleValueLabel.text = _weaponArmoryController.CurrentMuzzleName;
            if (_tacticalValueLabel != null) _tacticalValueLabel.text = _weaponArmoryController.CurrentTacticalName;
            if (_armorySummaryLabel != null) _armorySummaryLabel.text = _weaponArmoryController.GetSummaryText();

            _opticCycleButton?.SetEnabled(_weaponArmoryController.SupportsOptic);
            _muzzleCycleButton?.SetEnabled(_weaponArmoryController.SupportsMuzzle);
            _tacticalCycleButton?.SetEnabled(_weaponArmoryController.SupportsUnderbarrel);
        }

        public void UpdateGunAnchoredButtons()
        {
            bool isReady = _sessionManager == null || _sessionManager.CurrentState == SessionState.Ready;
            if (!isReady || _weaponArmoryController == null || _uiDocument == null || _uiDocument.rootVisualElement == null)
            {
                return;
            }

            var panel = _uiDocument.rootVisualElement.panel;
            if (_cachedCamera == null) _cachedCamera = Camera.main;
            if (panel == null || _cachedCamera == null) return;

            PositionOnGun(_opticCycleButton, panel, _cachedCamera, _weaponArmoryController.GetOpticSlotWorldPos(), new Vector2(95f, -115f));
            PositionOnGun(_muzzleCycleButton, panel, _cachedCamera, _weaponArmoryController.GetMuzzleSlotWorldPos(), new Vector2(-235f, -45f));
            PositionOnGun(_tacticalCycleButton, panel, _cachedCamera, _weaponArmoryController.GetTacticalSlotWorldPos(), new Vector2(-235f, 45f));
        }

        private static void PositionOnGun(VisualElement el, IPanel panel, Camera cam, Vector3 worldPos, Vector2 panelOffset)
        {
            if (el == null) return;
            Vector3 screenPos = cam.WorldToScreenPoint(worldPos);
            if (screenPos.z <= 0f) return;

            Vector2 panelPos = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screenPos.x, Screen.height - screenPos.y));
            el.style.left = panelPos.x + panelOffset.x;
            el.style.top = panelPos.y + panelOffset.y;
        }
    }
}
