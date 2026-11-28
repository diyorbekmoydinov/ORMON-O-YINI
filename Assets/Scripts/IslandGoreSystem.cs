using System.Collections;
using UnityEngine;

/// <summary>
/// Orol Qon va Kallani Chopish Tizimi (Island Gore & Decapitation System).
/// - Haqiqiy arterial qon favvorasi va zarralari (Particle System).
/// - 100% HAQIQIY 3D BookHead kallasi uzilib uchishi (Original 3D Model).
/// - Bo'yin tomiridan to'xtovsiz qon otilishi.
/// - Keraksiz qizil silindrlar va "qo'g'irchoq" shakllar yo'qotilgan!
/// </summary>
public static class IslandGoreSystem
{
    private static Material bloodParticleMaterial;
    private static Material bloodMistMaterial;
    private static Material groundBloodMaterial;
    private static Texture2D bloodDropletTex;
    private static Material invisibleMaterial;

    public static Material GetInvisibleMaterial()
    {
        if (invisibleMaterial == null)
        {
            Shader invShader = IslandAssetRegistry.FindShader("Custom/Invisible", "Universal Render Pipeline/Unlit", "Unlit/Transparent", "Sprites/Default");
            if (invShader != null)
            {
                invisibleMaterial = new Material(invShader);
                invisibleMaterial.name = "Gore_Invisible_Mat";
            }
        }
        return invisibleMaterial;
    }

    public static Texture2D GetBloodDropletTexture()
    {
        return BuildBloodDropletTex();
    }

    private static Texture2D BuildBloodDropletTex()
    {
        if (bloodDropletTex != null) return bloodDropletTex;
        int sz = 64;
        Texture2D tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        float half = (sz - 1) * 0.5f;
        for (int y = 0; y < sz; y++)
        {
            for (int x = 0; x < sz; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01((1f - r) * 1.45f);
                a = a * a * (3f - 2f * a);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        bloodDropletTex = tex;
        return tex;
    }

    private static void EnsureParticleMaterial()
    {
        Texture2D tex = BuildBloodDropletTex();

        if (bloodParticleMaterial == null)
        {
            Shader psShader = IslandAssetRegistry.FindTransparentShader();
            if (psShader != null)
            {
                bloodParticleMaterial = new Material(psShader);
                bloodParticleMaterial.name = "Blood_Particle_URP_Mat";
                if (bloodParticleMaterial.HasProperty("_BaseMap")) bloodParticleMaterial.SetTexture("_BaseMap", tex);
                bloodParticleMaterial.mainTexture = tex;
                Color c = new Color(0.62f, 0.02f, 0.02f, 0.94f);
                if (bloodParticleMaterial.HasProperty("_BaseColor")) bloodParticleMaterial.SetColor("_BaseColor", c);
                bloodParticleMaterial.color = c;
                if (bloodParticleMaterial.HasProperty("_SrcBlend")) bloodParticleMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (bloodParticleMaterial.HasProperty("_DstBlend")) bloodParticleMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (bloodParticleMaterial.HasProperty("_ZWrite")) bloodParticleMaterial.SetInt("_ZWrite", 0);
                if (bloodParticleMaterial.HasProperty("_UseVertexColor")) bloodParticleMaterial.SetFloat("_UseVertexColor", 1f);
                bloodParticleMaterial.renderQueue = 3020;
            }
        }

        if (bloodMistMaterial == null)
        {
            Shader psShader = IslandAssetRegistry.FindTransparentShader();
            if (psShader != null)
            {
                bloodMistMaterial = new Material(psShader);
                bloodMistMaterial.name = "Blood_Mist_URP_Mat";
                if (bloodMistMaterial.HasProperty("_BaseMap")) bloodMistMaterial.SetTexture("_BaseMap", tex);
                bloodMistMaterial.mainTexture = tex;
                Color c = new Color(0.55f, 0.02f, 0.02f, 0.62f);
                if (bloodMistMaterial.HasProperty("_BaseColor")) bloodMistMaterial.SetColor("_BaseColor", c);
                bloodMistMaterial.color = c;
                if (bloodMistMaterial.HasProperty("_SrcBlend")) bloodMistMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (bloodMistMaterial.HasProperty("_DstBlend")) bloodMistMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (bloodMistMaterial.HasProperty("_ZWrite")) bloodMistMaterial.SetInt("_ZWrite", 0);
                if (bloodMistMaterial.HasProperty("_UseVertexColor")) bloodMistMaterial.SetFloat("_UseVertexColor", 1f);
                bloodMistMaterial.renderQueue = 3019;
            }
        }

        if (groundBloodMaterial == null)
        {
            Shader gShader = IslandAssetRegistry.FindTransparentShader();
            if (gShader != null)
            {
                groundBloodMaterial = new Material(gShader);
                groundBloodMaterial.name = "Ground_Blood_Spatter_Mat";
                if (groundBloodMaterial.HasProperty("_BaseMap")) groundBloodMaterial.SetTexture("_BaseMap", tex);
                groundBloodMaterial.mainTexture = tex;
                Color c = new Color(0.36f, 0.01f, 0.01f, 0.78f);
                if (groundBloodMaterial.HasProperty("_BaseColor")) groundBloodMaterial.SetColor("_BaseColor", c);
                groundBloodMaterial.color = c;
                if (groundBloodMaterial.HasProperty("_SrcBlend")) groundBloodMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (groundBloodMaterial.HasProperty("_DstBlend")) groundBloodMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (groundBloodMaterial.HasProperty("_ZWrite")) groundBloodMaterial.SetInt("_ZWrite", 0);
                if (groundBloodMaterial.HasProperty("_UseVertexColor")) groundBloodMaterial.SetFloat("_UseVertexColor", 0f);
                groundBloodMaterial.renderQueue = 3005;
            }
        }
    }

    /// <summary>
    /// Zarbada otiladigan haqiqiy yorqin qon sachrashi (cho'zilgan qon tomchilari + qon buluti + yerga sachragan dog'lar):
    /// </summary>
    private const int SPRAY_POOL_SIZE = 8;
    private const int SPLAT_POOL_SIZE = 16;

    private sealed class PooledSpray
    {
        public GameObject root;
        public ParticleSystem mainPs;
        public ParticleSystem mistPs;
        public PooledGoreAutoDeactivate timer;
    }

    // Object Pool: ~8 talik aylana qon sachrash effekti + 16 talik yerdagi dog'lar (Destroy o'rniga SetActive(false)):
    private static readonly PooledSpray[] sprayPool = new PooledSpray[SPRAY_POOL_SIZE];
    private static readonly GameObject[] splatPool = new GameObject[SPLAT_POOL_SIZE];
    private static readonly PooledGoreAutoDeactivate[] splatTimers = new PooledGoreAutoDeactivate[SPLAT_POOL_SIZE];
    private static int sprayPoolCursor = 0;
    private static int splatPoolCursor = 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetGorePools()
    {
        System.Array.Clear(sprayPool, 0, sprayPool.Length);
        System.Array.Clear(splatPool, 0, splatPool.Length);
        System.Array.Clear(splatTimers, 0, splatTimers.Length);
        sprayPoolCursor = 0;
        splatPoolCursor = 0;
    }

    private static PooledSpray CreatePooledSpray()
    {
        GameObject bloodFx = new GameObject("Blood_Spray_FX");

        ParticleSystem ps = bloodFx.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystemRenderer psr = bloodFx.GetComponent<ParticleSystemRenderer>();

        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = bloodParticleMaterial;

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.24f, 0.46f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.1f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
        main.startColor = new Color(0.65f, 0.025f, 0.02f, 0.94f);
        main.gravityModifier = 1.65f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var coll = ps.collision;
        coll.enabled = false;

        var emission = ps.emission;
        emission.rateOverTime = 0;
        emission.SetBursts(new ParticleSystem.Burst[] {
            new ParticleSystem.Burst(0.0f, 28, 40)
        });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 32f;
        shape.radius = 0.05f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new GradientColorKey[] {
                new GradientColorKey(new Color(0.96f, 0.06f, 0.04f), 0.0f),
                new GradientColorKey(new Color(0.45f, 0.01f, 0.01f), 1.0f)
            },
            new GradientAlphaKey[] {
                new GradientAlphaKey(0.98f, 0.0f),
                new GradientAlphaKey(0.88f, 0.65f),
                new GradientAlphaKey(0.0f, 1.0f)
            }
        );
        col.color = grad;

        // Qisqa qizil qon buluti:
        GameObject mistObj = new GameObject("Blood_Mist_Sub");
        mistObj.transform.SetParent(bloodFx.transform, false);
        ParticleSystem mistPs = mistObj.AddComponent<ParticleSystem>();
        mistPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystemRenderer mistRend = mistObj.GetComponent<ParticleSystemRenderer>();
        mistRend.renderMode = ParticleSystemRenderMode.Billboard;
        mistRend.sharedMaterial = bloodMistMaterial;

        var mMain = mistPs.main;
        mMain.playOnAwake = false;
        mMain.loop = false;
        mMain.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.50f);
        mMain.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.4f);
        mMain.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.38f);
        mMain.startColor = new Color(0.85f, 0.04f, 0.04f, 0.65f);
        mMain.gravityModifier = 0.35f;
        mMain.simulationSpace = ParticleSystemSimulationSpace.World;

        var mEm = mistPs.emission;
        mEm.rateOverTime = 0;
        mEm.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0.0f, 6, 10) });

        var mCol = mistPs.colorOverLifetime;
        mCol.enabled = true;
        Gradient mGrad = new Gradient();
        mGrad.SetKeys(
            new GradientColorKey[] {
                new GradientColorKey(new Color(0.85f, 0.04f, 0.04f), 0.0f),
                new GradientColorKey(new Color(0.35f, 0.01f, 0.01f), 1.0f)
            },
            new GradientAlphaKey[] {
                new GradientAlphaKey(0.68f, 0.0f),
                new GradientAlphaKey(0.0f, 1.0f)
            }
        );
        mCol.color = mGrad;

        PooledSpray entry = new PooledSpray();
        entry.root = bloodFx;
        entry.mainPs = ps;
        entry.mistPs = mistPs;
        entry.timer = bloodFx.AddComponent<PooledGoreAutoDeactivate>();
        bloodFx.SetActive(false);
        return entry;
    }

    private static GameObject CreatePooledSplat()
    {
        GameObject splat = GameObject.CreatePrimitive(PrimitiveType.Quad);
        splat.name = "Ground_Blood_Splat";
        Object.Destroy(splat.GetComponent<Collider>());
        Renderer sr = splat.GetComponent<Renderer>();
        sr.sharedMaterial = groundBloodMaterial;
        sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        sr.receiveShadows = false;
        splat.AddComponent<PooledGoreAutoDeactivate>();
        splat.SetActive(false);
        return splat;
    }

    /// <summary>
    /// Zarbada otiladigan haqiqiy yorqin qon sachrashi (Object Pool: 0 ta yangi GameObject, 0 GC):
    /// </summary>
    public static void SpawnBloodSpray(Vector3 point, Vector3 normal, int count = 32)
    {
        EnsureParticleMaterial();

        int slot = sprayPoolCursor;
        sprayPoolCursor = (sprayPoolCursor + 1) % SPRAY_POOL_SIZE;
        PooledSpray entry = sprayPool[slot];
        if (entry == null || entry.root == null || entry.mainPs == null || entry.mistPs == null || entry.timer == null)
        {
            entry = CreatePooledSpray();
            sprayPool[slot] = entry;
        }

        // To'liq reset: transform, masshtab, zarralar, rang va burst:
        Vector3 sprayDir = (normal + Vector3.up * 0.16f).normalized;
        Transform tr = entry.root.transform;
        tr.SetPositionAndRotation(point, Quaternion.LookRotation(sprayDir));
        tr.localScale = Vector3.one;
        entry.root.SetActive(true);

        entry.mainPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = entry.mainPs.main;
        main.startColor = new Color(0.65f, 0.025f, 0.02f, 0.94f);
        var mMain = entry.mistPs.main;
        mMain.startColor = new Color(0.85f, 0.04f, 0.04f, 0.65f);

        var emission = entry.mainPs.emission;
        emission.SetBurst(0, new ParticleSystem.Burst(0.0f, (short)Mathf.Max(16, count - 4), (short)(count + 8)));

        entry.mainPs.Clear(true);
        entry.mainPs.Play(true);
        entry.timer.Arm(1.4f);

        // Yerga sachragan kichik yumaloq qon tomchilari (1-2 dona, 12 soniyada yo'qoladi):
        Terrain t = Terrain.activeTerrain;
        if (t != null)
        {
            int splats = Random.Range(1, 3);
            for (int i = 0; i < splats; i++)
            {
                Vector2 off = Random.insideUnitCircle * 0.65f;
                Vector3 sp = new Vector3(point.x + off.x, 0f, point.z + off.y);
                float gy = t.SampleHeight(sp) + t.transform.position.y;
                if (Mathf.Abs(point.y - gy) > 3.0f) continue;

                int si = splatPoolCursor;
                splatPoolCursor = (splatPoolCursor + 1) % SPLAT_POOL_SIZE;
                GameObject splat = splatPool[si];
                if (splat == null || splatTimers[si] == null)
                {
                    splat = CreatePooledSplat();
                    splatPool[si] = splat;
                    splatTimers[si] = splat.GetComponent<PooledGoreAutoDeactivate>();
                }

                float sc = Random.Range(0.14f, 0.28f);
                splat.transform.SetPositionAndRotation(
                    new Vector3(sp.x, gy + 0.025f, sp.z),
                    Quaternion.Euler(90f, Random.Range(0f, 360f), 0f));
                splat.transform.localScale = new Vector3(sc, sc, 1f);
                splat.SetActive(true);
                splatTimers[si].Arm(12f);
            }
        }
    }

    private const int MAX_ACTIVE_PUDDLES = 28;
    private static readonly System.Collections.Generic.Queue<GameObject> activePuddleRoots = new System.Collections.Generic.Queue<GameObject>();
    private static readonly RaycastHit[] puddleHitBuffer = new RaycastHit[16];
    private static Mesh[] cachedMainPuddleMeshes;
    private static Mesh[] cachedDropMeshes;

    /// <summary>
    /// Sahnani yuklashda havoda qolib ketgan keraksiz qon disklari bo'lsa darhol tozalash:
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CleanFloatingDiscsOnLoad()
    {
        activePuddleRoots.Clear();
        foreach (var puddle in Object.FindObjectsByType<GameObject>())
        {
            if (puddle != null && puddle.name.StartsWith("Blood_Puddle"))
            {
                Object.Destroy(puddle);
            }
        }
    }

    /// <summary>
    /// Organik, tabiiy va notekis qon sachrashi to'ri (Xotira sizmasligi uchun bir marta yaratilib keshda qayta ishlatiladi):
    /// </summary>
    private static Mesh CreateSplatterMesh(float baseRadius, int vertexCount, int variantSeed)
    {
        Mesh mesh = new Mesh();
        mesh.name = "Cached_Blood_Splatter_" + variantSeed;
        mesh.hideFlags = HideFlags.DontSave;

        Vector3[] vertices = new Vector3[vertexCount + 1];
        Vector2[] uv = new Vector2[vertexCount + 1];
        int[] triangles = new int[vertexCount * 3];

        vertices[0] = Vector3.zero; // markaz
        uv[0] = new Vector2(0.5f, 0.5f);

        float angleStep = 360f / vertexCount;
        float seedOffset = variantSeed * 7.91f;
        for (int i = 0; i < vertexCount; i++)
        {
            float ang = i * angleStep * Mathf.Deg2Rad;
            float seed = (i * 13.37f) + seedOffset;
            float noise = Mathf.Sin(seed) * 0.35f + Mathf.Cos(seed * 2.1f) * 0.25f;
            float r = baseRadius * Mathf.Clamp(0.55f + noise, 0.25f, 1.45f);

            if ((i + variantSeed) % 3 == 0)
            {
                float streak = 1.25f + Mathf.Abs(Mathf.Sin(seed * 1.73f)) * 0.38f;
                r *= streak;
            }

            float x = Mathf.Cos(ang) * r;
            float z = Mathf.Sin(ang) * r;

            vertices[i + 1] = new Vector3(x, 0.001f, z);
            uv[i + 1] = new Vector2(0.5f + (x / (baseRadius * 3f)), 0.5f + (z / (baseRadius * 3f)));
        }

        for (int i = 0; i < vertexCount; i++)
        {
            int next = (i + 1) % vertexCount;
            triangles[i * 3] = 0;
            triangles[i * 3 + 1] = i + 1;
            triangles[i * 3 + 2] = next + 1;
        }

        mesh.vertices = vertices;
        mesh.uv = uv;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void EnsureCachedSplatterMeshes()
    {
        if (cachedMainPuddleMeshes == null || cachedMainPuddleMeshes.Length == 0 || cachedMainPuddleMeshes[0] == null)
        {
            cachedMainPuddleMeshes = new Mesh[6];
            for (int i = 0; i < cachedMainPuddleMeshes.Length; i++)
            {
                cachedMainPuddleMeshes[i] = CreateSplatterMesh(1.0f, 18, i + 1);
            }
        }
        if (cachedDropMeshes == null || cachedDropMeshes.Length == 0 || cachedDropMeshes[0] == null)
        {
            cachedDropMeshes = new Mesh[6];
            for (int i = 0; i < cachedDropMeshes.Length; i++)
            {
                cachedDropMeshes[i] = CreateSplatterMesh(1.0f, 10, i + 21);
            }
        }
    }

    /// <summary>
    /// Yerga to'kiladigan haqiqiy notekis qon hovuzi va sachragan tomchilar (0 Mesh xotira sizishi va 0 GC):
    /// </summary>
    public static void SpawnBloodPuddle(Vector3 position)
    {
        EnsureParticleMaterial();
        EnsureCachedSplatterMeshes();

        // 1. Havoda qolib ketmasligi uchun pastdagi haqiqiy yer/pol sathini topish (RaycastNonAlloc — 0 GC):
        Vector3 rayOrigin = position + Vector3.up * 0.8f;
        Vector3 groundPos = position;
        Vector3 groundNormal = Vector3.up;
        bool foundGround = false;

        int hitCount = Physics.RaycastNonAlloc(rayOrigin, Vector3.down, puddleHitBuffer, 25.0f, ~0, QueryTriggerInteraction.Ignore);
        float closestDist = float.MaxValue;
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit h = puddleHitBuffer[i];
            if (h.collider == null) continue;
            if (h.collider.isTrigger) continue;
            if (h.collider.name.StartsWith("Blood")) continue;
            if (h.collider.GetComponentInParent<IslandMonsterAI>() != null) continue;
            if (h.collider.GetComponentInParent<FirstPersonPlayerController>() != null) continue;

            if (h.distance < closestDist)
            {
                closestDist = h.distance;
                groundPos = h.point;
                groundNormal = h.normal;
                foundGround = true;
            }
        }

        if (!foundGround)
        {
            Terrain terrain = Terrain.activeTerrain;
            if (terrain != null)
            {
                float tY = terrain.SampleHeight(position) + terrain.transform.position.y;
                groundPos = new Vector3(position.x, tY, position.z);
                groundNormal = Vector3.up;
                foundGround = true;
            }
        }

        if (!foundGround) return;

        // Aktiv qon hovuzlari sonini cheklash (ko'p jang bo'lganda FPS tushmasligi uchun):
        while (activePuddleRoots.Count > 0 && activePuddleRoots.Peek() == null)
        {
            activePuddleRoots.Dequeue();
        }
        while (activePuddleRoots.Count >= MAX_ACTIVE_PUDDLES)
        {
            GameObject oldest = activePuddleRoots.Dequeue();
            if (oldest != null) Object.Destroy(oldest);
        }

        // 1. Asosiy notekis organik qon hovuzi:
        float mainRadius = Random.Range(0.55f, 0.95f);
        GameObject mainPuddle = new GameObject("Blood_Splatter_Main");
        mainPuddle.transform.position = groundPos + groundNormal * 0.012f;
        mainPuddle.transform.rotation = Quaternion.FromToRotation(Vector3.up, groundNormal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        mainPuddle.transform.localScale = new Vector3(mainRadius, 1f, mainRadius);

        MeshFilter mf = mainPuddle.AddComponent<MeshFilter>();
        mf.sharedMesh = cachedMainPuddleMeshes[Random.Range(0, cachedMainPuddleMeshes.Length)];
        MeshRenderer mr = mainPuddle.AddComponent<MeshRenderer>();
        mr.sharedMaterial = bloodParticleMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        // 2. Asosiy hovuz atrofida sachragan 3-4 ta mayda qon tomchilari (bitta root ichida — alohida Update sarflamaydi!):
        int dropCount = Random.Range(3, 5);
        float invMain = 1f / Mathf.Max(0.1f, mainRadius);
        for (int d = 0; d < dropCount; d++)
        {
            Vector2 randCircle = Random.insideUnitCircle * Random.Range(1.3f, 2.1f);
            GameObject dropObj = new GameObject("Blood_Splatter_Drop");
            dropObj.transform.SetParent(mainPuddle.transform, false);
            dropObj.transform.localPosition = new Vector3(randCircle.x, -0.0005f, randCircle.y);
            dropObj.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            float dropR = Random.Range(0.08f, 0.22f) * invMain;
            dropObj.transform.localScale = new Vector3(dropR, 1f, dropR);

            MeshFilter dmf = dropObj.AddComponent<MeshFilter>();
            dmf.sharedMesh = cachedDropMeshes[Random.Range(0, cachedDropMeshes.Length)];
            MeshRenderer dmr = dropObj.AddComponent<MeshRenderer>();
            dmr.sharedMaterial = bloodParticleMaterial;
            dmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            dmr.receiveShadows = false;
        }

        mainPuddle.AddComponent<BloodPuddleGroundAnchor>();
        activePuddleRoots.Enqueue(mainPuddle);
        Object.Destroy(mainPuddle, 35.0f);
    }

    /// <summary>
    /// Tanadan uzilgan qo'l yoki a'zo (Severed Limb) effekti:
    /// </summary>
    public static void SpawnSeveredLimb(Vector3 point, Vector3 normal, IslandMonsterAI.BodyPart limbPart)
    {
        SpawnBloodSpray(point, normal, 24);
        // Bolta zarbasi nuqtasi havoda bo'lgani sababli, qon hovuzi raycast orqali yerga tushiriladi:
        SpawnBloodPuddle(point);
    }

    /// <summary>
    /// Kalla uzilishining soddalashtirilgan chaqiruvi:
    /// </summary>
    public static GameObject SpawnSeveredHead(Vector3 position, Vector3 forceDir)
    {
        return SpawnSeveredHead(position, Quaternion.identity, forceDir, null);
    }

    /// <summary>
    /// Uzilgan bo'yin tomiridan to'xtovsiz otiladigan qon favvorasi:
    /// </summary>
    public static ParticleSystem CreateContinuousBloodFountain(Transform parentStump, Vector3 localDirection)
    {
        EnsureParticleMaterial();

        GameObject fountainObj = new GameObject("Arterial_Blood_Fountain");
        fountainObj.transform.SetParent(parentStump, false);
        fountainObj.transform.localPosition = Vector3.zero;
        fountainObj.transform.localRotation = Quaternion.LookRotation(localDirection);

        ParticleSystem ps = fountainObj.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystemRenderer psr = fountainObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = bloodParticleMaterial;

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.65f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 2.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.085f);
        main.startColor = new Color(0.62f, 0.015f, 0.015f, 0.95f);
        main.gravityModifier = 1.8f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var fColl = ps.collision;
        fColl.enabled = false;

        var emission = ps.emission;
        emission.rateOverTime = 35f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 15f;
        shape.radius = 0.03f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new GradientColorKey[] {
                new GradientColorKey(new Color(0.72f, 0.02f, 0.02f), 0.0f),
                new GradientColorKey(new Color(0.32f, 0.01f, 0.01f), 1.0f)
            },
            new GradientAlphaKey[] {
                new GradientAlphaKey(0.96f, 0.0f),
                new GradientAlphaKey(0.85f, 0.7f),
                new GradientAlphaKey(0.0f, 1.0f)
            }
        );
        col.color = grad;

        psr.sharedMaterial = bloodParticleMaterial;
        ps.Play();

        Object.Destroy(fountainObj, 7.0f);
        return ps;
    }

    /// <summary>
    /// 100% HAQIQIY BookHead kallasi uzilib uchishi (Original 3D Model):
    /// Qo'g'irchoq yoki kubik emas, aynan BookHeadMonster 3D modeli ishlatiladi!
    /// </summary>
    public static GameObject SpawnSeveredHead(Vector3 position, Quaternion rotation, Vector3 forceDir, Collider playerCollider = null)
    {
        GameObject severedHeadRoot = new GameObject("Uzilgan_Haqiqiy_BookHead");
        severedHeadRoot.transform.position = position;
        severedHeadRoot.transform.rotation = rotation;

        GameObject monsterPrefab = IslandAssetRegistry.Load<GameObject>("Assets/BookHeadMonster/URP/Prefabs/BookHeadMonster_withBlood.prefab")
                                ?? IslandAssetRegistry.Load<GameObject>("Assets/BookHeadMonster/URP/Prefabs/BookHeadMonster.prefab");

        if (monsterPrefab != null)
        {
            GameObject clone = Object.Instantiate(monsterPrefab, severedHeadRoot.transform);
            clone.name = "BookHead_Mesh_Clone";

            // Animatsiyani to'xtatish:
            Animator anim = clone.GetComponent<Animator>();
            if (anim != null) Object.DestroyImmediate(anim);

            // Barcha qo'shimcha skriptlarni tozalash:
            foreach (var mono in clone.GetComponentsInChildren<MonoBehaviour>())
            {
                Object.DestroyImmediate(mono);
            }

            // Kalla markazini topish:
            Transform headTr = null;
            foreach (Transform t in clone.GetComponentsInChildren<Transform>())
            {
                if (t.name.Equals("head", System.StringComparison.OrdinalIgnoreCase))
                {
                    headTr = t;
                    break;
                }
            }

            // Kallani aylanish markaziga keltirish:
            if (headTr != null)
            {
                Vector3 headWorld = headTr.position;
                Vector3 offset = clone.transform.position - headWorld;
                clone.transform.localPosition = offset;
            }

            // Tanani ko'rinmas qilish (Faqat Kitob Kallasi, Ko'z va Tishlar qoladi!):
            Material inv = GetInvisibleMaterial();
            Material part3WithBlood = IslandAssetRegistry.Load<Material>("Assets/BookHeadMonster/URP/Materials/M_BookHeadMonster_withBlood_part_3.mat");

            foreach (var smr in clone.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (smr.name.Equals("Body", System.StringComparison.OrdinalIgnoreCase))
                {
                    Material[] mats = smr.materials;
                    if (mats.Length >= 3)
                    {
                        mats[0] = inv; // Gavda va qo'llar ko'rinmas
                        mats[1] = inv; // Oyoqlar ko'rinmas
                        if (part3WithBlood != null) mats[2] = part3WithBlood; // Haqiqiy qonli BookHead
                        smr.materials = mats;
                    }
                }
                else if (smr.name.Equals("Eye", System.StringComparison.OrdinalIgnoreCase))
                {
                    smr.enabled = true; // Yovuz ko'z ko'rinadi
                }
                else if (smr.name.Equals("Teeth", System.StringComparison.OrdinalIgnoreCase))
                {
                    smr.enabled = true; // O'tkir tishlar ko'rinadi
                }
            }
        }

        // Fizika va to'qnashuv:
        SphereCollider sc = severedHeadRoot.AddComponent<SphereCollider>();
        sc.radius = 0.28f;
        sc.center = Vector3.zero;

        if (playerCollider != null)
        {
            Physics.IgnoreCollision(sc, playerCollider, true);
        }

        Rigidbody rb = severedHeadRoot.AddComponent<Rigidbody>();
        rb.mass = 3.8f;
        Vector3 launchVel = (forceDir.normalized * Random.Range(3.8f, 5.5f)) + Vector3.up * Random.Range(3.2f, 4.8f);
        rb.linearVelocity = launchVel;
        rb.angularVelocity = Random.insideUnitSphere * 12.0f;

        Object.Destroy(severedHeadRoot, 25f);
        return severedHeadRoot;
    }
}

/// <summary>
/// Qon hovuzining havoda muallaq qolib ketishining oldini oluvchi silliq yer fiksatori:
/// </summary>
public class BloodPuddleGroundAnchor : MonoBehaviour
{
    private float timer = 0f;
    private float groundCheckTimer = 0.4f;
    private Vector3 initialScale = Vector3.one;

    void Awake()
    {
        initialScale = transform.localScale;
        SnapToGround();
    }

    public void SnapToGround()
    {
        Vector3 rayOrigin = transform.position + Vector3.up * 0.8f;
        if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 20.0f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (!hit.collider.name.StartsWith("Blood") && !hit.collider.CompareTag("Player"))
            {
                transform.position = hit.point + hit.normal * 0.012f;
                transform.rotation = Quaternion.FromToRotation(Vector3.up, hit.normal) * Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
                return;
            }
        }

        Terrain t = Terrain.activeTerrain;
        if (t != null)
        {
            float ty = t.SampleHeight(transform.position) + t.transform.position.y;
            transform.position = new Vector3(transform.position.x, ty + 0.012f, transform.position.z);
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;
        timer += dt;
        groundCheckTimer -= dt;

        if (groundCheckTimer <= 0f)
        {
            groundCheckTimer = 0.6f;
            Terrain t = Terrain.activeTerrain;
            if (t != null)
            {
                float groundY = t.SampleHeight(transform.position) + t.transform.position.y;
                if (transform.position.y > groundY + 0.45f &&
                    !(IslandHermitCamp.Instance != null && IslandHermitCamp.Instance.IsPointInsideHouse(transform.position)))
                {
                    Destroy(gameObject);
                    return;
                }
            }
        }

        // Oxirgi 6 soniyada chiziqli silliq so'nib yo'qolish:
        if (timer > 29.0f)
        {
            float s = Mathf.Clamp01((35.0f - timer) / 6.0f);
            transform.localScale = new Vector3(initialScale.x * s, initialScale.y, initialScale.z * s);
        }
    }
}

/// <summary>
/// Pool'dagi qon effektlarini Destroy qilmasdan, belgilangan vaqtdan keyin SetActive(false) qiluvchi yengil taymer:
/// </summary>
public class PooledGoreAutoDeactivate : MonoBehaviour
{
    private float remaining = 0f;

    public void Arm(float seconds)
    {
        remaining = seconds;
        enabled = true;
    }

    void Update()
    {
        remaining -= Time.deltaTime;
        if (remaining <= 0f)
        {
            gameObject.SetActive(false);
        }
    }
}
