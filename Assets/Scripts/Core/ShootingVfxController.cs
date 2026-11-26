using System.Collections;
using UnityEngine;

namespace AMIShootingSimulation.Core
{
    /// <summary>
    /// Plays Inspector-editable Unity ParticleSystem VFX prefabs for muzzle flash,
    /// shell ejection, and target/environment impacts.
    /// </summary>
    public class ShootingVfxController : MonoBehaviour
    {
        [Header("VFX Prefabs (Assets/Prefabs/VFX)")]
        [SerializeField] private ParticleSystem muzzleFlashPrefab;
        [SerializeField] private ParticleSystem shellEjectPrefab;
        [SerializeField] private ParticleSystem targetHitPrefab;
        [SerializeField] private ParticleSystem bullseyeHitPrefab;
        [SerializeField] private ParticleSystem missDustPrefab;
        [SerializeField] private ParticleSystem equipFlashPrefab;

        [Header("Muzzle Light")]
        [SerializeField] private Light muzzleLight;
        [SerializeField] private Color muzzleLightColor = new Color(1f, 0.78f, 0.25f, 1f);
        [SerializeField] private float muzzleLightIntensity = 4.5f;
        [SerializeField] private float muzzleLightDuration = 0.05f;

        private Light _muzzleLight;

        private void Awake()
        {
            _muzzleLight = muzzleLight != null ? muzzleLight : GetComponentInChildren<Light>(true);
            if (_muzzleLight != null)
            {
                _muzzleLight.type = LightType.Point;
                _muzzleLight.color = muzzleLightColor;
                _muzzleLight.intensity = muzzleLightIntensity;
                _muzzleLight.range = 4.5f;
                _muzzleLight.enabled = false;
            }
        }

        public void PlayMuzzleFlash(Vector3 origin, Vector3 forward, Vector3 right, bool isSuppressed = false)
        {
            Vector3 fwd = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
            Quaternion lookFwd = Quaternion.LookRotation(fwd);

            if (muzzleFlashPrefab != null)
            {
                float sizeScale = isSuppressed ? 0.38f : 1f;
                float speedScale = isSuppressed ? 0.45f : 1f;
                SpawnPrefab(muzzleFlashPrefab, origin + fwd * 0.02f, lookFwd * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)), sizeScale, speedScale);
            }

            if (shellEjectPrefab != null)
            {
                Vector3 ejectDir = (right * 0.85f + Vector3.up * 0.6f - fwd * 0.18f).normalized;
                SpawnPrefab(shellEjectPrefab, origin - fwd * 0.12f + right * 0.022f, Quaternion.LookRotation(ejectDir));
            }

            if (_muzzleLight != null)
            {
                _muzzleLight.transform.position = origin;
                _muzzleLight.intensity = isSuppressed ? muzzleLightIntensity * 0.25f : muzzleLightIntensity;
                _muzzleLight.range = isSuppressed ? 1.8f : 4.5f;
                StopAllCoroutines();
                StartCoroutine(FlashLightRoutine());
            }
        }

        public void PlayEquipEffect(Vector3 worldPos)
        {
            if (equipFlashPrefab != null)
            {
                SpawnPrefab(equipFlashPrefab, worldPos, Quaternion.identity);
            }
        }

        public void PlayImpactEffect(Vector3 hitPoint, Vector3 surfaceNormal, bool isHit, int points = 0)
        {
            Vector3 dir = surfaceNormal.sqrMagnitude > 0.001f ? surfaceNormal.normalized : Vector3.back;
            Quaternion rot = Quaternion.LookRotation(dir);

            ParticleSystem prefab = !isHit
                ? missDustPrefab
                : (points >= 10 && bullseyeHitPrefab != null ? bullseyeHitPrefab : targetHitPrefab);

            if (prefab != null)
            {
                SpawnPrefab(prefab, hitPoint + dir * 0.02f, rot);
            }
        }

        private static void SpawnPrefab(ParticleSystem prefab, Vector3 position, Quaternion rotation, float sizeScale = 1f, float speedScale = 1f)
        {
            var instance = Instantiate(prefab, position, rotation);
            if (!Mathf.Approximately(sizeScale, 1f) || !Mathf.Approximately(speedScale, 1f))
            {
                var systems = instance.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < systems.Length; i++)
                {
                    var main = systems[i].main;
                    main.startSizeMultiplier *= sizeScale;
                    main.startSpeedMultiplier *= speedScale;
                }
            }
            instance.Play(true);
            float maxDuration = instance.main.duration + instance.main.startLifetime.constantMax + 0.5f;
            Destroy(instance.gameObject, Mathf.Max(1.0f, maxDuration));
        }

        private IEnumerator FlashLightRoutine()
        {
            _muzzleLight.enabled = true;
            yield return new WaitForSeconds(muzzleLightDuration);
            _muzzleLight.enabled = false;
        }
    }
}
