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

        private Label _udpHeaderLabel;
        private Label _udpLogLabel;

        public UdpMonitorPresenter(MultiPortUdpListener udpListener)
        {
            _udpListener = udpListener;
        }

        public void Bind(VisualElement root)
        {
            _udpHeaderLabel = root.Q<Label>("UdpHeaderLabel");
            _udpLogLabel = root.Q<Label>("UdpLogLabel");
        }

        public void HandleUdpEvent(UdpMessageEvent evt)
        {
            RefreshHeader();
            string tag = evt.isError ? "ERR" : (evt.isMalformed ? "MALFORMED" : "OK");
            string line = $"[{evt.receivedAtUtc}] :{evt.port} [{tag}] {evt.command} {evt.detail}".Trim();
            _logLines.Enqueue(line);
            while (_logLines.Count > 7) _logLines.Dequeue();

            if (_udpLogLabel != null)
            {
                _udpLogLabel.text = string.Join("\n", _logLines);
            }
        }

        public void RefreshHeader()
        {
            if (_udpHeaderLabel == null || _udpListener == null) return;
            string ports = string.Join(", ", _udpListener.ConfiguredPorts);
            string state = _udpListener.IsListening ? "Listening" : "Stopped";
            _udpHeaderLabel.text = $"UDP [{state}] Ports: {ports} | Rx: {_udpListener.TotalPacketsReceived} | Err: {_udpListener.TotalErrorCount}";
        }
    }
}
