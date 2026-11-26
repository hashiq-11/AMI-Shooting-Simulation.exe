using AMIShootingSimulation.Core;
using UnityEngine.UIElements;

namespace AMIShootingSimulation.UI
{
    /// <summary>
    /// Presents the top HUD bar, live telemetry counters, session state badge,
    /// session control buttons, and restart confirmation modal.
    /// </summary>
    public sealed class HudTelemetryPresenter
    {
        private readonly SessionManager _sessionManager;
        private readonly System.Action _onHideAnalysisDrawer;

        private TextField _shooterNameInput;
        private Label _sessionIdLabel;
        private VisualElement _statusBadge;
        private Label _statusLabel;
        private Label _shotsLabel;
        private Label _scoreLabel;
        private Label _timerLabel;
        private Label _toastLabel;

        private Button _startButton;
        private Button _pauseResumeButton;
        private Label _pauseResumeLabel;
        private Button _restartButton;
        private Button _endButton;
        private Button _toggleAnalysisButton;

        private VisualElement _restartModal;
        private Button _confirmRestartButton;
        private Button _cancelRestartButton;

        private bool _eventsBound;
        private string _lastSessionId;
        private SessionState? _lastState;
        private int _lastShots = -1;
        private int _lastMaxShots = -1;
        private int _lastScore = -1;
        private int _lastTimerTenths = -1;

        public HudTelemetryPresenter(SessionManager sessionManager, System.Action onHideAnalysisDrawer)
        {
            _sessionManager = sessionManager;
            _onHideAnalysisDrawer = onHideAnalysisDrawer;
        }

        public void Bind(VisualElement root)
        {
            _shooterNameInput = root.Q<TextField>("ShooterNameInput");
            _sessionIdLabel = root.Q<Label>("SessionIdLabel");
            _statusBadge = root.Q<VisualElement>("StatusBadge");
            _statusLabel = root.Q<Label>("StatusLabel");
            _shotsLabel = root.Q<Label>("ShotsLabel");
            _scoreLabel = root.Q<Label>("ScoreLabel");
            _timerLabel = root.Q<Label>("TimerLabel");
            _toastLabel = root.Q<Label>("ToastLabel");

            _startButton = root.Q<Button>("StartButton");
            _pauseResumeButton = root.Q<Button>("PauseResumeButton");
            _pauseResumeLabel = root.Q<Label>("PauseResumeLabel");
            _restartButton = root.Q<Button>("RestartButton");
            _endButton = root.Q<Button>("EndButton");
            _toggleAnalysisButton = root.Q<Button>("ToggleAnalysisButton");

            _restartModal = root.Q<VisualElement>("RestartModal");
            _confirmRestartButton = root.Q<Button>("ConfirmRestartButton");
            _cancelRestartButton = root.Q<Button>("CancelRestartButton");

            if (_eventsBound) return;
            _eventsBound = true;

            if (_shooterNameInput != null && _sessionManager != null)
            {
                _shooterNameInput.value = _sessionManager.ShooterName;
                _shooterNameInput.RegisterValueChangedCallback(evt => _sessionManager.ShooterName = evt.newValue);
            }

            if (_startButton != null) _startButton.clicked += () =>
            {
                _onHideAnalysisDrawer?.Invoke();
                if (_toastLabel != null) _toastLabel.text = "Session started — Left-click target to fire!";
                _sessionManager?.StartSession();
            };

            if (_pauseResumeButton != null) _pauseResumeButton.clicked += () =>
            {
                if (_sessionManager == null) return;
                if (_sessionManager.CurrentState == SessionState.Active) _sessionManager.PauseSession();
                else if (_sessionManager.CurrentState == SessionState.Paused) _sessionManager.ResumeSession();
            };

            if (_restartButton != null) _restartButton.clicked += () => UiVisibilityHelper.SetVisible(_restartModal, true);

            if (_confirmRestartButton != null) _confirmRestartButton.clicked += () =>
            {
                UiVisibilityHelper.SetVisible(_restartModal, false);
                _onHideAnalysisDrawer?.Invoke();
                if (_toastLabel != null) _toastLabel.text = "Session restarted.";
                _sessionManager?.RestartSessionConfirmed();
            };

            if (_cancelRestartButton != null) _cancelRestartButton.clicked += () => UiVisibilityHelper.SetVisible(_restartModal, false);
            if (_endButton != null) _endButton.clicked += () => _sessionManager?.EndSession(SessionEndReason.UserEnded);
        }

        public void ShowShotToast(ShotRecord shot)
        {
            if (_toastLabel != null && shot != null)
            {
                _toastLabel.text = $"Shot #{shot.shotOrder}: {shot.zoneName} (+{shot.points} pts) @ {shot.elapsedSeconds:F2}s";
            }
        }

        public void RefreshHud()
        {
            if (_sessionManager == null) return;
            var session = _sessionManager.CurrentSession;

            if (_sessionIdLabel != null && session != null && _lastSessionId != session.sessionId)
            {
                _lastSessionId = session.sessionId;
                _sessionIdLabel.text = $"Session: {session.sessionId}";
            }

            SessionState state = _sessionManager.CurrentState;
            if (_lastState != state)
            {
                _lastState = state;
                if (_statusLabel != null)
                    _statusLabel.text = state.ToString().ToUpperInvariant();

                if (_statusBadge != null)
                {
                    _statusBadge.RemoveFromClassList("status-badge--ready");
                    _statusBadge.RemoveFromClassList("status-badge--active");
                    _statusBadge.RemoveFromClassList("status-badge--paused");
                    _statusBadge.RemoveFromClassList("status-badge--ended");

                    string mod = state switch
                    {
                        SessionState.Active => "status-badge--active",
                        SessionState.Paused => "status-badge--paused",
                        SessionState.Ended => "status-badge--ended",
                        _ => "status-badge--ready"
                    };
                    _statusBadge.AddToClassList(mod);
                }
            }

            int shots = session != null ? session.shotCount : 0;
            int maxShots = _sessionManager.MaxShots;
            if (_shotsLabel != null && (shots != _lastShots || maxShots != _lastMaxShots))
            {
                _lastShots = shots;
                _lastMaxShots = maxShots;
                _shotsLabel.text = $"Shots: {shots} / {maxShots}";
            }

            int score = session != null ? session.totalScore : 0;
            if (_scoreLabel != null && score != _lastScore)
            {
                _lastScore = score;
                _scoreLabel.text = $"Score: {score}";
            }

            int timerTenths = UnityEngine.Mathf.RoundToInt(_sessionManager.RemainingSeconds * 10f);
            if (_timerLabel != null && timerTenths != _lastTimerTenths)
            {
                _lastTimerTenths = timerTenths;
                _timerLabel.text = $"Time: {timerTenths * 0.1f:F1}s";
            }
        }

        public void RefreshButtonStates()
        {
            if (_sessionManager == null) return;
            var state = _sessionManager.CurrentState;

            _shooterNameInput?.SetEnabled(state == SessionState.Ready || state == SessionState.Ended);
            _startButton?.SetEnabled(state == SessionState.Ready || state == SessionState.Ended);
            _pauseResumeButton?.SetEnabled(state == SessionState.Active || state == SessionState.Paused);
            if (_pauseResumeLabel != null) _pauseResumeLabel.text = (state == SessionState.Paused) ? "Resume" : "Pause";
            _restartButton?.SetEnabled(state == SessionState.Active || state == SessionState.Paused || state == SessionState.Ended);
            _endButton?.SetEnabled(state == SessionState.Active || state == SessionState.Paused);
            _toggleAnalysisButton?.SetEnabled(state == SessionState.Ended);
        }
    }
}
