using UnityEngine;

namespace AMIShootingSimulation.Core
{
    /// <summary>
    /// Plays real AudioClip assets from Assets/Audio for gunshots, suppressed shots,
    /// weapon/accessory swaps, and target impacts.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class ShootingAudioController : MonoBehaviour
    {
        [Range(0f, 1f)]
        [SerializeField] private float masterVolume = 0.75f;
        [SerializeField] private AudioSource sfxSource;

        [Header("Audio Clips (Assets/Audio)")]
        [SerializeField] private AudioClip gunshotClip;
        [SerializeField] private AudioClip suppressedGunshotClip;
        [SerializeField] private AudioClip targetHitClip;
        [SerializeField] private AudioClip bullseyeClip;
        [SerializeField] private AudioClip missThudClip;
        [SerializeField] private AudioClip weaponSwapClip;
        [SerializeField] private AudioClip accessoryAttachClip;
        [SerializeField] private AudioClip uiStartClip;

        private AudioSource _sfxSource;

        private void Awake()
        {
            _sfxSource = sfxSource != null ? sfxSource : GetComponent<AudioSource>();
            if (_sfxSource != null)
            {
                _sfxSource.playOnAwake = false;
                _sfxSource.spatialBlend = 0f;
            }
        }

        public void PlayGunshot()
        {
            if (_sfxSource == null || gunshotClip == null) return;
            _sfxSource.pitch = Random.Range(0.95f, 1.05f);
            _sfxSource.PlayOneShot(gunshotClip, masterVolume * 0.9f);
        }

        public void PlaySuppressedGunshot()
        {
            if (_sfxSource == null) return;
            AudioClip clip = suppressedGunshotClip != null ? suppressedGunshotClip : gunshotClip;
            if (clip == null) return;
            _sfxSource.pitch = suppressedGunshotClip != null ? Random.Range(0.96f, 1.04f) : Random.Range(1.30f, 1.42f);
            _sfxSource.PlayOneShot(clip, masterVolume * (suppressedGunshotClip != null ? 0.65f : 0.42f));
        }

        public void PlayImpact(bool isHit, int points)
        {
            if (_sfxSource == null) return;
            _sfxSource.pitch = 1f;
            if (!isHit && missThudClip != null)
            {
                _sfxSource.PlayOneShot(missThudClip, masterVolume * 0.55f);
            }
            else if (isHit && points >= 10 && bullseyeClip != null)
            {
                _sfxSource.PlayOneShot(bullseyeClip, masterVolume * 0.7f);
            }
            else if (isHit && targetHitClip != null)
            {
                _sfxSource.PlayOneShot(targetHitClip, masterVolume * 0.6f);
            }
        }

        public void PlayWeaponSwap()
        {
            if (_sfxSource == null || weaponSwapClip == null) return;
            _sfxSource.pitch = Random.Range(0.96f, 1.04f);
            _sfxSource.PlayOneShot(weaponSwapClip, masterVolume * 0.65f);
        }

        public void PlayAccessoryAttach()
        {
            if (_sfxSource == null || accessoryAttachClip == null) return;
            _sfxSource.pitch = Random.Range(1.04f, 1.12f);
            _sfxSource.PlayOneShot(accessoryAttachClip, masterVolume * 0.65f);
        }

        public void PlaySessionChime()
        {
            if (_sfxSource == null || uiStartClip == null) return;
            _sfxSource.pitch = 1f;
            _sfxSource.PlayOneShot(uiStartClip, masterVolume * 0.5f);
        }
    }
}
