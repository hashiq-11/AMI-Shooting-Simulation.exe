using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AMIShootingSimulation.Analysis;
using AMIShootingSimulation.Persistence;
using UnityEngine;

namespace AMIShootingSimulation.Core
{
    /// <summary>
    /// Controls the shooting session lifecycle (Ready -> Active <-> Paused -> Ended),
    /// enforces the 60-second timer and 10-shot limit, and coordinates local analysis and MySQL persistence.
    /// </summary>
    public class SessionManager : MonoBehaviour
    {
        [Header("Session Configuration")]
        [SerializeField] private string placeholderShooterName = "Shooter_01";
        [SerializeField] private string scenarioName = "Standard 10-Shot Range";
        [SerializeField] private string targetName = "5-Zone Circle Target (0.75m)";
        [SerializeField] private float timeLimitSeconds = 60f;
        [SerializeField] private int maxShots = 10;

        [Header("Scene References")]
        [SerializeField] private TargetController targetController;
        [SerializeField] private ShooterController shooterController;
        [SerializeField] private Replay.ReplayController replayController;

        public SessionState CurrentState { get; private set; } = SessionState.Ready;
        public SessionRecord CurrentSession { get; private set; }
        public SessionAnalysisSummary LatestAnalysis { get; private set; }
        public float ElapsedSeconds { get; private set; }
        public float RemainingSeconds => Mathf.Max(0f, timeLimitSeconds - ElapsedSeconds);
        public int MaxShots => maxShots;
        public float TimeLimitSeconds => timeLimitSeconds;
        public string ShooterName
        {
            get => placeholderShooterName;
            set => placeholderShooterName = string.IsNullOrWhiteSpace(value) ? "Shooter_01" : value.Trim();
        }

        public bool IsSavingToDatabase { get; private set; }
        public bool? LastDatabaseSaveSucceeded { get; private set; }
        public string LastDatabaseStatusMessage { get; private set; } = "Not saved yet.";

        public event Action<SessionState> OnSessionStateChanged;
        public event Action<ShotRecord> OnShotRecorded;
        public event Action OnSessionUpdated;
        public event Action<SessionRecord, SessionAnalysisSummary> OnSessionEnded;
        public event Action<bool, string> OnDatabaseSaveStatusChanged;

        private MySqlSessionRepository _repository;

        private void Awake()
        {
            _repository = new MySqlSessionRepository();
            InitializeBlankSession();
        }

        private void Update()
        {
            if (CurrentState != SessionState.Active)
            {
                return;
            }

            ElapsedSeconds += Time.deltaTime;
            if (ElapsedSeconds >= timeLimitSeconds)
            {
                ElapsedSeconds = timeLimitSeconds;
                EndSession(SessionEndReason.TimeExpired);
                return;
            }

            OnSessionUpdated?.Invoke();
        }

        private void InitializeBlankSession()
        {
            ElapsedSeconds = 0f;
            LastDatabaseSaveSucceeded = null;
            LastDatabaseStatusMessage = "Ready to start.";
            CurrentSession = new SessionRecord
            {
                sessionId = Guid.NewGuid().ToString("N").Substring(0, 12).ToUpperInvariant(),
                shooterName = placeholderShooterName,
                scenarioName = scenarioName,
                targetName = targetName,
                timeLimitSeconds = timeLimitSeconds,
                maxShots = maxShots,
                endReason = SessionEndReason.None,
                shots = new List<ShotRecord>()
            };
            LatestAnalysis = ShotAnalyzer.Analyze(CurrentSession);
        }

        public bool CanFire()
        {
            return CurrentState == SessionState.Active
                   && CurrentSession != null
                   && CurrentSession.shotCount < maxShots
                   && RemainingSeconds > 0f;
        }

        public void StartSession()
        {
            if (replayController != null)
            {
                replayController.StopReplay(restoreSessionMarkers: false);
            }

            if (targetController != null) targetController.ClearMarkers();
            if (shooterController != null) shooterController.ClearLiveTracers();

            InitializeBlankSession();
            CurrentSession.startedAtUtc = DateTime.UtcNow.ToString("o");
            CurrentState = SessionState.Active;

            OnSessionStateChanged?.Invoke(CurrentState);
            OnSessionUpdated?.Invoke();
            OnDatabaseSaveStatusChanged?.Invoke(false, "Session in progress (will save on end).");
        }

        public void PauseSession()
        {
            if (CurrentState != SessionState.Active) return;

            CurrentState = SessionState.Paused;
            OnSessionStateChanged?.Invoke(CurrentState);
            OnSessionUpdated?.Invoke();
        }

        public void ResumeSession()
        {
            if (CurrentState != SessionState.Paused) return;

            CurrentState = SessionState.Active;
            OnSessionStateChanged?.Invoke(CurrentState);
            OnSessionUpdated?.Invoke();
        }

        /// <summary>
        /// Discards current progress and starts a fresh active session.
        /// Should be called after the UI confirmation step.
        /// </summary>
        public void RestartSessionConfirmed()
        {
            StartSession();
        }

        public void EndSession(SessionEndReason reason = SessionEndReason.UserEnded)
        {
            if (CurrentState == SessionState.Ready || CurrentState == SessionState.Ended)
            {
                return;
            }

            CurrentState = SessionState.Ended;
            CurrentSession.endedAtUtc = DateTime.UtcNow.ToString("o");
            CurrentSession.durationSeconds = ElapsedSeconds;
            CurrentSession.endReason = reason;
            LatestAnalysis = ShotAnalyzer.Analyze(CurrentSession);

            OnSessionStateChanged?.Invoke(CurrentState);
            OnSessionUpdated?.Invoke();
            OnSessionEnded?.Invoke(CurrentSession, LatestAnalysis);

            _ = SaveCurrentSessionToMySqlAsync();
        }

        public ShotRecord RecordShot(
            Vector2 mouseScreenPos,
            Vector3 firingOrigin,
            Vector3 impactWorldPos,
            List<Vector3> trajectoryPoints,
            bool hasTargetPlaneImpact,
            Vector2 targetLocalXY,
            float radialDistance,
            bool isHit,
            string zoneName,
            int points)
        {
            if (!CanFire())
            {
                return null;
            }

            int order = CurrentSession.shotCount + 1;
            var shot = new ShotRecord
            {
                shotId = $"{CurrentSession.sessionId}_S{order:D2}",
                sessionId = CurrentSession.sessionId,
                shotOrder = order,
                timestampUtc = DateTime.UtcNow.ToString("o"),
                elapsedSeconds = ElapsedSeconds,
                mouseScreenPosition = mouseScreenPos,
                firingOrigin = firingOrigin,
                impactWorldPosition = impactWorldPos,
                trajectoryPoints = trajectoryPoints != null ? new List<Vector3>(trajectoryPoints) : new List<Vector3>(),
                hasTargetPlaneImpact = hasTargetPlaneImpact,
                targetLocalPosition = targetLocalXY,
                radialDistanceFromCenter = radialDistance,
                isHit = isHit,
                zoneName = zoneName,
                points = points
            };

            CurrentSession.shots.Add(shot);
            CurrentSession.shotCount = CurrentSession.shots.Count;
            CurrentSession.totalScore += points;
            LatestAnalysis = ShotAnalyzer.Analyze(CurrentSession);

            OnShotRecorded?.Invoke(shot);
            OnSessionUpdated?.Invoke();

            if (CurrentSession.shotCount >= maxShots)
            {
                EndSession(SessionEndReason.ShotLimitReached);
            }

            return shot;
        }

        public async void RetryDatabaseSave()
        {
            if (CurrentSession == null || CurrentState != SessionState.Ended || IsSavingToDatabase)
            {
                return;
            }

            await SaveCurrentSessionToMySqlAsync();
        }

        public async Task<DatabaseSaveResult> TestDatabaseConnectionAsync(DatabaseConfig overrideConfig = null)
        {
            _repository ??= new MySqlSessionRepository();
            return await _repository.TestConnectionAsync(overrideConfig);
        }

        public async Task<DatabaseSaveResult> SaveAndTestDatabaseConfigAsync(DatabaseConfig config)
        {
            if (!DatabaseConfigLoader.SaveUserConfig(config, out string savedPath, out string saveError))
            {
                return new DatabaseSaveResult { Success = false, Message = $"Failed to save config: {saveError}" };
            }

            var testResult = await TestDatabaseConnectionAsync(config);
            if (testResult.Success && CurrentState == SessionState.Ended && CurrentSession != null && !IsSavingToDatabase)
            {
                await SaveCurrentSessionToMySqlAsync();
                return new DatabaseSaveResult
                {
                    Success = LastDatabaseSaveSucceeded ?? testResult.Success,
                    Message = LastDatabaseStatusMessage
                };
            }

            return testResult;
        }

        private async Task SaveCurrentSessionToMySqlAsync()
        {
            if (CurrentSession == null) return;

            IsSavingToDatabase = true;
            LastDatabaseStatusMessage = "Saving session results to MySQL...";
            OnDatabaseSaveStatusChanged?.Invoke(false, LastDatabaseStatusMessage);

            var result = await _repository.SaveSessionAsync(CurrentSession);
            if (this == null || !Application.isPlaying) return;

            IsSavingToDatabase = false;
            LastDatabaseSaveSucceeded = result.Success;
            LastDatabaseStatusMessage = result.Message;
            OnDatabaseSaveStatusChanged?.Invoke(result.Success, result.Message);
        }
    }
}
