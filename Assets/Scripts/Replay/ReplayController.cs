using System;
using System.Collections;
using System.Collections.Generic;
using AMIShootingSimulation.Core;
using UnityEngine;

namespace AMIShootingSimulation.Replay
{
    /// <summary>
    /// Replays a completed SessionRecord locally without mutating the stored session data.
    /// Reproduces shots in original order with recorded trajectories, impact markers, and timing.
    /// </summary>
    public class ReplayController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private TargetController targetController;
        [SerializeField] private ShootingVfxController vfxController;
        [SerializeField] private ShootingAudioController audioController;
        [SerializeField] private LineRenderer trailPrefab;

        [Header("Replay Visual Settings")]
        [SerializeField] private float projectileTravelDuration = 0.16f;
        [SerializeField] private float trailWidth = 0.022f;
        [SerializeField] private bool keepPreviousReplayTrailsVisible = true;

        public bool IsReplaying { get; private set; }
        public bool IsReplayPaused { get; private set; }
        public float PlaybackSpeed { get; private set; } = 1f;
        public float ReplayClockSeconds { get; private set; }
        public int CurrentShotIndex { get; private set; } = -1;
        public int TotalReplayShots => _session != null ? _session.shots.Count : 0;

        public event Action<ShotRecord, int, int> OnReplayShotStarted;
        public event Action<ShotRecord, int, int> OnReplayShotImpacted;
        public event Action OnReplayStateChanged;
        public event Action OnReplayCompleted;

        private SessionRecord _session;
        private Coroutine _replayCoroutine;
        private readonly List<LineRenderer> _replayTrails = new List<LineRenderer>();
        private GameObject _activeProjectile;

        public void SetPlaybackSpeed(float speed)
        {
            PlaybackSpeed = Mathf.Clamp(speed, 0.25f, 4f);
            OnReplayStateChanged?.Invoke();
        }

        public void StartReplay(SessionRecord session)
        {
            if (session == null || session.shots == null || session.shots.Count == 0)
            {
                return;
            }

            StopReplay(restoreSessionMarkers: false);

            _session = session;
            IsReplaying = true;
            IsReplayPaused = false;
            ReplayClockSeconds = 0f;
            CurrentShotIndex = -1;

            if (targetController != null)
            {
                targetController.ClearMarkers();
            }

            _replayCoroutine = StartCoroutine(RunReplayRoutine());
            OnReplayStateChanged?.Invoke();
        }

        public void TogglePauseReplay()
        {
            if (!IsReplaying) return;
            IsReplayPaused = !IsReplayPaused;
            OnReplayStateChanged?.Invoke();
        }

        public void StopReplay(bool restoreSessionMarkers = true)
        {
            if (_replayCoroutine != null)
            {
                StopCoroutine(_replayCoroutine);
                _replayCoroutine = null;
            }

            ClearReplayVisuals();
            IsReplaying = false;
            IsReplayPaused = false;
            CurrentShotIndex = -1;

            if (restoreSessionMarkers && _session != null && targetController != null)
            {
                RestoreAllSessionMarkers(_session);
            }

            OnReplayStateChanged?.Invoke();
        }

        public void StepNextShot(SessionRecord session)
        {
            if (session == null || session.shots == null || session.shots.Count == 0) return;

            if (_replayCoroutine != null)
            {
                StopCoroutine(_replayCoroutine);
                _replayCoroutine = null;
            }

            if (!IsReplaying || _session != session)
            {
                ClearReplayVisuals();
                if (targetController != null) targetController.ClearMarkers();
                _session = session;
                IsReplaying = true;
                CurrentShotIndex = -1;
            }

            IsReplayPaused = true;
            int nextIndex = Mathf.Clamp(CurrentShotIndex + 1, 0, _session.shots.Count - 1);
            if (nextIndex > CurrentShotIndex)
            {
                CurrentShotIndex = nextIndex;
                var shot = _session.shots[CurrentShotIndex];
                ReplayClockSeconds = shot.elapsedSeconds;
                RenderShotImmediate(shot, CurrentShotIndex + 1, _session.shots.Count);
            }

            OnReplayStateChanged?.Invoke();
        }

        public void StepPreviousShot(SessionRecord session)
        {
            if (session == null || session.shots == null || session.shots.Count == 0) return;

            if (_replayCoroutine != null)
            {
                StopCoroutine(_replayCoroutine);
                _replayCoroutine = null;
            }

            _session = session;
            IsReplaying = true;
            IsReplayPaused = true;

            int targetIndex = Mathf.Max(0, CurrentShotIndex - 1);
            ClearReplayVisuals();
            if (targetController != null) targetController.ClearMarkers();

            for (int i = 0; i <= targetIndex; i++)
            {
                CurrentShotIndex = i;
                var shot = _session.shots[i];
                ReplayClockSeconds = shot.elapsedSeconds;
                RenderShotImmediate(shot, i + 1, _session.shots.Count);
            }

            OnReplayStateChanged?.Invoke();
        }

        public void RestoreAllSessionMarkers(SessionRecord session)
        {
            if (targetController == null || session == null) return;
            targetController.ClearMarkers();

            for (int i = 0; i < session.shots.Count; i++)
            {
                var shot = session.shots[i];
                if (shot.hasTargetPlaneImpact)
                {
                    targetController.SpawnImpactMarker(shot.impactWorldPosition, shot.shotOrder, shot.isHit);
                }
            }
        }

        private IEnumerator RunReplayRoutine()
        {
            int total = _session.shots.Count;

            for (int i = 0; i < total; i++)
            {
                var shot = _session.shots[i];

                // Wait until replay clock reaches the recorded shot elapsed time
                while (ReplayClockSeconds < shot.elapsedSeconds)
                {
                    if (!IsReplayPaused)
                    {
                        ReplayClockSeconds += Time.deltaTime * PlaybackSpeed;
                    }
                    yield return null;
                }

                CurrentShotIndex = i;
                OnReplayShotStarted?.Invoke(shot, i + 1, total);
                OnReplayStateChanged?.Invoke();

                yield return StartCoroutine(AnimateShotTrajectory(shot));

                if (shot.hasTargetPlaneImpact && targetController != null)
                {
                    targetController.SpawnImpactMarker(shot.impactWorldPosition, shot.shotOrder, shot.isHit, isReplayHighlight: true);
                }

                vfxController?.PlayImpactEffect(shot.impactWorldPosition, Vector3.back, shot.isHit, shot.points);
                audioController?.PlayImpact(shot.isHit, shot.points);

                OnReplayShotImpacted?.Invoke(shot, i + 1, total);
                OnReplayStateChanged?.Invoke();
            }

            IsReplaying = false;
            IsReplayPaused = false;
            _replayCoroutine = null;
            OnReplayStateChanged?.Invoke();
            OnReplayCompleted?.Invoke();
        }

        private IEnumerator AnimateShotTrajectory(ShotRecord shot)
        {
            if (!keepPreviousReplayTrailsVisible)
            {
                ClearTrailsOnly();
            }

            GetTrajectoryEndpoints(shot, out Vector3 start, out Vector3 end);
            LineRenderer lr = CreateTrail(start, start, shot.isHit, shot.shotOrder);

            if (_activeProjectile == null)
            {
                _activeProjectile = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _activeProjectile.name = "ReplayProjectile";
                _activeProjectile.transform.localScale = Vector3.one * 0.055f;
                var col = _activeProjectile.GetComponent<Collider>();
                if (col != null) Destroy(col);
                var rend = _activeProjectile.GetComponent<Renderer>();
                if (rend != null) rend.material.color = Color.yellow;
            }
            _activeProjectile.SetActive(true);
            _activeProjectile.transform.position = start;

            float duration = Mathf.Max(0.05f, projectileTravelDuration / PlaybackSpeed);
            float t = 0f;
            while (t < duration)
            {
                if (!IsReplayPaused)
                {
                    t += Time.deltaTime;
                    float progress = Mathf.Clamp01(t / duration);
                    Vector3 pos = Vector3.Lerp(start, end, progress);
                    _activeProjectile.transform.position = pos;
                    if (lr != null) lr.SetPosition(1, pos);
                }
                yield return null;
            }

            _activeProjectile.transform.position = end;
            if (lr != null) lr.SetPosition(1, end);
            _activeProjectile.SetActive(false);
        }

        private void RenderShotImmediate(ShotRecord shot, int indexOneBased, int total)
        {
            OnReplayShotStarted?.Invoke(shot, indexOneBased, total);

            GetTrajectoryEndpoints(shot, out Vector3 start, out Vector3 end);
            CreateTrail(start, end, shot.isHit, shot.shotOrder);

            if (shot.hasTargetPlaneImpact && targetController != null)
            {
                targetController.SpawnImpactMarker(shot.impactWorldPosition, shot.shotOrder, shot.isHit, isReplayHighlight: true);
            }

            OnReplayShotImpacted?.Invoke(shot, indexOneBased, total);
        }

        private static void GetTrajectoryEndpoints(ShotRecord shot, out Vector3 start, out Vector3 end)
        {
            bool hasPoints = shot.trajectoryPoints != null && shot.trajectoryPoints.Count > 0;
            start = hasPoints ? shot.trajectoryPoints[0] : shot.firingOrigin;
            end = hasPoints ? shot.trajectoryPoints[shot.trajectoryPoints.Count - 1] : shot.impactWorldPosition;
        }

        private LineRenderer CreateTrail(Vector3 start, Vector3 end, bool isHit, int shotOrder)
        {
            if (trailPrefab == null) return null;

            LineRenderer lr = Instantiate(trailPrefab);
            lr.name = $"ReplayTrail_Shot{shotOrder}";
            lr.useWorldSpace = true;
            lr.startWidth = trailWidth;
            lr.endWidth = trailWidth * 0.45f;
            Color c = isHit ? new Color(0.15f, 0.95f, 0.55f, 0.9f) : new Color(0.95f, 0.35f, 0.35f, 0.8f);
            lr.startColor = c;
            lr.endColor = c;
            lr.positionCount = 2;
            lr.SetPosition(0, start);
            lr.SetPosition(1, end);
            _replayTrails.Add(lr);
            return lr;
        }

        private void ClearTrailsOnly()
        {
            for (int i = 0; i < _replayTrails.Count; i++)
            {
                if (_replayTrails[i] != null)
                {
                    _replayTrails[i].gameObject.SetActive(false);
                    Destroy(_replayTrails[i].gameObject);
                }
            }
            _replayTrails.Clear();
        }

        private void ClearReplayVisuals()
        {
            ClearTrailsOnly();
            if (_activeProjectile != null)
            {
                Destroy(_activeProjectile);
                _activeProjectile = null;
            }
        }
    }
}
