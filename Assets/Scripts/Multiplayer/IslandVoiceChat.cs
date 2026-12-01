using UnityEngine;

/// <summary>
/// Real vaqtli Mikrofon Ovozli Aloqa Tizimi (Voice Chat + 3D Yaqinlik + Loopback Sinovi).
/// Zero-GC oldindan ajratilgan buferlar orqali 8 kHz Mu-Law formatida mikrofon ovozini uzatadi.
/// </summary>
public class IslandVoiceChat : MonoBehaviour
{
    public static IslandVoiceChat Instance { get; private set; }

    public bool IsMuted { get; private set; } = false;
    public bool IsProximity3D { get; private set; } = true;
    public bool IsLoopbackTest { get; private set; } = false;
    public bool IsTransmitting { get; private set; }
    public float CurrentMicLevel { get; private set; }
    public string MicStatusText { get; private set; } = "Tayyor";

    private string micDeviceName;
    private AudioClip micClip;
    private int lastMicSamplePos;
    private float hangTimer;
    private const float VadThreshold = 0.014f;

    private readonly float[] micReadBuf = new float[IslandNetProtocol.VoiceFrameSamples];
    private readonly byte[] encodedFrameBuf = new byte[IslandNetProtocol.VoiceFrameSamples];

    // Mikrofonni yakka holda sinash (Loopback) uchun halqali bufer:
    private AudioSource loopbackAudio;
    private readonly object loopLock = new object();
    private readonly float[] loopRing = new float[16000];
    private int loopReadPos;
    private int loopWritePos;
    private int loopBufferedCount;
    private double loopPhase;
    private double loopStep = 8000.0 / 48000.0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandVoiceChat");
        obj.AddComponent<IslandVoiceChat>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        IsProximity3D = PlayerPrefs.GetInt("Island_Voice3D", 1) == 1;

        int outRate = Mathf.Max(8000, AudioSettings.outputSampleRate);
        loopStep = IslandNetProtocol.VoiceSampleRate / (double)outRate;
    }

    void Start()
    {
        loopbackAudio = gameObject.AddComponent<AudioSource>();
        loopbackAudio.playOnAwake = true;
        loopbackAudio.loop = true;
        loopbackAudio.spatialBlend = 0f;
        loopbackAudio.volume = 0.9f;
        int outRate = Mathf.Max(8000, AudioSettings.outputSampleRate);
        loopbackAudio.clip = AudioClip.Create("VoiceLoopbackCarrier", outRate, 1, outRate, false);
        loopbackAudio.Play();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (micClip != null && !string.IsNullOrEmpty(micDeviceName) && Microphone.IsRecording(micDeviceName))
        {
            Microphone.End(micDeviceName);
        }
    }

    public void ToggleMute()
    {
        SetMuted(!IsMuted);
    }

    public void SetMuted(bool muted)
    {
        IsMuted = muted;
        if (!muted) EnsureMicrophoneStarted();
        else
        {
            IsTransmitting = false;
            CurrentMicLevel = 0f;
        }
    }

    public void ToggleProximityMode()
    {
        IsProximity3D = !IsProximity3D;
        PlayerPrefs.SetInt("Island_Voice3D", IsProximity3D ? 1 : 0);
        PlayerPrefs.Save();

        if (IslandMultiplayerManager.Instance != null)
        {
            IslandMultiplayerManager.Instance.UpdateAllAvatarsProximity(IsProximity3D);
        }
    }

    public void ToggleLoopbackTest()
    {
        IsLoopbackTest = !IsLoopbackTest;
        if (IsLoopbackTest)
        {
            SetMuted(false);
        }
    }

    public void EnsureMicrophoneStarted()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone))
        {
            MicStatusText = "Mikrofon ruxsati kutilmoqda...";
            UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone);
            return;
        }
#endif
        if (micClip != null && !string.IsNullOrEmpty(micDeviceName) && Microphone.IsRecording(micDeviceName))
        {
            MicStatusText = "Mikrofon faol";
            return;
        }

        string[] devices = Microphone.devices;
        if (devices == null || devices.Length == 0)
        {
            MicStatusText = "Mikrofon topilmadi";
            return;
        }

        micDeviceName = devices[0];
        micClip = Microphone.Start(micDeviceName, true, 2, IslandNetProtocol.VoiceSampleRate);
        lastMicSamplePos = 0;
        MicStatusText = micClip != null ? "Mikrofon faol" : "Mikrofon ishga tushmadi";
    }

    void Update()
    {
        bool needMic = !IsMuted && (IsLoopbackTest || (IslandMultiplayerManager.Instance != null && IslandMultiplayerManager.Instance.IsConnectedOrHost));
        if (!needMic)
        {
            IsTransmitting = false;
            CurrentMicLevel = Mathf.Lerp(CurrentMicLevel, 0f, Time.deltaTime * 10f);
            return;
        }

        if (micClip == null || string.IsNullOrEmpty(micDeviceName) || !Microphone.IsRecording(micDeviceName))
        {
            EnsureMicrophoneStarted();
            return;
        }

        int currentPos = Microphone.GetPosition(micDeviceName);
        if (currentPos < 0) return;

        int clipSamples = micClip.samples;
        int available = currentPos >= lastMicSamplePos
            ? currentPos - lastMicSamplePos
            : (clipSamples - lastMicSamplePos) + currentPos;

        int framesProcessed = 0;
        while (available >= IslandNetProtocol.VoiceFrameSamples && framesProcessed < 4)
        {
            micClip.GetData(micReadBuf, lastMicSamplePos);
            lastMicSamplePos = (lastMicSamplePos + IslandNetProtocol.VoiceFrameSamples) % clipSamples;
            available -= IslandNetProtocol.VoiceFrameSamples;
            framesProcessed++;
            ProcessCapturedFrame();
        }

        if (hangTimer > 0f) hangTimer -= Time.deltaTime;
        IsTransmitting = hangTimer > 0f;
    }

    private void ProcessCapturedFrame()
    {
        double sumSq = 0.0;
        for (int i = 0; i < IslandNetProtocol.VoiceFrameSamples; i++)
        {
            float s = micReadBuf[i];
            sumSq += s * s;
            encodedFrameBuf[i] = IslandNetProtocol.EncodeMuLaw(s);
        }

        float rms = Mathf.Sqrt((float)(sumSq / IslandNetProtocol.VoiceFrameSamples));
        CurrentMicLevel = Mathf.Lerp(CurrentMicLevel, Mathf.Clamp01(rms * 6.5f), 0.45f);

        if (rms >= VadThreshold)
        {
            hangTimer = 0.25f;
        }

        if (hangTimer <= 0f) return;

        if (IslandMultiplayerManager.Instance != null && IslandMultiplayerManager.Instance.IsConnectedOrHost)
        {
            IslandMultiplayerManager.Instance.SendLocalVoiceFrame(encodedFrameBuf, IslandNetProtocol.VoiceFrameSamples);
        }

        if (IsLoopbackTest)
        {
            PushLoopbackTestFrame();
        }
    }

    private void PushLoopbackTestFrame()
    {
        lock (loopLock)
        {
            for (int i = 0; i < IslandNetProtocol.VoiceFrameSamples; i++)
            {
                loopRing[loopWritePos] = IslandNetProtocol.DecodeMuLaw(encodedFrameBuf[i]);
                loopWritePos = (loopWritePos + 1) % loopRing.Length;
                if (loopBufferedCount < loopRing.Length) loopBufferedCount++;
                else loopReadPos = (loopReadPos + 1) % loopRing.Length;
            }
        }
    }

    void OnAudioFilterRead(float[] data, int channels)
    {
        if (!IsLoopbackTest || data == null || channels <= 0) return;

        int frames = data.Length / channels;
        lock (loopLock)
        {
            if (loopBufferedCount < 2) return;
            for (int f = 0; f < frames; f++)
            {
                if (loopBufferedCount < 2) break;
                int i0 = loopReadPos;
                int i1 = (loopReadPos + 1) % loopRing.Length;
                float mono = Mathf.Lerp(loopRing[i0], loopRing[i1], (float)loopPhase);

                int baseIdx = f * channels;
                for (int c = 0; c < channels; c++) data[baseIdx + c] += mono;

                loopPhase += loopStep;
                while (loopPhase >= 1.0 && loopBufferedCount > 0)
                {
                    loopPhase -= 1.0;
                    loopReadPos = (loopReadPos + 1) % loopRing.Length;
                    loopBufferedCount--;
                }
            }
        }
    }
}
