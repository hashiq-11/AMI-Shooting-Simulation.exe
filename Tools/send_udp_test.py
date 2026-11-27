#!/usr/bin/env python3
"""
UDP telemetry test tool for the AMI Shooting Simulation Unity app.
Continuously streams packets to Unity (ports 5005/5006), and can optionally bind
an external UDP listener socket (--listen-port) to display packets sent OUT by Unity.
"""

import argparse
import json
import socket
import threading
import time

HOST = "127.0.0.1"
BURST_MESSAGES = [
    (5005, "PING"),
    (5006, "NOTE:Range telemetry online"),
    (5005, json.dumps({"command": "NOTE", "detail": "JSON payload on port 5005"})),
    (5006, "{invalid_json_test"),
    (5005, "   "),
]


def send_packet(sock: socket.socket, host: str, port: int, payload: str) -> None:
    sock.sendto(payload.encode("utf-8"), (host, port))
    print(f"[PY -> UNITY] {host}:{port} | {payload}")


def listen_loop(bind_port: int, stop_event: threading.Event) -> None:
    rx_sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    rx_sock.settimeout(0.5)
    rx_sock.bind(("0.0.0.0", bind_port))
    print(f"[LISTENING] Receiving outbound Unity UDP telemetry on 0.0.0.0:{bind_port}...")
    try:
        while not stop_event.is_set():
            try:
                data, addr = rx_sock.recvfrom(4096)
                text = data.decode("utf-8", errors="replace").strip()
                print(f"[UNITY -> PY] from {addr[0]}:{addr[1]} -> :{bind_port} | {text}")
            except socket.timeout:
                continue
    finally:
        rx_sock.close()


def main() -> None:
    parser = argparse.ArgumentParser(description="Bidirectional UDP telemetry test tool for AMI Shooting Simulation.")
    parser.add_argument("--host", default=HOST, help="Target Unity host IP (default: 127.0.0.1)")
    parser.add_argument("--interval", type=float, default=1.0, help="Seconds between outbound test packets (default: 1.0)")
    parser.add_argument("--once", action="store_true", help="Send a single 5-packet validation burst and exit")
    parser.add_argument("--listen-port", type=int, default=0, help="Optional local UDP port to receive packets sent BY Unity (e.g. 5007)")
    args = parser.parse_args()

    stop_event = threading.Event()
    listener_thread = None
    if args.listen_port > 0:
        listener_thread = threading.Thread(target=listen_loop, args=(args.listen_port, stop_event), daemon=True)
        listener_thread.start()

    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    try:
        if args.once:
            for port, payload in BURST_MESSAGES:
                send_packet(sock, args.host, port, payload)
                time.sleep(0.25)
            if args.listen_port > 0:
                print("Listening for 5 seconds before exit...")
                time.sleep(5)
            return

        print(f"Streaming continuous UDP packets to {args.host}:5005/5006 every {args.interval:.2f}s (Ctrl+C to stop)...")
        seq = 1
        while True:
            port = 5005 if seq % 2 == 1 else 5006
            cmd = "PING" if seq % 3 != 0 else "NOTE"
            payload = json.dumps({
                "command": cmd,
                "detail": f"External stream packet #{seq} on port {port}"
            })
            send_packet(sock, args.host, port, payload)
            seq += 1
            time.sleep(max(0.1, args.interval))
    except KeyboardInterrupt:
        print("\nStopped UDP telemetry test.")
    finally:
        stop_event.set()
        if listener_thread is not None:
            listener_thread.join(timeout=1.0)
        sock.close()


if __name__ == "__main__":
    main()
