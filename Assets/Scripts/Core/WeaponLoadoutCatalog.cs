using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace AMIShootingSimulation.Core
{
    /// <summary>
    /// Pure C# catalog holding pistol, optic, muzzle, and tactical options,
    /// cycling indices, modifier calculation, and formatted loadout summaries.
    /// </summary>
    public sealed class WeaponLoadoutCatalog
    {
        private readonly List<PistolOption> _pistols = new List<PistolOption>();
        private readonly List<OpticOption> _optics = new List<OpticOption>();
        private readonly List<MuzzleOption> _muzzles = new List<MuzzleOption>();
        private readonly List<TacticalOption> _tacticals = new List<TacticalOption>();
        private readonly StringBuilder _summaryBuilder = new StringBuilder(64);

        public int PistolIndex { get; private set; }
        public int OpticIndex { get; private set; }
        public int MuzzleIndex { get; private set; }
        public int TacticalIndex { get; private set; }

        public PistolOption CurrentPistol => _pistols.Count > 0 ? _pistols[PistolIndex] : null;
        public OpticOption CurrentOptic => _optics.Count > 0 ? _optics[OpticIndex] : null;
        public MuzzleOption CurrentMuzzle => _muzzles.Count > 0 ? _muzzles[MuzzleIndex] : null;
        public TacticalOption CurrentTactical => _tacticals.Count > 0 ? _tacticals[TacticalIndex] : null;

        public void Build(GameObject[] pistolPrefabs, GameObject[] opticPrefabs, GameObject[] muzzlePrefabs, GameObject[] tacticalPrefabs)
        {
            _pistols.Clear();
            float[] recoils = { 1.0f, 0.96f, 0.92f, 1.05f, 0.90f };
            if (pistolPrefabs != null)
            {
                for (int i = 0; i < pistolPrefabs.Length; i++)
                {
                    if (pistolPrefabs[i] == null) continue;
                    _pistols.Add(new PistolOption
                    {
                        displayName = pistolPrefabs[i].name.Replace("_", " "),
                        prefab = pistolPrefabs[i],
                        recoilMultiplier = i < recoils.Length ? recoils[i] : 1.0f
                    });
                }
            }

            _optics.Clear();
            _optics.Add(new OpticOption { displayName = "Iron Sights", swayMultiplier = 1.0f });
            if (opticPrefabs != null)
            {
                foreach (var p in opticPrefabs)
                {
                    if (p == null) continue;
                    _optics.Add(new OpticOption
                    {
                        displayName = p.name.Replace("Optic_Pistol_", "Optic ").Replace("_", " "),
                        prefab = p,
                        swayMultiplier = 0.65f
                    });
                }
            }

            _muzzles.Clear();
            _muzzles.Add(new MuzzleOption { displayName = "Standard", recoilMultiplier = 1.0f, isSuppressed = false });
            if (muzzlePrefabs != null)
            {
                foreach (var p in muzzlePrefabs)
                {
                    if (p == null) continue;
                    bool supp = p.name.IndexOf("Suppressor", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool brake = p.name.IndexOf("Brake", StringComparison.OrdinalIgnoreCase) >= 0;
                    _muzzles.Add(new MuzzleOption
                    {
                        displayName = p.name.Replace("Muzzle_Pistol_", "").Replace("_", " "),
                        prefab = p,
                        isSuppressed = supp,
                        recoilMultiplier = brake ? 0.72f : (supp ? 0.80f : 0.88f)
                    });
                }
            }

            _tacticals.Clear();
            _tacticals.Add(new TacticalOption { displayName = "None" });
            if (tacticalPrefabs != null)
            {
                foreach (var p in tacticalPrefabs)
                {
                    if (p == null) continue;
                    if (p.name.IndexOf("Rail", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    bool isLaser = p.name.IndexOf("Laser", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool isLight = p.name.IndexOf("Light", StringComparison.OrdinalIgnoreCase) >= 0;
                    _tacticals.Add(new TacticalOption
                    {
                        displayName = p.name.Replace("_Pistol_", " ").Replace("_", " "),
                        prefab = p,
                        hasLaser = isLaser,
                        hasFlashlight = isLight
                    });
                }
            }

            PistolIndex = Mathf.Clamp(PistolIndex, 0, Mathf.Max(0, _pistols.Count - 1));
            OpticIndex = Mathf.Clamp(OpticIndex, 0, Mathf.Max(0, _optics.Count - 1));
            MuzzleIndex = Mathf.Clamp(MuzzleIndex, 0, Mathf.Max(0, _muzzles.Count - 1));
            TacticalIndex = Mathf.Clamp(TacticalIndex, 0, Mathf.Max(0, _tacticals.Count - 1));
        }

        public bool CyclePistol(int delta)
        {
            if (_pistols.Count == 0) return false;
            PistolIndex = (PistolIndex + delta + _pistols.Count) % _pistols.Count;
            return true;
        }

        public bool CycleOptic(int delta)
        {
            if (_optics.Count == 0) return false;
            OpticIndex = (OpticIndex + delta + _optics.Count) % _optics.Count;
            return true;
        }

        public bool CycleMuzzle(int delta)
        {
            if (_muzzles.Count == 0) return false;
            MuzzleIndex = (MuzzleIndex + delta + _muzzles.Count) % _muzzles.Count;
            return true;
        }

        public bool CycleTactical(int delta)
        {
            if (_tacticals.Count == 0) return false;
            TacticalIndex = (TacticalIndex + delta + _tacticals.Count) % _tacticals.Count;
            return true;
        }

        public void ResetToDefaults()
        {
            PistolIndex = 0;
            OpticIndex = 0;
            MuzzleIndex = 0;
            TacticalIndex = 0;
        }

        public LoadoutModifiers ComputeModifiers(WeaponSocketProfile profile)
        {
            var pistol = CurrentPistol;
            var optic = CurrentOptic;
            var muzzle = CurrentMuzzle;
            var tactical = CurrentTactical;

            return new LoadoutModifiers
            {
                recoilMultiplier = (pistol != null ? pistol.recoilMultiplier : 1f)
                                   * (profile.supportsMuzzle && muzzle != null && muzzle.prefab != null ? muzzle.recoilMultiplier : 1f),
                swayMultiplier = profile.supportsOptic && optic != null && optic.prefab != null ? optic.swayMultiplier : 1f,
                isSuppressed = profile.supportsMuzzle && muzzle != null && muzzle.isSuppressed,
                hasLaser = profile.supportsUnderbarrel && tactical != null && tactical.hasLaser,
                hasFlashlight = profile.supportsUnderbarrel && tactical != null && tactical.hasFlashlight
            };
        }

        public string FormatSummary(LoadoutModifiers mods)
        {
            _summaryBuilder.Clear();
            _summaryBuilder.Append("Recoil ").Append(Mathf.RoundToInt(mods.recoilMultiplier * 100f)).Append('%');
            _summaryBuilder.Append(" | ").Append(mods.isSuppressed ? "Suppressed" : "Standard");
            if (mods.hasLaser) _summaryBuilder.Append(" | Laser");
            if (mods.hasFlashlight) _summaryBuilder.Append(" | Light");
            return _summaryBuilder.ToString();
        }
    }
}
