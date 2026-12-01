using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;

/// <summary>
/// Orolda Omon Qolish — Ko'p O'yinchili Online Tarmoq Boshqaruvchisi (UDP LAN + Direct IP + Internet Relay).
/// - 16 tagacha o'yinchi birgalikda bitta orolda harakatlanadi, daraxt kesadi, uy quradi va gaplashadi.
/// - Tarmoq paketlari fon oqimida (Thread) o'qiladi va Update() da xavfsiz asosiy oqimga uzatiladi.
/// </summary>
public class IslandMultiplayerManager : MonoBehaviour
{
    public enum NetSessionMode
    {
        Offline = 0,
        Host = 1,
        Client = 2,
        RelayRoom = 3
    }

    public class LanRoomInfo
    {
        public string IpAddress;
        public int GamePort;
        public string RoomName;
        public int PlayerCount;
        public float LastSeenTime;
    }

    private struct IncomingPacket
    {
        public byte[] Data;
        public int Length;
        public IPEndPoint Sender;
    }

    public static IslandMultiplayerManager Instance { get; private set; }

    public NetSessionMode Mode { get; private set; } = NetSessionMode.Offline;
    public bool IsConnectedOrHost => Mode != NetSessionMode.Offline;
    public ushort LocalPeerId { get; private set; } = 1;
    public string LocalPlayerName { get; private set; } = "O'yinchi";
    public string RoomName { get; private set; } = "Orol Xonasi";
    public string RoomCode { get; private set; } = "OROL01";
    public string ServerAddress { get; private set; } = "127.0.0.1";
    public int ServerPort { get; private set; } = IslandNetProtocol.DefaultGamePort;
    public string RelayAddress { get; private set; } = "127.0.0.1";
    public int RelayPort { get; private set; } = IslandNetProtocol.DefaultRelayPort;
    public string StatusMessage { get; private set; } = "Oflayn (Yakka o'yin)";
    public string LocalLanIp { get; private set; } = "127.0.0.1";
    public int ConnectedCount => Mode == NetSessionMode.Offline ? 1 : (remoteAvatars.Count + 1);

    public readonly List<LanRoomInfo> DiscoveredLanRooms = new List<LanRoomInfo>();
    public readonly List<string> ChatMessages = new List<string>();
    public IReadOnlyDictionary<ushort, RemotePlayerAvatar> RemoteAvatars => remoteAvatars;

    private readonly Dictionary<ushort, RemotePlayerAvatar> remoteAvatars = new Dictionary<ushort, RemotePlayerAvatar>();
    private readonly Dictionary<ushort, IPEndPoint> hostPeerEndpoints = new Dictionary<ushort, IPEndPoint>();
    private readonly Dictionary<IPEndPoint, ushort> hostEndpointToPeer = new Dictionary<IPEndPoint, ushort>();
    private readonly Dictionary<ushort, float> peerLastSeen = new Dictionary<ushort, float>();
    private readonly ConcurrentQueue<IncomingPacket> gameRecvQueue = new ConcurrentQueue<IncomingPacket>();
    private readonly ConcurrentQueue<IncomingPacket> discoveryRecvQueue = new ConcurrentQueue<IncomingPacket>();
    private readonly List<ushort> pruneBuffer = new List<ushort>(16);

    private UdpClient gameUdp;
    private UdpClient discoveryUdp;
    private Thread gameRecvThread;
    private Thread discoveryRecvThread;
    private volatile bool runningThreads;
    private IPEndPoint remoteTargetEndpoint;
    private ushort nextHostAssignId = 2;

    private float stateSendTimer;
    private float beaconTimer;
    private float heartbeatTimer;
    private float timeSyncTimer;

    private readonly MemoryStream writeStream = new MemoryStream(512);
    private BinaryWriter writer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandMultiplayerManager");
        obj.AddComponent<IslandMultiplayerManager>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        writer = new BinaryWriter(writeStream);
        LocalPlayerName = PlayerPrefs.GetString("Island_NetPlayerName", $"O'yinchi_{UnityEngine.Random.Range(10, 99)}");
        RelayAddress = PlayerPrefs.GetString("Island_RelayIp", "127.0.0.1");
        RoomCode = PlayerPrefs.GetString("Island_RoomCode", "OROL01");
        LocalLanIp = ResolveLocalIpv4();
    }

    void Start()
    {
        StartDiscoveryListener();
    }

    void OnApplicationQuit()
    {
        Disconnect();
        StopDiscoveryListener();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        Disconnect();
        StopDiscoveryListener();
        writer?.Dispose();
        writeStream.Dispose();
    }

    public void SetPlayerName(string newName)
    {
        if (string.IsNullOrWhiteSpace(newName)) return;
        LocalPlayerName = newName.Trim();
        if (LocalPlayerName.Length > 20) LocalPlayerName = LocalPlayerName.Substring(0, 20);
        PlayerPrefs.SetString("Island_NetPlayerName", LocalPlayerName);
        PlayerPrefs.Save();
    }

    public void StartHost(int port = IslandNetProtocol.DefaultGamePort, string roomName = null)
    {
        Disconnect();
        LocalLanIp = ResolveLocalIpv4();
        RoomName = string.IsNullOrWhiteSpace(roomName) ? $"{LocalPlayerName} Oroli" : roomName.Trim();
        ServerPort = port;
        LocalPeerId = 1;
        nextHostAssignId = 2;

        try
        {
            gameUdp = new UdpClient(port) { EnableBroadcast = true };
            Mode = NetSessionMode.Host;
            StartGameRecvThread();
            IslandVoiceChat.Instance?.EnsureMicrophoneStarted();
            StatusMessage = $"Xona ochildi! IP: {LocalLanIp}:{port}";
            AddChatLine($"🏠 Xona yaratildi ({LocalLanIp}:{port})");
        }
        catch (Exception ex)
        {
            StatusMessage = $"Port {port} band: {ex.Message}";
            Disconnect();
        }
    }

    public void JoinDirect(string ip, int port = IslandNetProtocol.DefaultGamePort)
    {
        if (string.IsNullOrWhiteSpace(ip))
        {
            StatusMessage = "IP manzilni kiriting!";
            return;
        }

        Disconnect();
        ServerAddress = ip.Trim();
        ServerPort = port;

        if (!TryResolveEndpoint(ServerAddress, port, out remoteTargetEndpoint))
        {
            StatusMessage = $"Manzil topilmadi: {ServerAddress}";
            return;
        }

        try
        {
            gameUdp = new UdpClient(0);
            Mode = NetSessionMode.Client;
            LocalPeerId = 0;
            StartGameRecvThread();
            SendJoinRequest();
            IslandVoiceChat.Instance?.EnsureMicrophoneStarted();
            StatusMessage = $"Ulanilmoqda: {ServerAddress}:{port}...";
            AddChatLine($"🔗 {ServerAddress}:{port} ga ulanilmoqda...");
        }
        catch (Exception ex)
        {
            StatusMessage = $"Ulanish xatosi: {ex.Message}";
            Disconnect();
        }
    }

    public void JoinRelayRoom(string relayIp, int relayPort, string roomCode)
    {
        if (string.IsNullOrWhiteSpace(relayIp))
        {
            StatusMessage = "Relay server IP kiriting!";
            return;
        }

        Disconnect();
        RelayAddress = relayIp.Trim();
        RelayPort = relayPort;
        RoomCode = IslandNetProtocol.NormalizeRoomCode(roomCode);
        PlayerPrefs.SetString("Island_RelayIp", RelayAddress);
        PlayerPrefs.SetString("Island_RoomCode", RoomCode);
        PlayerPrefs.Save();

        if (!TryResolveEndpoint(RelayAddress, relayPort, out remoteTargetEndpoint))
        {
            StatusMessage = $"Relay server topilmadi: {RelayAddress}";
            return;
        }

        try
        {
            gameUdp = new UdpClient(0);
            Mode = NetSessionMode.RelayRoom;
            LocalPeerId = (ushort)UnityEngine.Random.Range(2, 60000);
            StartGameRecvThread();
            SendJoinRequest();
            IslandVoiceChat.Instance?.EnsureMicrophoneStarted();
            StatusMessage = $"Internet Xona: {RoomCode} ({RelayAddress}:{relayPort})";
            AddChatLine($"🌐 Xona kodi '{RoomCode}' ga kirdingiz");
        }
        catch (Exception ex)
        {
            StatusMessage = $"Relay xatosi: {ex.Message}";
            Disconnect();
        }
    }

    public void Disconnect()
    {
        if (Mode != NetSessionMode.Offline && gameUdp != null && LocalPeerId != 0)
        {
            SendSimplePacket(NetMsgType.PlayerLeft);
        }

        runningThreads = false;
        try { gameUdp?.Close(); } catch { }
        try { gameUdp?.Dispose(); } catch { }
        gameUdp = null;
        remoteTargetEndpoint = null;

        Mode = NetSessionMode.Offline;
        LocalPeerId = 1;
        hostPeerEndpoints.Clear();
        hostEndpointToPeer.Clear();
        peerLastSeen.Clear();

        foreach (var kv in remoteAvatars)
        {
            if (kv.Value != null) Destroy(kv.Value.gameObject);
        }
        remoteAvatars.Clear();

        while (gameRecvQueue.TryDequeue(out _)) { }
        StatusMessage = "Oflayn (Yakka o'yin)";
    }

    public void UpdateAllAvatarsProximity(bool proximity3D)
    {
        foreach (var kv in remoteAvatars)
        {
            if (kv.Value != null) kv.Value.SetSpatialProximityMode(proximity3D);
        }
    }

    public void NotifyLocalTreeChop(Vector3 treePos, int damage)
    {
        if (Mode == NetSessionMode.Offline || LocalPeerId == 0) return;

        ResetWriter();
        IslandNetProtocol.WriteHeader(writer, NetMsgType.TreeChop, LocalPeerId);
        IslandNetProtocol.WriteVector3(writer, treePos);
        writer.Write(damage);
        SendPayloadFromWriter();
    }

    public void NotifyLocalBuildPlaced(int pieceType, Vector3 pos, Quaternion rot)
    {
        if (Mode == NetSessionMode.Offline || LocalPeerId == 0) return;

        ResetWriter();
        IslandNetProtocol.WriteHeader(writer, NetMsgType.BuildPlace, LocalPeerId);
        writer.Write((byte)Mathf.Clamp(pieceType, 0, 20));
        IslandNetProtocol.WriteVector3(writer, pos);
        IslandNetProtocol.WriteQuaternion(writer, rot);
        SendPayloadFromWriter();
    }

    public void SendLocalVoiceFrame(byte[] mulawData, int length)
    {
        if (Mode == NetSessionMode.Offline || LocalPeerId == 0 || mulawData == null || length <= 0) return;

        ResetWriter();
        IslandNetProtocol.WriteHeader(writer, NetMsgType.VoiceFrame, LocalPeerId);
        writer.Write((ushort)length);
        writer.Write(mulawData, 0, length);
        SendPayloadFromWriter();
    }

    public void SendChatMessage(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        string clean = text.Trim();
        if (clean.Length > 110) clean = clean.Substring(0, 110);

        AddChatLine($"{LocalPlayerName}: {clean}");
        if (Mode == NetSessionMode.Offline || LocalPeerId == 0) return;

        ResetWriter();
        IslandNetProtocol.WriteHeader(writer, NetMsgType.ChatText, LocalPeerId);
        IslandNetProtocol.WriteShortString(writer, LocalPlayerName, 24);
        IslandNetProtocol.WriteShortString(writer, clean, 120);
        SendPayloadFromWriter();
    }

    void Update()
    {
        DrainDiscoveryPackets();
        PruneStaleLanRooms();

        if (Mode == NetSessionMode.Offline) return;

        DrainGamePackets();
        PruneTimedOutPeers();

        float dt = Time.deltaTime;
        stateSendTimer += dt;
        if (stateSendTimer >= 0.05f) // 20 Hz sinxronizatsiya
        {
            stateSendTimer = 0f;
            if (LocalPeerId != 0) SendLocalPlayerState();
        }

        heartbeatTimer += dt;
        if (heartbeatTimer >= 2.0f)
        {
            heartbeatTimer = 0f;
            if (Mode == NetSessionMode.Client && LocalPeerId == 0) SendJoinRequest();
            else if (LocalPeerId != 0) SendSimplePacket(Mode == NetSessionMode.RelayRoom ? NetMsgType.JoinRequest : NetMsgType.Heartbeat);
        }

        if (Mode == NetSessionMode.Host)
        {
            beaconTimer += dt;
            if (beaconTimer >= 1.5f)
            {
                beaconTimer = 0f;
                BroadcastLanDiscoveryBeacon();
            }

            timeSyncTimer += dt;
            if (timeSyncTimer >= 5.0f)
            {
                timeSyncTimer = 0f;
                SendTimeSync();
            }
        }
    }

    private void SendLocalPlayerState()
    {
        var player = FirstPersonPlayerController.Instance;
        if (player == null) return;

        ResetWriter();
        IslandNetProtocol.WriteHeader(writer, NetMsgType.PlayerState, LocalPeerId);
        IslandNetProtocol.WriteVector3(writer, player.transform.position);
        writer.Write(player.transform.eulerAngles.y);
        writer.Write(player.cameraPitch);

        byte flags = 0;
        if (player.isCrouching) flags |= 1;
        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null && cc.isGrounded) flags |= 2;
        if (player.isSwimming) flags |= 4;
        if (IslandVoiceChat.Instance != null && IslandVoiceChat.Instance.IsTransmitting) flags |= 8;
        writer.Write(flags);
        writer.Write((byte)Mathf.Clamp(player.activeHotbarIndex, 0, 255));

        SendPayloadFromWriter();
    }

    private void SendJoinRequest()
    {
        ResetWriter();
        IslandNetProtocol.WriteHeader(writer, NetMsgType.JoinRequest, LocalPeerId);
        IslandNetProtocol.WriteShortString(writer, LocalPlayerName, 24);
        SendPayloadFromWriter();
    }

    private void SendTimeSync()
    {
        if (DayNightAtmosphereController.Instance == null) return;
        ResetWriter();
        IslandNetProtocol.WriteHeader(writer, NetMsgType.TimeSync, LocalPeerId);
        writer.Write(DayNightAtmosphereController.Instance.timeOfDay);
        SendPayloadFromWriter();
    }

    private void SendSimplePacket(NetMsgType msgType)
    {
        ResetWriter();
        IslandNetProtocol.WriteHeader(writer, msgType, LocalPeerId);
        if (msgType == NetMsgType.JoinRequest)
        {
            IslandNetProtocol.WriteShortString(writer, LocalPlayerName, 24);
        }
        SendPayloadFromWriter();
    }

    private void DrainGamePackets()
    {
        while (gameRecvQueue.TryDequeue(out IncomingPacket pkt))
        {
            HandleIncomingGamePacket(pkt);
        }
    }

    private void HandleIncomingGamePacket(IncomingPacket pkt)
    {
        int offset = 0;
        int len = pkt.Length;
        if (Mode == NetSessionMode.RelayRoom &&
            IslandNetProtocol.TryUnwrapRelayPacket(pkt.Data, pkt.Length, out int relayOff, out int relayLen))
        {
            offset = relayOff;
            len = relayLen;
        }

        using (MemoryStream ms = new MemoryStream(pkt.Data, offset, len, false))
        using (BinaryReader r = new BinaryReader(ms))
        {
            if (!IslandNetProtocol.TryReadHeader(r, len, out NetMsgType type, out ushort senderId)) return;
            if (senderId != 0 && senderId == LocalPeerId) return;

            if (senderId != 0) peerLastSeen[senderId] = Time.time;

            switch (type)
            {
                case NetMsgType.JoinRequest:
                    HandleJoinRequest(r, senderId, pkt.Sender, pkt.Data, offset, len);
                    break;

                case NetMsgType.JoinAccept:
                    HandleJoinAccept(r, senderId);
                    break;

                case NetMsgType.PlayerLeft:
                    RemoveRemotePeer(senderId);
                    break;

                case NetMsgType.Heartbeat:
                    if (Mode == NetSessionMode.Host && senderId != 0)
                    {
                        hostPeerEndpoints[senderId] = pkt.Sender;
                        hostEndpointToPeer[pkt.Sender] = senderId;
                    }
                    break;

                case NetMsgType.PlayerState:
                    HandlePlayerState(r, senderId);
                    ForwardIfHost(senderId, pkt.Data, offset, len);
                    break;

                case NetMsgType.VoiceFrame:
                    HandleVoiceFrame(r, senderId);
                    ForwardIfHost(senderId, pkt.Data, offset, len);
                    break;

                case NetMsgType.TreeChop:
                    Vector3 treePos = IslandNetProtocol.ReadVector3(r);
                    int dmg = r.ReadInt32();
                    ChoppableTree.ApplyNetworkTreeChop(treePos, dmg);
                    ForwardIfHost(senderId, pkt.Data, offset, len);
                    break;

                case NetMsgType.BuildPlace:
                    int pieceType = r.ReadByte();
                    Vector3 bPos = IslandNetProtocol.ReadVector3(r);
                    Quaternion bRot = IslandNetProtocol.ReadQuaternion(r);
                    IslandBaseBuildingSystem.Instance?.PlaceNetworkPiece(pieceType, bPos, bRot);
                    ForwardIfHost(senderId, pkt.Data, offset, len);
                    break;

                case NetMsgType.TimeSync:
                    float netTime = r.ReadSingle();
                    if (DayNightAtmosphereController.Instance != null && Mode != NetSessionMode.Host)
                    {
                        DayNightAtmosphereController.Instance.timeOfDay = netTime;
                    }
                    break;

                case NetMsgType.ChatText:
                    string senderName = IslandNetProtocol.ReadShortString(r);
                    string chatMsg = IslandNetProtocol.ReadShortString(r);
                    AddChatLine($"{senderName}: {chatMsg}");
                    ForwardIfHost(senderId, pkt.Data, offset, len);
                    break;
            }
        }
    }

    private void HandleJoinRequest(BinaryReader r, ushort senderId, IPEndPoint ep, byte[] data, int off, int len)
    {
        string joinerName = IslandNetProtocol.ReadShortString(r);
        if (Mode == NetSessionMode.Host)
        {
            if (remoteAvatars.Count + 1 >= IslandNetProtocol.MaxPlayers) return;
            if (!hostEndpointToPeer.TryGetValue(ep, out ushort assignedId))
            {
                assignedId = nextHostAssignId++;
                if (nextHostAssignId >= 60000) nextHostAssignId = 2;
                hostEndpointToPeer[ep] = assignedId;
                hostPeerEndpoints[assignedId] = ep;
                AddChatLine($"🟢 {joinerName} orolga qo'shildi!");
            }

            peerLastSeen[assignedId] = Time.time;
            EnsureAvatar(assignedId, joinerName);

            // Yangi kirganga o'z ID sini yuborish:
            ResetWriter();
            IslandNetProtocol.WriteHeader(writer, NetMsgType.JoinAccept, LocalPeerId);
            writer.Write(assignedId);
            IslandNetProtocol.WriteShortString(writer, LocalPlayerName, 24);
            SendRawBytesTo(writeStream.GetBuffer(), (int)writeStream.Position, ep);
        }
        else if (Mode == NetSessionMode.RelayRoom && senderId != 0)
        {
            bool isNew = !remoteAvatars.ContainsKey(senderId);
            EnsureAvatar(senderId, joinerName);
            if (isNew)
            {
                AddChatLine($"🟢 {joinerName} xonaga qo'shildi!");
                ResetWriter();
                IslandNetProtocol.WriteHeader(writer, NetMsgType.JoinAccept, LocalPeerId);
                writer.Write(senderId);
                IslandNetProtocol.WriteShortString(writer, LocalPlayerName, 24);
                SendPayloadFromWriter();
            }
        }
    }

    private void HandleJoinAccept(BinaryReader r, ushort senderId)
    {
        ushort targetId = r.ReadUInt16();
        string peerName = IslandNetProtocol.ReadShortString(r);

        if (Mode == NetSessionMode.Client && LocalPeerId == 0)
        {
            LocalPeerId = targetId;
            StatusMessage = $"Ulandi! ({ServerAddress}:{ServerPort})";
            AddChatLine($"✅ Xonaga kirdingiz ({peerName} bilan)");
        }

        if (senderId != 0 && senderId != LocalPeerId)
        {
            EnsureAvatar(senderId, peerName);
        }
    }

    private void HandlePlayerState(BinaryReader r, ushort senderId)
    {
        if (senderId == 0) return;
        Vector3 pos = IslandNetProtocol.ReadVector3(r);
        float yaw = r.ReadSingle();
        float pitch = r.ReadSingle();
        byte flags = r.ReadByte();
        byte hotbar = r.ReadByte();

        RemotePlayerAvatar avatar = EnsureAvatar(senderId, null);
        avatar.ApplyNetworkState(pos, yaw, pitch, flags, hotbar);
    }

    private void HandleVoiceFrame(BinaryReader r, ushort senderId)
    {
        if (senderId == 0) return;
        int byteLen = r.ReadUInt16();
        if (byteLen <= 0 || byteLen > 1024) return;
        byte[] voiceBytes = r.ReadBytes(byteLen);
        RemotePlayerAvatar avatar = EnsureAvatar(senderId, null);
        avatar.PushVoiceFrame(voiceBytes, 0, voiceBytes.Length);
    }

    private RemotePlayerAvatar EnsureAvatar(ushort peerId, string name)
    {
        if (remoteAvatars.TryGetValue(peerId, out RemotePlayerAvatar existing) && existing != null)
        {
            if (!string.IsNullOrWhiteSpace(name)) existing.UpdateName(name);
            return existing;
        }

        Vector3 spawn = FirstPersonPlayerController.Instance != null
            ? FirstPersonPlayerController.Instance.transform.position + Vector3.right * 2f
            : Vector3.zero;
        RemotePlayerAvatar created = RemotePlayerAvatar.Create(peerId, name, spawn);
        remoteAvatars[peerId] = created;
        return created;
    }

    private void RemoveRemotePeer(ushort peerId)
    {
        if (remoteAvatars.TryGetValue(peerId, out RemotePlayerAvatar av))
        {
            if (av != null)
            {
                AddChatLine($"🔴 {av.PlayerName} chiqib ketdi.");
                Destroy(av.gameObject);
            }
            remoteAvatars.Remove(peerId);
        }
        peerLastSeen.Remove(peerId);
        if (hostPeerEndpoints.TryGetValue(peerId, out IPEndPoint ep))
        {
            hostEndpointToPeer.Remove(ep);
            hostPeerEndpoints.Remove(peerId);
        }
    }

    private void PruneTimedOutPeers()
    {
        pruneBuffer.Clear();
        float now = Time.time;
        foreach (var kv in peerLastSeen)
        {
            if (now - kv.Value > 12.0f) pruneBuffer.Add(kv.Key);
        }
        for (int i = 0; i < pruneBuffer.Count; i++)
        {
            RemoveRemotePeer(pruneBuffer[i]);
        }
    }

    private void ForwardIfHost(ushort originalSender, byte[] buf, int offset, int len)
    {
        if (Mode != NetSessionMode.Host || gameUdp == null) return;
        byte[] copy = new byte[len];
        Buffer.BlockCopy(buf, offset, copy, 0, len);
        foreach (var kv in hostPeerEndpoints)
        {
            if (kv.Key == originalSender) continue;
            SendRawBytesTo(copy, len, kv.Value);
        }
    }

    private void BroadcastLanDiscoveryBeacon()
    {
        if (gameUdp == null) return;
        using (MemoryStream ms = new MemoryStream(128))
        using (BinaryWriter w = new BinaryWriter(ms))
        {
            IslandNetProtocol.WriteHeader(w, NetMsgType.DiscoveryBeacon, LocalPeerId);
            w.Write(ServerPort);
            w.Write((byte)Mathf.Clamp(ConnectedCount, 1, 255));
            IslandNetProtocol.WriteShortString(w, RoomName, 36);
            byte[] data = ms.ToArray();
            try
            {
                gameUdp.Send(data, data.Length, new IPEndPoint(IPAddress.Broadcast, IslandNetProtocol.DiscoveryPort));
            }
            catch { }
        }
    }

    private void DrainDiscoveryPackets()
    {
        while (discoveryRecvQueue.TryDequeue(out IncomingPacket pkt))
        {
            using (MemoryStream ms = new MemoryStream(pkt.Data, 0, pkt.Length, false))
            using (BinaryReader r = new BinaryReader(ms))
            {
                if (!IslandNetProtocol.TryReadHeader(r, pkt.Length, out NetMsgType type, out _)) continue;
                if (type != NetMsgType.DiscoveryBeacon) continue;

                int port = r.ReadInt32();
                int count = r.ReadByte();
                string rName = IslandNetProtocol.ReadShortString(r);
                string ipStr = pkt.Sender.Address.ToString();

                LanRoomInfo found = null;
                for (int i = 0; i < DiscoveredLanRooms.Count; i++)
                {
                    if (DiscoveredLanRooms[i].IpAddress == ipStr && DiscoveredLanRooms[i].GamePort == port)
                    {
                        found = DiscoveredLanRooms[i];
                        break;
                    }
                }
                if (found == null)
                {
                    found = new LanRoomInfo { IpAddress = ipStr, GamePort = port };
                    DiscoveredLanRooms.Add(found);
                }
                found.RoomName = rName;
                found.PlayerCount = count;
                found.LastSeenTime = Time.time;
            }
        }
    }

    private void PruneStaleLanRooms()
    {
        float now = Time.time;
        for (int i = DiscoveredLanRooms.Count - 1; i >= 0; i--)
        {
            if (now - DiscoveredLanRooms[i].LastSeenTime > 5.0f) DiscoveredLanRooms.RemoveAt(i);
        }
    }

    private void ResetWriter()
    {
        writeStream.SetLength(0);
        writeStream.Position = 0;
    }

    private void SendPayloadFromWriter()
    {
        if (gameUdp == null) return;
        int len = (int)writeStream.Position;
        byte[] buf = writeStream.GetBuffer();

        if (Mode == NetSessionMode.Host)
        {
            byte[] packet = new byte[len];
            Buffer.BlockCopy(buf, 0, packet, 0, len);
            foreach (var kv in hostPeerEndpoints)
            {
                SendRawBytesTo(packet, len, kv.Value);
            }
        }
        else if (Mode == NetSessionMode.Client && remoteTargetEndpoint != null)
        {
            SendRawBytesTo(buf, len, remoteTargetEndpoint);
        }
        else if (Mode == NetSessionMode.RelayRoom && remoteTargetEndpoint != null)
        {
            byte[] wrapped = IslandNetProtocol.WrapRelayPacket(RoomCode, buf, len);
            SendRawBytesTo(wrapped, wrapped.Length, remoteTargetEndpoint);
        }
    }

    private void SendRawBytesTo(byte[] data, int len, IPEndPoint ep)
    {
        if (gameUdp == null || ep == null) return;
        try { gameUdp.Send(data, len, ep); } catch { }
    }

    private void StartGameRecvThread()
    {
        runningThreads = true;
        gameRecvThread = new Thread(GameRecvLoop) { IsBackground = true };
        gameRecvThread.Start();
    }

    private void GameRecvLoop()
    {
        while (runningThreads && gameUdp != null)
        {
            try
            {
                IPEndPoint sender = new IPEndPoint(IPAddress.Any, 0);
                byte[] bytes = gameUdp.Receive(ref sender);
                if (bytes != null && bytes.Length > 0)
                {
                    gameRecvQueue.Enqueue(new IncomingPacket { Data = bytes, Length = bytes.Length, Sender = sender });
                }
            }
            catch { if (!runningThreads) break; }
        }
    }

    private void StartDiscoveryListener()
    {
        try
        {
            discoveryUdp = new UdpClient();
            discoveryUdp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            discoveryUdp.Client.Bind(new IPEndPoint(IPAddress.Any, IslandNetProtocol.DiscoveryPort));
            discoveryRecvThread = new Thread(DiscoveryRecvLoop) { IsBackground = true };
            discoveryRecvThread.Start();
        }
        catch { }
    }

    private void DiscoveryRecvLoop()
    {
        while (discoveryUdp != null)
        {
            try
            {
                IPEndPoint sender = new IPEndPoint(IPAddress.Any, 0);
                byte[] bytes = discoveryUdp.Receive(ref sender);
                if (bytes != null && bytes.Length > 0)
                {
                    discoveryRecvQueue.Enqueue(new IncomingPacket { Data = bytes, Length = bytes.Length, Sender = sender });
                }
            }
            catch { break; }
        }
    }

    private void StopDiscoveryListener()
    {
        try { discoveryUdp?.Close(); } catch { }
        try { discoveryUdp?.Dispose(); } catch { }
        discoveryUdp = null;
    }

    private void AddChatLine(string line)
    {
        ChatMessages.Add(line);
        if (ChatMessages.Count > 12) ChatMessages.RemoveAt(0);
    }

    private static bool TryResolveEndpoint(string hostOrIp, int port, out IPEndPoint ep)
    {
        ep = null;
        try
        {
            if (IPAddress.TryParse(hostOrIp, out IPAddress parsed))
            {
                ep = new IPEndPoint(parsed, port);
                return true;
            }
            IPAddress[] addrs = Dns.GetHostAddresses(hostOrIp);
            for (int i = 0; i < addrs.Length; i++)
            {
                if (addrs[i].AddressFamily == AddressFamily.InterNetwork)
                {
                    ep = new IPEndPoint(addrs[i], port);
                    return true;
                }
            }
        }
        catch { }
        return false;
    }

    private static string ResolveLocalIpv4()
    {
        try
        {
            using (Socket s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, 0))
            {
                s.Connect("8.8.8.8", 65530);
                if (s.LocalEndPoint is IPEndPoint ep) return ep.Address.ToString();
            }
        }
        catch { }
        return "127.0.0.1";
    }
}
