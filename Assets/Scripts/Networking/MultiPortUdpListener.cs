using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using AMIShootingSimulation.Core;
using UnityEngine;

namespace AMIShootingSimulation.Networking
{
    /// <summary>
    /// Bidirectional non-blocking UDP service:
    /// - Receives on multiple configured ports via dedicated background threads.
    /// - Continuously sends live simulation telemetry (heartbeat + instant shot/state packets)
    ///   via a background UdpClient without blocking the Unity main thread.
    /// </summary>
    public class MultiPortUdpListener : MonoBehaviour
    {
        [Serializable]
        private class UdpJsonCommand
        {
            public string command;
            public string detail;
            public string note;
        }

        [Header("UDP Receive Configuration")]
        [SerializeField] private int[] listenPorts = { 5005, 5006 };
        [SerializeField] private bool startOnEnable = true;

        [Header("Continuous UDP Send Configuration")]
        [SerializeField] private bool continuousStreamEnabled = true;
        [SerializeField] private string sendTargetHost = "127.0.0.1";
        [SerializeField] private int sendTargetPort = 5005;
        [SerializeField] private float streamIntervalSeconds = 1.0f;

        [Header("Optional Session Integration")]
        [SerializeField] private SessionManager sessionManager;

        public IReadOnlyList<int> ConfiguredPorts => listenPorts;
        public bool IsListening { get; private set; }
        public bool IsStreamingEnabled => continuousStreamEnabled;
        public string SendTargetHost => sendTargetHost;
        public int SendTargetPort => sendTargetPort;
        public int TotalPacketsSent { get; private set; }
        public int TotalPacketsReceived { get; private set; }
        public int TotalErrorCount { get; private set; }
        public string LastTelemetryNote { get; private set; } = "Continuous UDP telemetry ready.";

        public event Action<UdpMessageEvent> OnUdpEventProcessed;

        private readonly ConcurrentQueue<UdpMessageEvent> _mainThreadQueue = new ConcurrentQueue<UdpMessageEvent>();
        private readonly List<UdpClient> _clients = new List<UdpClient>();
        private readonly List<Thread> _threads = new List<Thread>();
        private UdpClient _sendClient;
        private volatile bool _stopRequested;
        private float _streamTimer;

        private void OnEnable()
        {
            if (startOnEnable)
            {
                StartListeners();
            }
            EnsureSenderInitialized();
            SubscribeSessionEvents();
        }

        private void OnDisable()
        {
            UnsubscribeSessionEvents();
            StopListeners();
            CloseSender();
        }

        private void OnApplicationQuit()
        {
            UnsubscribeSessionEvents();
            StopListeners();
            CloseSender();
        }

        public void SetStreamingEnabled(bool enabled)
        {
            continuousStreamEnabled = enabled;
            _streamTimer = 0f;
            if (enabled)
            {
                SendTelemetrySnapshot("STREAM_ON");
            }
        }

        public void SetSendTarget(string host, int port)
        {
            TrySetSendTarget(host, port, out _);
        }

        public bool TrySetSendTarget(string host, int port, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(host))
            {
                error = "Target host/IP cannot be empty.";
                return false;
            }

            if (port < 1 || port > 65535)
            {
                error = "Target port must be between 1 and 65535.";
                return false;
            }

            sendTargetHost = host.Trim();
            sendTargetPort = port;
            _streamTimer = 0f;
            SendTelemetrySnapshot("TARGET_SET");
            return true;
        }

        public void SendManualPing()
        {
            SendTelemetrySnapshot("PING");
        }

        public void StartListeners()
        {
            if (IsListening) return;

            _stopRequested = false;
            _clients.Clear();
            _threads.Clear();

            if (listenPorts == null || listenPorts.Length == 0)
            {
                listenPorts = new[] { 5005, 5006 };
            }

            foreach (int port in listenPorts)
            {
                if (port <= 0 || port > 65535)
                {
                    EnqueueError(port, $"Invalid port number: {port}");
                    continue;
                }

                try
                {
                    var client = new UdpClient(port);
                    client.Client.ReceiveTimeout = 500;
                    _clients.Add(client);

                    var thread = new Thread(() => ReceiveLoop(port, client))
                    {
                        IsBackground = true,
                        Name = $"AMI_UDP_Listener_{port}"
                    };
                    _threads.Add(thread);
                    thread.Start();
                }
                catch (Exception ex)
                {
                    EnqueueError(port, $"Failed to bind UDP port {port}: {ex.Message}");
                }
            }

            IsListening = _clients.Count > 0;
        }

        public void StopListeners()
        {
            _stopRequested = true;
            IsListening = false;

            for (int i = 0; i < _clients.Count; i++)
            {
                try { _clients[i]?.Close(); } catch { /* ignore shutdown close */ }
            }

            for (int i = 0; i < _threads.Count; i++)
            {
                try
                {
                    if (_threads[i] != null && _threads[i].IsAlive)
                    {
                        _threads[i].Join(250);
                    }
                }
                catch { /* ignore shutdown join */ }
            }

            _clients.Clear();
            _threads.Clear();
        }

        private void EnsureSenderInitialized()
        {
            if (_sendClient == null)
            {
                _sendClient = new UdpClient();
            }
        }

        private void CloseSender()
        {
            try { _sendClient?.Close(); } catch { /* ignore shutdown close */ }
            _sendClient = null;
        }

        private void SubscribeSessionEvents()
        {
            if (sessionManager == null) return;
            sessionManager.OnShotRecorded += HandleShotRecorded;
            sessionManager.OnSessionStateChanged += HandleSessionStateChanged;
        }

        private void UnsubscribeSessionEvents()
        {
            if (sessionManager == null) return;
            sessionManager.OnShotRecorded -= HandleShotRecorded;
            sessionManager.OnSessionStateChanged -= HandleSessionStateChanged;
        }

        private void HandleShotRecorded(ShotRecord shot)
        {
            if (!continuousStreamEnabled || shot == null) return;
            string detail = $"Shot #{shot.shotOrder}: {shot.zoneName} (+{shot.points}) @ {shot.elapsedSeconds:F2}s";
            SendUdpPacket("SHOT", detail);
        }

        private void HandleSessionStateChanged(SessionState state)
        {
            if (!continuousStreamEnabled) return;
            string sessionId = sessionManager?.CurrentSession?.sessionId ?? "--------";
            SendUdpPacket("STATE", $"{sessionId} -> {state}");
        }

        private void SendTelemetrySnapshot(string command)
        {
            string sessionId = sessionManager?.CurrentSession?.sessionId ?? "--------";
            string state = sessionManager != null ? sessionManager.CurrentState.ToString().ToUpperInvariant() : "READY";
            int shots = sessionManager?.CurrentSession?.shotCount ?? 0;
            int score = sessionManager?.CurrentSession?.totalScore ?? 0;
            float rem = sessionManager != null ? sessionManager.RemainingSeconds : 60f;
            string detail = $"{sessionId} | {state} | {shots}/10 | {score}pts | {rem:F1}s";
            SendUdpPacket(command, detail);
        }

        public void SendUdpPacket(string command, string detail)
        {
            if (_stopRequested) return;
            EnsureSenderInitialized();
            var client = _sendClient;
            if (client == null) return;

            string safeCmd = string.IsNullOrWhiteSpace(command) ? "TELEMETRY" : command.Trim().ToUpperInvariant();
            string safeDetail = detail ?? string.Empty;
            string payload = JsonUtility.ToJson(new UdpJsonCommand { command = safeCmd, detail = safeDetail });
            byte[] bytes = Encoding.UTF8.GetBytes(payload);
            string targetHost = string.IsNullOrWhiteSpace(sendTargetHost) ? "127.0.0.1" : sendTargetHost.Trim();
            int targetPort = Mathf.Clamp(sendTargetPort, 1, 65535);

            try
            {
                // Non-blocking async UDP send
                _ = client.SendAsync(bytes, bytes.Length, targetHost, targetPort).ContinueWith(t =>
                {
                    if (_stopRequested) return;

                    if (t.IsFaulted)
                    {
                        Exception inner = t.Exception?.GetBaseException();
                        if (inner is ObjectDisposedException) return;
                        EnqueueError(targetPort, $"Send failed ({targetHost}:{targetPort}): {inner?.Message ?? "Unknown error"}");
                    }
                    else if (_mainThreadQueue.Count < 256)
                    {
                        _mainThreadQueue.Enqueue(new UdpMessageEvent
                        {
                            port = targetPort,
                            remoteEndPoint = $"{targetHost}:{targetPort}",
                            rawPayload = payload,
                            command = safeCmd,
                            detail = safeDetail,
                            receivedAtUtc = DateTime.UtcNow.ToString("HH:mm:ss"),
                            isOutgoing = true
                        });
                    }
                });
            }
            catch (Exception ex)
            {
                EnqueueError(targetPort, $"Send failed ({targetHost}:{targetPort}): {ex.Message}");
            }
        }

        private void ReceiveLoop(int port, UdpClient client)
        {
            var remoteEp = new IPEndPoint(IPAddress.Any, 0);

            while (!_stopRequested)
            {
                try
                {
                    byte[] data = client.Receive(ref remoteEp);
                    if (data == null || data.Length == 0)
                    {
                        if (_mainThreadQueue.Count < 256)
                        {
                            _mainThreadQueue.Enqueue(new UdpMessageEvent
                            {
                                port = port,
                                remoteEndPoint = remoteEp.ToString(),
                                rawPayload = string.Empty,
                                command = "EMPTY",
                                detail = "Empty UDP datagram ignored.",
                                receivedAtUtc = DateTime.UtcNow.ToString("HH:mm:ss"),
                                isMalformed = true
                            });
                        }
                        continue;
                    }

                    int byteCount = Math.Min(data.Length, 2048);
                    string text = Encoding.UTF8.GetString(data, 0, byteCount).Trim();
                    UdpMessageEvent evt = ParsePayload(port, remoteEp.ToString(), text);
                    if (_mainThreadQueue.Count < 256)
                    {
                        _mainThreadQueue.Enqueue(evt);
                    }
                }
                catch (SocketException sex)
                {
                    if (_stopRequested) break;
                    if (sex.SocketErrorCode == SocketError.TimedOut ||
                        sex.SocketErrorCode == SocketError.Interrupted)
                    {
                        continue;
                    }

                    EnqueueError(port, $"Socket error ({sex.SocketErrorCode}): {sex.Message}");
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    if (_stopRequested) break;
                    EnqueueError(port, $"Receive error: {ex.Message}");
                }
            }
        }

        private UdpMessageEvent ParsePayload(int port, string remoteEndPoint, string raw)
        {
            var evt = new UdpMessageEvent
            {
                port = port,
                remoteEndPoint = remoteEndPoint,
                rawPayload = raw,
                receivedAtUtc = DateTime.UtcNow.ToString("HH:mm:ss")
            };

            if (string.IsNullOrWhiteSpace(raw))
            {
                evt.command = "MALFORMED";
                evt.detail = "Blank payload.";
                evt.isMalformed = true;
                return evt;
            }

            if (raw.StartsWith("{"))
            {
                try
                {
                    var parsed = JsonUtility.FromJson<UdpJsonCommand>(raw);
                    if (parsed == null || string.IsNullOrWhiteSpace(parsed.command))
                    {
                        evt.command = "MALFORMED_JSON";
                        evt.detail = "JSON missing 'command' field.";
                        evt.isMalformed = true;
                        return evt;
                    }

                    evt.command = parsed.command.Trim().ToUpperInvariant();
                    evt.detail = !string.IsNullOrWhiteSpace(parsed.detail) ? parsed.detail : (parsed.note ?? string.Empty);
                    return evt;
                }
                catch (Exception ex)
                {
                    evt.command = "MALFORMED_JSON";
                    evt.detail = $"Invalid JSON: {ex.Message}";
                    evt.isMalformed = true;
                    return evt;
                }
            }

            int colonIdx = raw.IndexOf(':');
            if (colonIdx > 0)
            {
                evt.command = raw.Substring(0, colonIdx).Trim().ToUpperInvariant();
                evt.detail = raw.Substring(colonIdx + 1).Trim();
            }
            else
            {
                evt.command = raw.ToUpperInvariant();
                evt.detail = string.Empty;
            }

            return evt;
        }

        private void EnqueueError(int port, string message)
        {
            if (_mainThreadQueue.Count >= 256) return;
            _mainThreadQueue.Enqueue(new UdpMessageEvent
            {
                port = port,
                remoteEndPoint = "N/A",
                rawPayload = string.Empty,
                command = "ERROR",
                detail = message,
                receivedAtUtc = DateTime.UtcNow.ToString("HH:mm:ss"),
                isError = true
            });
        }

        private void Update()
        {
            if (continuousStreamEnabled)
            {
                _streamTimer += Time.unscaledDeltaTime;
                if (_streamTimer >= Mathf.Max(0.25f, streamIntervalSeconds))
                {
                    _streamTimer = 0f;
                    SendTelemetrySnapshot("TELEMETRY");
                }
            }

            // Drain queue safely on the Unity main thread
            int processedThisFrame = 0;
            while (processedThisFrame < 32 && _mainThreadQueue.TryDequeue(out UdpMessageEvent evt))
            {
                processedThisFrame++;
                if (evt.isError || evt.isMalformed)
                {
                    TotalErrorCount++;
                }
                else if (evt.isOutgoing)
                {
                    TotalPacketsSent++;
                }
                else
                {
                    TotalPacketsReceived++;
                    HandleMainThreadCommand(evt);
                }

                OnUdpEventProcessed?.Invoke(evt);
            }
        }

        private void HandleMainThreadCommand(UdpMessageEvent evt)
        {
            switch (evt.command)
            {
                case "NOTE":
                    LastTelemetryNote = string.IsNullOrWhiteSpace(evt.detail) ? "(empty note)" : evt.detail;
                    break;
                case "PING":
                    LastTelemetryNote = $"PING received on port {evt.port} at {evt.receivedAtUtc}";
                    break;
                case "TELEMETRY":
                case "SHOT":
                case "STATE":
                    break;
                case "START":
                    sessionManager?.StartSession();
                    break;
                case "PAUSE":
                    sessionManager?.PauseSession();
                    break;
                case "RESUME":
                    sessionManager?.ResumeSession();
                    break;
                case "END":
                    sessionManager?.EndSession(SessionEndReason.UserEnded);
                    break;
                default:
                    LastTelemetryNote = $"[{evt.port}] {evt.command} {evt.detail}".Trim();
                    break;
            }
        }
    }
}
