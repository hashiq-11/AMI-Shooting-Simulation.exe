using System;
using UnityEngine;

namespace AMIShootingSimulation.Core
{
    /// <summary>
    /// Handles weapon prefab instantiation, socket resolution, bounds-based attachment mounting,
    /// firing-origin alignment, and cached URP material fallback conversion.
    /// </summary>
    public sealed class WeaponAttachmentAssembler
    {
        private readonly Transform _visualRoot;
        private readonly Transform _weaponRoot;

        private GameObject _currentWeaponGo;
        private GameObject _currentOpticGo;
        private GameObject _currentMuzzleGo;
        private GameObject _currentTacticalGo;
        private Transform _muzzleAnchor;
        private Transform _opticSocket;
        private Transform _muzzleSocket;
        private Transform _underbarrelSocket;

        public Light AttachedFlashlight { get; private set; }
        public WeaponSocketProfile CurrentSocketProfile { get; private set; }
        public Vector3 OpticSlotWorldPos => _opticSocket != null ? _opticSocket.position : _weaponRoot.position;
        public Vector3 MuzzleSlotWorldPos => _muzzleSocket != null ? _muzzleSocket.position : _weaponRoot.position;
        public Vector3 TacticalSlotWorldPos => _underbarrelSocket != null ? _underbarrelSocket.position : _weaponRoot.position;

        public WeaponAttachmentAssembler(Transform weaponRoot, Transform visualRoot)
        {
            _weaponRoot = weaponRoot;
            _visualRoot = visualRoot;
        }

        public void RebuildWeapon(PistolOption pistol, WeaponController weaponController)
        {
            if (_visualRoot == null) return;

            for (int i = _visualRoot.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.Destroy(_visualRoot.GetChild(i).gameObject);
            }

            _currentWeaponGo = null;
            _currentOpticGo = null;
            _currentMuzzleGo = null;
            _currentTacticalGo = null;

            if (pistol != null && pistol.prefab != null)
            {
                _currentWeaponGo = UnityEngine.Object.Instantiate(pistol.prefab, _visualRoot, false);
                _currentWeaponGo.name = pistol.displayName.Replace(" ", "_");
                _currentWeaponGo.transform.localPosition = Vector3.zero;
                _currentWeaponGo.transform.localRotation = Quaternion.identity;
            }

            ResolveWeaponSockets(pistol);
            EnsureFiringOrigin();

            if (_muzzleAnchor != null && _muzzleSocket != null)
            {
                _muzzleAnchor.localPosition = _muzzleSocket.localPosition;
            }

            var authored = _currentWeaponGo != null ? _currentWeaponGo.GetComponent<WeaponSockets>() : null;
            Transform slide = authored != null && authored.slideTransform != null
                ? authored.slideTransform
                : FindChildContaining(_currentWeaponGo, "BarrelGuard");
            Transform trigger = authored != null && authored.triggerTransform != null
                ? authored.triggerTransform
                : FindChildContaining(_currentWeaponGo, "Trigger");
            weaponController?.SetWeaponParts(slide, trigger);
        }

        public void AttachAccessories(OpticOption optic, MuzzleOption muzzle, TacticalOption tactical)
        {
            if (_currentOpticGo != null) UnityEngine.Object.Destroy(_currentOpticGo);
            if (_currentMuzzleGo != null) UnityEngine.Object.Destroy(_currentMuzzleGo);
            if (_currentTacticalGo != null) UnityEngine.Object.Destroy(_currentTacticalGo);
            _currentOpticGo = null;
            _currentMuzzleGo = null;
            _currentTacticalGo = null;

            if (CurrentSocketProfile.supportsOptic && optic != null && optic.prefab != null && _opticSocket != null)
            {
                _currentOpticGo = UnityEngine.Object.Instantiate(optic.prefab, _opticSocket, false);
                _currentOpticGo.transform.localPosition = Vector3.zero;
                _currentOpticGo.transform.localRotation = Quaternion.identity;
            }

            float muzzleExtendZ = 0f;
            if (CurrentSocketProfile.supportsMuzzle && muzzle != null && muzzle.prefab != null && _muzzleSocket != null)
            {
                _currentMuzzleGo = UnityEngine.Object.Instantiate(muzzle.prefab, _muzzleSocket, false);
                _currentMuzzleGo.transform.localPosition = Vector3.zero;
                _currentMuzzleGo.transform.localRotation = Quaternion.identity;
                Bounds mb = GetHierarchyMeshBounds(_currentMuzzleGo);
                muzzleExtendZ = Mathf.Max(0f, mb.max.z);
            }

            if (_muzzleAnchor != null)
            {
                _muzzleAnchor.localPosition = CurrentSocketProfile.muzzleSocketLocal + new Vector3(0f, 0f, muzzleExtendZ);
            }

            AttachedFlashlight = null;
            if (CurrentSocketProfile.supportsUnderbarrel && tactical != null && tactical.prefab != null && _underbarrelSocket != null)
            {
                _currentTacticalGo = UnityEngine.Object.Instantiate(tactical.prefab, _underbarrelSocket, false);
                _currentTacticalGo.transform.localPosition = Vector3.zero;
                _currentTacticalGo.transform.localRotation = Quaternion.identity;
                AttachedFlashlight = _currentTacticalGo.GetComponentInChildren<Light>(true);
            }
        }

        private void EnsureFiringOrigin()
        {
            if (_muzzleAnchor != null || _weaponRoot == null) return;
            var existingMuzzle = _weaponRoot.Find("FiringOrigin");
            if (existingMuzzle != null)
            {
                _muzzleAnchor = existingMuzzle;
                return;
            }

            var m = new GameObject("FiringOrigin");
            m.transform.SetParent(_weaponRoot, false);
            _muzzleAnchor = m.transform;
        }

        private void ResolveWeaponSockets(PistolOption pistol)
        {
            var authored = _currentWeaponGo != null ? _currentWeaponGo.GetComponent<WeaponSockets>() : null;
            if (authored != null)
            {
                _opticSocket = authored.opticSocket != null ? authored.opticSocket : _currentWeaponGo.transform.Find("Socket_Optic");
                _muzzleSocket = authored.muzzleSocket != null ? authored.muzzleSocket : _currentWeaponGo.transform.Find("Socket_Muzzle");
                _underbarrelSocket = authored.underbarrelSocket != null ? authored.underbarrelSocket : _currentWeaponGo.transform.Find("Socket_Underbarrel");
                CurrentSocketProfile = new WeaponSocketProfile
                {
                    supportsOptic = _opticSocket != null,
                    supportsMuzzle = _muzzleSocket != null,
                    supportsUnderbarrel = _underbarrelSocket != null,
                    opticSocketLocal = _opticSocket != null ? _opticSocket.localPosition : Vector3.zero,
                    muzzleSocketLocal = _muzzleSocket != null ? _muzzleSocket.localPosition : Vector3.zero,
                    underbarrelSocketLocal = _underbarrelSocket != null ? _underbarrelSocket.localPosition : Vector3.zero
                };
                return;
            }

            string weaponName = pistol != null ? pistol.displayName.Replace(" ", "_") : "Pistol_K";
            CurrentSocketProfile = WeaponSocketProfile.ForWeapon(weaponName);

            Transform parent = _currentWeaponGo != null ? _currentWeaponGo.transform : _visualRoot;
            _opticSocket = CurrentSocketProfile.supportsOptic ? CreateSocket(parent, "Socket_Optic", CurrentSocketProfile.opticSocketLocal) : null;
            _muzzleSocket = CurrentSocketProfile.supportsMuzzle ? CreateSocket(parent, "Socket_Muzzle", CurrentSocketProfile.muzzleSocketLocal) : null;
            _underbarrelSocket = CurrentSocketProfile.supportsUnderbarrel ? CreateSocket(parent, "Socket_Underbarrel", CurrentSocketProfile.underbarrelSocketLocal) : null;
        }

        private static Transform CreateSocket(Transform parent, string socketName, Vector3 localPos)
        {
            var go = new GameObject(socketName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            return go.transform;
        }

        private static Bounds GetHierarchyMeshBounds(GameObject go)
        {
            Bounds total = new Bounds(Vector3.zero, Vector3.zero);
            bool hasAny = false;
            if (go == null) return total;

            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                Vector3 c = (mf.transform == go.transform ? Vector3.zero : mf.transform.localPosition)
                            + Vector3.Scale(mb.center, mf.transform.localScale);
                Vector3 s = Vector3.Scale(mb.size, mf.transform.localScale);
                Bounds partB = new Bounds(c, s);
                if (!hasAny) { total = partB; hasAny = true; }
                else total.Encapsulate(partB);
            }
            return total;
        }

        private static Transform FindChildContaining(GameObject root, string token)
        {
            if (root == null) return null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0) return t;
            }
            return null;
        }
    }
}
