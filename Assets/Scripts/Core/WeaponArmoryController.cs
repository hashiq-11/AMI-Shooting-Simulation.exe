using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace AMIShootingSimulation.Core
{
    /// <summary>
    /// Facade coordinating the pre-session Weapon Armory loadout catalog,
    /// socket-based 3D weapon assembly, and showcase presentation.
    /// </summary>
    public class WeaponArmoryController : MonoBehaviour
    {
        [Header("Scene References")]
        [SerializeField] private SessionManager sessionManager;
        [SerializeField] private WeaponController weaponController;
        [SerializeField] private ShootingVfxController vfxController;
        [SerializeField] private ShootingAudioController audioController;
        [SerializeField] private UIDocument hudDocument;

        [Header("Weapon & Attachment Prefabs")]
        [SerializeField] private GameObject[] pistolPrefabs = Array.Empty<GameObject>();
        [SerializeField] private GameObject[] opticPrefabs = Array.Empty<GameObject>();
        [SerializeField] private GameObject[] muzzlePrefabs = Array.Empty<GameObject>();
        [SerializeField] private GameObject[] tacticalPrefabs = Array.Empty<GameObject>();

        [Header("Showcase & Stance Transforms")]
        [SerializeField] private Vector3 showcasePosition = new Vector3(0f, 1.56f, -8.85f);
        [SerializeField] private float showcaseScale = 1.65f;
        [SerializeField] private float defaultPitch = 6f;
        [SerializeField] private float defaultYaw = -112f;
        [SerializeField] private float dragSensitivity = 0.32f;
        [SerializeField] private float returnDelaySeconds = 1.6f;
        [SerializeField] private float returnSmoothSpeed = 4.5f;
        [SerializeField] private float transitionSpeed = 10f;

        [SerializeField] private Vector3 stancePosition = new Vector3(0.20f, 1.47f, -9.52f);
        [SerializeField] private float stanceScale = 1.05f;

        private readonly WeaponLoadoutCatalog _catalog = new WeaponLoadoutCatalog();
        private WeaponAttachmentAssembler _assembler;
        private WeaponShowcasePresenter _showcase;

        public string CurrentPistolName => _catalog.CurrentPistol != null ? _catalog.CurrentPistol.displayName : "Pistol";
        public string CurrentOpticName => !SupportsOptic ? "N/A" : (_catalog.CurrentOptic != null ? _catalog.CurrentOptic.displayName : "Iron Sights");
        public string CurrentMuzzleName => !SupportsMuzzle ? "N/A" : (_catalog.CurrentMuzzle != null ? _catalog.CurrentMuzzle.displayName : "Standard");
        public string CurrentTacticalName => !SupportsUnderbarrel ? "N/A (No Rail)" : (_catalog.CurrentTactical != null ? _catalog.CurrentTactical.displayName : "None");
        public bool SupportsOptic => _assembler != null && _assembler.CurrentSocketProfile.supportsOptic;
        public bool SupportsMuzzle => _assembler != null && _assembler.CurrentSocketProfile.supportsMuzzle;
        public bool SupportsUnderbarrel => _assembler != null && _assembler.CurrentSocketProfile.supportsUnderbarrel;
        public LoadoutModifiers CurrentModifiers { get; private set; } = LoadoutModifiers.Default;
        public bool IsSuppressed => CurrentModifiers.isSuppressed;
        public bool IsLoadoutLocked => sessionManager != null && sessionManager.CurrentState != SessionState.Ready;

        public event Action OnLoadoutChanged;

        private void Awake()
        {
            _catalog.Build(pistolPrefabs, opticPrefabs, muzzlePrefabs, tacticalPrefabs);

            Transform visualRoot = EnsureVisualRoot();
            Transform weaponRoot = weaponController != null ? weaponController.transform : transform;
            _assembler = new WeaponAttachmentAssembler(weaponRoot, visualRoot);
            _showcase = new WeaponShowcasePresenter(
                weaponController,
                hudDocument,
                showcasePosition,
                showcaseScale,
                stancePosition,
                stanceScale,
                defaultPitch,
                defaultYaw,
                dragSensitivity,
                returnDelaySeconds,
                returnSmoothSpeed,
                transitionSpeed);
        }

        private void OnEnable()
        {
            if (sessionManager != null)
            {
                sessionManager.OnSessionStateChanged += HandleSessionStateChanged;
            }
        }

        private void OnDisable()
        {
            if (sessionManager != null)
            {
                sessionManager.OnSessionStateChanged -= HandleSessionStateChanged;
            }
        }

        private void Start()
        {
            RebuildWeaponModel(playEffect: false);
            bool ready = sessionManager == null || sessionManager.CurrentState == SessionState.Ready;
            _showcase?.SetShowcaseState(ready, instant: true);
        }

        private void Update()
        {
            _showcase?.Tick(Time.deltaTime);
        }

        public void ResetShowcaseRotation()
        {
            _showcase?.ResetRotation();
            if (!IsLoadoutLocked)
            {
                _catalog.ResetToDefaults();
                RebuildWeaponModel(playEffect: true, isWeaponSwap: true);
            }
        }
        public Vector3 GetOpticSlotWorldPos() => _assembler != null ? _assembler.OpticSlotWorldPos : transform.position;
        public Vector3 GetMuzzleSlotWorldPos() => _assembler != null ? _assembler.MuzzleSlotWorldPos : transform.position;
        public Vector3 GetTacticalSlotWorldPos() => _assembler != null ? _assembler.TacticalSlotWorldPos : transform.position;

        public void CyclePistol(int delta)
        {
            if (IsLoadoutLocked || !_catalog.CyclePistol(delta)) return;
            RebuildWeaponModel(playEffect: true, isWeaponSwap: true);
        }

        public void CycleOptic() => CycleOptic(1);
        public void CycleOptic(int delta)
        {
            if (IsLoadoutLocked || !SupportsOptic || !_catalog.CycleOptic(delta)) return;
            ApplyAccessories(playEffect: true);
        }

        public void CycleMuzzle() => CycleMuzzle(1);
        public void CycleMuzzle(int delta)
        {
            if (IsLoadoutLocked || !SupportsMuzzle || !_catalog.CycleMuzzle(delta)) return;
            ApplyAccessories(playEffect: true);
        }

        public void CycleTactical() => CycleTactical(1);
        public void CycleTactical(int delta)
        {
            if (IsLoadoutLocked || !SupportsUnderbarrel || !_catalog.CycleTactical(delta)) return;
            ApplyAccessories(playEffect: true);
        }

        public string GetSummaryText() => _catalog.FormatSummary(CurrentModifiers);

        private void HandleSessionStateChanged(SessionState state)
        {
            _showcase?.SetShowcaseState(state == SessionState.Ready, instant: false);
            OnLoadoutChanged?.Invoke();
        }

        private void RebuildWeaponModel(bool playEffect, bool isWeaponSwap = false)
        {
            _assembler?.RebuildWeapon(_catalog.CurrentPistol, weaponController);
            ApplyAccessories(playEffect: false);

            if (playEffect)
            {
                vfxController?.PlayEquipEffect(weaponController != null ? weaponController.transform.position : showcasePosition);
                if (isWeaponSwap) audioController?.PlayWeaponSwap();
                else audioController?.PlayAccessoryAttach();
            }
        }

        private void ApplyAccessories(bool playEffect)
        {
            if (_assembler == null) return;

            _assembler.AttachAccessories(_catalog.CurrentOptic, _catalog.CurrentMuzzle, _catalog.CurrentTactical);

            var mods = _catalog.ComputeModifiers(_assembler.CurrentSocketProfile);
            CurrentModifiers = mods;
            weaponController?.SetAttachedFlashlight(_assembler.AttachedFlashlight);
            weaponController?.SetLoadoutModifiers(mods.recoilMultiplier, mods.swayMultiplier, mods.hasLaser, mods.hasFlashlight);

            if (playEffect)
            {
                vfxController?.PlayEquipEffect(weaponController != null ? weaponController.transform.position : showcasePosition);
                audioController?.PlayAccessoryAttach();
            }

            OnLoadoutChanged?.Invoke();
        }

        private Transform EnsureVisualRoot()
        {
            if (weaponController == null) return null;

            var existingVisual = weaponController.transform.Find("WeaponVisualRoot");
            if (existingVisual != null) return existingVisual;

            var vr = new GameObject("WeaponVisualRoot");
            vr.transform.SetParent(weaponController.transform, false);
            for (int i = weaponController.transform.childCount - 1; i >= 0; i--)
            {
                var child = weaponController.transform.GetChild(i);
                if (child == vr.transform || child.name == "FiringOrigin" || child.name == "WeaponLaserSight") continue;
                child.SetParent(vr.transform, true);
            }
            return vr.transform;
        }
    }
}
