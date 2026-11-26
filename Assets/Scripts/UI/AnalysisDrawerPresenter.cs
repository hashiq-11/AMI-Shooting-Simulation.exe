using System.Collections;
using System.Diagnostics;
using AMIShootingSimulation.Analysis;
using AMIShootingSimulation.Core;
using AMIShootingSimulation.Replay;
using AMIShootingSimulation.Reporting;
using UnityEngine;
using UnityEngine.UIElements;

namespace AMIShootingSimulation.UI
{
    /// <summary>
    /// Presents the post-session Analysis Drawer: KPIs, shot breakdown table,
    /// MySQL save status, local replay controls, and CSV/HTML report exports.
    /// </summary>
    public sealed class AnalysisDrawerPresenter
    {
        private readonly MonoBehaviour _coroutineHost;
        private readonly SessionManager _sessionManager;
        private readonly TargetController _targetController;
        private readonly ReplayController _replayController;
        private readonly float _postShotLimitDelaySeconds;

        private readonly float[] _speedOptions = { 0.5f, 1f, 2f };
        private int _speedIndex = 1;
        private bool _eventsBound;
        private Coroutine _openDelayCoroutine;

        private VisualElement _analysisDrawer;
        private Button _toggleAnalysisButton;
        private Button _closeAnalysisButton;
        private VisualElement _dbBanner;
        private Label _dbStatusLabel;
        private Button _retryDbButton;

        private Label _kpiScoreValue;
        private Label _kpiAccuracyValue;
        private Label _kpiBestValue;
        private Label _kpiGroupValue;
        private ScrollView _shotTableScroll;

        private Button _playReplayButton;
        private Button _pauseReplayButton;
        private Label _pauseReplayLabel;
        private Button _stopReplayButton;
        private Button _prevShotButton;
        private Button _nextShotButton;
        private Button _speedButton;
        private Label _speedLabel;
        private Label _replayStatusLabel;

        private Button _exportCsvButton;
        private Button _exportHtmlButton;
        private Button _openFolderButton;
        private Label _reportStatusLabel;

        public AnalysisDrawerPresenter(
            MonoBehaviour coroutineHost,
            SessionManager sessionManager,
            TargetController targetController,
            ReplayController replayController,
            float postShotLimitDelaySeconds)
        {
            _coroutineHost = coroutineHost;
            _sessionManager = sessionManager;
            _targetController = targetController;
            _replayController = replayController;
            _postShotLimitDelaySeconds = postShotLimitDelaySeconds;
        }

        public void Bind(VisualElement root)
        {
            _analysisDrawer = root.Q<VisualElement>("AnalysisDrawer");
            _toggleAnalysisButton = root.Q<Button>("ToggleAnalysisButton");
            _closeAnalysisButton = root.Q<Button>("CloseAnalysisButton");
            _dbBanner = root.Q<VisualElement>("DbBanner");
            _dbStatusLabel = root.Q<Label>("DbStatusLabel");
            _retryDbButton = root.Q<Button>("RetryDbButton");

            _kpiScoreValue = root.Q<Label>("KpiScoreValue");
            _kpiAccuracyValue = root.Q<Label>("KpiAccuracyValue");
            _kpiBestValue = root.Q<Label>("KpiBestValue");
            _kpiGroupValue = root.Q<Label>("KpiGroupValue");
            _shotTableScroll = root.Q<ScrollView>("ShotTableScroll");

            _playReplayButton = root.Q<Button>("PlayReplayButton");
            _pauseReplayButton = root.Q<Button>("PauseReplayButton");
            _pauseReplayLabel = root.Q<Label>("PauseReplayLabel");
            _stopReplayButton = root.Q<Button>("StopReplayButton");
            _prevShotButton = root.Q<Button>("PrevShotButton");
            _nextShotButton = root.Q<Button>("NextShotButton");
            _speedButton = root.Q<Button>("SpeedButton");
            _speedLabel = root.Q<Label>("SpeedLabel");
            _replayStatusLabel = root.Q<Label>("ReplayStatusLabel");

            _exportCsvButton = root.Q<Button>("ExportCsvButton");
            _exportHtmlButton = root.Q<Button>("ExportHtmlButton");
            _openFolderButton = root.Q<Button>("OpenFolderButton");
            _reportStatusLabel = root.Q<Label>("ReportStatusLabel");

            if (_eventsBound) return;
            _eventsBound = true;

            if (_toggleAnalysisButton != null) _toggleAnalysisButton.clicked += () =>
            {
                if (_analysisDrawer == null) return;
                CancelPendingOpen();
                bool show = _analysisDrawer.ClassListContains("hidden");
                UiVisibilityHelper.SetVisible(_analysisDrawer, show);
                if (show) Populate();
            };

            if (_closeAnalysisButton != null) _closeAnalysisButton.clicked += HideDrawer;
            if (_retryDbButton != null) _retryDbButton.clicked += () => _sessionManager?.RetryDatabaseSave();

            if (_playReplayButton != null) _playReplayButton.clicked += () =>
            {
                if (_sessionManager?.CurrentSession != null)
                    _replayController?.StartReplay(_sessionManager.CurrentSession);
            };
            if (_pauseReplayButton != null) _pauseReplayButton.clicked += () => _replayController?.TogglePauseReplay();
            if (_stopReplayButton != null) _stopReplayButton.clicked += () => _replayController?.StopReplay(restoreSessionMarkers: true);
            if (_prevShotButton != null) _prevShotButton.clicked += () =>
            {
                if (_sessionManager?.CurrentSession != null)
                    _replayController?.StepPreviousShot(_sessionManager.CurrentSession);
            };
            if (_nextShotButton != null) _nextShotButton.clicked += () =>
            {
                if (_sessionManager?.CurrentSession != null)
                    _replayController?.StepNextShot(_sessionManager.CurrentSession);
            };
            if (_speedButton != null) _speedButton.clicked += () =>
            {
                _speedIndex = (_speedIndex + 1) % _speedOptions.Length;
                _replayController?.SetPlaybackSpeed(_speedOptions[_speedIndex]);
            };

            if (_exportCsvButton != null) _exportCsvButton.clicked += ExportCsvReport;
            if (_exportHtmlButton != null) _exportHtmlButton.clicked += ExportAndPrintHtmlReport;
            if (_openFolderButton != null) _openFolderButton.clicked += OpenReportsFolder;
        }

        public void HideDrawer()
        {
            CancelPendingOpen();
            UiVisibilityHelper.SetVisible(_analysisDrawer, false);
        }

        public void HandleSessionEnded(SessionRecord session)
        {
            CancelPendingOpen();

            bool delayOpen = session != null
                             && session.endReason == SessionEndReason.ShotLimitReached
                             && _postShotLimitDelaySeconds > 0f
                             && _coroutineHost != null;
            if (delayOpen)
            {
                _openDelayCoroutine = _coroutineHost.StartCoroutine(OpenAfterDelay(_postShotLimitDelaySeconds));
            }
            else
            {
                UiVisibilityHelper.SetVisible(_analysisDrawer, true);
                Populate();
            }
        }

        public void CancelPendingOpen()
        {
            if (_openDelayCoroutine != null && _coroutineHost != null)
            {
                _coroutineHost.StopCoroutine(_openDelayCoroutine);
                _openDelayCoroutine = null;
            }
        }

        public void HandleDatabaseSaveStatusChanged(bool success, string message)
        {
            if (_dbStatusLabel != null) _dbStatusLabel.text = message;
            if (_dbBanner != null)
            {
                _dbBanner.RemoveFromClassList("db-banner--success");
                _dbBanner.RemoveFromClassList("db-banner--error");
                if (_sessionManager != null && _sessionManager.CurrentState == SessionState.Ended && !_sessionManager.IsSavingToDatabase)
                {
                    _dbBanner.AddToClassList(success ? "db-banner--success" : "db-banner--error");
                }
            }

            bool showRetry = _sessionManager != null && _sessionManager.CurrentState == SessionState.Ended && !success && !_sessionManager.IsSavingToDatabase;
            UiVisibilityHelper.SetVisible(_retryDbButton, showRetry);
        }

        public void RefreshReplayUi()
        {
            if (_replayController == null) return;
            bool hasShots = _sessionManager?.CurrentSession != null && _sessionManager.CurrentSession.shots.Count > 0;

            _playReplayButton?.SetEnabled(hasShots && !_replayController.IsReplaying);
            _pauseReplayButton?.SetEnabled(_replayController.IsReplaying);
            if (_pauseReplayLabel != null) _pauseReplayLabel.text = _replayController.IsReplayPaused ? "Resume" : "Pause";
            _stopReplayButton?.SetEnabled(_replayController.IsReplaying);
            _prevShotButton?.SetEnabled(hasShots);
            _nextShotButton?.SetEnabled(hasShots);
            if (_speedLabel != null) _speedLabel.text = $"{_replayController.PlaybackSpeed:0.##}x";
        }

        public void HandleReplayShotStarted(ShotRecord shot, int index, int total)
        {
            if (_replayStatusLabel != null)
                _replayStatusLabel.text = $"Replaying Shot #{shot.shotOrder}/{total} @ {shot.elapsedSeconds:F2}s — Firing...";
        }

        public void HandleReplayShotImpacted(ShotRecord shot, int index, int total)
        {
            if (_replayStatusLabel != null)
                _replayStatusLabel.text = $"Replay Shot #{shot.shotOrder}/{total} @ {shot.elapsedSeconds:F2}s — {shot.zoneName} (+{shot.points} pts)";
        }

        public void HandleReplayCompleted()
        {
            if (_replayStatusLabel != null)
                _replayStatusLabel.text = "Replay completed. Press Play to watch again.";
        }

        private IEnumerator OpenAfterDelay(float delaySeconds)
        {
            yield return new WaitForSeconds(delaySeconds);
            _openDelayCoroutine = null;
            if (_sessionManager != null && _sessionManager.CurrentState == SessionState.Ended)
            {
                UiVisibilityHelper.SetVisible(_analysisDrawer, true);
                Populate();
            }
        }

        private void Populate()
        {
            if (_sessionManager?.CurrentSession == null) return;
            var session = _sessionManager.CurrentSession;
            var summary = _sessionManager.LatestAnalysis ?? ShotAnalyzer.Analyze(session);

            if (_kpiScoreValue != null)
                _kpiScoreValue.text = $"{session.totalScore} pts (Match: {summary.scoreMatchesSum})";
            if (_kpiAccuracyValue != null)
                _kpiAccuracyValue.text = $"{summary.hitCount}/{session.shotCount} ({summary.accuracyPercent:F1}%)";
            if (_kpiBestValue != null)
                _kpiBestValue.text = $"{summary.averageScorePerShot:F2} avg / #{summary.bestShotOrder} ({summary.bestShotPoints})";
            if (_kpiGroupValue != null)
                _kpiGroupValue.text = $"{summary.meanRadialErrorMeters:F3} m ({summary.groupSpreadLabel})";

            if (_shotTableScroll != null)
            {
                _shotTableScroll.Clear();
                foreach (var shot in session.shots)
                {
                    var row = new VisualElement();
                    row.AddToClassList("shot-row");

                    row.Add(MakeCell($"#{shot.shotOrder}", "col-order"));
                    row.Add(MakeCell($"{shot.elapsedSeconds:F2}s", "col-time"));
                    string pos = shot.hasTargetPlaneImpact
                        ? $"({shot.targetLocalPosition.x:F3}, {shot.targetLocalPosition.y:F3})"
                        : "Off-Target";
                    row.Add(MakeCell(pos, "col-pos"));

                    var resLabel = MakeCell(shot.isHit ? "HIT" : "MISS", "col-res");
                    resLabel.AddToClassList(shot.isHit ? "res-hit" : "res-miss");
                    row.Add(resLabel);

                    row.Add(MakeCell(shot.zoneName, "col-zone"));
                    row.Add(MakeCell(shot.points.ToString(), "col-pts"));
                    _shotTableScroll.Add(row);
                }
            }

            RefreshReplayUi();
        }

        private static Label MakeCell(string text, string className)
        {
            var label = new Label(text);
            label.AddToClassList(className);
            return label;
        }

        private void ExportCsvReport()
        {
            if (_sessionManager?.CurrentSession == null) return;
            string path = SessionReportExporter.ExportCsv(_sessionManager.CurrentSession, _sessionManager.LatestAnalysis);
            if (_reportStatusLabel != null) _reportStatusLabel.text = $"CSV exported: {path}";
        }

        private void ExportAndPrintHtmlReport()
        {
            if (_sessionManager?.CurrentSession == null) return;
            string path = SessionReportExporter.ExportPrintableHtml(_sessionManager.CurrentSession, _sessionManager.LatestAnalysis, _targetController);
            if (_reportStatusLabel != null) _reportStatusLabel.text = $"HTML exported: {path}";
            Application.OpenURL("file:///" + path.Replace("\\", "/"));
        }

        private static void OpenReportsFolder()
        {
            string dir = SessionReportExporter.GetReportsDirectory();
            Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
        }
    }
}
