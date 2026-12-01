using UnityEngine;

/// <summary>
/// Tarmoqdagi do'stimizning 3D qahramon modeli, ism yorlig'i va real vaqtli 3D ovoz karnayi.
/// Do'stimiz yoningizda tursa balandroq, uzoqlashsa sekinroq eshitiladi (Spatial Voice Chat).
/// </summary>
public class RemotePlayerAvatar : MonoBehaviour
{
    public ushort PeerId { get; private set; }
    public string PlayerName { get; private set; } = "O'yinchi";
    public float LastPacketTime { get; private set; }
    public bool IsSpeaking => Time.time - lastVoicePacketTime < 0.28f;

    private Vector3 targetPos;
    private float targetYaw;
    private float targetPitch;
    private bool targetCrouching;
    private bool targetSwimming;
    private bool targetGrounded = true;
    private bool remoteSpeakingFlag;
    private float lastVoicePacketTime = -10f;

    private Transform bodyHips;
    private Transform headPivot;
    private Transform leftArmPivot;
    private Transform rightArmPivot;
    private Transform leftLegPivot;
    private Transform rightLegPivot;
    private Transform nameplatePivot;
    private TextMesh nameplateText;
    private GameObject heldAxeVisual;
    private GameObject heldTorchVisual;

    private float walkPhase;
    private bool lastDisplayedSpeaking;
    private string lastDisplayedName = "";

    // 3D Ovoz ijrosi uchun xavfsiz halqali bufer (Audio Thread <-> Main Thread):
    private AudioSource voiceAudioSource;
    private readonly object ringLock = new object();
    private readonly float[] voiceRing = new float[16000];
    private int ringReadPos;
    private int ringWritePos;
    private int ringBufferedCount;
    private double resamplePhase;
    private double resampleStep = 8000.0 / 48000.0;

    private static Material sharedSkinMat;
    private static Material sharedPantsMat;
    private static Material sharedBootMat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        sharedSkinMat = null;
        sharedPantsMat = null;
        sharedBootMat = null;
    }

    public static RemotePlayerAvatar Create(ushort peerId, string playerName, Vector3 startPos)
    {
        GameObject root = new GameObject($"RemotePlayer_{peerId}");
        root.transform.position = startPos;
        RemotePlayerAvatar avatar = root.AddComponent<RemotePlayerAvatar>();
        avatar.Initialize(peerId, playerName, startPos);
        return avatar;
    }

    private void Initialize(ushort peerId, string playerName, Vector3 startPos)
    {
        PeerId = peerId;
        PlayerName = string.IsNullOrWhiteSpace(playerName) ? $"O'yinchi {peerId}" : playerName.Trim();
        targetPos = startPos;
        LastPacketTime = Time.time;

        int outRate = Mathf.Max(8000, AudioSettings.outputSampleRate);
        resampleStep = IslandNetProtocol.VoiceSampleRate / (double)outRate;

        BuildSurvivorVisual();
        SetupVoiceAudioSource(outRate);
        SetSpatialProximityMode(IslandVoiceChat.Instance == null || IslandVoiceChat.Instance.IsProximity3D);
    }

    public void ApplyNetworkState(Vector3 pos, float yaw, float pitch, byte flags, byte hotbarIdx)
    {
        targetPos = pos;
        targetYaw = yaw;
        targetPitch = pitch;
        targetCrouching = (flags & 1) != 0;
        targetGrounded = (flags & 2) != 0;
        targetSwimming = (flags & 4) != 0;
        remoteSpeakingFlag = (flags & 8) != 0;
        LastPacketTime = Time.time;

        if (heldAxeVisual != null) heldAxeVisual.SetActive(hotbarIdx == 0);
        if (heldTorchVisual != null) heldTorchVisual.SetActive(hotbarIdx == 1);
    }

    public void UpdateName(string newName)
    {
        if (!string.IsNullOrWhiteSpace(newName)) PlayerName = newName.Trim();
    }

    public void SetSpatialProximityMode(bool proximity3D)
    {
        if (voiceAudioSource == null) return;
        voiceAudioSource.spatialBlend = proximity3D ? 1.0f : 0.0f;
    }

    public void PushVoiceFrame(byte[] packet, int offset, int length)
    {
        if (packet == null || length <= 0 || offset + length > packet.Length) return;

        lastVoicePacketTime = Time.time;
        lock (ringLock)
        {
            for (int i = 0; i < length; i++)
            {
                float sample = IslandNetProtocol.DecodeMuLaw(packet[offset + i]);
                voiceRing[ringWritePos] = sample;
                ringWritePos = (ringWritePos + 1) % voiceRing.Length;
                if (ringBufferedCount < voiceRing.Length)
                {
                    ringBufferedCount++;
                }
                else
                {
                    ringReadPos = (ringReadPos + 1) % voiceRing.Length;
                }
            }
        }
    }

    void OnAudioFilterRead(float[] data, int channels)
    {
        if (data == null || channels <= 0) return;

        int frames = data.Length / channels;
        lock (ringLock)
        {
            if (ringBufferedCount < 2)
            {
                return;
            }

            for (int f = 0; f < frames; f++)
            {
                if (ringBufferedCount < 2) break;

                int idx0 = ringReadPos;
                int idx1 = (ringReadPos + 1) % voiceRing.Length;
                float s0 = voiceRing[idx0];
                float s1 = voiceRing[idx1];
                float mono = Mathf.Lerp(s0, s1, (float)resamplePhase);

                int baseIdx = f * channels;
                for (int c = 0; c < channels; c++)
                {
                    data[baseIdx + c] += mono;
                }

                resamplePhase += resampleStep;
                while (resamplePhase >= 1.0 && ringBufferedCount > 0)
                {
                    resamplePhase -= 1.0;
                    ringReadPos = (ringReadPos + 1) % voiceRing.Length;
                    ringBufferedCount--;
                }
            }
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;
        Vector3 prevPos = transform.position;
        transform.position = Vector3.Lerp(prevPos, targetPos, dt * 14f);
        float speed = (transform.position - prevPos).magnitude / Mathf.Max(0.001f, dt);

        Quaternion desiredRot = Quaternion.Euler(0f, targetYaw, 0f);
        transform.rotation = Quaternion.Slerp(transform.rotation, desiredRot, dt * 14f);

        if (bodyHips != null)
        {
            Vector3 hp = bodyHips.localPosition;
            hp.y = Mathf.Lerp(hp.y, targetCrouching ? 0.58f : 0.86f, dt * 12f);
            bodyHips.localPosition = hp;
        }

        if (headPivot != null)
        {
            headPivot.localRotation = Quaternion.Slerp(headPivot.localRotation, Quaternion.Euler(Mathf.Clamp(targetPitch * 0.55f, -35f, 35f), 0f, 0f), dt * 14f);
        }

        float legSwing = 0f;
        if (!targetGrounded || targetSwimming)
        {
            legSwing = Mathf.Sin(Time.time * 5f) * 16f;
        }
        else if (speed > 0.3f)
        {
            walkPhase += dt * (speed > 6.0f ? 12.5f : 8.5f);
            legSwing = Mathf.Sin(walkPhase) * (speed > 6.0f ? 38f : 24f);
        }

        if (leftLegPivot != null) leftLegPivot.localRotation = Quaternion.Slerp(leftLegPivot.localRotation, Quaternion.Euler(legSwing, 0f, 0f), dt * 14f);
        if (rightLegPivot != null) rightLegPivot.localRotation = Quaternion.Slerp(rightLegPivot.localRotation, Quaternion.Euler(-legSwing, 0f, 0f), dt * 14f);
        if (leftArmPivot != null) leftArmPivot.localRotation = Quaternion.Slerp(leftArmPivot.localRotation, Quaternion.Euler(-legSwing * 0.7f, 0f, -4f), dt * 14f);
        if (rightArmPivot != null) rightArmPivot.localRotation = Quaternion.Slerp(rightArmPivot.localRotation, Quaternion.Euler(legSwing * 0.7f - 14f, 0f, 4f), dt * 14f);

        bool speakingNow = IsSpeaking || remoteSpeakingFlag;
        if (nameplateText != null && (speakingNow != lastDisplayedSpeaking || !string.Equals(lastDisplayedName, PlayerName)))
        {
            lastDisplayedSpeaking = speakingNow;
            lastDisplayedName = PlayerName;
            nameplateText.text = speakingNow ? $"🔊 {PlayerName}" : PlayerName;
            nameplateText.color = speakingNow ? new Color(0.35f, 1.0f, 0.52f) : Color.white;
        }
    }

    void LateUpdate()
    {
        if (nameplatePivot == null) return;
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 dir = nameplatePivot.position - cam.transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.001f)
        {
            nameplatePivot.rotation = Quaternion.LookRotation(dir);
        }
    }

    private void SetupVoiceAudioSource(int outRate)
    {
        voiceAudioSource = gameObject.AddComponent<AudioSource>();
        voiceAudioSource.playOnAwake = true;
        voiceAudioSource.loop = true;
        voiceAudioSource.volume = 1.0f;
        voiceAudioSource.rolloffMode = AudioRolloffMode.Linear;
        voiceAudioSource.minDistance = 3.0f;
        voiceAudioSource.maxDistance = 42.0f;
        voiceAudioSource.dopplerLevel = 0f;

        AudioClip carrier = AudioClip.Create($"RemoteVoiceCarrier_{PeerId}", outRate, 1, outRate, false);
        voiceAudioSource.clip = carrier;
        voiceAudioSource.Play();
    }

    private void BuildSurvivorVisual()
    {
        EnsureSharedMaterials();

        float hue = ((PeerId * 0.6180339887f) % 1.0f);
        Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material shirtMat = CreateMat(s, Color.HSVToRGB(hue, 0.65f, 0.85f), 0.12f, 0.4f);

        bodyHips = CreatePivot("Hips", transform, new Vector3(0f, 0.86f, 0f));
        Transform torsoPivot = CreatePivot("Torso", bodyHips, Vector3.zero);
        headPivot = CreatePivot("HeadPivot", torsoPivot, new Vector3(0f, 0.56f, 0f));
        leftArmPivot = CreatePivot("LeftArmPivot", torsoPivot, new Vector3(-0.30f, 0.44f, 0f));
        rightArmPivot = CreatePivot("RightArmPivot", torsoPivot, new Vector3(0.30f, 0.44f, 0f));
        leftLegPivot = CreatePivot("LeftLegPivot", bodyHips, new Vector3(-0.13f, 0f, 0f));
        rightLegPivot = CreatePivot("RightLegPivot", bodyHips, new Vector3(0.13f, 0f, 0f));

        CreatePart(PrimitiveType.Cube, "Torso", torsoPivot, new Vector3(0f, 0.26f, 0f), new Vector3(0.44f, 0.52f, 0.24f), shirtMat);
        CreatePart(PrimitiveType.Sphere, "Head", headPivot, new Vector3(0f, 0.14f, 0f), new Vector3(0.28f, 0.30f, 0.28f), sharedSkinMat);
        CreatePart(PrimitiveType.Cube, "LeftArm", leftArmPivot, new Vector3(0f, -0.24f, 0f), new Vector3(0.12f, 0.48f, 0.12f), shirtMat);
        CreatePart(PrimitiveType.Cube, "RightArm", rightArmPivot, new Vector3(0f, -0.24f, 0f), new Vector3(0.12f, 0.48f, 0.12f), shirtMat);
        CreatePart(PrimitiveType.Cube, "LeftLeg", leftLegPivot, new Vector3(0f, -0.43f, 0f), new Vector3(0.16f, 0.86f, 0.18f), sharedPantsMat);
        CreatePart(PrimitiveType.Cube, "RightLeg", rightLegPivot, new Vector3(0f, -0.43f, 0f), new Vector3(0.16f, 0.86f, 0.18f), sharedPantsMat);

        // Qo'lda ko'rinadigan soddalashtirilgan bolta va mash'ala belgisi:
        heldAxeVisual = CreatePart(PrimitiveType.Cube, "HeldAxe", rightArmPivot, new Vector3(0f, -0.46f, 0.18f), new Vector3(0.05f, 0.08f, 0.55f), sharedBootMat);
        heldTorchVisual = CreatePart(PrimitiveType.Cylinder, "HeldTorch", rightArmPivot, new Vector3(0f, -0.44f, 0.16f), new Vector3(0.06f, 0.24f, 0.06f), shirtMat);
        heldTorchVisual.SetActive(false);

        nameplatePivot = CreatePivot("Nameplate", transform, new Vector3(0f, 2.08f, 0f));
        GameObject textObj = new GameObject("NameText");
        textObj.transform.SetParent(nameplatePivot, false);
        nameplateText = textObj.AddComponent<TextMesh>();
        nameplateText.text = PlayerName;
        nameplateText.alignment = TextAlignment.Center;
        nameplateText.anchor = TextAnchor.MiddleCenter;
        nameplateText.fontSize = 36;
        nameplateText.characterSize = 0.065f;
        nameplateText.fontStyle = FontStyle.Bold;
        nameplateText.color = Color.white;
    }

    private static Transform CreatePivot(string name, Transform parent, Vector3 pos)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = pos;
        return obj.transform;
    }

    private static GameObject CreatePart(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
    {
        GameObject obj = GameObject.CreatePrimitive(type);
        obj.name = name;
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = pos;
        obj.transform.localScale = scale;
        Collider col = obj.GetComponent<Collider>();
        if (col != null) Destroy(col);
        Renderer r = obj.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
        return obj;
    }

    private static void EnsureSharedMaterials()
    {
        if (sharedSkinMat != null) return;
        Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        sharedSkinMat = CreateMat(s, new Color(0.88f, 0.72f, 0.60f), 0.05f, 0.25f);
        sharedPantsMat = CreateMat(s, new Color(0.18f, 0.22f, 0.28f), 0.08f, 0.30f);
        sharedBootMat = CreateMat(s, new Color(0.45f, 0.48f, 0.52f), 0.55f, 0.55f);
    }

    private static Material CreateMat(Shader shader, Color col, float metallic, float smooth)
    {
        Material m = new Material(shader);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
        if (m.HasProperty("_Color")) m.SetColor("_Color", col);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        return m;
    }
}
