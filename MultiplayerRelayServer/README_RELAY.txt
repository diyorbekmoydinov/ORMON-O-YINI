OROLDA OMON QOLISH — INTERNET RELAY SERVER QO'LLANMASI
========================================================

1) Bir xil Wi-Fi yoki telefon Hotspot da o'ynash uchun HECH QANDAY SERVER KERAK EMAS!
   - 1-o'yinchi: [F9] -> "Xona Yaratish (Host)" tugmasini bosadi.
   - Boshqa do'stlar (PC yoki Android): [F9] -> topilgan xonada "Qo'shilish" ni bosadi!

2) Har xil shahar / 4G-5G mobil internet orqali Xona Kodi bilan o'ynash uchun:
   - Istalgan server (VPS / Oracle Cloud / AWS / port ochilgan kompyuter) da UDP 7779 portini oching va ishga tushiring:
       python3 relay_server.py
   - O'yin ichida hamma do'stlar [F9] -> "2. Internet (Xona Kodi)" ga o'tib:
       Relay IP: <server IP manzili>
       Port: 7779
       Kod: OROL01 (hamma bir xil 4-6 harfli kod yozadi)
       -> "Xonaga Kirish" tugmasini bosadi!
