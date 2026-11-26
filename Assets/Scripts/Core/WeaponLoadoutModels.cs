using System;
using UnityEngine;

namespace AMIShootingSimulation.Core
{
    [Serializable]
    public class PistolOption
    {
        public string id;
        public string displayName;
        public GameObject prefab;
        public float recoilMultiplier = 1f;
        public float swayMultiplier = 1f;
    }

    [Serializable]
    public class OpticOption
    {
        public string id;
        public string displayName;
        public GameObject prefab;
        public float recoilMultiplier = 1f;
        public float swayMultiplier = 1f;
    }

    [Serializable]
    public class MuzzleOption
    {
        public string id;
        public string displayName;
        public GameObject prefab;
        public float recoilMultiplier = 1f;
        public float swayMultiplier = 1f;
        public bool isSuppressed;
    }

    [Serializable]
    public class TacticalOption
    {
        public string id;
        public string displayName;
        public GameObject prefab;
        public float recoilMultiplier = 1f;
        public float swayMultiplier = 1f;
        public bool hasLaser;
        public bool hasFlashlight;
    }

    [Serializable]
    public struct WeaponSocketProfile
    {
        public Vector3 opticSocketLocal;
        public Vector3 muzzleSocketLocal;
        public Vector3 underbarrelSocketLocal;
        public bool supportsOptic;
        public bool supportsMuzzle;
        public bool supportsUnderbarrel;

        public static WeaponSocketProfile ForWeapon(string weaponName)
        {
            if (string.IsNullOrEmpty(weaponName)) weaponName = "";
            if (weaponName.IndexOf("Pistol_L", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new WeaponSocketProfile
                {
                    opticSocketLocal = new Vector3(0f, 0.075f, 0.015f),
                    muzzleSocketLocal = new Vector3(0f, 0.061f, 0.154f),
                    underbarrelSocketLocal = new Vector3(0f, 0.025f, 0.052f),
                    supportsOptic = true,
                    supportsMuzzle = true,
                    supportsUnderbarrel = true
                };
            }
            if (weaponName.IndexOf("Pistol_M", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new WeaponSocketProfile
                {
                    opticSocketLocal = new Vector3(0f, 0.062f, 0.025f),
                    muzzleSocketLocal = new Vector3(0f, 0.0335f, 0.169f),
                    underbarrelSocketLocal = Vector3.zero,
                    supportsOptic = true,
                    supportsMuzzle = true,
                    supportsUnderbarrel = false // Target pistol has no underbarrel Picatinny rail
                };
            }
            if (weaponName.IndexOf("Pistol_N", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new WeaponSocketProfile
                {
                    opticSocketLocal = new Vector3(0f, 0.059f, 0.015f),
                    muzzleSocketLocal = new Vector3(0f, 0.047f, 0.151f),
                    underbarrelSocketLocal = new Vector3(0f, 0.014f, 0.044f),
                    supportsOptic = true,
                    supportsMuzzle = true,
                    supportsUnderbarrel = true
                };
            }
            if (weaponName.IndexOf("Pistol_O", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new WeaponSocketProfile
                {
                    opticSocketLocal = new Vector3(0f, 0.052f, 0.015f),
                    muzzleSocketLocal = new Vector3(0f, 0.040f, 0.152f),
                    underbarrelSocketLocal = new Vector3(0f, 0.012f, 0.042f),
                    supportsOptic = true,
                    supportsMuzzle = true,
                    supportsUnderbarrel = true
                };
            }

            // Default: Pistol_K
            return new WeaponSocketProfile
            {
                opticSocketLocal = new Vector3(0f, 0.056f, 0.010f),
                muzzleSocketLocal = new Vector3(0f, 0.0405f, 0.161f),
                underbarrelSocketLocal = new Vector3(0f, 0.012f, 0.048f),
                supportsOptic = true,
                supportsMuzzle = true,
                supportsUnderbarrel = true
            };
        }
    }

    [Serializable]
    public struct LoadoutModifiers
    {
        public float recoilMultiplier;
        public float swayMultiplier;
        public bool isSuppressed;
        public bool hasLaser;
        public bool hasFlashlight;

        public static LoadoutModifiers Default => new LoadoutModifiers
        {
            recoilMultiplier = 1f,
            swayMultiplier = 1f,
            isSuppressed = false,
            hasLaser = false,
            hasFlashlight = false
        };

        public string ToSummaryText()
        {
            int recoilPct = Mathf.RoundToInt(recoilMultiplier * 100f);
            string soundTag = isSuppressed ? "Suppressed" : "Standard";

            if (hasLaser && hasFlashlight)
                return $"Recoil {recoilPct}% | {soundTag} | Laser + Light";
            if (hasLaser)
                return $"Recoil {recoilPct}% | {soundTag} | Laser";
            if (hasFlashlight)
                return $"Recoil {recoilPct}% | {soundTag} | Light";

            return $"Recoil {recoilPct}% | {soundTag}";
        }
    }
}
