using AMIShootingSimulation.Core;
using AMIShootingSimulation.Networking;
using AMIShootingSimulation.Replay;
using UnityEngine;
using UnityEngine.UIElements;

namespace AMIShootingSimulation.UI
{
    /// <summary>
    /// Thin coordinator for the UI Toolkit UIDocument. Delegates rendering and
    /// interaction to dedicated single-purpose UI presenters.
    /// </summary>
    public class SimulationHUDController : MonoBehaviour
    {
        [Header("Core References")]
        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private SessionManager sessionManager;
        [SerializeField] private TargetController targetController;
        [SerializeField] private ReplayController replayController;
        [SerializeField] private MultiPortUdpListener udpListener;
        [SerializeField] private WeaponArmoryController weaponArmoryController;

        [Header("UX Timing")]
        [SerializeField] private float postShotLimitAnalysisDelaySeconds = 1.5f;

        private HudTelemetryPresenter _telemetryPresenter;
        private AnalysisDrawerPresenter _analysisPresenter;
        private UdpMonitorPresenter _udpPresenter;
        private ArmoryOverlayPresenter _armoryPresenter;
        private DbSettingsPresenter _dbSettingsPresenter;
        private VisualElement _boundRoot;

        private void Awake()
        {
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();

            _analysisPresenter = new AnalysisDrawerPresenter(
                this,
                sessionManager,
                targetController,
                replayController,
                postShotLimitAnalysisDelaySeconds);
            _telemetryPresenter = new HudTelemetryPresenter(sessionManager, _analysisPresenter.HideDrawer);
            _udpPresenter = new UdpMonitorPresenter(udpListener);
            _armoryPresenter = new ArmoryOverlayPresenter(sessionManager, weaponArmoryController, uiDocument);
            _dbSettingsPresenter = new DbSettingsPresenter(sessionManager);
        }

        private void OnEnable()
        {
            TryBindAndRefresh();
            SubscribeEvents();
        }

        private void Start()
        {
            TryBindAndRefresh();
        }

        private void OnDisable()
        {
            _analysisPresenter?.CancelPendingOpen();
            UnsubscribeEvents();
        }

        private void LateUpdate()
        {
            if (uiDocument != null && uiDocument.rootVisualElement != null && uiDocument.rootVisualElement != _boundRoot)
            {
                TryBindAndRefresh();
            }

            _armoryPresenter?.UpdateGunAnchoredButtons();
        }

        private void TryBindAndRefresh()
        {
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
            if (uiDocument == null || uiDocument.rootVisualElement == null) return;

            var root = uiDocument.rootVisualElement;
            _boundRoot = root;
            _telemetryPresenter?.Bind(root);
            _analysisPresenter?.Bind(root);
            _udpPresenter?.Bind(root);
            _armoryPresenter?.Bind(root);
            _dbSettingsPresenter?.Bind(root);

            _telemetryPresenter?.RefreshHud();
            _telemetryPresenter?.RefreshButtonStates();
            _udpPresenter?.RefreshHeader();
            _analysisPresenter?.RefreshReplayUi();
            _armoryPresenter?.Refresh();
        }

        private void SubscribeEvents()
        {
            if (sessionManager != null)
            {
                sessionManager.OnSessionStateChanged += HandleSessionStateChanged;
                sessionManager.OnShotRecorded += HandleShotRecorded;
                sessionManager.OnSessionUpdated += HandleSessionUpdated;
                sessionManager.OnSessionEnded += HandleSessionEnded;
                sessionManager.OnDatabaseSaveStatusChanged += HandleDatabaseSaveStatusChanged;
            }

            if (replayController != null)
            {
                replayController.OnReplayStateChanged += HandleReplayStateChanged;
                replayController.OnReplayShotStarted += HandleReplayShotStarted;
                replayController.OnReplayShotImpacted += HandleReplayShotImpacted;
                replayController.OnReplayCompleted += HandleReplayCompleted;
            }

            if (udpListener != null)
            {
                udpListener.OnUdpEventProcessed += HandleUdpEvent;
            }

            if (weaponArmoryController != null)
            {
                weaponArmoryController.OnLoadoutChanged += HandleLoadoutChanged;
            }
        }

        private void UnsubscribeEvents()
        {
            if (sessionManager != null)
            {
                sessionManager.OnSessionStateChanged -= HandleSessionStateChanged;
                sessionManager.OnShotRecorded -= HandleShotRecorded;
                sessionManager.OnSessionUpdated -= HandleSessionUpdated;
                sessionManager.OnSessionEnded -= HandleSessionEnded;
                sessionManager.OnDatabaseSaveStatusChanged -= HandleDatabaseSaveStatusChanged;
            }

            if (replayController != null)
            {
                replayController.OnReplayStateChanged -= HandleReplayStateChanged;
                replayController.OnReplayShotStarted -= HandleReplayShotStarted;
                replayController.OnReplayShotImpacted -= HandleReplayShotImpacted;
                replayController.OnReplayCompleted -= HandleReplayCompleted;
            }

            if (udpListener != null)
            {
                udpListener.OnUdpEventProcessed -= HandleUdpEvent;
            }

            if (weaponArmoryController != null)
            {
                weaponArmoryController.OnLoadoutChanged -= HandleLoadoutChanged;
            }
        }

        private void HandleSessionStateChanged(SessionState state)
        {
            if (state != SessionState.Ended)
            {
                _analysisPresenter?.CancelPendingOpen();
            }
            if (state == SessionState.Active || state == SessionState.Ready)
            {
                _analysisPresenter?.HideDrawer();
            }

            _telemetryPresenter?.RefreshHud();
            _telemetryPresenter?.RefreshButtonStates();
            _armoryPresenter?.Refresh();
        }

        private void HandleShotRecorded(ShotRecord shot) => _telemetryPresenter?.ShowShotToast(shot);
        private void HandleSessionUpdated() => _telemetryPresenter?.RefreshHud();

        private void HandleSessionEnded(SessionRecord session, SessionAnalysisSummary summary)
        {
            _telemetryPresenter?.RefreshButtonStates();
            _analysisPresenter?.HandleSessionEnded(session);
        }

        private void HandleDatabaseSaveStatusChanged(bool success, string message) => _analysisPresenter?.HandleDatabaseSaveStatusChanged(success, message);
        private void HandleReplayStateChanged() => _analysisPresenter?.RefreshReplayUi();
        private void HandleReplayShotStarted(ShotRecord shot, int index, int total) => _analysisPresenter?.HandleReplayShotStarted(shot, index, total);
        private void HandleReplayShotImpacted(ShotRecord shot, int index, int total) => _analysisPresenter?.HandleReplayShotImpacted(shot, index, total);
        private void HandleReplayCompleted() => _analysisPresenter?.HandleReplayCompleted();
        private void HandleUdpEvent(UdpMessageEvent evt) => _udpPresenter?.HandleUdpEvent(evt);
        private void HandleLoadoutChanged() => _armoryPresenter?.Refresh();
    }
}
