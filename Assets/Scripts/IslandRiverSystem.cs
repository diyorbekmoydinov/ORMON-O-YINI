using UnityEngine;

/// <summary>
/// Orol Tog'i va O'rmoni Bo'ylab Oqib Tushuvchi Haqiqiy Daryo Tizimi (Realistic Island River System).
/// - Tog' bulog'idan boshlanib, qalin tropik o'rmon va oromgoh yonidan o'tib dengizga quyiladi.
/// - Suv oqimi, shaffoflik va qirg'oq ko'piklari bilan boyitilgan.
/// </summary>
public class IslandRiverSystem : MonoBehaviour
{
    public static IslandRiverSystem Instance { get; private set; }

    [Header("Daryo Sozlamalari")]
    public float flowSpeed = 1.4f;
    private Renderer riverRenderer;
    private AudioSource riverAudio;

    void Awake()
    {
        Instance = this;
        SetupRiverAudio();
    }

    private void SetupRiverAudio()
    {
        riverAudio = GetComponent<AudioSource>();
        if (riverAudio == null) riverAudio = gameObject.AddComponent<AudioSource>();

        riverAudio.playOnAwake = false;
        riverAudio.loop = true;
        riverAudio.spatialBlend = 0f; // Dinamik 2D masofa miksi
        riverAudio.volume = 0f;

        AudioClip clip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_RiverFlow.ogg")
                      ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/RiverFlow.wav");
        if (clip != null)
        {
            riverAudio.clip = clip;
        }
    }

    void Start()
    {
        BuildIslandRiver();
    }

    [ContextMenu("Rebuild Island River")]
    public void BuildIslandRiver()
    {
        // O'rmon orasidagi tekis ko'k ko'lmak/lenta foydalanuvchi talabiga ko'ra olib tashlandi;
        // suv chelagi to'g'ridan-to'g'ri orol sohillari va chuqur suvlardan to'ldiriladi.
        MeshFilter mf = GetComponent<MeshFilter>();
        if (mf != null) mf.sharedMesh = null;

        riverRenderer = GetComponent<MeshRenderer>();
        if (riverRenderer != null) riverRenderer.enabled = false;

        if (riverAudio != null && riverAudio.isPlaying) riverAudio.Stop();
    }

    void Update()
    {
        if (riverAudio != null && riverAudio.isPlaying) riverAudio.Stop();
    }

    public float GetDistanceToRiver(Vector3 pos)
    {
        return 9999f;
    }

    public bool IsNearRiver(Vector3 pos, float threshold = 8.5f)
    {
        return false;
    }
}
