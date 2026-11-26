"""
Multi-port UDP test sender for AMI 3D Shooting Simulation.
Sends valid plain-text, JSON, and intentionally malformed packets across ports 5005 and 5006
to demonstrate non-blocking reception on background threads.
"""
import json
import socket
import time

HOST = "127.0.0.1"
MESSAGES = [
    (5005, "PING"),
    (5006, "NOTE:Range telemetry online"),
    (5005, json.dumps({"command": "NOTE", "detail": "JSON payload on port 5005"})),
    (5006, "{invalid_json_test"),
    (5005, "   "),
]


def main() -> None:
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    try:
        for port, payload in MESSAGES:
            sock.sendto(payload.encode("utf-8"), (HOST, port))
            print(f"Sent to {HOST}:{port} -> {payload!r}")
            time.sleep(0.35)
    finally:
        sock.close()


if __name__ == "__main__":
    main()
