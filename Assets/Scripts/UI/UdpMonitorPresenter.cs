using System.Collections.Generic;
using AMIShootingSimulation.Core;
using AMIShootingSimulation.Networking;
using UnityEngine.UIElements;

namespace AMIShootingSimulation.UI
{
    /// <summary>
    /// Presents the UDP listener status header and rolling packet log.
    /// </summary>
    public sealed class UdpMonitorPresenter
    {
        private readonly MultiPortUdpListener _udpListener;
        private readonly Queue<string> _logLines = new Queue<string>();

        private VisualElement _boundRoot;
        private Label _udpHeaderLabel;
        private Label _udpLogLabel;
        private Button _streamToggleButton;
        private Label _streamToggleLabel;
        private Button _sendTestButton;
        private TextField _targetHostInput;
        private TextField _targetPortInput;
        private Button _applyTargetButton;

        public UdpMonitorPresenter(MultiPortUdpListener udpListener)
        {
            _udpListener = udpListener;
        }

        public void Bind(VisualElement root)
        {
            if (root == null) return;
            bool rootChanged = _boundRoot != root;
            _boundRoot = root;

            _udpHeaderLabel = root.Q<Label>("UdpHeaderLabel");
            _udpLogLabel = root.Q<Label>("UdpLogLabel");
            _streamToggleButton = root.Q<Button>("UdpStreamToggleButton");
            _streamToggleLabel = root.Q<Label>("UdpStreamToggleLabel");
            _sendTestButton = root.Q<Button>("UdpSendTestButton");
            _targetHostInput = root.Q<TextField>("UdpTargetHostInput");
            _targetPortInput = root.Q<TextField>("UdpTargetPortInput");
            _applyTargetButton = root.Q<Button>("UdpApplyTargetButton");

            if (_udpListener != null)
            {
                _targetHostInput?.SetValueWithoutNotify(_udpListener.SendTargetHost ?? "127.0.0.1");
                _targetPortInput?.SetValueWithoutNotify(_udpListener.SendTargetPort.ToString());
            }

            if (!rootChanged) return;

            if (_streamToggleButton != null)
            {
                _streamToggleButton.clicked += HandleToggleStreamClicked;
            }
            if (_sendTestButton != null)
            {
                _sendTestButton.clicked += HandleSendTestClicked;
            }
            if (_applyTargetButton != null)
            {
                _applyTargetButton.clicked += HandleApplyTargetClicked;
            }
        }

        public void HandleUdpEvent(UdpMessageEvent evt)
        {
            RefreshHeader();
            string tag = evt.isError
                ? "ERR"
                : (evt.isMalformed ? "MALFORMED" : (evt.isOutgoing ? "TX" : "RX"));
            string line = $"[{evt.receivedAtUtc}] :{evt.port} [{tag}] {evt.command} {evt.detail}".Trim();
            EnqueueLogLine(line);
        }

        public void RefreshHeader()
        {
            if (_udpHeaderLabel == null || _udpListener == null) return;
            string ports = string.Join(", ", _udpListener.ConfiguredPorts);
            string state = _udpListener.IsListening ? "Active" : "Stopped";
            string streamState = _udpListener.IsStreamingEnabled ? "ON" : "OFF";
            _udpHeaderLabel.text = $"UDP [{state}] Rx:{ports} | Tx->{_udpListener.SendTargetHost}:{_udpListener.SendTargetPort} | Tx:{_udpListener.TotalPacketsSent} Rx:{_udpListener.TotalPacketsReceived} Err:{_udpListener.TotalErrorCount}";

            if (_streamToggleLabel != null)
            {
                _streamToggleLabel.text = $"Stream: {streamState}";
            }
        }

        private void EnqueueLogLine(string line)
        {
            _logLines.Enqueue(line);
            while (_logLines.Count > 7) _logLines.Dequeue();

            if (_udpLogLabel != null)
            {
                _udpLogLabel.text = string.Join("\n", _logLines);
            }
        }

        private void HandleToggleStreamClicked()
        {
            if (_udpListener == null) return;
            _udpListener.SetStreamingEnabled(!_udpListener.IsStreamingEnabled);
            RefreshHeader();
        }

        private void HandleSendTestClicked()
        {
            _udpListener?.SendManualPing();
            RefreshHeader();
        }

        private void HandleApplyTargetClicked()
        {
            if (_udpListener == null) return;
            string host = _targetHostInput?.value?.Trim() ?? string.Empty;
            string portText = _targetPortInput?.value?.Trim() ?? string.Empty;
            if (!int.TryParse(portText, out int port))
            {
                EnqueueLogLine("[UI] [ERR] TX Port must be a number (1-65535).");
                return;
            }

            if (!_udpListener.TrySetSendTarget(host, port, out string error))
            {
                EnqueueLogLine($"[UI] [ERR] {error}");
                return;
            }

            RefreshHeader();
        }
    }
}
