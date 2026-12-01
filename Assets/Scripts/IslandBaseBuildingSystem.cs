using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Magnit-Snap Uy va Himoya To'siqlari Qurilish Tizimi (Snap-Grid Base Building System — [Z]):
/// - [Z] tugmasi bilan Qurilish Rejimini yoqish/o'chirish (o'yin paytida ekranni band qilmaydi!).
/// - [1]–[6] yoki sichqoncha g'ildiragi (Scroll) bilan detal tanlash:
///     1: Poydevor / Pol (4x4m, 3 Yog'och) — bir-biriga magnitdek yonma-yon ulanadi
///     2: Yog'och Devor (4x3.2m, 2 Yog'och) — poydevor chetiga va boshqa devorlarga magnitdek yopishadi
///     3: Eshikli Devor (3 Yog'och) — [E] bilan ochilib-yopiladigan haqiqiy eshik (zombilar kira olmaydi!)
///     4: Derazali Devor (2 Yog'och) — ichkaridan nayza otib mudofaa qilish uchun
///     5: Tom / Shift (3 Yog'och) — devorlar tepasiga avtomatik yopishadi
///     6: Himoya To'sig'i / Zabor (2 Yog'och) — baza atrofini o'rash uchun zanjirdek bir-biriga ulanadi!
/// - [R] — Burish | [Chap Klik] — Qurish | [O'ng Klik] — Buzish (yog'ochni 100% qaytarib olish)
/// - 0% FPS yuklamasi: barcha qismlar yagona GPU-Instanced materialdan foydalanadi.
/// </summary>
public class IslandBaseBuildingSystem : MonoBehaviour
{
    public static IslandBaseBuildingSystem Instance { get; private set; }
    public static bool IsBuildMode => Instance != null && Instance.isBuildMode;

    public enum PieceType
    {
        Foundation = 0, // Poydevor / Pol
        Wall = 1,       // Yog'och Devor
        DoorWall = 2,   // Eshikli Devor
        WindowWall = 3, // Derazali Devor
        Roof = 4,       // Tom / 2-Qavat Poli
        Palisade = 5,   // O'tkir Himoya To'sig'i (Zabor)
        Stairs = 6,     // Yog'och Zina (2-Qavatga chiqish uchun)
        Sofa = 7,       // Haqiqiy Dam Olish Divani ([E] O'tirish)
        HalfFloor = 8   // Yarim Pol / Yarim Tom (Zina ustini ochiq qoldirish uchun)
    }

    private const float GRID_SIZE = 4.0f;
    private const float WALL_HEIGHT = 3.2f;
    private const float SNAP_RANGE = 3.2f;
    private const int MAX_PLACED_PIECES = 350;

    public bool isBuildMode = false;
    public PieceType selectedPiece = PieceType.Palisade;

    private FirstPersonPlayerController player;
    private Terrain cachedTerrain;
    private AudioSource buildAudio;
    private AudioClip placeClip;

    private GameObject ghostRoot;
    private PieceType ghostBuiltType = (PieceType)(-1);
    private readonly List<Renderer> ghostRenderers = new List<Renderer>();
    private readonly List<BuiltStructurePiece> placedPieces = new List<BuiltStructurePiece>();
    private static readonly RaycastHit[] buildPlacementHits = new RaycastHit[16];

    private Material woodMat;
    private Material darkBeamMat;
    private Material sofaFabricMat;
    private Material sofaCushionMat;
    private Material sofaPillowMat;
    private Material sofaBlanketMat;
    private Material ghostValidMat;
    private Material ghostInvalidMat;
    private Material ghostSnapMat;

    private float userYawOffset = 0f;
    private Vector3 currentPlacePos;
    private Quaternion currentPlaceRot = Quaternion.identity;
    private bool currentIsSnapped = false;
    private bool currentCanBuild = false;
    private string currentBlockReason = "";
    private string currentPlacementHint = "";
    private BuiltStructurePiece aimedDemolishPiece;

    private Texture2D barBgTex;
    private GUIStyle barStyle;
    private GUIStyle snapStyle;

    private static readonly string[] PieceNames = new string[]
    {
        "🪵 Poydevor (Pol)",
        "🧱 Yog'och Devor",
        "🚪 Eshikli Devor",
        "🪟 Derazali Devor",
        "🏠 Tom / 2-Qavat Poli",
        "🛡️ Himoya To'sig'i",
        "🪜 Yog'och Zina (2-Qavat)",
        "🛋️ Dam Olish Divani",
        "🪵 Yarim Pol / Tom"
    };

    private static readonly int[] PieceWoodCosts = new int[] { 3, 2, 3, 2, 3, 2, 4, 3, 2 };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandBaseBuildingSystem");
        obj.AddComponent<IslandBaseBuildingSystem>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        buildAudio = gameObject.AddComponent<AudioSource>();
        buildAudio.spatialBlend = 0f;
        buildAudio.playOnAwake = false;
        placeClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_WoodBuild.ogg")
                 ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/WoodChop.wav");
    }

    void Update()
    {
        if (player == null)
        {
            player = FirstPersonPlayerController.Instance;
            if (player == null) player = FindAnyObjectByType<FirstPersonPlayerController>();
            return;
        }

        if (cachedTerrain == null)
        {
            cachedTerrain = Terrain.activeTerrain;
            if (cachedTerrain == null) cachedTerrain = FindAnyObjectByType<Terrain>();
        }

        if (player.isOnShipDeck || player.isIntroCutsceneActive || HermitIntroCinematic.isCinematicPlaying ||
            IslandHotAirBalloon.IsPlayerFlying || PlayerParachuteSystem.IsParachuting || IslandDreamArenaSystem.IsDreamActive ||
            IslandDemoMenuManager.IsMenuOpen || IslandWorldMap.IsMapOpen || HermitBarterShop.IsShopOpen)
        {
            if (isBuildMode) SetBuildMode(false);
            aimedDemolishPiece = null;
            return;
        }

        // [Z] — Qurilish Rejimini yoqish / o'chirish (Divanda o'tirganda [Z] uxlash uchun ishlatiladi!):
        if (Input.GetKeyDown(KeyCode.Z) && !BuiltInteractiveSofa.IsAnyPlayerSitting)
        {
            SetBuildMode(!isBuildMode);
        }

        // Oddiy rejimda ham [G] bilan to'siq/qurilmani oldiga kelib qaytarib olish:
        if (!isBuildMode)
        {
            UpdateDemolishAimOnly();
            if (Input.GetKeyDown(KeyCode.G) && aimedDemolishPiece != null)
            {
                DemolishPiece(aimedDemolishPiece);
            }
            return;
        }

        // [1]–[9] raqamlar yoki Scroll bilan detal tanlash:
        if (Input.GetKeyDown(KeyCode.Alpha1)) SelectPiece(PieceType.Foundation);
        else if (Input.GetKeyDown(KeyCode.Alpha2)) SelectPiece(PieceType.Wall);
        else if (Input.GetKeyDown(KeyCode.Alpha3)) SelectPiece(PieceType.DoorWall);
        else if (Input.GetKeyDown(KeyCode.Alpha4)) SelectPiece(PieceType.WindowWall);
        else if (Input.GetKeyDown(KeyCode.Alpha5)) SelectPiece(PieceType.Roof);
        else if (Input.GetKeyDown(KeyCode.Alpha6)) SelectPiece(PieceType.Palisade);
        else if (Input.GetKeyDown(KeyCode.Alpha7)) SelectPiece(PieceType.Stairs);
        else if (Input.GetKeyDown(KeyCode.Alpha8)) SelectPiece(PieceType.Sofa);
        else if (Input.GetKeyDown(KeyCode.Alpha9)) SelectPiece(PieceType.HalfFloor);

        float scroll = Input.mouseScrollDelta.y;
        if (Mathf.Abs(scroll) > 0.05f)
        {
            int idx = (int)selectedPiece + (scroll > 0 ? -1 : 1);
            if (idx < 0) idx = 8;
            if (idx > 8) idx = 0;
            SelectPiece((PieceType)idx);
        }

        // [R] — Burish (To'siq uchun 45°, uy qismlari uchun 90°):
        if (Input.GetKeyDown(KeyCode.R))
        {
            float step = (selectedPiece == PieceType.Palisade) ? 45f : 90f;
            userYawOffset = Mathf.Repeat(userYawOffset + step, 360f);
        }

        UpdateGhostPlacement();

        bool uiBlocking = IslandMobileControls.IsMobileUIActive || IslandMultiplayerUI.IsOpen;

        // [R] yoki Mobil Burish:
        if (IslandMobileControls.ConsumeBuildRotate())
        {
            float step = (selectedPiece == PieceType.Palisade) ? 45f : 90f;
            userYawOffset = Mathf.Repeat(userYawOffset + step, 360f);
        }

        int cycleDelta = IslandMobileControls.ConsumeBuildCycleDelta();
        if (cycleDelta != 0)
        {
            int idx = ((int)selectedPiece + cycleDelta % 9 + 9) % 9;
            SelectPiece((PieceType)idx);
        }

        // Chap Klik yoki Mobil Qurish:
        if ((!uiBlocking && Input.GetMouseButtonDown(0)) || IslandMobileControls.ConsumeBuildPlace())
        {
            TryPlaceCurrentPiece();
        }

        // O'ng Klik, [G] yoki Mobil Buzish:
        if ((!uiBlocking && Input.GetMouseButtonDown(1)) || Input.GetKeyDown(KeyCode.G) || IslandMobileControls.ConsumeBuildDemolish())
        {
            TryDemolishAimedPiece();
        }
    }

    public void SetBuildMode(bool active)
    {
        isBuildMode = active;
        if (active)
        {
            EnsureMaterials();
            RebuildGhostMesh();
            if (player != null)
            {
                player.ShowNotification(Loc.T(
                    "<color=#7CFC00>🔨 <b>QURILISH REJIMI YOQILDI!</b> [1–9] Tanlash | [R] Burish | [Chap Klik] Qurish | [O'ng Klik] Buzish | [Z] Chiqish</color>",
                    "<color=#7CFC00>🔨 <b>BUILD MODE ON!</b> [1–9] Select | [R] Rotate | [LMB] Place | [RMB] Demolish | [Z] Exit</color>",
                    "<color=#7CFC00>🔨 <b>РЕЖИМ СТРОИТЕЛЬСТВА!</b> [1–9] Выбор | [R] Поворот | [ЛКМ] Строить | [ПКМ] Снести | [Z] Выход</color>"
                ), 4.5f);
            }
        }
        else
        {
            if (ghostRoot != null) ghostRoot.SetActive(false);
        }
    }

    private void SelectPiece(PieceType type)
    {
        selectedPiece = type;
        RebuildGhostMesh();
    }

    private void EnsureMaterials()
    {
        if (woodMat != null) return;

        Shader urpLit = IslandAssetRegistry.FindShader("Universal Render Pipeline/Lit", "Standard");

        Texture2D barkTex = IslandAssetRegistry.Load<Texture2D>("Assets/ForestVision/Materials/Barks/Textures/Barks_1.png");
        if (barkTex == null) barkTex = IslandAssetRegistry.Load<Texture2D>("Assets/Medieval_house_lite/Textures/doors/doors_BaseColor.png");

        if (urpLit != null)
        {
            woodMat = new Material(urpLit);
            woodMat.color = new Color(0.68f, 0.50f, 0.34f);
            woodMat.SetFloat("_Smoothness", 0.14f);
            woodMat.enableInstancing = true;
            if (barkTex != null)
            {
                woodMat.SetTexture("_BaseMap", barkTex);
                woodMat.mainTexture = barkTex;
            }

            darkBeamMat = new Material(urpLit);
            darkBeamMat.color = new Color(0.42f, 0.29f, 0.18f);
            darkBeamMat.SetFloat("_Smoothness", 0.12f);
            darkBeamMat.enableInstancing = true;
            if (barkTex != null)
            {
                darkBeamMat.SetTexture("_BaseMap", barkTex);
                darkBeamMat.mainTexture = barkTex;
            }

            // Haqiqiy yumshoq matoli divan materiallari (GPU Instanced):
            sofaFabricMat = new Material(urpLit) { name = "Sofa_Upholstery_Mat" };
            Color fabCol = new Color(0.46f, 0.18f, 0.16f); // Chuqur iliq bordo-jigarrang baxmal mato
            sofaFabricMat.color = fabCol;
            if (sofaFabricMat.HasProperty("_BaseColor")) sofaFabricMat.SetColor("_BaseColor", fabCol);
            if (sofaFabricMat.HasProperty("_Smoothness")) sofaFabricMat.SetFloat("_Smoothness", 0.22f);
            sofaFabricMat.enableInstancing = true;

            sofaCushionMat = new Material(urpLit) { name = "Sofa_PlushCushion_Mat" };
            Color cushCol = new Color(0.84f, 0.78f, 0.68f); // Yumshoq qaymoqrang zig'ir to'shak
            sofaCushionMat.color = cushCol;
            if (sofaCushionMat.HasProperty("_BaseColor")) sofaCushionMat.SetColor("_BaseColor", cushCol);
            if (sofaCushionMat.HasProperty("_Smoothness")) sofaCushionMat.SetFloat("_Smoothness", 0.16f);
            sofaCushionMat.enableInstancing = true;

            sofaPillowMat = new Material(urpLit) { name = "Sofa_Pillow_Mat" };
            Color pilCol = new Color(0.86f, 0.64f, 0.28f); // Iliq oltinrang yostiqlar
            sofaPillowMat.color = pilCol;
            if (sofaPillowMat.HasProperty("_BaseColor")) sofaPillowMat.SetColor("_BaseColor", pilCol);
            if (sofaPillowMat.HasProperty("_Smoothness")) sofaPillowMat.SetFloat("_Smoothness", 0.18f);
            sofaPillowMat.enableInstancing = true;

            sofaBlanketMat = new Material(urpLit) { name = "Sofa_Blanket_Mat" };
            Color blkCol = new Color(0.20f, 0.34f, 0.44f); // To'q moviy jun adyol
            sofaBlanketMat.color = blkCol;
            if (sofaBlanketMat.HasProperty("_BaseColor")) sofaBlanketMat.SetColor("_BaseColor", blkCol);
            if (sofaBlanketMat.HasProperty("_Smoothness")) sofaBlanketMat.SetFloat("_Smoothness", 0.14f);
            sofaBlanketMat.enableInstancing = true;
        }

        Shader ghostShader = IslandAssetRegistry.FindTransparentShader();

        ghostValidMat = MakeGhostMat(ghostShader, new Color(0.18f, 0.92f, 0.35f, 0.48f));
        ghostSnapMat = MakeGhostMat(ghostShader, new Color(0.20f, 0.95f, 1.0f, 0.58f));
        ghostInvalidMat = MakeGhostMat(ghostShader, new Color(0.95f, 0.22f, 0.18f, 0.48f));
    }

    private Material MakeGhostMat(Shader s, Color c)
    {
        if (s == null)
        {
            s = IslandAssetRegistry.FindTransparentShader();
        }
        if (s == null) return null;

        Material m = new Material(s);
        m.color = c;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_UseVertexColor")) m.SetFloat("_UseVertexColor", 0f);
        if (m.HasProperty("_SrcBlend")) m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        if (m.HasProperty("_DstBlend")) m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        if (m.HasProperty("_ZWrite")) m.SetInt("_ZWrite", 0);
        m.renderQueue = 3050;
        return m;
    }

    private void RebuildGhostMesh()
    {
        EnsureMaterials();
        if (ghostRoot != null) Destroy(ghostRoot);
        ghostRenderers.Clear();

        ghostRoot = BuildPieceVisual(selectedPiece, true);
        ghostRoot.name = "Build_Ghost_Preview";
        ghostBuiltType = selectedPiece;

        foreach (var col in ghostRoot.GetComponentsInChildren<Collider>(true))
        {
            Destroy(col);
        }
        foreach (var r in ghostRoot.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sharedMaterial = ghostValidMat;
            ghostRenderers.Add(r);
        }
    }

    private void UpdateGhostPlacement()
    {
        if (ghostRoot == null || ghostBuiltType != selectedPiece) RebuildGhostMesh();
        ghostRoot.SetActive(true);

        Transform cam = player.cameraTransform != null ? player.cameraTransform : Camera.main.transform;
        Vector3 rayOrigin = cam.position;
        Vector3 rayDir = cam.forward;

        // Avval buzish uchun qarab turgan qurilgan qismni tekshirish:
        aimedDemolishPiece = null;
        if (Physics.Raycast(rayOrigin, rayDir, out RaycastHit demHit, 10.5f, ~0, QueryTriggerInteraction.Ignore))
        {
            aimedDemolishPiece = demHit.collider.GetComponentInParent<BuiltStructurePiece>();
        }

        // Joylashuv nuqtasini aniqlash: Himoya to'sig'i va Poydevor uchun boshqa to'siqlar ustiga chiqib ketmasin!
        Vector3 rawPoint = rayOrigin + rayDir * 6.5f;
        int hitCount = Physics.RaycastNonAlloc(rayOrigin, rayDir, buildPlacementHits, 11.5f, ~0, QueryTriggerInteraction.Ignore);
        float minDist = float.MaxValue;
        bool ignoreBuiltPiece = (selectedPiece == PieceType.Palisade || selectedPiece == PieceType.Foundation);
        for (int hIdx = 0; hIdx < hitCount; hIdx++)
        {
            float d = buildPlacementHits[hIdx].distance;
            if (d >= minDist) continue;

            Collider col = buildPlacementHits[hIdx].collider;
            if (col == null) continue;
            Transform ht = col.transform;
            if (ht == player.transform || ht.IsChildOf(player.transform)) continue;
            // To'siq yoki poydevor qo'yayotganda boshqa to'siqning ustini zamin deb hisoblamaymiz!
            if (ignoreBuiltPiece && ht.GetComponentInParent<BuiltStructurePiece>() != null)
            {
                continue;
            }
            minDist = d;
            rawPoint = buildPlacementHits[hIdx].point;
        }

        float groundY = SampleGroundY(rawPoint);
        if (selectedPiece == PieceType.Foundation || selectedPiece == PieceType.Palisade)
        {
            rawPoint.y = groundY;
        }
        else if (rawPoint.y < groundY)
        {
            rawPoint.y = groundY;
        }

        float angleStep = (selectedPiece == PieceType.Palisade || selectedPiece == PieceType.Sofa) ? 45f : 90f;
        float baseYaw = Mathf.Round((player.transform.eulerAngles.y + userYawOffset) / angleStep) * angleStep;
        currentPlacePos = rawPoint;
        currentPlaceRot = Quaternion.Euler(0f, baseYaw, 0f);
        currentIsSnapped = false;

        // MAGNIT-SNAP QIDIRUVI (Eng yaqin qo'shni pol, yarim pol, devor, burchak, tom yoki zina nuqtasiga yopishish!):
        if (TryFindBestSnapSocket(rawPoint, out Vector3 snapPos, out Quaternion snapRot))
        {
            currentPlacePos = snapPos;
            currentPlaceRot = snapRot;
            currentIsSnapped = true;
        }

        ghostRoot.transform.position = currentPlacePos;
        ghostRoot.transform.rotation = currentPlaceRot;

        int cost = PieceWoodCosts[(int)selectedPiece];
        bool hasEnoughWood = (player.woodCount >= cost);
        bool notUnderwater = currentPlacePos.y >= 0.4f;
        bool blockedByExisting = IsBlockedByExistingPiece(currentPlacePos, selectedPiece);
        bool blockedByWorld = IsBlockedByWorldObstacle(currentPlacePos, currentPlaceRot, selectedPiece, out string worldBlockReason);

        currentCanBuild = hasEnoughWood && notUnderwater && !blockedByExisting && !blockedByWorld;
        if (!notUnderwater) currentBlockReason = Loc.T("Suv ichiga qurib bo'lmaydi!", "Cannot build underwater!", "Нельзя строить в воде!");
        else if (blockedByWorld) currentBlockReason = worldBlockReason;
        else if (blockedByExisting) currentBlockReason = Loc.T("Bu joyda allaqachon qurilma bor!", "A structure is already here!", "Здесь уже есть постройка!");
        else if (!hasEnoughWood) currentBlockReason = Loc.T($"Yog'och yetmaydi ({cost} ta kerak)!", $"Not enough Wood ({cost} needed)!", $"Не хватает дерева (нужно {cost})!");
        else currentBlockReason = "";

        currentPlacementHint = "";
        if (currentCanBuild && selectedPiece == PieceType.Roof)
        {
            for (int i = 0; i < placedPieces.Count; i++)
            {
                BuiltStructurePiece st = placedPieces[i];
                if (st == null || st.pieceType != PieceType.Stairs) continue;
                float dy = currentPlacePos.y - st.transform.position.y;
                if (Mathf.Abs(dy - WALL_HEIGHT) < 0.85f)
                {
                    float dx = currentPlacePos.x - st.transform.position.x;
                    float dz = currentPlacePos.z - st.transform.position.z;
                    if (dx * dx + dz * dz < 1.85f * 1.85f)
                    {
                        currentPlacementHint = Loc.T(
                            "⚠️ Zina ustini yopib qo'yadi! Ochiq qoldirish uchun [9] Yarim Pol qo'ying",
                            "⚠️ Will block the stair opening! Use [9] Half Floor to leave it open",
                            "⚠️ Перекроет проход над лестницей! Используйте [9] Полупол"
                        );
                        break;
                    }
                }
            }
        }

        Material targetMat = !currentCanBuild ? ghostInvalidMat : (currentIsSnapped ? ghostSnapMat : ghostValidMat);
        for (int i = 0; i < ghostRenderers.Count; i++)
        {
            if (ghostRenderers[i] != null) ghostRenderers[i].sharedMaterial = targetMat;
        }
    }

    private bool TryFindBestSnapSocket(Vector3 aimPoint, out Vector3 bestPos, out Quaternion bestRot)
    {
        bestPos = aimPoint;
        bestRot = currentPlaceRot;
        float bestDistSq = SNAP_RANGE * SNAP_RANGE;
        bool found = false;

        float half = GRID_SIZE * 0.5f;
        float quarter = GRID_SIZE * 0.25f;

        for (int i = 0; i < placedPieces.Count; i++)
        {
            BuiltStructurePiece p = placedPieces[i];
            if (p == null) continue;

            if ((p.transform.position - aimPoint).sqrMagnitude > 144f) continue;

            Transform pt = p.transform;
            Vector3 pPos = pt.position;
            Quaternion pRot = pt.rotation;
            Vector3 fwd = pt.forward;
            Vector3 right = pt.right;

            // 1. POYDEVOR (Foundation):
            if (selectedPiece == PieceType.Foundation)
            {
                if (p.pieceType == PieceType.Foundation)
                {
                    Vector3[] dirs = new Vector3[] { fwd, -fwd, right, -right };
                    for (int d = 0; d < 4; d++)
                    {
                        Vector3 cand = pPos + dirs[d] * GRID_SIZE;
                        float dSq = (cand - aimPoint).sqrMagnitude;
                        if (dSq < bestDistSq && !IsSpotOccupied(cand, PieceType.Foundation))
                        {
                            bestDistSq = dSq;
                            bestPos = cand;
                            bestRot = pRot;
                            found = true;
                        }
                    }
                }
                else if (IsWallCategory(p.pieceType))
                {
                    Vector3[] sides = new Vector3[] { fwd * half, -fwd * half };
                    for (int s = 0; s < 2; s++)
                    {
                        Vector3 cand = pPos + sides[s] - Vector3.up * 0.20f;
                        float dSq = (cand - aimPoint).sqrMagnitude;
                        if (dSq < bestDistSq && !IsSpotOccupied(cand, PieceType.Foundation))
                        {
                            bestDistSq = dSq;
                            bestPos = cand;
                            bestRot = pRot;
                            found = true;
                        }
                    }
                }
            }
            // 2. DEVOR / ESHIK / DERAZA -> Poydevor, Tom, Yarim Pol va Devor qirralariga ulanadi:
            else if (IsWallCategory(selectedPiece))
            {
                if (p.pieceType == PieceType.Foundation || p.pieceType == PieceType.Roof)
                {
                    Vector3[] edgeOffsets = new Vector3[]
                    {
                        fwd * half,
                        -fwd * half,
                        right * half,
                        -right * half
                    };
                    Quaternion[] edgeRots = new Quaternion[]
                    {
                        pRot,
                        pRot * Quaternion.Euler(0f, 180f, 0f),
                        pRot * Quaternion.Euler(0f, 90f, 0f),
                        pRot * Quaternion.Euler(0f, -90f, 0f)
                    };

                    for (int e = 0; e < 4; e++)
                    {
                        Vector3 cand = pPos + edgeOffsets[e] + Vector3.up * 0.20f;
                        float dSq = (cand - aimPoint).sqrMagnitude;
                        if (dSq < bestDistSq && !IsSpotOccupied(cand, PieceType.Wall))
                        {
                            bestDistSq = dSq;
                            bestPos = cand;
                            bestRot = edgeRots[e];
                            found = true;
                        }
                    }
                }
                else if (p.pieceType == PieceType.HalfFloor)
                {
                    Vector3[] halfEdges = new Vector3[]
                    {
                        fwd * quarter,
                        -fwd * quarter
                    };
                    Quaternion[] halfRots = new Quaternion[]
                    {
                        pRot,
                        pRot * Quaternion.Euler(0f, 180f, 0f)
                    };
                    for (int e = 0; e < 2; e++)
                    {
                        Vector3 cand = pPos + halfEdges[e] + Vector3.up * 0.20f;
                        float dSq = (cand - aimPoint).sqrMagnitude;
                        if (dSq < bestDistSq && !IsSpotOccupied(cand, PieceType.Wall))
                        {
                            bestDistSq = dSq;
                            bestPos = cand;
                            bestRot = halfRots[e];
                            found = true;
                        }
                    }
                }
                else if (IsWallCategory(p.pieceType))
                {
                    Vector3[] cands = new Vector3[]
                    {
                        pPos + right * GRID_SIZE,
                        pPos - right * GRID_SIZE,
                        pPos + Vector3.up * WALL_HEIGHT,
                        pPos + right * half + fwd * half,
                        pPos + right * half - fwd * half,
                        pPos - right * half + fwd * half,
                        pPos - right * half - fwd * half
                    };
                    Quaternion[] candRots = new Quaternion[]
                    {
                        pRot,
                        pRot,
                        pRot,
                        pRot * Quaternion.Euler(0f, 90f, 0f),
                        pRot * Quaternion.Euler(0f, -90f, 0f),
                        pRot * Quaternion.Euler(0f, -90f, 0f),
                        pRot * Quaternion.Euler(0f, 90f, 0f)
                    };
                    for (int c = 0; c < cands.Length; c++)
                    {
                        float dSq = (cands[c] - aimPoint).sqrMagnitude;
                        if (dSq < bestDistSq && !IsSpotOccupied(cands[c], PieceType.Wall))
                        {
                            bestDistSq = dSq;
                            bestPos = cands[c];
                            bestRot = candRots[c];
                            found = true;
                        }
                    }
                }
            }
            // 3. TOM (Roof):
            else if (selectedPiece == PieceType.Roof)
            {
                if (p.pieceType == PieceType.Foundation)
                {
                    Vector3 cand = pPos + Vector3.up * (WALL_HEIGHT + 0.20f);
                    float dSq = (cand - aimPoint).sqrMagnitude;
                    if (dSq < bestDistSq && !IsSpotOccupied(cand, PieceType.Roof))
                    {
                        bestDistSq = dSq;
                        bestPos = cand;
                        bestRot = pRot;
                        found = true;
                    }
                }
                else if (p.pieceType == PieceType.Roof)
                {
                    Vector3[] dirs = new Vector3[] { fwd, -fwd, right, -right };
                    for (int d = 0; d < 4; d++)
                    {
                        Vector3 cand = pPos + dirs[d] * GRID_SIZE;
                        float dSq = (cand - aimPoint).sqrMagnitude;
                        if (dSq < bestDistSq && !IsSpotOccupied(cand, PieceType.Roof))
                        {
                            bestDistSq = dSq;
                            bestPos = cand;
                            bestRot = pRot;
                            found = true;
                        }
                    }
                }
                else if (IsWallCategory(p.pieceType))
                {
                    Vector3[] sides = new Vector3[]
                    {
                        pPos + Vector3.up * WALL_HEIGHT + fwd * half,
                        pPos + Vector3.up * WALL_HEIGHT - fwd * half
                    };
                    for (int s = 0; s < 2; s++)
                    {
                        float dSq = (sides[s] - aimPoint).sqrMagnitude;
                        if (dSq < bestDistSq && !IsSpotOccupied(sides[s], PieceType.Roof))
                        {
                            bestDistSq = dSq;
                            bestPos = sides[s];
                            bestRot = pRot;
                            found = true;
                        }
                    }
                }
            }
            // 4. HIMOYA TO'SIG'I (Palisade Fence):
            else if (selectedPiece == PieceType.Palisade && p.pieceType == PieceType.Palisade)
            {
                Quaternion newRot = pRot * Quaternion.Euler(0f, userYawOffset, 0f);
                Vector3 newRight = newRot * Vector3.right;

                Vector3 rightJoint = pPos + right * (GRID_SIZE * 0.5f);
                Vector3 candRight = rightJoint + newRight * (GRID_SIZE * 0.5f);
                candRight.y = SampleGroundY(candRight);

                Vector3 leftJoint = pPos - right * (GRID_SIZE * 0.5f);
                Vector3 candLeft = leftJoint - newRight * (GRID_SIZE * 0.5f);
                candLeft.y = SampleGroundY(candLeft);

                float dR = (candRight - aimPoint).sqrMagnitude;
                if (dR < bestDistSq && !IsSpotOccupied(candRight, PieceType.Palisade))
                {
                    bestDistSq = dR;
                    bestPos = candRight;
                    bestRot = newRot;
                    found = true;
                }

                float dL = (candLeft - aimPoint).sqrMagnitude;
                if (dL < bestDistSq && !IsSpotOccupied(candLeft, PieceType.Palisade))
                {
                    bestDistSq = dL;
                    bestPos = candLeft;
                    bestRot = newRot;
                    found = true;
                }
            }
            // 5. YOG'OCH ZINA (Stairs) -> Markazga hamda chap/o'ng YARIM katak chetiga yopishadi!
            else if (selectedPiece == PieceType.Stairs)
            {
                if (p.pieceType == PieceType.Foundation || p.pieceType == PieceType.Roof)
                {
                    Quaternion[] stairRots = new Quaternion[]
                    {
                        pRot,
                        pRot * Quaternion.Euler(0f, 90f, 0f),
                        pRot * Quaternion.Euler(0f, 180f, 0f),
                        pRot * Quaternion.Euler(0f, 270f, 0f)
                    };
                    float[] latOffsets = new float[] { 0f, -quarter, quarter };

                    // A) Ichki zina (markaz + chap/o'ng yarim pol yoniga):
                    for (int r = 0; r < 4; r++)
                    {
                        Vector3 stairRight = stairRots[r] * Vector3.right;
                        for (int l = 0; l < latOffsets.Length; l++)
                        {
                            Vector3 cand = pPos + Vector3.up * 0.20f + stairRight * latOffsets[l];
                            float dSq = (cand - aimPoint).sqrMagnitude;
                            if (dSq < bestDistSq && !IsSpotOccupied(cand, PieceType.Stairs))
                            {
                                bestDistSq = dSq;
                                bestPos = cand;
                                bestRot = stairRots[r];
                                found = true;
                            }
                        }
                    }

                    // B) Tashqi kirish zinasi / Rampa:
                    Vector3[] edgeOffsets = new Vector3[]
                    {
                        pRot * new Vector3(0f, 0f, -GRID_SIZE),
                        pRot * new Vector3(0f, 0f, GRID_SIZE),
                        pRot * new Vector3(-GRID_SIZE, 0f, 0f),
                        pRot * new Vector3(GRID_SIZE, 0f, 0f)
                    };
                    for (int e = 0; e < 4; e++)
                    {
                        Vector3 cand = pPos + edgeOffsets[e] + Vector3.up * 0.20f;
                        float dSq = (cand - aimPoint).sqrMagnitude;
                        if (dSq < bestDistSq && !IsSpotOccupied(cand, PieceType.Stairs))
                        {
                            bestDistSq = dSq;
                            bestPos = cand;
                            bestRot = stairRots[e];
                            found = true;
                        }
                    }
                }
            }
            // 6. DAM OLISH DIVANI (Sofa):
            else if (selectedPiece == PieceType.Sofa)
            {
                if (p.pieceType == PieceType.Foundation || p.pieceType == PieceType.Roof || p.pieceType == PieceType.HalfFloor)
                {
                    Vector3 cand = new Vector3(aimPoint.x, pPos.y + (p.pieceType == PieceType.Foundation ? 0.20f : 0.24f), aimPoint.z);
                    float dSq = (cand - aimPoint).sqrMagnitude;
                    if (dSq < bestDistSq && !IsSpotOccupied(cand, PieceType.Sofa))
                    {
                        bestDistSq = dSq;
                        bestPos = cand;
                        bestRot = currentPlaceRot;
                        found = true;
                    }
                }
            }
            // 7. YARIM POL / YARIM TOM (HalfFloor) -> Zina yonidagi yarim bo'shliqni yopish yoki ayvon qurish uchun:
            else if (selectedPiece == PieceType.HalfFloor)
            {
                if (p.pieceType == PieceType.Foundation)
                {
                    Vector3 ceilBase = pPos + Vector3.up * (WALL_HEIGHT + 0.20f);
                    Vector3[] ceilOffsets = new Vector3[]
                    {
                        fwd * quarter,
                        -fwd * quarter,
                        right * quarter,
                        -right * quarter
                    };
                    Quaternion[] ceilRots = new Quaternion[]
                    {
                        pRot,
                        pRot,
                        pRot * Quaternion.Euler(0f, 90f, 0f),
                        pRot * Quaternion.Euler(0f, 90f, 0f)
                    };
                    for (int c = 0; c < 4; c++)
                    {
                        Vector3 cand = ceilBase + ceilOffsets[c];
                        float dSq = (cand - aimPoint).sqrMagnitude;
                        if (dSq < bestDistSq && !IsSpotOccupied(cand, PieceType.HalfFloor))
                        {
                            bestDistSq = dSq;
                            bestPos = cand;
                            bestRot = ceilRots[c];
                            found = true;
                        }
                    }

                    // Yerdagi tashqi yarim ayvonlar:
                    float edgeDist = half + quarter;
                    Vector3[] porchOffsets = new Vector3[]
                    {
                        fwd * edgeDist,
                        -fwd * edgeDist,
                        right * edgeDist,
                        -right * edgeDist
                    };
                    for (int c = 0; c < 4; c++)
                    {
                        Vector3 cand = pPos + porchOffsets[c];
                        float dSq = (cand - aimPoint).sqrMagnitude;
                        if (dSq < bestDistSq && !IsSpotOccupied(cand, PieceType.HalfFloor))
                        {
                            bestDistSq = dSq;
                            bestPos = cand;
                            bestRot = ceilRots[c];
                            found = true;
                        }
                    }
                }
                else if (IsWallCategory(p.pieceType))
                {
                    Vector3[] wallTops = new Vector3[]
                    {
                        pPos + Vector3.up * WALL_HEIGHT + fwd * quarter,
                        pPos + Vector3.up * WALL_HEIGHT - fwd * quarter
                    };
                    for (int s = 0; s < 2; s++)
                    {
                        float dSq = (wallTops[s] - aimPoint).sqrMagnitude;
                        if (dSq < bestDistSq && !IsSpotOccupied(wallTops[s], PieceType.HalfFloor))
                        {
                            bestDistSq = dSq;
                            bestPos = wallTops[s];
                            bestRot = pRot;
                            found = true;
                        }
                    }
                }
                else if (p.pieceType == PieceType.Roof)
                {
                    float edgeDist = half + quarter;
                    Vector3[] roofEdges = new Vector3[]
                    {
                        fwd * edgeDist,
                        -fwd * edgeDist,
                        right * edgeDist,
                        -right * edgeDist
                    };
                    Quaternion[] roofEdgeRots = new Quaternion[]
                    {
                        pRot,
                        pRot,
                        pRot * Quaternion.Euler(0f, 90f, 0f),
                        pRot * Quaternion.Euler(0f, 90f, 0f)
                    };
                    for (int c = 0; c < 4; c++)
                    {
                        Vector3 cand = pPos + roofEdges[c];
                        float dSq = (cand - aimPoint).sqrMagnitude;
                        if (dSq < bestDistSq && !IsSpotOccupied(cand, PieceType.HalfFloor))
                        {
                            bestDistSq = dSq;
                            bestPos = cand;
                            bestRot = roofEdgeRots[c];
                            found = true;
                        }
                    }
                }
                else if (p.pieceType == PieceType.HalfFloor)
                {
                    Vector3[] adjOffsets = new Vector3[]
                    {
                        fwd * half,
                        -fwd * half,
                        right * GRID_SIZE,
                        -right * GRID_SIZE
                    };
                    for (int c = 0; c < 4; c++)
                    {
                        Vector3 cand = pPos + adjOffsets[c];
                        float dSq = (cand - aimPoint).sqrMagnitude;
                        if (dSq < bestDistSq && !IsSpotOccupied(cand, PieceType.HalfFloor))
                        {
                            bestDistSq = dSq;
                            bestPos = cand;
                            bestRot = pRot;
                            found = true;
                        }
                    }
                }
            }
        }

        return found;
    }

    private bool IsBlockedByWorldObstacle(Vector3 pos, Quaternion rot, PieceType type, out string reason)
    {
        reason = "";

        // 1. Olov (Gulxan va Qo'riqlash mash'alalari ustiga/yopishib qurib bo'lmaydi):
        var fires = Campfire.AllCampfires;
        for (int i = 0; i < fires.Count; i++)
        {
            Campfire cf = fires[i];
            if (cf == null) continue;
            float dx = pos.x - cf.transform.position.x;
            float dz = pos.z - cf.transform.position.z;
            if (dx * dx + dz * dz < 2.1f * 2.1f)
            {
                reason = Loc.T("Olov / Gulxan ustiga qurib bo'lmaydi!", "Cannot build over fire / campfire!", "Нельзя строить поверх костра!");
                return true;
            }
        }

        var torches = IslandStandingTorchSystem.AllPlacedTorches;
        for (int i = 0; i < torches.Count; i++)
        {
            StandingPerimeterTorch st = torches[i];
            if (st == null) continue;
            float dx = pos.x - st.transform.position.x;
            float dz = pos.z - st.transform.position.z;
            if (dx * dx + dz * dz < 1.3f * 1.3f)
            {
                reason = Loc.T("Olov / Mash'ala ustiga qurib bo'lmaydi!", "Cannot build over fire / torch!", "Нельзя строить поверх факела!");
                return true;
            }
        }

        // 2. Fizik tekshiruv: faqat daraxtlar, to'nkalar va toshlar/qoyalar ustiga qurib bo'lmaydi; boshqa barcha joyda qurish erkin!
        Vector3 boxCenter;
        Vector3 halfExtents;
        if (type == PieceType.Foundation || type == PieceType.Roof)
        {
            boxCenter = pos + Vector3.up * 1.1f;
            halfExtents = new Vector3(1.92f, 1.8f, 1.92f);
        }
        else if (type == PieceType.HalfFloor)
        {
            boxCenter = pos + Vector3.up * 1.0f;
            halfExtents = new Vector3(1.92f, 1.5f, 0.95f);
        }
        else if (IsWallCategory(type) || type == PieceType.Palisade)
        {
            boxCenter = pos + Vector3.up * 1.5f;
            halfExtents = new Vector3(1.92f, 1.6f, 0.55f);
        }
        else
        {
            boxCenter = pos + Vector3.up * 0.9f;
            halfExtents = new Vector3(1.15f, 1.15f, 1.15f);
        }

        Collider[] hits = Physics.OverlapBox(boxCenter, halfExtents, rot, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i];
            if (col == null || col is TerrainCollider) continue;
            if (player != null && (col.transform == player.transform || col.transform.IsChildOf(player.transform))) continue;
            if (col.GetComponentInParent<BuiltStructurePiece>() != null) continue;

            if (col.GetComponentInParent<ChoppableTree>() != null || col.GetComponentInParent<WaterableTreeStump>() != null)
            {
                reason = Loc.T("Daraxt ustiga qurib bo'lmaydi! Avval daraxtni kesing.", "Cannot build on a tree! Chop it down first.", "Нельзя строить на дереве! Сначала срубите его.");
                return true;
            }

            CollectibleResource cr = col.GetComponentInParent<CollectibleResource>();
            if (cr != null && cr.resourceType == CollectibleResource.ResourceType.Stone)
            {
                reason = Loc.T("Tosh ustiga qurib bo'lmaydi!", "Cannot build on rocks!", "Нельзя строить на камнях!");
                return true;
            }

            string nLow = col.gameObject.name.ToLower();
            string pLow = col.transform.parent != null ? col.transform.parent.name.ToLower() : "";
            if (nLow.Contains("tree") || nLow.Contains("daraxt") || nLow.Contains("stump") || nLow.Contains("tonka") ||
                pLow.Contains("tree") || pLow.Contains("oak") || pLow.Contains("pine") || pLow.Contains("plane_tree"))
            {
                reason = Loc.T("Daraxt ustiga qurib bo'lmaydi!", "Cannot build on a tree!", "Нельзя строить на дереве!");
                return true;
            }
            if (nLow.Contains("rock") || nLow.Contains("stone") || nLow.Contains("tosh") || nLow.Contains("boulder") || nLow.Contains("cliff") ||
                pLow.Contains("rock") || pLow.Contains("tosh") || pLow.Contains("boulder"))
            {
                reason = Loc.T("Tosh ustiga qurib bo'lmaydi!", "Cannot build on rocks!", "Нельзя строить на камнях!");
                return true;
            }
        }

        // 3. Terrain ichidagi statik daraxtlarni tekshirish:
        if (cachedTerrain != null && cachedTerrain.terrainData != null)
        {
            TerrainData td = cachedTerrain.terrainData;
            Vector3 tPos = cachedTerrain.transform.position;
            TreeInstance[] trees = td.treeInstances;
            for (int t = 0; t < trees.Length; t++)
            {
                Vector3 wp = new Vector3(
                    tPos.x + trees[t].position.x * td.size.x,
                    pos.y,
                    tPos.z + trees[t].position.z * td.size.z);
                float dx = pos.x - wp.x;
                float dz = pos.z - wp.z;
                if (dx * dx + dz * dz < 2.15f * 2.15f)
                {
                    reason = Loc.T("Daraxt ustiga qurib bo'lmaydi!", "Cannot build on a tree!", "Нельзя строить на дереве!");
                    return true;
                }
            }
        }

        return false;
    }

    public bool IsPointInsidePlayerStructure(Vector3 worldPos, float margin = 0.65f)
    {
        float half = GRID_SIZE * 0.5f + margin;
        int nearbyWalls = 0;

        for (int i = 0; i < placedPieces.Count; i++)
        {
            BuiltStructurePiece p = placedPieces[i];
            if (p == null) continue;

            if (p.pieceType == PieceType.Foundation || p.pieceType == PieceType.Roof)
            {
                Vector3 local = p.transform.InverseTransformPoint(worldPos);
                if (Mathf.Abs(local.x) <= half && Mathf.Abs(local.z) <= half &&
                    worldPos.y >= p.transform.position.y - 1.2f && worldPos.y <= p.transform.position.y + 4.5f)
                {
                    return true;
                }
            }
            else if (p.pieceType == PieceType.HalfFloor)
            {
                Vector3 local = p.transform.InverseTransformPoint(worldPos);
                if (Mathf.Abs(local.x) <= half && Mathf.Abs(local.z) <= (GRID_SIZE * 0.25f + margin) &&
                    worldPos.y >= p.transform.position.y - 1.2f && worldPos.y <= p.transform.position.y + 4.5f)
                {
                    return true;
                }
            }
            else if (IsWallCategory(p.pieceType) || p.pieceType == PieceType.Palisade)
            {
                float dx = worldPos.x - p.transform.position.x;
                float dz = worldPos.z - p.transform.position.z;
                if (dx * dx + dz * dz <= 3.3f * 3.3f)
                {
                    nearbyWalls++;
                    if (nearbyWalls >= 2) return true;
                }
            }
        }
        return false;
    }

    private bool IsBlockedByExistingPiece(Vector3 pos, PieceType type)
    {
        for (int i = 0; i < placedPieces.Count; i++)
        {
            BuiltStructurePiece p = placedPieces[i];
            if (p == null) continue;
            Vector3 diff = p.transform.position - pos;
            float horizSq = diff.x * diff.x + diff.z * diff.z;

            if (type == PieceType.Palisade && p.pieceType == PieceType.Palisade)
            {
                if (horizSq < 2.95f * 2.95f) return true;
            }
            if (type == PieceType.HalfFloor && p.pieceType == PieceType.HalfFloor)
            {
                if (Mathf.Abs(diff.y) < 0.6f && horizSq < 0.85f * 0.85f) return true;
                continue;
            }
            if ((type == PieceType.HalfFloor && p.pieceType == PieceType.Roof) ||
                (type == PieceType.Roof && p.pieceType == PieceType.HalfFloor))
            {
                if (Mathf.Abs(diff.y) < 0.6f && horizSq < 1.55f * 1.55f) return true;
            }

            bool sameGroup = (p.pieceType == type) || (IsWallCategory(p.pieceType) && IsWallCategory(type));
            if (sameGroup && diff.sqrMagnitude < 1.35f * 1.35f)
            {
                return true;
            }
        }
        return false;
    }

    private bool IsSpotOccupied(Vector3 pos, PieceType checkCategory)
    {
        return IsBlockedByExistingPiece(pos, checkCategory);
    }

    private bool IsWallCategory(PieceType t)
    {
        return t == PieceType.Wall || t == PieceType.DoorWall || t == PieceType.WindowWall;
    }

    private float SampleGroundY(Vector3 p)
    {
        if (cachedTerrain != null)
        {
            return cachedTerrain.SampleHeight(p) + cachedTerrain.transform.position.y;
        }
        return p.y;
    }

    private void TryPlaceCurrentPiece()
    {
        if (placedPieces.Count >= MAX_PLACED_PIECES)
        {
            player.ShowNotification(Loc.T(
                $"<color=#FF6666>⚠️ Maksimal qurilish limiti ({MAX_PLACED_PIECES} ta qism) to'ldi! Yangisini qurish uchun eskisini [O'ng Klik] / [G] bilan buzishingiz mumkin.</color>",
                $"<color=#FF6666>⚠️ Max build limit ({MAX_PLACED_PIECES} pieces) reached! Demolish old pieces with [RMB] / [G].</color>",
                $"<color=#FF6666>⚠️ Достигнут лимит построек ({MAX_PLACED_PIECES} шт.)! Снесите старые [ПКМ] / [G].</color>"
            ), 3.5f);
            return;
        }
        int cost = PieceWoodCosts[(int)selectedPiece];
        string locPieceName = GetPieceName(selectedPiece);
        if (player.woodCount < cost)
        {
            player.ShowNotification(Loc.T(
                $"<color=#FF6666>⚠️ Yog'och yetmaydi! {locPieceName} uchun {cost} ta Yog'och kerak (Sizda: {player.woodCount}).</color>",
                $"<color=#FF6666>⚠️ Not enough Wood! {locPieceName} needs {cost} Wood (You have: {player.woodCount}).</color>",
                $"<color=#FF6666>⚠️ Не хватает дерева! Для {locPieceName} нужно {cost} (У вас: {player.woodCount}).</color>"
            ), 2.8f);
            return;
        }
        if (!currentCanBuild)
        {
            string warn = string.IsNullOrEmpty(currentBlockReason)
                ? Loc.T("Bu joyga qurib bo'lmaydi!", "Cannot build here!", "Здесь нельзя строить!")
                : currentBlockReason;
            player.ShowNotification($"<color=#FF6666>⚠️ {warn}</color>", 2.4f);
            return;
        }

        player.woodCount -= cost;

        GameObject builtObj = BuildPieceVisual(selectedPiece, false);
        builtObj.name = $"Built_{selectedPiece}_{placedPieces.Count + 1}";
        builtObj.transform.position = currentPlacePos;
        builtObj.transform.rotation = currentPlaceRot;

        BuiltStructurePiece comp = builtObj.AddComponent<BuiltStructurePiece>();
        comp.pieceType = selectedPiece;
        comp.woodRefund = cost;
        placedPieces.Add(comp);
        IslandMultiplayerManager.Instance?.NotifyLocalBuildPlaced((int)selectedPiece, currentPlacePos, currentPlaceRot);

        if (buildAudio != null && placeClip != null)
        {
            buildAudio.pitch = Random.Range(0.92f, 1.08f);
            buildAudio.PlayOneShot(placeClip, 0.90f * IslandDemoMenuManager.SfxVolume);
        }

        player.ShowNotification(Loc.T(
            $"<color=#7CFC00>🔨 {locPieceName} qurildi! (-{cost} Yog'och | Qoldi: {player.woodCount})</color>",
            $"<color=#7CFC00>🔨 Built {locPieceName}! (-{cost} Wood | Left: {player.woodCount})</color>",
            $"<color=#7CFC00>🔨 Построено: {locPieceName}! (-{cost} Дерева | Осталось: {player.woodCount})</color>"
        ), 2.2f);
    }

    public BuiltStructurePiece AimedDemolishPiece => aimedDemolishPiece;

    public static string GetPieceName(PieceType type)
    {
        return GetLocalizedPieceName((int)type);
    }

    public void UpdateDemolishAimOnly()
    {
        Camera cam = (player != null && player.cameraTransform != null) ? player.cameraTransform.GetComponent<Camera>() : Camera.main;
        Vector3 rayOrigin = cam != null ? cam.transform.position : (player != null ? player.transform.position + Vector3.up * 1.6f : Vector3.zero);
        Vector3 rayDir = cam != null ? cam.transform.forward : Vector3.forward;

        aimedDemolishPiece = null;
        if (Physics.Raycast(rayOrigin, rayDir, out RaycastHit hit, 4.8f, ~0, QueryTriggerInteraction.Ignore))
        {
            aimedDemolishPiece = hit.collider.GetComponentInParent<BuiltStructurePiece>();
        }
    }

    public bool DemolishPiece(BuiltStructurePiece piece)
    {
        if (piece == null) return false;
        if (player == null) player = FirstPersonPlayerController.Instance;
        int refund = piece.woodRefund;
        string pName = GetPieceName(piece.pieceType);

        placedPieces.Remove(piece);
        Destroy(piece.gameObject);
        if (aimedDemolishPiece == piece) aimedDemolishPiece = null;

        if (player != null)
        {
            player.woodCount += refund;
            player.ShowNotification(Loc.T(
                $"<color=#7CFC00>♻️ <b>{pName.ToUpper()} QAYTARIB OLINDI!</b> +{refund} ta Yog'och inventarga qaytarildi (Jami: {player.woodCount}).</color>",
                $"<color=#7CFC00>♻️ <b>{pName.ToUpper()} DISMANTLED!</b> +{refund} Wood returned to inventory (Total: {player.woodCount}).</color>",
                $"<color=#7CFC00>♻️ <b>РАЗОБРАНО: {pName.ToUpper()}!</b> +{refund} Дерева возвращено (Всего: {player.woodCount}).</color>"
            ), 3.0f);
        }

        if (buildAudio != null && placeClip != null)
        {
            buildAudio.pitch = 0.78f;
            buildAudio.PlayOneShot(placeClip, 0.85f * IslandDemoMenuManager.SfxVolume);
        }
        return true;
    }

    public bool TryDismantleAimed(FirstPersonPlayerController p)
    {
        UpdateDemolishAimOnly();
        if (aimedDemolishPiece != null)
        {
            return DemolishPiece(aimedDemolishPiece);
        }
        return false;
    }

    private void TryDemolishAimedPiece()
    {
        if (aimedDemolishPiece != null)
        {
            DemolishPiece(aimedDemolishPiece);
        }
    }

    public List<BuiltStructurePiece> GetPlacedPieces()
    {
        return placedPieces;
    }

    /// <summary>
    /// Berilgan nuqta o'yinchi qurgan uy (poydevor, devor, eshik, deraza, tom yoki zabor) ichidaligini tekshiradi.
    /// </summary>
    public bool IsPointInsidePlayerHouse(Vector3 worldPos, float margin = 0.55f)
    {
        for (int i = 0; i < placedPieces.Count; i++)
        {
            BuiltStructurePiece piece = placedPieces[i];
            if (piece == null || piece.pieceType == PieceType.Sofa) continue;

            Vector3 local = piece.transform.InverseTransformPoint(worldPos);
            if (piece.pieceType == PieceType.Foundation ||
                piece.pieceType == PieceType.Roof ||
                piece.pieceType == PieceType.HalfFloor)
            {
                float halfX = GRID_SIZE * 0.5f + margin;
                float halfZ = (piece.pieceType == PieceType.HalfFloor ? GRID_SIZE * 0.25f : GRID_SIZE * 0.5f) + margin;
                if (Mathf.Abs(local.x) <= halfX && Mathf.Abs(local.z) <= halfZ && local.y >= -1.8f && local.y <= 7.0f)
                {
                    return true;
                }
            }
            else if (piece.pieceType == PieceType.Wall ||
                     piece.pieceType == PieceType.DoorWall ||
                     piece.pieceType == PieceType.WindowWall ||
                     piece.pieceType == PieceType.Palisade)
            {
                if (Mathf.Abs(local.x) <= GRID_SIZE * 0.5f + margin * 0.6f &&
                    Mathf.Abs(local.z) <= 0.65f + margin &&
                    local.y >= -1.0f &&
                    local.y <= WALL_HEIGHT + 0.5f)
                {
                    return true;
                }
            }
        }
        return false;
    }

    public bool TryGetFloorHeightAt(Vector3 worldPos, out float floorY)
    {
        floorY = 0f;
        bool found = false;
        float bestY = float.NegativeInfinity;

        for (int i = 0; i < placedPieces.Count; i++)
        {
            BuiltStructurePiece p = placedPieces[i];
            if (p == null) continue;
            if (p.pieceType != PieceType.Foundation && p.pieceType != PieceType.HalfFloor) continue;

            Vector3 local = p.transform.InverseTransformPoint(worldPos);
            float halfX = GRID_SIZE * 0.5f + 0.15f;
            float halfZ = (p.pieceType == PieceType.HalfFloor ? GRID_SIZE * 0.25f : GRID_SIZE * 0.5f) + 0.15f;
            if (Mathf.Abs(local.x) <= halfX && Mathf.Abs(local.z) <= halfZ &&
                worldPos.y >= p.transform.position.y - 0.9f && worldPos.y <= p.transform.position.y + 2.6f)
            {
                float topY = p.transform.position.y + 0.24f;
                if (!found || topY > bestY)
                {
                    bestY = topY;
                    found = true;
                }
            }
        }

        if (found) floorY = bestY;
        return found;
    }

    private bool HasFoundationNear(Vector3 probeWorldPos, float refY, out BuiltStructurePiece foundation)
    {
        foundation = null;
        for (int i = 0; i < placedPieces.Count; i++)
        {
            BuiltStructurePiece p = placedPieces[i];
            if (p == null || p.pieceType != PieceType.Foundation) continue;
            if (Mathf.Abs(p.transform.position.y - refY) > 0.85f) continue;

            Vector3 local = p.transform.InverseTransformPoint(probeWorldPos);
            if (Mathf.Abs(local.x) <= GRID_SIZE * 0.5f + 0.25f &&
                Mathf.Abs(local.z) <= GRID_SIZE * 0.5f + 0.25f)
            {
                foundation = p;
                return true;
            }
        }
        return false;
    }

    private bool HasRoofAbove(Vector3 floorCenter)
    {
        for (int i = 0; i < placedPieces.Count; i++)
        {
            BuiltStructurePiece p = placedPieces[i];
            if (p == null || (p.pieceType != PieceType.Roof && p.pieceType != PieceType.HalfFloor)) continue;
            float dx = p.transform.position.x - floorCenter.x;
            float dz = p.transform.position.z - floorCenter.z;
            if (dx * dx + dz * dz <= 3.0f * 3.0f && p.transform.position.y > floorCenter.y + 1.8f)
            {
                return true;
            }
        }
        return false;
    }

    private bool IsBlockedByWallPieceNear(Vector3 probePos, float refY)
    {
        for (int i = 0; i < placedPieces.Count; i++)
        {
            BuiltStructurePiece p = placedPieces[i];
            if (p == null) continue;
            if (!IsWallCategory(p.pieceType) && p.pieceType != PieceType.Palisade) continue;
            if (Mathf.Abs(p.transform.position.y - refY) > 1.2f) continue;
            float dx = p.transform.position.x - probePos.x;
            float dz = p.transform.position.z - probePos.z;
            if (dx * dx + dz * dz <= 1.6f * 1.6f) return true;
        }
        return false;
    }

    private void PopulateInteriorFloorPoints(NpcShelterTarget target, float baseFloorAnchorY, Vector3 doorCenter)
    {
        for (int i = 0; i < placedPieces.Count; i++)
        {
            BuiltStructurePiece f = placedPieces[i];
            if (f == null || f.pieceType != PieceType.Foundation) continue;
            if (Mathf.Abs(f.transform.position.y - baseFloorAnchorY) > 0.65f) continue;
            if (Vector3.Distance(f.transform.position, doorCenter) > 16.0f) continue;

            float fy = f.transform.position.y + 0.24f;
            Vector3 centerPt = new Vector3(f.transform.position.x, fy, f.transform.position.z);
            Vector3[] candidates = new Vector3[]
            {
                centerPt,
                centerPt + f.transform.right * 0.65f + f.transform.forward * 0.45f,
                centerPt - f.transform.right * 0.65f - f.transform.forward * 0.45f
            };

            for (int c = 0; c < candidates.Length; c++)
            {
                Vector3 pt = candidates[c];
                bool blocked = false;
                for (int s = 0; s < placedPieces.Count; s++)
                {
                    BuiltStructurePiece sp = placedPieces[s];
                    if (sp != null && sp.pieceType == PieceType.Sofa &&
                        Vector2.Distance(new Vector2(sp.transform.position.x, sp.transform.position.z), new Vector2(pt.x, pt.z)) < 1.1f)
                    {
                        blocked = true;
                        break;
                    }
                }
                if (!blocked)
                {
                    for (int fIdx = 0; fIdx < Campfire.AllCampfires.Count; fIdx++)
                    {
                        Campfire cf = Campfire.AllCampfires[fIdx];
                        if (cf != null && Vector2.Distance(new Vector2(cf.transform.position.x, cf.transform.position.z), new Vector2(pt.x, pt.z)) < 1.2f)
                        {
                            blocked = true;
                            break;
                        }
                    }
                }
                if (!blocked) target.interiorWalkPoints.Add(pt);
            }
        }
    }

    public bool TryFindBestPlayerHouseShelter(Vector3 npcPos, Vector3 playerPos, float maxRadius, bool isDog, out NpcShelterTarget target)
    {
        target = null;
        if (placedPieces == null || placedPieces.Count == 0) return false;

        float bestScore = float.NegativeInfinity;
        NpcShelterTarget bestTarget = null;
        Terrain activeT = Terrain.activeTerrain;

        // 1. Eshikli devor (DoorWall) mavjud bo'lgan uylarni qidirish:
        for (int i = 0; i < placedPieces.Count; i++)
        {
            BuiltStructurePiece dw = placedPieces[i];
            if (dw == null || dw.pieceType != PieceType.DoorWall) continue;

            Vector3 doorPos = dw.transform.position;
            float distNpc = Vector3.Distance(npcPos, doorPos);
            if (distNpc > maxRadius && Vector3.Distance(playerPos, doorPos) > maxRadius) continue;

            Vector3 fwd = dw.transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();

            bool fPlus = HasFoundationNear(doorPos + fwd * 1.8f, doorPos.y, out BuiltStructurePiece fPlusPiece);
            bool fMinus = HasFoundationNear(doorPos - fwd * 1.8f, doorPos.y, out BuiltStructurePiece fMinusPiece);
            if (!fPlus && !fMinus) continue;

            Vector3 inwardDir;
            BuiltStructurePiece insideFoundation;
            if (fPlus && !fMinus)
            {
                inwardDir = fwd;
                insideFoundation = fPlusPiece;
            }
            else if (fMinus && !fPlus)
            {
                inwardDir = -fwd;
                insideFoundation = fMinusPiece;
            }
            else
            {
                inwardDir = fwd;
                insideFoundation = fPlusPiece;
            }

            float fy = insideFoundation.transform.position.y + 0.24f;
            Vector3 outDoor = doorPos - inwardDir * 2.15f;
            if (TryGetFloorHeightAt(outDoor, out float outFloorY)) outDoor.y = outFloorY;
            else if (activeT != null) outDoor.y = activeT.SampleHeight(outDoor) + activeT.transform.position.y;
            else outDoor.y = fy - 0.12f;

            bool hasRoof = HasRoofAbove(insideFoundation.transform.position);
            bool playerNear = Vector3.Distance(playerPos, insideFoundation.transform.position) <= 14.0f;

            float score = (hasRoof ? 40f : 10f) + (playerNear ? 55f : 0f) - distNpc * 0.5f;
            if (score > bestScore)
            {
                bestScore = score;
                bestTarget = new NpcShelterTarget
                {
                    isValid = true,
                    isPlayerHouse = true,
                    outsideDoor = outDoor,
                    doorThreshold = new Vector3(doorPos.x, fy, doorPos.z),
                    insideEntry = new Vector3(doorPos.x + inwardDir.x * 1.75f, fy, doorPos.z + inwardDir.z * 1.75f),
                    floorY = fy,
                    doorComponent = dw.GetComponentInChildren<BuiltInteractiveDoor>(true),
                    ownerPiece = dw,
                    houseRoot = dw.transform
                };
                PopulateInteriorFloorPoints(bestTarget, insideFoundation.transform.position.y, doorPos);
                if (bestTarget.interiorWalkPoints.Count == 0)
                {
                    bestTarget.interiorWalkPoints.Add(bestTarget.insideEntry);
                }
            }
        }

        if (bestTarget != null)
        {
            target = bestTarget;
            return true;
        }

        // 2. Zaxira: Agar eshikli devor yo'q, lekin ochiq kirishli pol+tomli boshpana qurilgan bo'lsa:
        for (int i = 0; i < placedPieces.Count; i++)
        {
            BuiltStructurePiece f = placedPieces[i];
            if (f == null || f.pieceType != PieceType.Foundation) continue;

            float distNpc = Vector3.Distance(npcPos, f.transform.position);
            if (distNpc > maxRadius) continue;

            bool hasRoof = HasRoofAbove(f.transform.position);
            bool playerNear = Vector3.Distance(playerPos, f.transform.position) <= 14.0f;
            if (!hasRoof && !playerNear) continue;

            Vector3[] dirs = new Vector3[] { f.transform.forward, -f.transform.forward, f.transform.right, -f.transform.right };
            Vector3 chosenEdgePos = Vector3.zero;
            Vector3 chosenInward = Vector3.zero;
            bool foundOpenEdge = false;

            for (int d = 0; d < dirs.Length; d++)
            {
                Vector3 edgeCenter = f.transform.position + dirs[d] * (GRID_SIZE * 0.5f);
                if (!IsBlockedByWallPieceNear(edgeCenter, f.transform.position.y) &&
                    !HasFoundationNear(f.transform.position + dirs[d] * GRID_SIZE, f.transform.position.y, out _))
                {
                    chosenEdgePos = edgeCenter;
                    chosenInward = -dirs[d].normalized;
                    foundOpenEdge = true;
                    break;
                }
            }

            if (!foundOpenEdge) continue;

            float fy = f.transform.position.y + 0.24f;
            Vector3 outPt = chosenEdgePos - chosenInward * 2.0f;
            if (activeT != null) outPt.y = activeT.SampleHeight(outPt) + activeT.transform.position.y;
            else outPt.y = fy - 0.12f;

            float score = (hasRoof ? 25f : 5f) + (playerNear ? 45f : 0f) - distNpc * 0.5f;
            if (score > bestScore)
            {
                bestScore = score;
                bestTarget = new NpcShelterTarget
                {
                    isValid = true,
                    isPlayerHouse = true,
                    outsideDoor = outPt,
                    doorThreshold = new Vector3(chosenEdgePos.x, fy, chosenEdgePos.z),
                    insideEntry = new Vector3(chosenEdgePos.x + chosenInward.x * 1.65f, fy, chosenEdgePos.z + chosenInward.z * 1.65f),
                    floorY = fy,
                    doorComponent = null,
                    ownerPiece = f,
                    houseRoot = f.transform
                };
                PopulateInteriorFloorPoints(bestTarget, f.transform.position.y, chosenEdgePos);
                if (bestTarget.interiorWalkPoints.Count == 0)
                {
                    bestTarget.interiorWalkPoints.Add(new Vector3(f.transform.position.x, fy, f.transform.position.z));
                }
            }
        }

        if (bestTarget != null)
        {
            target = bestTarget;
            return true;
        }
        return false;
    }

    public bool IsPointNearPlayerBuilding(Vector3 worldPos, float minClearance = 5.0f)
    {
        float sq = minClearance * minClearance;
        for (int i = 0; i < placedPieces.Count; i++)
        {
            BuiltStructurePiece piece = placedPieces[i];
            if (piece == null || piece.pieceType == PieceType.Sofa) continue;
            float dx = worldPos.x - piece.transform.position.x;
            float dz = worldPos.z - piece.transform.position.z;
            if ((dx * dx + dz * dz) <= sq) return true;
        }
        return false;
    }

    public bool TryGetHousePushOutDirection(Vector3 worldPos, out Vector3 pushOutDir)
    {
        pushOutDir = Vector3.forward;
        Vector3 sum = Vector3.zero;
        int count = 0;
        const float maxCheckSq = 100f; // 10m radius

        for (int i = 0; i < placedPieces.Count; i++)
        {
            BuiltStructurePiece piece = placedPieces[i];
            if (piece == null || piece.pieceType == PieceType.Sofa) continue;
            Vector3 p = piece.transform.position;
            float dx = worldPos.x - p.x;
            float dz = worldPos.z - p.z;
            if ((dx * dx + dz * dz) <= maxCheckSq)
            {
                sum += p;
                count++;
            }
        }

        if (count == 0) return false;
        Vector3 avgCenter = sum / count;
        Vector3 dir = worldPos - avgCenter;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
        pushOutDir = dir.normalized;
        return true;
    }

    public void ClearAllPlacedPieces()
    {
        for (int i = 0; i < placedPieces.Count; i++)
        {
            if (placedPieces[i] != null && placedPieces[i].gameObject != null)
            {
                Destroy(placedPieces[i].gameObject);
            }
        }
        placedPieces.Clear();
    }

    public void RestorePiece(PieceType type, Vector3 pos, Quaternion rot)
    {
        EnsureMaterials();
        GameObject builtObj = BuildPieceVisual(type, false);
        builtObj.name = $"Built_{type}_{placedPieces.Count + 1}";
        builtObj.transform.position = pos;
        builtObj.transform.rotation = rot;

        BuiltStructurePiece comp = builtObj.AddComponent<BuiltStructurePiece>();
        comp.pieceType = type;
        comp.woodRefund = PieceWoodCosts[(int)type];
        placedPieces.Add(comp);
    }

    public void PlaceNetworkPiece(int pieceType, Vector3 pos, Quaternion rot)
    {
        int clamped = Mathf.Clamp(pieceType, 0, PieceWoodCosts.Length - 1);
        for (int i = 0; i < placedPieces.Count; i++)
        {
            if (placedPieces[i] != null && (placedPieces[i].transform.position - pos).sqrMagnitude < 0.12f)
            {
                return;
            }
        }
        RestorePiece((PieceType)clamped, pos, rot);
        if (buildAudio != null && placeClip != null)
        {
            buildAudio.PlayOneShot(placeClip, 0.7f * IslandDemoMenuManager.SfxVolume);
        }
    }

    /// <summary>
    /// Har bir qurilish detalini real yog'och to'sin va taxtalardan chiroyli 3D yig'ish (GPU Instanced — 0 FPS yuk!):
    /// </summary>
    private GameObject BuildPieceVisual(PieceType type, bool isGhost)
    {
        GameObject root = new GameObject($"Piece_{type}");

        switch (type)
        {
            case PieceType.Foundation:
            {
                // Asosiy 4x4m yog'och pol taxtasi:
                AddBox(root.transform, "Deck", new Vector3(0f, 0.12f, 0f), new Vector3(GRID_SIZE, 0.24f, GRID_SIZE), woodMat, !isGhost);
                // 4 ta burchak tirgak ustuni (qiya tepalikda havoda osilib qolmasligi uchun yerga qadaladi!):
                float c = GRID_SIZE * 0.44f;
                AddBox(root.transform, "Pillar_FL", new Vector3(-c, -1.1f, c), new Vector3(0.28f, 2.4f, 0.28f), darkBeamMat, false);
                AddBox(root.transform, "Pillar_FR", new Vector3(c, -1.1f, c), new Vector3(0.28f, 2.4f, 0.28f), darkBeamMat, false);
                AddBox(root.transform, "Pillar_BL", new Vector3(-c, -1.1f, -c), new Vector3(0.28f, 2.4f, 0.28f), darkBeamMat, false);
                AddBox(root.transform, "Pillar_BR", new Vector3(c, -1.1f, -c), new Vector3(0.28f, 2.4f, 0.28f), darkBeamMat, false);
                break;
            }

            case PieceType.Wall:
            {
                // Mustahkam yog'och devor paneli + 2 chetki burchak ustun + tepa/past to'sin (0 bo'shliq!):
                AddBox(root.transform, "Wall_Main", new Vector3(0f, WALL_HEIGHT * 0.5f, 0f), new Vector3(GRID_SIZE, WALL_HEIGHT, 0.26f), woodMat, !isGhost);
                AddBox(root.transform, "Post_L", new Vector3(-GRID_SIZE * 0.5f, WALL_HEIGHT * 0.5f, 0f), new Vector3(0.30f, WALL_HEIGHT + 0.08f, 0.30f), darkBeamMat, false);
                AddBox(root.transform, "Post_R", new Vector3(GRID_SIZE * 0.5f, WALL_HEIGHT * 0.5f, 0f), new Vector3(0.30f, WALL_HEIGHT + 0.08f, 0.30f), darkBeamMat, false);
                AddBox(root.transform, "Top_Beam", new Vector3(0f, WALL_HEIGHT - 0.12f, 0f), new Vector3(GRID_SIZE + 0.08f, 0.26f, 0.32f), darkBeamMat, false);
                AddBox(root.transform, "Bottom_Skirt", new Vector3(0f, -0.10f, 0f), new Vector3(GRID_SIZE, 0.26f, 0.26f), darkBeamMat, false);
                break;
            }

            case PieceType.DoorWall:
            {
                // Chap, o'ng va tepa eshik ramkasi + burchak ustunlar:
                AddBox(root.transform, "Left_Wall", new Vector3(-1.35f, WALL_HEIGHT * 0.5f, 0f), new Vector3(1.30f, WALL_HEIGHT, 0.26f), woodMat, !isGhost);
                AddBox(root.transform, "Right_Wall", new Vector3(1.35f, WALL_HEIGHT * 0.5f, 0f), new Vector3(1.30f, WALL_HEIGHT, 0.26f), woodMat, !isGhost);
                AddBox(root.transform, "Top_Lintel", new Vector3(0f, 2.78f, 0f), new Vector3(1.44f, 0.85f, 0.28f), darkBeamMat, !isGhost);
                AddBox(root.transform, "Post_L", new Vector3(-GRID_SIZE * 0.5f, WALL_HEIGHT * 0.5f, 0f), new Vector3(0.30f, WALL_HEIGHT + 0.08f, 0.30f), darkBeamMat, false);
                AddBox(root.transform, "Post_R", new Vector3(GRID_SIZE * 0.5f, WALL_HEIGHT * 0.5f, 0f), new Vector3(0.30f, WALL_HEIGHT + 0.08f, 0.30f), darkBeamMat, false);
                AddBox(root.transform, "Top_Beam", new Vector3(0f, WALL_HEIGHT - 0.12f, 0f), new Vector3(GRID_SIZE + 0.08f, 0.26f, 0.32f), darkBeamMat, false);
                AddBox(root.transform, "Bottom_Skirt_L", new Vector3(-1.35f, -0.10f, 0f), new Vector3(1.30f, 0.26f, 0.26f), darkBeamMat, false);
                AddBox(root.transform, "Bottom_Skirt_R", new Vector3(1.35f, -0.10f, 0f), new Vector3(1.30f, 0.26f, 0.26f), darkBeamMat, false);

                // Ochilib-yopiladigan haqiqiy eshik ([E] bilan ochiladi!):
                GameObject pivot = new GameObject("Door_Hinge_Pivot");
                pivot.transform.SetParent(root.transform, false);
                pivot.transform.localPosition = new Vector3(-0.68f, 0f, 0f);
                GameObject leaf = AddBox(pivot.transform, "Door_Leaf", new Vector3(0.68f, 1.16f, 0f), new Vector3(1.34f, 2.30f, 0.14f), darkBeamMat, !isGhost);
                // Tutqich:
                AddBox(leaf.transform, "Handle", new Vector3(0.50f, 0f, 0f), new Vector3(0.08f, 0.22f, 0.24f), woodMat, false);

                if (!isGhost)
                {
                    BuiltInteractiveDoor door = pivot.AddComponent<BuiltInteractiveDoor>();
                    door.doorPivot = pivot.transform;
                }
                break;
            }

            case PieceType.WindowWall:
            {
                // Pastki devor, tepa devor, chap/o'ng ustunlar + burchak ustunlar (o'rtada keng deraza — nayza otish mumkin!):
                AddBox(root.transform, "Win_Bottom", new Vector3(0f, 0.62f, 0f), new Vector3(GRID_SIZE, 1.24f, 0.26f), woodMat, !isGhost);
                AddBox(root.transform, "Win_Top", new Vector3(0f, 2.82f, 0f), new Vector3(GRID_SIZE, 0.76f, 0.26f), woodMat, !isGhost);
                AddBox(root.transform, "Win_Left", new Vector3(-1.45f, 1.85f, 0f), new Vector3(1.10f, 1.22f, 0.26f), woodMat, !isGhost);
                AddBox(root.transform, "Win_Right", new Vector3(1.45f, 1.85f, 0f), new Vector3(1.10f, 1.22f, 0.26f), woodMat, !isGhost);
                AddBox(root.transform, "Win_Sill", new Vector3(0f, 1.26f, 0f), new Vector3(1.90f, 0.12f, 0.36f), darkBeamMat, false);
                AddBox(root.transform, "Post_L", new Vector3(-GRID_SIZE * 0.5f, WALL_HEIGHT * 0.5f, 0f), new Vector3(0.30f, WALL_HEIGHT + 0.08f, 0.30f), darkBeamMat, false);
                AddBox(root.transform, "Post_R", new Vector3(GRID_SIZE * 0.5f, WALL_HEIGHT * 0.5f, 0f), new Vector3(0.30f, WALL_HEIGHT + 0.08f, 0.30f), darkBeamMat, false);
                AddBox(root.transform, "Top_Beam", new Vector3(0f, WALL_HEIGHT - 0.12f, 0f), new Vector3(GRID_SIZE + 0.08f, 0.26f, 0.32f), darkBeamMat, false);
                AddBox(root.transform, "Bottom_Skirt", new Vector3(0f, -0.10f, 0f), new Vector3(GRID_SIZE, 0.26f, 0.26f), darkBeamMat, false);
                break;
            }

            case PieceType.Roof:
            {
                // Mustahkam tekis tom/shift (devor ustiga mahkam yopiladi — tirqish qolmaydi!):
                AddBox(root.transform, "Roof_Slab", new Vector3(0f, 0.12f, 0f), new Vector3(GRID_SIZE + 0.28f, 0.24f, GRID_SIZE + 0.28f), darkBeamMat, !isGhost);
                AddBox(root.transform, "Roof_Beam_1", new Vector3(0f, 0.0f, -1.3f), new Vector3(GRID_SIZE, 0.18f, 0.20f), woodMat, false);
                AddBox(root.transform, "Roof_Beam_2", new Vector3(0f, 0.0f, 1.3f), new Vector3(GRID_SIZE, 0.18f, 0.20f), woodMat, false);
                break;
            }

            case PieceType.HalfFloor:
            {
                // Yarim pol / yarim tom (4m x 2m): zina yonini yopib, zina ochiq joyini saqlab qoladi!
                AddBox(root.transform, "Half_Slab", new Vector3(0f, 0.12f, 0f), new Vector3(GRID_SIZE + 0.22f, 0.24f, GRID_SIZE * 0.5f + 0.08f), darkBeamMat, !isGhost);
                AddBox(root.transform, "Half_Beam", new Vector3(0f, 0.0f, 0f), new Vector3(GRID_SIZE, 0.18f, 0.20f), woodMat, false);
                break;
            }

            case PieceType.Palisade:
            {
                // 8 ta uchli yog'och qoziqdan iborat haqiqiy qal'a himoya to'sig'i (Palisade Fence):
                int logs = 8;
                float step = GRID_SIZE / logs;
                for (int i = 0; i < logs; i++)
                {
                    float lx = -GRID_SIZE * 0.5f + step * (i + 0.5f);
                    float h = 2.65f + ((i % 2 == 0) ? 0.22f : -0.08f);
                    GameObject log = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    log.name = $"Fence_Log_{i}";
                    log.transform.SetParent(root.transform, false);
                    log.transform.localPosition = new Vector3(lx, h * 0.5f - 0.15f, 0f);
                    log.transform.localScale = new Vector3(0.46f, h * 0.5f, 0.46f);
                    Renderer r = log.GetComponent<Renderer>();
                    r.sharedMaterial = (i % 3 == 0) ? darkBeamMat : woodMat;
                    r.shadowCastingMode = (i == 0 || i == 4) ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    Destroy(log.GetComponent<Collider>());
                }
                // 2 ta gorizontal bog'lovchi to'sin:
                AddBox(root.transform, "Rail_Low", new Vector3(0f, 0.72f, 0f), new Vector3(GRID_SIZE, 0.18f, 0.54f), darkBeamMat, false);
                AddBox(root.transform, "Rail_High", new Vector3(0f, 1.95f, 0f), new Vector3(GRID_SIZE, 0.18f, 0.54f), darkBeamMat, false);

                // Zombilar o'ta olmasligi uchun yagona silliq BoxCollider:
                if (!isGhost)
                {
                    BoxCollider bc = root.AddComponent<BoxCollider>();
                    bc.center = new Vector3(0f, 1.35f, 0f);
                    bc.size = new Vector3(GRID_SIZE, 2.70f, 0.52f);
                }
                break;
            }

            case PieceType.Stairs:
            {
                // 2-Qavatga chiqish uchun qulay yog'och zina (Staircase):
                int steps = 10;
                float stepRun = (GRID_SIZE - 0.4f) / steps;
                float stepRise = WALL_HEIGHT / steps;
                float width = 1.75f;

                for (int s = 0; s < steps; s++)
                {
                    float sz = -GRID_SIZE * 0.5f + stepRun * (s + 0.5f);
                    float sy = stepRise * (s + 0.5f);
                    AddBox(root.transform, $"Step_{s}", new Vector3(0f, sy, sz), new Vector3(width, stepRise * 0.95f, stepRun * 1.05f), woodMat, false);
                }

                // Qiya yon to'sinlar (Stringers):
                float rampAngle = Mathf.Atan2(WALL_HEIGHT, GRID_SIZE) * Mathf.Rad2Deg;
                float rampLen = Mathf.Sqrt(GRID_SIZE * GRID_SIZE + WALL_HEIGHT * WALL_HEIGHT);
                Quaternion rampRot = Quaternion.Euler(-rampAngle, 0f, 0f);

                GameObject beamL = AddBox(root.transform, "Stringer_L", new Vector3(-width * 0.5f - 0.06f, WALL_HEIGHT * 0.5f, 0f), new Vector3(0.12f, 0.28f, rampLen), darkBeamMat, false);
                beamL.transform.localRotation = rampRot;

                GameObject beamR = AddBox(root.transform, "Stringer_R", new Vector3(width * 0.5f + 0.06f, WALL_HEIGHT * 0.5f, 0f), new Vector3(0.12f, 0.28f, rampLen), darkBeamMat, false);
                beamR.transform.localRotation = rampRot;

                // Tutqich / Panjara (Handrail):
                GameObject rail = AddBox(root.transform, "Handrail", new Vector3(width * 0.5f + 0.06f, WALL_HEIGHT * 0.5f + 0.92f, 0f), new Vector3(0.08f, 0.08f, rampLen), darkBeamMat, false);
                rail.transform.localRotation = rampRot;

                // O'yinchi zinadan tiqilmasdan, ravon yugurib chiqishi uchun silliq nishab rampa kollayder:
                if (!isGhost)
                {
                    GameObject colObj = new GameObject("Stair_Walk_Collider");
                    colObj.transform.SetParent(root.transform, false);
                    colObj.transform.localPosition = new Vector3(0f, WALL_HEIGHT * 0.5f + 0.05f, 0f);
                    colObj.transform.localRotation = rampRot;
                    BoxCollider bc = colObj.AddComponent<BoxCollider>();
                    bc.size = new Vector3(width, 0.18f, rampLen);
                }
                break;
            }

            case PieceType.Sofa:
            {
                Material uphMat = sofaFabricMat != null ? sofaFabricMat : darkBeamMat;
                Material cushMat = sofaCushionMat != null ? sofaCushionMat : woodMat;
                Material pilMat = sofaPillowMat != null ? sofaPillowMat : woodMat;
                Material blkMat = sofaBlanketMat != null ? sofaBlanketMat : uphMat;

                // 1. Mustahkam yong'oq yog'och karkas va 4 ta burama oyoqcha:
                AddBox(root.transform, "Sofa_WoodFrame", new Vector3(0f, 0.15f, 0f), new Vector3(2.26f, 0.12f, 0.98f), darkBeamMat, !isGhost);
                AddCylinder(root.transform, "Leg_FL", new Vector3(-1.02f, 0.05f, 0.40f), Quaternion.identity, new Vector3(0.09f, 0.05f, 0.09f), darkBeamMat);
                AddCylinder(root.transform, "Leg_FR", new Vector3(1.02f, 0.05f, 0.40f), Quaternion.identity, new Vector3(0.09f, 0.05f, 0.09f), darkBeamMat);
                AddCylinder(root.transform, "Leg_BL", new Vector3(-1.02f, 0.05f, -0.40f), Quaternion.identity, new Vector3(0.09f, 0.05f, 0.09f), darkBeamMat);
                AddCylinder(root.transform, "Leg_BR", new Vector3(1.02f, 0.05f, -0.40f), Quaternion.identity, new Vector3(0.09f, 0.05f, 0.09f), darkBeamMat);

                // 2. Yumshoq baxmal korpus asosi va orqa devori:
                AddBox(root.transform, "Sofa_UpholsteredBase", new Vector3(0f, 0.25f, 0.01f), new Vector3(2.22f, 0.14f, 0.94f), uphMat, false);
                AddBox(root.transform, "Sofa_OuterBack", new Vector3(0f, 0.64f, -0.42f), new Vector3(2.22f, 0.72f, 0.14f), uphMat, !isGhost);

                // 3. 3 ta alohida qalin yumshoq o'rindiq yostiqlari (Seat Cushions + yumaloq old qirrasi):
                AddBox(root.transform, "Seat_Collider_Main", new Vector3(0f, 0.39f, 0.06f), new Vector3(1.92f, 0.18f, 0.78f), cushMat, !isGhost);
                for (int c = -1; c <= 1; c++)
                {
                    float cx = c * 0.63f;
                    AddBox(root.transform, "Seat_Cushion_" + (c + 2), new Vector3(cx, 0.41f, 0.06f), new Vector3(0.60f, 0.17f, 0.76f), cushMat, false);
                    AddCylinder(root.transform, "Seat_FrontRoll_" + (c + 2), new Vector3(cx, 0.41f, 0.44f), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.16f, 0.30f, 0.16f), cushMat);

                    // Qiya ergonomik orqa yostiqlar (Back Cushions):
                    GameObject backCush = AddBox(root.transform, "Back_Cushion_" + (c + 2), new Vector3(cx, 0.72f, -0.27f), new Vector3(0.60f, 0.46f, 0.18f), cushMat, false);
                    backCush.transform.localRotation = Quaternion.Euler(-11f, 0f, 0f);
                }

                // 4. Yumaloq yostiqli chap va o'ng tirsaklagichlar (Rolled Armrests):
                AddBox(root.transform, "Armrest_L", new Vector3(-1.04f, 0.48f, 0.02f), new Vector3(0.18f, 0.42f, 0.90f), uphMat, !isGhost);
                AddCylinder(root.transform, "ArmRoll_L", new Vector3(-1.02f, 0.69f, 0.02f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.22f, 0.45f, 0.22f), uphMat);

                AddBox(root.transform, "Armrest_R", new Vector3(1.04f, 0.48f, 0.02f), new Vector3(0.18f, 0.42f, 0.90f), uphMat, !isGhost);
                AddCylinder(root.transform, "ArmRoll_R", new Vector3(1.02f, 0.69f, 0.02f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.22f, 0.45f, 0.22f), uphMat);

                // 5. Uxlash uchun yumshoq bosh yostig'i, yon yostiqchalar va taxlangan jun adyol:
                GameObject sleepPillow = AddBox(root.transform, "Sleep_Head_Pillow", new Vector3(-0.74f, 0.56f, 0.05f), new Vector3(0.38f, 0.13f, 0.52f), pilMat, false);
                sleepPillow.transform.localRotation = Quaternion.Euler(0f, 8f, -18f);

                GameObject throwPillow = AddBox(root.transform, "Throw_Cushion_R", new Vector3(0.76f, 0.60f, -0.08f), new Vector3(0.34f, 0.32f, 0.14f), pilMat, false);
                throwPillow.transform.localRotation = Quaternion.Euler(-14f, -22f, 10f);

                AddBox(root.transform, "Folded_Sleep_Blanket", new Vector3(0.62f, 0.50f, 0.12f), new Vector3(0.56f, 0.06f, 0.68f), blkMat, false);

                if (!isGhost)
                {
                    BuiltInteractiveSofa sofa = root.AddComponent<BuiltInteractiveSofa>();
                    sofa.sitPoint = root.transform;
                }
                break;
            }
        }

        return root;
    }

    private GameObject AddCylinder(Transform parent, string name, Vector3 localPos, Quaternion localRot, Vector3 scale, Material mat)
    {
        GameObject obj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        obj.name = name;
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = localPos;
        obj.transform.localRotation = localRot;
        obj.transform.localScale = scale;
        Renderer r = obj.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        Destroy(obj.GetComponent<Collider>());
        return obj;
    }

    private GameObject AddBox(Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat, bool keepCollider)
    {
        GameObject obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obj.name = name;
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = localPos;
        obj.transform.localScale = scale;
        Renderer r = obj.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = keepCollider ? ShadowCastingMode.On : ShadowCastingMode.Off;
        r.receiveShadows = false;
        if (!keepCollider) Destroy(obj.GetComponent<Collider>());
        return obj;
    }

    void OnGUI()
    {
        // Faqat [Z] Qurilish Rejimi yoqilgandagina ixcham pastki panel ko'rinadi (oddiy o'yinda 0 yozuv!):
        if (!isBuildMode || player == null || IslandDemoMenuManager.IsMenuOpen || IslandWorldMap.IsMapOpen) return;

        if (barStyle == null)
        {
            barBgTex = IslandUiShared.MakeTex(new Color(0.06f, 0.09f, 0.13f, 0.88f));

            barStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                richText = true
            };
            barStyle.normal.textColor = Color.white;

            snapStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                richText = true
            };
            snapStyle.normal.textColor = new Color(0.25f, 1.0f, 1.0f);
        }

        bool isMobBuild = IslandMobileControls.IsMobileUIActive;
        // Agar qurib bo'lmaydigan to'siq bo'lsa sababini ko'rsatish, aks holda ogohlantirish/magnit ko'rsatkichi:
        if (!currentCanBuild && !string.IsNullOrEmpty(currentBlockReason))
        {
            GUI.Label(new Rect((Screen.width - 520f) * 0.5f, Screen.height * 0.54f, 520f, 28f),
                $"<color=#FF5555>⛔ {Loc.Auto(currentBlockReason)}</color>", snapStyle);
        }
        else if (currentCanBuild && !string.IsNullOrEmpty(currentPlacementHint))
        {
            GUI.Label(new Rect((Screen.width - 660f) * 0.5f, Screen.height * 0.54f, 660f, 28f),
                $"<color=#FFD166>{Loc.Auto(currentPlacementHint)}</color>", snapStyle);
        }
        else if (currentIsSnapped)
        {
            string snapMsg = isMobBuild
                ? Loc.T("🧲 MAGNIT ULANDI! ✅ QURISH ni bosing", "🧲 SNAPPED! Tap ✅ BUILD", "🧲 ПРИМАГНИЧЕНО! Нажмите ✅")
                : Loc.T("🧲 MAGNIT ULANDI! (Chap Klik — Qurish)", "🧲 SNAPPED! (LMB — Build)", "🧲 ПРИМАГНИЧЕНО! (ЛКМ — Строить)");
            GUI.Label(new Rect((Screen.width - 380f) * 0.5f, Screen.height * 0.54f, 380f, 26f), snapMsg, snapStyle);
        }
        else if (aimedDemolishPiece != null)
        {
            string demMsg = isMobBuild
                ? Loc.T($"<color=#FFD700>♻️ 🗑 BUZISH (+{aimedDemolishPiece.woodRefund} Yog'och)</color>",
                        $"<color=#FFD700>♻️ 🗑 DISMANTLE (+{aimedDemolishPiece.woodRefund} Wood)</color>",
                        $"<color=#FFD700>♻️ 🗑 РАЗОБРАТЬ (+{aimedDemolishPiece.woodRefund} Дерева)</color>")
                : Loc.T($"<color=#FFD700>♻️ [G] yoki O'ng Klik — Buzish (+{aimedDemolishPiece.woodRefund} Yog'och)</color>",
                        $"<color=#FFD700>♻️ [G] or RMB — Dismantle (+{aimedDemolishPiece.woodRefund} Wood)</color>",
                        $"<color=#FFD700>♻️ [G] или ПКМ — Разобрать (+{aimedDemolishPiece.woodRefund} Дерева)</color>");
            GUI.Label(new Rect((Screen.width - 420f) * 0.5f, Screen.height * 0.54f, 420f, 26f), demMsg, snapStyle);
        }

        int sel = (int)selectedPiece;
        int cost = PieceWoodCosts[sel];
        string woodCol = player.woodCount >= cost ? "#7CFC00" : "#FF5555";
        string pieceLocName = GetLocalizedPieceName(sel);

        if (isMobBuild)
        {
            float mw = Mathf.Min(Screen.width - 60f, 620f);
            float my = (Screen.height - Screen.safeArea.yMax) + 64f * Mathf.Clamp(Screen.height / 540f, 0.90f, 2.20f);
            Rect mr = new Rect((Screen.width - mw) * 0.5f, my, mw, 32f);
            GUI.DrawTexture(mr, barBgTex);
            string mobLine = Loc.T(
                $"🔨 <color=#FFD700>{pieceLocName}</color> ({cost} Yog'och)  |  Sizda: <color={woodCol}>🪵 {player.woodCount}</color>",
                $"🔨 <color=#FFD700>{pieceLocName}</color> ({cost} Wood)  |  Bag: <color={woodCol}>🪵 {player.woodCount}</color>",
                $"🔨 <color=#FFD700>{pieceLocName}</color> ({cost} Дерева)  |  У вас: <color={woodCol}>🪵 {player.woodCount}</color>");
            GUI.Label(mr, mobLine, barStyle);
            return;
        }

        float w = Mathf.Min(Screen.width - 30f, 1100f);
        float h = 58f;
        Rect r = new Rect((Screen.width - w) * 0.5f, Screen.height - h - 16f, w, h);
        GUI.DrawTexture(r, barBgTex);

        string line1 = Loc.T(
            $"🔨 <b>QURILISH REJIMI [Z]</b>  |  Tanlangan: <color=#FFD700>{pieceLocName}</color> ({cost} Yog'och)  |  Sizda: <color={woodCol}>🪵 {player.woodCount} ta</color>",
            $"🔨 <b>BUILD MODE [Z]</b>  |  Selected: <color=#FFD700>{pieceLocName}</color> ({cost} Wood)  |  In Bag: <color={woodCol}>🪵 {player.woodCount}</color>",
            $"🔨 <b>РЕЖИМ СТРОЙКИ [Z]</b>  |  Выбрано: <color=#FFD700>{pieceLocName}</color> ({cost} Дерева)  |  У вас: <color={woodCol}>🪵 {player.woodCount}</color>");
        string line2 = Loc.T(
            "[1] Pol  [2] Devor  [3] Eshik  [4] Deraza  [5] Tom  [6] To'siq  [7] Zina  [8] Divan  [9] Yarim Pol  •  <b>[R]</b> Burish  •  <b>Chap Klik</b> Qurish  •  <b>[G/O'ng]</b> Buzish",
            "[1] Floor  [2] Wall  [3] Door  [4] Window  [5] Roof  [6] Fence  [7] Stairs  [8] Sofa  [9] Half Floor  •  <b>[R]</b> Rotate  •  <b>LMB</b> Build  •  <b>[G/RMB]</b> Dismantle",
            "[1] Пол  [2] Стена  [3] Дверь  [4] Окно  [5] Крыша  [6] Забор  [7] Лестн.  [8] Диван  [9] Полупол  •  <b>[R]</b> Поворот  •  <b>ЛКМ</b> Строить  •  <b>[G/ПКМ]</b> Разобрать");

        GUI.Label(new Rect(r.x, r.y + 4f, w, 24f), line1, barStyle);
        GUI.Label(new Rect(r.x, r.y + 28f, w, 24f), line2, barStyle);
    }

    private static string GetLocalizedPieceName(int idx)
    {
        switch (idx)
        {
            case 0: return Loc.T("🪵 Poydevor (Pol)", "🪵 Foundation (Floor)", "🪵 Фундамент (Пол)");
            case 1: return Loc.T("🧱 Yog'och Devor", "🧱 Wooden Wall", "🧱 Деревянная стена");
            case 2: return Loc.T("🚪 Eshikli Devor", "🚪 Doorway Wall", "🚪 Стена с дверью");
            case 3: return Loc.T("🪟 Derazali Devor", "🪟 Window Wall", "🪟 Стена с окном");
            case 4: return Loc.T("🏠 Tom / 2-Qavat Poli", "🏠 Roof / 2nd Floor", "🏠 Крыша / 2-й этаж");
            case 5: return Loc.T("🛡️ Himoya To'sig'i", "🛡️ Palisade Fence", "🛡️ Защитный частокол");
            case 6: return Loc.T("🪜 Yog'och Zina (2-Qavat)", "🪜 Wooden Stairs", "🪜 Деревянная лестница");
            case 7: return Loc.T("🛋️ Dam Olish Divani", "🛋️ Rest Sofa", "🛋️ Диван для отдыха");
            case 8: return Loc.T("🪵 Yarim Pol / Tom", "🪵 Half Floor / Roof", "🪵 Полупол / Крыша");
            default: return "";
        }
    }
}

public class BuiltStructurePiece : MonoBehaviour
{
    public IslandBaseBuildingSystem.PieceType pieceType;
    public int woodRefund = 2;
}

public class BuiltInteractiveDoor : MonoBehaviour
{
    public Transform doorPivot;
    private bool isOpen = false;
    private bool wasEffectiveOpen = false;
    private bool audioInitialized = false;
    private float currentAngle = 0f;
    private float npcAutoOpenTimer = 0f;
    private AudioSource doorAudio;

    private static AudioClip s_doorOpenClip;
    private static AudioClip s_doorCloseClip;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetDoorClips()
    {
        s_doorOpenClip = null;
        s_doorCloseClip = null;
    }

    public bool IsOpenForPass => currentAngle >= 62f;

    public void OpenTemporarilyForNPC(float duration = 3.2f)
    {
        npcAutoOpenTimer = Mathf.Max(npcAutoOpenTimer, duration);
    }

    private void EnsureDoorAudio()
    {
        if (audioInitialized) return;
        audioInitialized = true;

        doorAudio = GetComponent<AudioSource>();
        if (doorAudio == null) doorAudio = gameObject.AddComponent<AudioSource>();
        doorAudio.spatialBlend = 0.82f;
        doorAudio.minDistance = 2.5f;
        doorAudio.maxDistance = 18.0f;
        doorAudio.playOnAwake = false;

        if (s_doorOpenClip == null) s_doorOpenClip = BuildDoorSoundClip(true);
        if (s_doorCloseClip == null) s_doorCloseClip = BuildDoorSoundClip(false);
        wasEffectiveOpen = isOpen || npcAutoOpenTimer > 0f;
    }

    /// <summary>
    /// Haqiqiy yog'och eshik zulfinining "shaq" etishi va oshiq-moshiq g'ichirlashi / yopilganda "to'q" etib joyiga tushish ovozi:
    /// </summary>
    private static AudioClip BuildDoorSoundClip(bool opening)
    {
        int sr = 44100;
        float dur = opening ? 0.42f : 0.34f;
        int samples = Mathf.CeilToInt(sr * dur);
        float[] data = new float[samples];
        float phase1 = 0f;
        float phase2 = 0f;

        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)sr;
            float s = 0f;

            if (opening)
            {
                // 1) Zulfin (latch) ochilishi (0..0.03s):
                if (t < 0.032f)
                {
                    float env = Mathf.Exp(-t * 145f);
                    s += Mathf.Sin(t * 2f * Mathf.PI * 640f) * 0.42f * env;
                    s += Mathf.Sin(t * 2f * Mathf.PI * 1220f) * 0.22f * env;
                }
                // 2) Yog'och oshiq-moshiq mayin g'ichirlashi (0.04..0.38s):
                if (t >= 0.035f && t <= 0.39f)
                {
                    float u = (t - 0.035f) / 0.355f;
                    float env = Mathf.Sin(u * Mathf.PI) * 0.34f;
                    float freq = Mathf.Lerp(175f, 248f, u) + Mathf.Sin(u * 34f) * 14f;
                    phase1 += 2f * Mathf.PI * freq / sr;
                    phase2 += 2f * Mathf.PI * (freq * 1.98f) / sr;
                    float stickSlip = Mathf.Sin(phase1) * 0.68f + Mathf.Sin(phase2) * 0.32f;
                    s += stickSlip * env;
                }
            }
            else
            {
                // 1) Qisqa yopilish harakati (0..0.17s):
                if (t < 0.175f)
                {
                    float u = t / 0.175f;
                    float env = Mathf.Sin(u * Mathf.PI) * 0.24f;
                    float freq = Mathf.Lerp(232f, 162f, u);
                    phase1 += 2f * Mathf.PI * freq / sr;
                    s += Mathf.Sin(phase1) * env;
                }
                // 2) Eshik kesakiga "to'q" etib yopilishi va zulfin tushishi (0.175..0.32s):
                if (t >= 0.175f)
                {
                    float dt = t - 0.175f;
                    float thudEnv = Mathf.Exp(-dt * 42f);
                    float clickEnv = Mathf.Exp(-dt * 170f);
                    s += Mathf.Sin(dt * 2f * Mathf.PI * 92f) * 0.62f * thudEnv;
                    s += Mathf.Sin(dt * 2f * Mathf.PI * 168f) * 0.30f * thudEnv;
                    s += Mathf.Sin(dt * 2f * Mathf.PI * 780f) * 0.28f * clickEnv;
                }
            }

            data[i] = Mathf.Clamp(s, -0.95f, 0.95f);
        }

        AudioClip clip = AudioClip.Create(opening ? "Door_Open_Wood" : "Door_Close_Wood", samples, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }

    private void PlayDoorSfx(bool opened)
    {
        EnsureDoorAudio();
        AudioClip clip = opened ? s_doorOpenClip : s_doorCloseClip;
        if (doorAudio != null && clip != null)
        {
            doorAudio.pitch = Random.Range(0.95f, 1.05f);
            doorAudio.PlayOneShot(clip, 0.85f * IslandDemoMenuManager.SfxVolume);
        }
    }

    void Update()
    {
        EnsureDoorAudio();

        if (npcAutoOpenTimer > 0f)
        {
            npcAutoOpenTimer -= Time.deltaTime;
        }

        bool effectiveOpen = isOpen || npcAutoOpenTimer > 0f;
        if (effectiveOpen != wasEffectiveOpen)
        {
            wasEffectiveOpen = effectiveOpen;
            PlayDoorSfx(effectiveOpen);
        }

        float targetAngle = effectiveOpen ? 95f : 0f;
        if (doorPivot != null && Mathf.Abs(currentAngle - targetAngle) > 0.1f)
        {
            currentAngle = Mathf.MoveTowards(currentAngle, targetAngle, Time.deltaTime * 240f);
            doorPivot.localRotation = Quaternion.Euler(0f, currentAngle, 0f);
        }

        if (IslandBaseBuildingSystem.IsBuildMode || IslandDemoMenuManager.IsMenuOpen || IslandWorldMap.IsMapOpen) return;

        FirstPersonPlayerController p = FirstPersonPlayerController.Instance;
        if (p == null || p.isIntroCutsceneActive) return;

        Vector3 doorPos = transform.position + transform.right * 0.65f;
        float doorDist = Vector3.Distance(p.transform.position, doorPos);
        if (doorDist <= 3.0f)
        {
            IslandInteractionFocus.RegisterCandidate(
                "built_door_" + GetEntityId(),
                isOpen
                    ? Loc.T("🚪 [E] Eshikni yopish", "🚪 [E] Close Door", "🚪 [E] Закрыть дверь")
                    : Loc.T("🚪 [E] Eshikni ochish", "🚪 [E] Open Door", "🚪 [E] Открыть дверь"),
                doorPos + Vector3.up * 1.0f,
                3.2f,
                0.45f,
                false,
                doorDist,
                0.6f,
                () => { isOpen = !isOpen; });
        }
    }
}

/// <summary>
/// O'yinchi qurgan shinam divanga [E] bosib o'tirish va dam olish tizimi.
/// O'tirganda personaj joni va charchog'i to'liq tiklanadi.
/// </summary>
public class BuiltInteractiveSofa : MonoBehaviour
{
    public static bool IsAnyPlayerSitting { get; private set; }

    public Transform sitPoint;
    private bool isPlayerSitting = false;
    private FirstPersonPlayerController player;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSittingFlag()
    {
        IsAnyPlayerSitting = false;
    }

    void OnDisable()
    {
        if (isPlayerSitting)
        {
            isPlayerSitting = false;
            IsAnyPlayerSitting = false;
        }
    }

    void Update()
    {
        if (IslandDreamArenaSystem.IsDreamActive) return;

        if (player == null)
        {
            player = FirstPersonPlayerController.Instance ?? FindAnyObjectByType<FirstPersonPlayerController>();
            if (player == null) return;
        }

        float dist = Vector3.Distance(player.transform.position, transform.position);
        if (isPlayerSitting)
        {
            IslandInteractionFocus.ConsumeThisFrame();
            if (player.playerHealth < player.maxPlayerHealth && Time.frameCount % 40 == 0)
            {
                player.playerHealth = Mathf.Min(player.playerHealth + 1, player.maxPlayerHealth);
            }
            player.SetInteractionPrompt(Loc.T(
                "🛋️ [Z] Yotib Uxlash (Tush ko'rish)  •  [E / WASD] Turish",
                "🛋️ [Z] Lie Down & Sleep (Dream)  •  [E / WASD] Stand Up",
                "🛋️ [Z] Лечь спать (Увидеть сон)  •  [E / WASD] Встать"
            ));

            if (Input.GetKeyDown(KeyCode.Z))
            {
                isPlayerSitting = false;
                IsAnyPlayerSitting = false;
                IslandDreamArenaSystem.EnsureExists().BeginSofaSleepAndDream(this);
                return;
            }

            bool getUp = Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Space) ||
                         Mathf.Abs(Input.GetAxisRaw("Horizontal")) > 0.15f || Mathf.Abs(Input.GetAxisRaw("Vertical")) > 0.15f;
            if (getUp)
            {
                StandUp();
            }
        }
        else if (dist <= 2.75f)
        {
            IslandInteractionFocus.RegisterCandidate(
                "built_sofa_" + GetEntityId(),
                Loc.T(
                    "🛋️ [E] Divanga O'tirish va Dam Olish ([Z] Uxlash)",
                    "🛋️ [E] Sit on Sofa & Rest ([Z] Sleep)",
                    "🛋️ [E] Сесть на диван и отдохнуть ([Z] Спать)"
                ),
                transform.position + Vector3.up * 0.45f,
                2.85f,
                0.45f,
                false,
                dist,
                0.5f,
                () => SitDown());
        }
    }

    void SitDown()
    {
        isPlayerSitting = true;
        IsAnyPlayerSitting = true;
        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        player.transform.position = transform.position + Vector3.up * 0.48f + transform.forward * 0.10f;
        player.transform.rotation = transform.rotation;
        if (cc != null) cc.enabled = true;
        player.ShowNotification(Loc.T(
            "<color=#7CFC00>🛋️ Yumshoq divanda dam olyapsiz. Yotib uxlash va tush ko'rish uchun <b>[Z]</b> bosing!</color>",
            "<color=#7CFC00>🛋️ Resting on the plush sofa. Press <b>[Z]</b> to lie down, sleep, and dream!</color>",
            "<color=#7CFC00>🛋️ Вы отдыхаете на мягком диване. Нажмите <b>[Z]</b>, чтобы уснуть и увидеть сон!</color>"
        ), 4.0f);
    }

    void StandUp()
    {
        isPlayerSitting = false;
        IsAnyPlayerSitting = false;
        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        player.transform.position = transform.position + transform.forward * 1.15f + Vector3.up * 0.1f;
        if (cc != null) cc.enabled = true;
        player.ShowNotification(Loc.T(
            "🏃 O'rningizdan turdingiz.",
            "🏃 You stood up.",
            "🏃 Вы встали."
        ), 1.5f);
    }
}
