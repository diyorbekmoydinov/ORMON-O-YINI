using System;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Orolda Omon Qolish — Yengil UDP Ko'p O'yinchili Tarmoq Protokoli va 8-bit Mu-Law Ovoz Kodeki.
/// Ovoz trafigi atigi ~8 KB/s (64 kbps) bo'lgani uchun mobil 4G/Wi-Fi da ham qotmaydi.
/// </summary>
public enum NetMsgType : byte
{
    JoinRequest = 1,
    JoinAccept = 2,
    PlayerLeft = 3,
    Heartbeat = 4,
    PlayerState = 5,
    VoiceFrame = 6,
    TreeChop = 7,
    BuildPlace = 8,
    TimeSync = 9,
    ChatText = 10,
    DiscoveryBeacon = 11,
    RelayHello = 12
}

public static class IslandNetProtocol
{
    public const int DefaultGamePort = 7777;
    public const int DiscoveryPort = 7778;
    public const int DefaultRelayPort = 7779;
    public const ushort ProtocolMagic = 0x4F52; // "OR"
    public const byte RelayMagic0 = (byte)'R';
    public const byte RelayMagic1 = (byte)'L';
    public const int RelayRoomCodeLen = 6;
    public const int VoiceSampleRate = 8000;
    public const int VoiceFrameSamples = 320; // 40 ms
    public const int MaxPlayers = 16;

    private static readonly float[] MuLawDecodeLut = BuildDecodeLut();

    private static float[] BuildDecodeLut()
    {
        float[] lut = new float[256];
        for (int i = 0; i < 256; i++)
        {
            lut[i] = DecodeMuLawMath((byte)i);
        }
        return lut;
    }

    public static byte EncodeMuLaw(float sample)
    {
        int pcm = Mathf.Clamp(Mathf.RoundToInt(sample * 32767f), -32767, 32767);
        int sign = (pcm >> 8) & 0x80;
        if (sign != 0) pcm = -pcm;
        if (pcm > 32635) pcm = 32635;
        pcm += 0x84;

        int exponent = 7;
        for (int expMask = 0x4000; (pcm & expMask) == 0 && exponent > 0; exponent--, expMask >>= 1) { }

        int mantissa = (pcm >> (exponent + 3)) & 0x0F;
        return (byte)~(sign | (exponent << 4) | mantissa);
    }

    public static float DecodeMuLaw(byte ulaw)
    {
        return MuLawDecodeLut[ulaw];
    }

    private static float DecodeMuLawMath(byte ulaw)
    {
        int u = ~ulaw;
        int sign = u & 0x80;
        int exponent = (u >> 4) & 0x07;
        int mantissa = u & 0x0F;
        int sample = ((mantissa << 3) + 0x84) << exponent;
        sample -= 0x84;
        if (sign != 0) sample = -sample;
        return Mathf.Clamp(sample / 32768f, -1f, 1f);
    }

    public static void WriteHeader(BinaryWriter w, NetMsgType type, ushort senderId)
    {
        w.Write(ProtocolMagic);
        w.Write((byte)type);
        w.Write(senderId);
    }

    public static bool TryReadHeader(BinaryReader r, int totalLength, out NetMsgType type, out ushort senderId)
    {
        type = 0;
        senderId = 0;
        if (totalLength < 5) return false;

        ushort magic = r.ReadUInt16();
        if (magic != ProtocolMagic) return false;

        type = (NetMsgType)r.ReadByte();
        senderId = r.ReadUInt16();
        return true;
    }

    public static void WriteShortString(BinaryWriter w, string value, int maxBytes = 48)
    {
        if (string.IsNullOrEmpty(value))
        {
            w.Write((byte)0);
            return;
        }
        byte[] utf8 = Encoding.UTF8.GetBytes(value);
        int len = Mathf.Min(utf8.Length, maxBytes);
        w.Write((byte)len);
        w.Write(utf8, 0, len);
    }

    public static string ReadShortString(BinaryReader r)
    {
        if (r.BaseStream.Position >= r.BaseStream.Length) return "";
        int len = r.ReadByte();
        if (len <= 0 || r.BaseStream.Position + len > r.BaseStream.Length) return "";
        byte[] buf = r.ReadBytes(len);
        return Encoding.UTF8.GetString(buf);
    }

    public static void WriteVector3(BinaryWriter w, Vector3 v)
    {
        w.Write(v.x);
        w.Write(v.y);
        w.Write(v.z);
    }

    public static Vector3 ReadVector3(BinaryReader r)
    {
        return new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
    }

    public static void WriteQuaternion(BinaryWriter w, Quaternion q)
    {
        w.Write(q.x);
        w.Write(q.y);
        w.Write(q.z);
        w.Write(q.w);
    }

    public static Quaternion ReadQuaternion(BinaryReader r)
    {
        return new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
    }

    public static string NormalizeRoomCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return "OROL01";
        string cleaned = code.Trim().ToUpperInvariant();
        if (cleaned.Length > RelayRoomCodeLen) cleaned = cleaned.Substring(0, RelayRoomCodeLen);
        return cleaned;
    }

    public static byte[] WrapRelayPacket(string roomCode, byte[] payload, int payloadLen)
    {
        string norm = NormalizeRoomCode(roomCode).PadRight(RelayRoomCodeLen, '_');
        byte[] packet = new byte[2 + RelayRoomCodeLen + payloadLen];
        packet[0] = RelayMagic0;
        packet[1] = RelayMagic1;
        for (int i = 0; i < RelayRoomCodeLen; i++)
        {
            packet[2 + i] = (byte)norm[i];
        }
        Buffer.BlockCopy(payload, 0, packet, 2 + RelayRoomCodeLen, payloadLen);
        return packet;
    }

    public static bool TryUnwrapRelayPacket(byte[] raw, int rawLen, out int payloadOffset, out int payloadLen)
    {
        payloadOffset = 0;
        payloadLen = rawLen;
        int headerSize = 2 + RelayRoomCodeLen;
        if (rawLen > headerSize && raw[0] == RelayMagic0 && raw[1] == RelayMagic1)
        {
            payloadOffset = headerSize;
            payloadLen = rawLen - headerSize;
            return true;
        }
        return false;
    }
}
