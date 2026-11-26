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
    /// Listens on multiple configured UDP ports using dedicated background threads so waiting
    /// for network packets never blocks the Unity main thread. Marshals events safely to Update().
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

        [Header("UDP Configuration")]
        [SerializeField] private int[] listenPorts = { 5005, 5006 };
        [SerializeField] private bool startOnEnable = true;

        [Header("Optional Session Integration")]
        [SerializeField] private SessionManager sessionManager;

        public IReadOnlyList<int> ConfiguredPorts => listenPorts;
        public bool IsListening { get; private set; }
        public int TotalPacketsReceived { get; private set; }
        public int TotalErrorCount { get; private set; }
        public string LastTelemetryNote { get; private set; } = "No external UDP notes yet.";

        public event Action<UdpMessageEvent> OnUdpEventProcessed;

        private readonly ConcurrentQueue<UdpMessageEvent> _mainThreadQueue = new ConcurrentQueue<UdpMessageEvent>();
        private readonly List<UdpClient> _clients = new List<UdpClient>();
        private readonly List<Thread> _threads = new List<Thread>();
        private volatile bool _stopRequested;

        private void OnEnable()
        {
            if (startOnEnable)
            {
                StartListeners();
            }
        }

        private void OnDisable()
        {
            StopListeners();
        }

        private void OnApplicationQuit()
        {
            StopListeners();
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

            // Plain-text format: COMMAND or COMMAND:DETAIL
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
            // Drain queue safely on the Unity main thread
            int processedThisFrame = 0;
            while (processedThisFrame < 32 && _mainThreadQueue.TryDequeue(out UdpMessageEvent evt))
            {
                processedThisFrame++;
                if (evt.isError || evt.isMalformed)
                {
                    TotalErrorCount++;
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
