#!/usr/bin/env python3
"""
Orolda Omon Qolish — Yengil Global Internet UDP Relay Server.
Har xil shahar va mobil 4G/5G internetdan bir xil Xona Kodi orqali ulanish uchun.
Ishga tushirish: python relay_server.py
"""
import socket
import sys
import time

PORT = int(sys.argv[1]) if len(sys.argv) > 1 else 7779
HEADER_LEN = 8  # b'RL' + 6-char room code
PEER_TTL = 22.0


def main() -> None:
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    sock.bind(("0.0.0.0", PORT))
    sock.settimeout(1.0)
    rooms: dict[str, dict[tuple[str, int], float]] = {}
    last_prune = time.time()

    print(f"[Relay] Orolda Omon Qolish UDP Relay Server port {PORT} da ishga tushdi...")
    try:
        while True:
            now = time.time()
            if now - last_prune >= 5.0:
                last_prune = now
                for code in list(rooms.keys()):
                    peers = rooms[code]
                    for addr in [a for a, ts in peers.items() if now - ts > PEER_TTL]:
                        del peers[addr]
                    if not peers:
                        del rooms[code]

            try:
                data, sender = sock.recvfrom(4096)
            except socket.timeout:
                continue

            if len(data) <= HEADER_LEN or data[0:2] != b"RL":
                continue

            room_code = data[2:8].decode("ascii", errors="ignore")
            peers = rooms.setdefault(room_code, {})
            peers[sender] = now

            for peer_addr in list(peers.keys()):
                if peer_addr != sender:
                    try:
                        sock.sendto(data, peer_addr)
                    except OSError:
                        pass
    except KeyboardInterrupt:
        print("\n[Relay] Server to'xtatildi.")
    finally:
        sock.close()


if __name__ == "__main__":
    main()
