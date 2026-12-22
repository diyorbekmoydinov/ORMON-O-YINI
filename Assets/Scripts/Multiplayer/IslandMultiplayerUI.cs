using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Online Ko'p O'yinchili Xona va Ovozli Suhbat (Lobby) Oynasi — [F9].
/// Wi-Fi / Hotspot orqali 1-bosishda ulanish, Internet Xona Kodi, Mikrofon sinovi va Chat.
/// </summary>
public class IslandMultiplayerUI : MonoBehaviour
{
    public static IslandMultiplayerUI Instance { get; private set; }
    public static bool IsOpen => Instance != null && Instance.isOpen;

    public bool isOpen;

    private int activeTab; // 0 = Wi-Fi / Mahalliy, 1 = Internet Xona Kodi
    private string nameInput = "O'yinchi";
    private string roomNameInput = "Orol Xonasi";
    private string directIpInput = "192.168.1.10";
    private string directPortInput = "7777";
    private string relayIpInput = "127.0.0.1";
    private string relayPortInput = "7779";
    private string roomCodeInput = "OROL01";
    private string chatInput = "";
    private Vector2 chatScroll;

    private Texture2D solidTex;
    private GUIStyle titleStyle;
    private GUIStyle sectionStyle;
    private GUIStyle labelStyle;
    private GUIStyle pillStyle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandMultiplayerUI");
        obj.AddComponent<IslandMultiplayerUI>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void Start()
    {
        solidTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        solidTex.SetPixel(0, 0, Color.white);
        solidTex.Apply();

        if (IslandMultiplayerManager.Instance != null)
        {
            nameInput = IslandMultiplayerManager.Instance.LocalPlayerName;
            relayIpInput = IslandMultiplayerManager.Instance.RelayAddress;
            roomCodeInput = IslandMultiplayerManager.Instance.RoomCode;
            directIpInput = IslandMultiplayerManager.Instance.LocalLanIp;
        }
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (solidTex != null) Destroy(solidTex);
    }

    public void ToggleOpen()
    {
        SetOpen(!isOpen);
    }

    public void SetOpen(bool open)
    {
        isOpen = open;
        if (open)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            IslandVoiceChat.Instance?.EnsureMicrophoneStarted();
        }
        else if (!IslandDemoMenuManager.IsMenuOpen && !IslandMobileControls.IsMobileUIActive && !IslandWorldMap.IsMapOpen)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    void Update()
    {
        bool f9Pressed = false;
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.f9Key.wasPressedThisFrame) f9Pressed = true;
#endif
        if (Input.GetKeyDown(KeyCode.F9)) f9Pressed = true;

        if (f9Pressed && !IslandDemoMenuManager.IsMenuOpen)
        {
            ToggleOpen();
        }
    }

    private void EnsureStyles()
    {
        if (titleStyle != null) return;

        titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 19,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        titleStyle.normal.textColor = new Color(0.98f, 0.85f, 0.35f);

        sectionStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold
        };
        sectionStyle.normal.textColor = new Color(0.45f, 0.90f, 1.0f);

        labelStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            wordWrap = true
        };
        labelStyle.normal.textColor = Color.white;

        pillStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold
        };
        pillStyle.normal.textColor = Color.white;
    }

    void OnGUI()
    {
        if (solidTex == null || IslandDemoMenuManager.IsMenuOpen) return;
        EnsureStyles();

        if (!isOpen)
        {
            DrawTopRightStatusPill();
            return;
        }

        DrawLobbyWindow();
    }

    private void DrawTopRightStatusPill()
    {
        if (IslandMobileControls.IsMobileUIActive || IslandZombieHorrorZone.IsCinemaHudHidden) return;

        var net = IslandMultiplayerManager.Instance;
        var voice = IslandVoiceChat.Instance;
        bool online = net != null && net.IsConnectedOrHost;
        int count = net != null ? net.ConnectedCount : 1;
        string micIcon = (voice == null || voice.IsMuted) ? "🔇" : (voice.IsTransmitting ? "🔊" : "🎤");

        string label = online ? $"🟢 {count} kishi | {micIcon} [F9]" : "🌐 Online [F9]";
        Rect pillRect = new Rect(Screen.width - 176f, 14f, 162f, 34f);
        GUI.color = online ? new Color(0.08f, 0.32f, 0.18f, 0.86f) : new Color(0.05f, 0.10f, 0.16f, 0.78f);
        GUI.DrawTexture(pillRect, solidTex);
        GUI.color = Color.white;

        if (GUI.Button(pillRect, label, pillStyle))
        {
            SetOpen(true);
        }
    }

    private void DrawLobbyWindow()
    {
        var net = IslandMultiplayerManager.Instance;
        var voice = IslandVoiceChat.Instance;
        if (net == null) return;

        float w = Mathf.Min(700f, Screen.width - 30f);
        float h = Mathf.Min(560f, Screen.height - 30f);
        float x = (Screen.width - w) * 0.5f;
        float y = (Screen.height - h) * 0.5f;

        GUI.color = new Color(0.04f, 0.07f, 0.11f, 0.94f);
        GUI.DrawTexture(new Rect(x, y, w, h), solidTex);
        GUI.color = new Color(0.95f, 0.76f, 0.25f, 0.85f);
        GUI.DrawTexture(new Rect(x, y, w, 3f), solidTex);
        GUI.color = Color.white;

        GUILayout.BeginArea(new Rect(x + 18f, y + 14f, w - 36f, h - 28f));

        bool mob = Application.isMobilePlatform;
        // Sarlavha + Yopish / Mobil tugmalari:
        GUILayout.BeginHorizontal();
        GUILayout.Label("🌐 OROLDA OMON QOLISH — ONLINE & OVOZLI ALOQA", titleStyle);
        if (!mob && GUILayout.Button(IslandMobileControls.IsMobileUIActive ? "📱 Mobil UI: YOQIQ [F8]" : "📱 Mobil UI: O'CHIQ [F8]", GUILayout.Width(165f), GUILayout.Height(28f)))
        {
            IslandMobileControls.Instance?.ToggleMobileMode();
        }
        if (GUILayout.Button(mob ? "✖ Yopish" : "✖ Yopish [F9]", GUILayout.Width(mob ? 120f : 105f), GUILayout.Height(mob ? 38f : 28f)))
        {
            SetOpen(false);
        }
        GUILayout.EndHorizontal();

        GUILayout.Space(6f);
        GUILayout.Label($"Holat: {net.StatusMessage}   |   Sizning IP: {net.LocalLanIp}", labelStyle);

        // Ism sozlamasi:
        GUILayout.BeginHorizontal();
        GUILayout.Label("Ismingiz:", sectionStyle, GUILayout.Width(72f));
        nameInput = GUILayout.TextField(nameInput, 20, GUILayout.Width(190f));
        if (GUILayout.Button("Saqlash", GUILayout.Width(80f)))
        {
            net.SetPlayerName(nameInput);
        }
        GUILayout.FlexibleSpace();
        if (net.IsConnectedOrHost && GUILayout.Button("🚪 Xonadan Chiqish", GUILayout.Width(145f)))
        {
            net.Disconnect();
        }
        GUILayout.EndHorizontal();

        GUILayout.Space(8f);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(activeTab == 0 ? "▶ 1. Wi-Fi / Mahalliy Tarmoq" : "1. Wi-Fi / Mahalliy Tarmoq", GUILayout.Height(28f))) activeTab = 0;
        if (GUILayout.Button(activeTab == 1 ? "▶ 2. Internet (Xona Kodi)" : "2. Internet (Xona Kodi)", GUILayout.Height(28f))) activeTab = 1;
        GUILayout.EndHorizontal();

        GUILayout.Space(6f);
        if (activeTab == 0) DrawLanTab(net);
        else DrawRelayTab(net);

        GUILayout.Space(8f);
        DrawVoicePanel(voice);

        GUILayout.Space(8f);
        DrawPlayersAndChat(net);

        GUILayout.EndArea();
    }

    private void DrawLanTab(IslandMultiplayerManager net)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label("Xona nomi:", labelStyle, GUILayout.Width(78f));
        roomNameInput = GUILayout.TextField(roomNameInput, 24, GUILayout.Width(180f));
        if (GUILayout.Button("🏠 Xona Yaratish (Host)", GUILayout.Height(26f)))
        {
            net.SetPlayerName(nameInput);
            net.StartHost(IslandNetProtocol.DefaultGamePort, roomNameInput);
        }
        GUILayout.EndHorizontal();

        GUILayout.Space(4f);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Do'st IP:", labelStyle, GUILayout.Width(65f));
        directIpInput = GUILayout.TextField(directIpInput, 32, GUILayout.Width(145f));
        GUILayout.Label("Port:", labelStyle, GUILayout.Width(36f));
        directPortInput = GUILayout.TextField(directPortInput, 6, GUILayout.Width(58f));
        if (GUILayout.Button("🔗 IP ga Ulanish", GUILayout.Width(120f)))
        {
            net.SetPlayerName(nameInput);
            int p = int.TryParse(directPortInput, out int parsed) ? parsed : IslandNetProtocol.DefaultGamePort;
            net.JoinDirect(directIpInput, p);
        }
        GUILayout.EndHorizontal();

        GUILayout.Label($"Wi-Fi / Hotspotdagi xonalar ({net.DiscoveredLanRooms.Count} ta):", sectionStyle);
        if (net.DiscoveredLanRooms.Count == 0)
        {
            GUILayout.Label("  Hozircha yaqin xonalar ko'rinmadi — do'stingiz 'Xona Yaratish' bossa shu yerda chiqadi.", labelStyle);
        }
        else
        {
            for (int i = 0; i < net.DiscoveredLanRooms.Count; i++)
            {
                var room = net.DiscoveredLanRooms[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label($"  • {room.RoomName} ({room.IpAddress}:{room.GamePort}) — {room.PlayerCount} kishi", labelStyle);
                if (GUILayout.Button("▶ Qo'shilish", GUILayout.Width(110f)))
                {
                    net.SetPlayerName(nameInput);
                    net.JoinDirect(room.IpAddress, room.GamePort);
                }
                GUILayout.EndHorizontal();
            }
        }
    }

    private void DrawRelayTab(IslandMultiplayerManager net)
    {
        GUILayout.Label("Har xil shahar/internet (4G/5G) dan o'ynash uchun Relay server manzili va bir xil Xona Kodini kiriting:", labelStyle);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Relay IP:", labelStyle, GUILayout.Width(64f));
        relayIpInput = GUILayout.TextField(relayIpInput, 48, GUILayout.Width(165f));
        GUILayout.Label("Port:", labelStyle, GUILayout.Width(36f));
        relayPortInput = GUILayout.TextField(relayPortInput, 6, GUILayout.Width(58f));
        GUILayout.Label("Kod:", labelStyle, GUILayout.Width(34f));
        roomCodeInput = GUILayout.TextField(roomCodeInput, 6, GUILayout.Width(80f));
        if (GUILayout.Button("🌐 Xonaga Kirish", GUILayout.Width(128f)))
        {
            net.SetPlayerName(nameInput);
            int p = int.TryParse(relayPortInput, out int parsed) ? parsed : IslandNetProtocol.DefaultRelayPort;
            net.JoinRelayRoom(relayIpInput, p, roomCodeInput);
        }
        GUILayout.EndHorizontal();
    }

    private void DrawVoicePanel(IslandVoiceChat voice)
    {
        if (voice == null) return;
        GUILayout.Label($"🎤 OVOZLI ALOQA ({voice.MicStatusText})", sectionStyle);

        GUILayout.BeginHorizontal();
        if (GUILayout.Button(voice.IsMuted ? "🔇 Mikrofon: O'CHIQ" : "🎤 Mikrofon: YOQIQ", GUILayout.Width(155f), GUILayout.Height(28f)))
        {
            voice.ToggleMute();
        }
        if (GUILayout.Button(voice.IsProximity3D ? "🔊 Ovoz: 3D Yaqinlik" : "📻 Ovoz: Butun Orol", GUILayout.Width(165f), GUILayout.Height(28f)))
        {
            voice.ToggleProximityMode();
        }
        if (GUILayout.Button(voice.IsLoopbackTest ? "🎧 Sinov: YOQIQ" : "🎧 Mikrofonni Sinash", GUILayout.Width(160f), GUILayout.Height(28f)))
        {
            voice.ToggleLoopbackTest();
        }
        GUILayout.EndHorizontal();

        Rect barBg = GUILayoutUtility.GetRect(10f, 10f);
        GUI.color = new Color(0.12f, 0.16f, 0.22f, 1f);
        GUI.DrawTexture(barBg, solidTex);
        GUI.color = voice.IsTransmitting ? new Color(0.22f, 0.95f, 0.42f, 1f) : new Color(0.25f, 0.72f, 0.92f, 0.85f);
        GUI.DrawTexture(new Rect(barBg.x, barBg.y, barBg.width * Mathf.Clamp01(voice.CurrentMicLevel), barBg.height), solidTex);
        GUI.color = Color.white;
    }

    private void DrawPlayersAndChat(IslandMultiplayerManager net)
    {
        GUILayout.BeginHorizontal();
        GUILayout.BeginVertical(GUILayout.Width(210f));
        GUILayout.Label($"👥 O'yinchilar ({net.ConnectedCount}/16):", sectionStyle);
        bool selfTalk = IslandVoiceChat.Instance != null && IslandVoiceChat.Instance.IsTransmitting;
        GUILayout.Label(selfTalk ? $"  🔊 {net.LocalPlayerName} (Siz)" : $"  • {net.LocalPlayerName} (Siz)", labelStyle);
        foreach (var kv in net.RemoteAvatars)
        {
            if (kv.Value == null) continue;
            string sp = kv.Value.IsSpeaking ? "🔊 " : "• ";
            GUILayout.Label($"  {sp}{kv.Value.PlayerName}", labelStyle);
        }
        GUILayout.EndVertical();

        GUILayout.BeginVertical();
        GUILayout.Label("💬 Tezkor Chat:", sectionStyle);
        chatScroll = GUILayout.BeginScrollView(chatScroll, GUILayout.Height(110f));
        for (int i = 0; i < net.ChatMessages.Count; i++)
        {
            GUILayout.Label(net.ChatMessages[i], labelStyle);
        }
        GUILayout.EndScrollView();

        GUILayout.BeginHorizontal();
        chatInput = GUILayout.TextField(chatInput, 100);
        if (GUILayout.Button("Yuborish", GUILayout.Width(85f)))
        {
            net.SendChatMessage(chatInput);
            chatInput = "";
        }
        GUILayout.EndHorizontal();
        GUILayout.EndVertical();
        GUILayout.EndHorizontal();
    }
}
