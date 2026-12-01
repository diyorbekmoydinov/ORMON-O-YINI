using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Jangovar Otiladigan Nayza, Tungi Himoya Tuzoqlari va Yasash (Crafting [K]) Tizimi:
/// - [O'ng Sichqoncha (RMB)] — 3D Jangovar Nayzani nishonga otish (Zombilar, Ulkan Tog' Devlari va Akulalarga kuchli zarba!).
/// - [K] — Yasash (Crafting) menyusi:
///   1) 3x Jangovar Nayza yasash (2 Yog'och + 1 Tosh)
///   2) Tikanli Himoya Tuzog'i (Spike Trap) o'rnatish (3 Yog'och + 2 Tosh) — zombilarni qiynab o'ldiradi!
///   3) 2x Dorivor Malham [Q] yasash (2 Yog'och + 1 Qovurilgan baliq)
///   4) Qurolni O'tkirlash (+15 doimiy Bolta va Nayza kuchi — 4 Tosh + 3 Yog'och)
/// </summary>
public class IslandWeaponAndCraftSystem : MonoBehaviour
{
    public static IslandWeaponAndCraftSystem Instance { get; private set; }
    public static bool IsCraftMenuOpen => Instance != null && Instance.isCraftOpen;

    public int spearCount = 0; // Boshida nayza yo'q — yasaladi [K] yoki Oqsoqol do'konidan [B] olinadi
    public int trapCount = 0;  // Kema halokatida hech narsa bo'lmaydi — tuzoq [K] orqali yasaladi
    public bool isCraftOpen = false;

    private FirstPersonPlayerController player;
    private AudioSource sfxSource;
    private AudioClip throwClip;
    private AudioClip craftClip;
    private float nextThrowTime = 0f;

    private Texture2D panelBgTex;
    private Texture2D btnTex;
    private Texture2D btnHoverTex;
    private GUIStyle titleStyle;
    private GUIStyle buttonStyle;
    private GUIStyle hintStyle;
    private GUIStyle spearHudStyle;
    private GUIStyle slotStyle;
    private Texture2D slotBgTex;

    private static readonly List<IslandSpikeTrap> activeTraps = new List<IslandSpikeTrap>();

    // Object Pool: otiladigan nayzalar (Destroy/Instantiate o'rniga qayta ishlatish):
    private const int SPEAR_POOL_MAX = 12;
    private static readonly List<ThrownSpearProjectile> spearPool = new List<ThrownSpearProjectile>(SPEAR_POOL_MAX);
    private static readonly List<ThrownSpearProjectile> activeThrownSpears = new List<ThrownSpearProjectile>(16);

    // Umumiy keshlangan materiallar (har otishda klonlanmaydi, GPU Instancing yoqilgan):
    private static Material s_spearWoodMat;
    private static Material s_spearDarkMetalMat;
    private static Material s_spearSteelBladeMat;
    private static Material s_fbShaftMat;
    private static Material s_fbTipMat;
    private static Material s_trapWoodMat;
    private static Material s_trapTipMat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticPools()
    {
        activeTraps.Clear();
        spearPool.Clear();
        activeThrownSpears.Clear();
        s_spearWoodMat = null;
        s_spearDarkMetalMat = null;
        s_spearSteelBladeMat = null;
        s_fbShaftMat = null;
        s_fbTipMat = null;
        s_trapWoodMat = null;
        s_trapTipMat = null;
    }

    private static ThrownSpearProjectile AcquirePooledSpear()
    {
        while (spearPool.Count > 0)
        {
            int last = spearPool.Count - 1;
            ThrownSpearProjectile p = spearPool[last];
            spearPool.RemoveAt(last);
            if (p != null) return p;
        }
        return null;
    }

    public static void ReturnSpearToPool(ThrownSpearProjectile spear)
    {
        if (spear == null) return;
        activeThrownSpears.Remove(spear);
        if (spearPool.Contains(spear)) return;
        if (spearPool.Count >= SPEAR_POOL_MAX)
        {
            Destroy(spear.gameObject);
            return;
        }
        spear.ResetForPool();
        spearPool.Add(spear);
    }

    public static void RecallAllActiveThrownSpears()
    {
        for (int i = activeThrownSpears.Count - 1; i >= 0; i--)
        {
            ThrownSpearProjectile sp = activeThrownSpears[i];
            if (sp != null)
            {
                ReturnSpearToPool(sp);
            }
        }
        activeThrownSpears.Clear();
    }

    private static void EnsureSpearMaterials()
    {
        if (s_spearWoodMat != null && s_spearDarkMetalMat != null && s_spearSteelBladeMat != null) return;

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Diffuse");
        Texture2D barkTex = IslandAssetRegistry.Load<Texture2D>("Assets/ForestVision/Materials/Barks/Textures/Barks_1.png");

        s_spearWoodMat = new Material(urpLit) { name = "Spear_Wood_Mat" };
        s_spearWoodMat.color = new Color(0.42f, 0.26f, 0.14f);
        if (s_spearWoodMat.HasProperty("_BaseColor")) s_spearWoodMat.SetColor("_BaseColor", s_spearWoodMat.color);
        if (barkTex != null)
        {
            s_spearWoodMat.mainTexture = barkTex;
            if (s_spearWoodMat.HasProperty("_BaseMap")) s_spearWoodMat.SetTexture("_BaseMap", barkTex);
        }
        if (s_spearWoodMat.HasProperty("_Smoothness")) s_spearWoodMat.SetFloat("_Smoothness", 0.30f);
        s_spearWoodMat.enableInstancing = true;

        s_spearDarkMetalMat = new Material(urpLit) { name = "Spear_DarkMetal_Mat" };
        s_spearDarkMetalMat.color = new Color(0.20f, 0.22f, 0.25f);
        if (s_spearDarkMetalMat.HasProperty("_BaseColor")) s_spearDarkMetalMat.SetColor("_BaseColor", s_spearDarkMetalMat.color);
        if (s_spearDarkMetalMat.HasProperty("_Metallic")) s_spearDarkMetalMat.SetFloat("_Metallic", 0.85f);
        if (s_spearDarkMetalMat.HasProperty("_Smoothness")) s_spearDarkMetalMat.SetFloat("_Smoothness", 0.45f);
        s_spearDarkMetalMat.enableInstancing = true;

        s_spearSteelBladeMat = new Material(urpLit) { name = "Spear_SteelBlade_Mat" };
        s_spearSteelBladeMat.color = new Color(0.84f, 0.88f, 0.92f);
        if (s_spearSteelBladeMat.HasProperty("_BaseColor")) s_spearSteelBladeMat.SetColor("_BaseColor", s_spearSteelBladeMat.color);
        if (s_spearSteelBladeMat.HasProperty("_Metallic")) s_spearSteelBladeMat.SetFloat("_Metallic", 0.95f);
        if (s_spearSteelBladeMat.HasProperty("_Smoothness")) s_spearSteelBladeMat.SetFloat("_Smoothness", 0.88f);
        s_spearSteelBladeMat.enableInstancing = true;
    }

    private static void EnsureFallbackSpearMaterials(Shader fallbackShader)
    {
        if (s_fbShaftMat != null && s_fbTipMat != null) return;

        s_fbShaftMat = new Material(fallbackShader) { name = "Spear_Fallback_Shaft_Mat", color = new Color(0.45f, 0.28f, 0.14f) };
        s_fbShaftMat.enableInstancing = true;
        s_fbTipMat = new Material(fallbackShader) { name = "Spear_Fallback_Tip_Mat", color = new Color(0.76f, 0.78f, 0.82f) };
        s_fbTipMat.SetFloat("_Metallic", 0.85f);
        s_fbTipMat.SetFloat("_Smoothness", 0.65f);
        s_fbTipMat.enableInstancing = true;
    }

    // --- Saqlash/yuklash (IslandSaveSystem) uchun o'rnatilgan tuzoqlar API'si ---
    public static IReadOnlyList<IslandSpikeTrap> GetActiveTraps()
    {
        activeTraps.RemoveAll(item => item == null);
        return activeTraps;
    }

    public static void UnregisterTrap(IslandSpikeTrap trap)
    {
        activeTraps.Remove(trap);
    }

    public void ClearAllPlacedTraps()
    {
        for (int i = activeTraps.Count - 1; i >= 0; i--)
        {
            if (activeTraps[i] != null) Destroy(activeTraps[i].gameObject);
        }
        activeTraps.Clear();
    }

    public IslandSpikeTrap RestorePlacedTrap(Vector3 pos, Quaternion rot, int remainingUses, float lifetime)
    {
        if (remainingUses <= 0 || lifetime <= 0f) return null;
        activeTraps.RemoveAll(item => item == null);
        IslandSpikeTrap trap = BuildSpikeTrap(pos, rot);
        trap.RemainingUses = remainingUses;
        trap.RemainingLifetime = lifetime;
        return trap;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandWeaponAndCraftSystem");
        obj.AddComponent<IslandWeaponAndCraftSystem>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        sfxSource = gameObject.AddComponent<AudioSource>();
        sfxSource.spatialBlend = 0f;
        sfxSource.volume = 0.85f;

        throwClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_SpearThrow.wav")
                 ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/SpearThrow.wav");
        craftClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_WoodBuild.ogg")
                 ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/WoodChop.wav");
    }

    void Update()
    {
        if (IslandDemoMenuManager.IsMenuOpen || IslandWorldMap.IsMapOpen || IslandMysteryAndFinale.IsReadingNote || HermitBarterShop.IsShopOpen || IslandBaseBuildingSystem.IsBuildMode || IslandBackpackUI.IsBackpackOpen)
        {
            if (isCraftOpen) SetCraftOpen(false);
            return;
        }

        if (player == null)
        {
            player = FirstPersonPlayerController.Instance;
            if (player == null) player = FindAnyObjectByType<FirstPersonPlayerController>();
            return;
        }

        if (player.isOnShipDeck || player.isIntroCutsceneActive)
        {
            if (isCraftOpen) SetCraftOpen(false);
            return;
        }

        // Foydalanuvchi talabiga binoan [K] Yasash menyusi o'chirildi — kerakli narsalar faqat Oqsoqoldan ([B]) olinadi!
        if (isCraftOpen) SetCraftOpen(false);

        if (isCraftOpen) return;

        // [X] — Sumkadagi Tikanli Himoya Tuzog'ini yerga o'rnatish (tush paytida real tuzoq sarflanmaydi):
        if (Input.GetKeyDown(KeyCode.X) && !IslandDreamArenaSystem.IsDreamActive)
        {
            if (trapCount > 0)
            {
                if (PlaceSpikeTrapInFront())
                {
                    trapCount--;
                    PlayCraftSfx();
                    player.ShowNotification(Loc.T(
                        $"<color=#7CFC00>🪤 Tuzoq o'rnatildi! 50 soniyadan keyin o'zi yo'qoladi (yoki [E] bilan olib tashlang). Qoldi: {trapCount} ta</color>",
                        $"<color=#7CFC00>🪤 Spike trap placed! Lasts 50s (or pick up with [E]). Left: {trapCount}</color>",
                        $"<color=#7CFC00>🪤 Ловушка установлена! Исчезнет через 50с (или заберите [E]). Осталось: {trapCount}</color>"
                    ), 3.5f);
                }
            }
            else
            {
                player.ShowNotification(Loc.T(
                    "<color=#FF8844>🪤 Sumkada tuzoq yo'q! Oqsoqol do'konidan [B] oling!</color>",
                    "<color=#FF8844>🪤 No traps in bag! Buy one at Elder Shop [B]!</color>",
                    "<color=#FF8844>🪤 Нет ловушек в сумке! Купите в лавке [B]!</color>"
                ), 2.8f);
            }
        }

        // [O'ng sichqoncha tugmasi — RMB] bilan 3D Jangovar Nayzani FAQAT qo'lga olinganda otish:
        if (Input.GetMouseButtonDown(1) && !Cursor.visible && Time.time >= nextThrowTime &&
            player.GetCurrentHotbarItemType() == FirstPersonPlayerController.HotbarItemType.Spear &&
            !player.IsSpearBusy)
        {
            TryThrowSpear();
        }
    }

    public bool TryPlaceTrapFromUI()
    {
        if (player == null || trapCount <= 0) return false;
        if (PlaceSpikeTrapInFront())
        {
            trapCount--;
            PlayCraftSfx();
            player.ShowNotification(Loc.T(
                $"<color=#7CFC00>🪤 Tuzoq o'rnatildi! Qoldi: {trapCount} ta</color>",
                $"<color=#7CFC00>🪤 Spike trap placed! Left: {trapCount}</color>",
                $"<color=#7CFC00>🪤 Ловушка установлена! Осталось: {trapCount}</color>"
            ), 3.0f);
            return true;
        }
        return false;
    }

    public void SetCraftOpen(bool open)
    {
        isCraftOpen = open;
        Cursor.lockState = open ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = open;
    }

    public void TryThrowSpear()
    {
        if (player == null) return;

        // Nayzani faqat hotbardan qo'lga olingandagina otish mumkin:
        if (player.GetCurrentHotbarItemType() != FirstPersonPlayerController.HotbarItemType.Spear || player.IsSpearBusy)
        {
            return;
        }

        if (spearCount <= 0)
        {
            player.ShowNotification(Loc.T(
                "<color=#FF8844>🏹 Sizda nayza yo'q! Oqsoqol do'konidan [B] sotib oling!</color>",
                "<color=#FF8844>🏹 You have no spears! Buy one at Elder Shop [B]!</color>",
                "<color=#FF8844>🏹 У вас нет копья! Купите в лавке [B]!</color>"
            ), 2.8f);
            return;
        }

        nextThrowTime = Time.time + 0.55f;
        spearCount--;

        Transform camTr = player.cameraTransform != null ? player.cameraTransform : player.transform;
        Vector3 spawnPos = camTr.position + camTr.forward * 1.15f + camTr.right * 0.25f - camTr.up * 0.12f;
        Vector3 dir = camTr.forward;

        ThrownSpearProjectile proj = AcquirePooledSpear();
        if (proj == null)
        {
            GameObject spearObj = Build3DSpearVisual();
            proj = spearObj.AddComponent<ThrownSpearProjectile>();
        }
        proj.PrepareForLaunch(spawnPos, Quaternion.LookRotation(dir));
        proj.Launch(dir, 38.0f, 70 + player.axeBonusDamage, player);
        if (!activeThrownSpears.Contains(proj)) activeThrownSpears.Add(proj);

        if (sfxSource != null && throwClip != null)
        {
            sfxSource.pitch = Random.Range(0.92f, 1.12f);
            sfxSource.PlayOneShot(throwClip, 0.95f * IslandDemoMenuManager.SfxVolume);
        }

        player.TriggerArmThrowAnimation();
        player.ApplyActiveHotbarSlot();
    }

    private static Transform FindChildRecursive(Transform parent, string targetName)
    {
        if (parent == null) return null;
        Transform direct = parent.Find(targetName);
        if (direct != null) return direct;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform res = FindChildRecursive(parent.GetChild(i), targetName);
            if (res != null) return res;
        }
        return null;
    }

    private static Bounds ComputeLocalBounds(Transform spaceRoot, Transform searchRoot)
    {
        Bounds b = new Bounds(Vector3.zero, Vector3.zero);
        bool has = false;
        Matrix4x4 inv = spaceRoot.worldToLocalMatrix;

        foreach (var mf in searchRoot.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf == null || mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            Matrix4x4 m = inv * mf.transform.localToWorldMatrix;
            Vector3 c = mb.center;
            Vector3 e = mb.extents;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 pt = m.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                        if (!has)
                        {
                            b = new Bounds(pt, Vector3.zero);
                            has = true;
                        }
                        else
                        {
                            b.Encapsulate(pt);
                        }
                    }
                }
            }
        }
        return b;
    }

    /// <summary>
    /// Haqiqiy 3D Jangovar Nayzani (Spear.fbx) to'g'ri yo'nalish (+Z uchli), insoniy o'lcham va URP materiallari bilan yaratish:
    /// </summary>
    public static GameObject CreateRealSpearObject(string objName, float targetLength = 1.95f)
    {
        GameObject spearPrefab = IslandAssetRegistry.Load<GameObject>("Assets/Models/SurvivalSpear/Spear.fbx");
        if (spearPrefab != null)
        {
            GameObject root = new GameObject(objName);
            GameObject pivot = new GameObject("Spear_Visual_Pivot");
            pivot.transform.localPosition = Vector3.zero;
            pivot.transform.localRotation = Quaternion.identity;
            pivot.transform.localScale = Vector3.one;

            GameObject inst = Instantiate(spearPrefab, pivot.transform);
            inst.name = "Spear_FBX_Model";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;

            foreach (var col in inst.GetComponentsInChildren<Collider>(true)) Destroy(col);
            foreach (var cam in inst.GetComponentsInChildren<Camera>(true)) Destroy(cam.gameObject);
            foreach (var lgt in inst.GetComponentsInChildren<Light>(true)) Destroy(lgt.gameObject);

            // FBX ichidagi qiyshaygan boshlang'ich transformatsiyani tekislash:
            Transform handelTr = FindChildRecursive(inst.transform, "Handel");
            Transform bladeTr = FindChildRecursive(inst.transform, "Blade");
            if (handelTr != null)
            {
                Quaternion invRot = Quaternion.Inverse(handelTr.localRotation);
                inst.transform.localRotation = invRot;
                inst.transform.localPosition = -(invRot * handelTr.localPosition);

                // Tig' (Blade) har doim +Z (oldinga) qarab turishini kafolatlash:
                if (bladeTr != null)
                {
                    Bounds bladeLocalB = ComputeLocalBounds(pivot.transform, bladeTr);
                    Bounds handelLocalB = ComputeLocalBounds(pivot.transform, handelTr);
                    if (bladeLocalB.center.z < handelLocalB.center.z)
                    {
                        Quaternion flip180 = Quaternion.Euler(0f, 180f, 0f);
                        inst.transform.localRotation = flip180 * inst.transform.localRotation;
                        inst.transform.localPosition = flip180 * inst.transform.localPosition;
                    }
                }
            }

            // O'lchamni real nayza uzunligiga (targetLength) moslash va markazni (0,0,0) ga keltirish:
            Bounds totalB = ComputeLocalBounds(pivot.transform, inst.transform);
            float rawLen = Mathf.Max(totalB.size.x, Mathf.Max(totalB.size.y, totalB.size.z));
            float s = targetLength / Mathf.Max(0.01f, rawLen);
            pivot.transform.localScale = Vector3.one * s;
            pivot.transform.localPosition = -(totalB.center * s);

            // Umumiy keshlangan URP materiallar (Yog'och dasta, To'q temir halqa, O'tkir yaltiroq po'lat tig'):
            EnsureSpearMaterials();
            Material woodMat = s_spearWoodMat;
            Material darkMetalMat = s_spearDarkMetalMat;
            Material steelBladeMat = s_spearSteelBladeMat;

            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                string rName = r.gameObject.name.ToLower();
                Material[] mats = r.sharedMaterials;
                if (mats == null || mats.Length == 0)
                {
                    r.sharedMaterial = rName.Contains("handel") ? woodMat : steelBladeMat;
                }
                else
                {
                    for (int m = 0; m < mats.Length; m++)
                    {
                        string mName = (mats[m] != null ? mats[m].name.ToLower() : rName);
                        if (mName.Contains("handel") || mName.Contains("handle"))
                        {
                            mats[m] = woodMat;
                        }
                        else if (mName.Contains("blade2"))
                        {
                            mats[m] = darkMetalMat;
                        }
                        else
                        {
                            mats[m] = steelBladeMat;
                        }
                    }
                    r.sharedMaterials = mats;
                }
            }

            pivot.transform.SetParent(root.transform, false);
            return root;
        }

        // Fallback agar FBX topilmasa:
        Shader fallbackShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        GameObject fbRoot = new GameObject(objName);

        EnsureFallbackSpearMaterials(fallbackShader);
        Material fbShaftMat = s_fbShaftMat;
        Material fbTipMat = s_fbTipMat;

        GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        shaft.transform.SetParent(fbRoot.transform, false);
        shaft.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        shaft.transform.localScale = new Vector3(0.045f, 0.95f, 0.045f);
        shaft.GetComponent<Renderer>().sharedMaterial = fbShaftMat;
        Destroy(shaft.GetComponent<Collider>());

        GameObject tip = GameObject.CreatePrimitive(PrimitiveType.Cube);
        tip.transform.SetParent(fbRoot.transform, false);
        tip.transform.localPosition = new Vector3(0f, 0f, 1.05f);
        tip.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
        tip.transform.localScale = new Vector3(0.11f, 0.035f, 0.26f);
        tip.GetComponent<Renderer>().sharedMaterial = fbTipMat;
        Destroy(tip.GetComponent<Collider>());

        return fbRoot;
    }

    private GameObject Build3DSpearVisual()
    {
        return CreateRealSpearObject("Thrown_Combat_Spear", 1.95f);
    }

    private bool PlaceSpikeTrapInFront()
    {
        if (player == null) return false;

        Vector3 fwd = player.transform.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        fwd.Normalize();

        Vector3 placePos = player.transform.position + fwd * 2.6f;
        Terrain t = Terrain.activeTerrain;
        if (t != null)
        {
            placePos.y = t.SampleHeight(placePos) + t.transform.position.y;
        }

        // Boshqa tuzoq ustiga qo'yib bo'lmaydi!
        activeTraps.RemoveAll(item => item == null);
        for (int i = 0; i < activeTraps.Count; i++)
        {
            if (Vector3.Distance(placePos, activeTraps[i].transform.position) < 2.2f)
            {
                player.ShowNotification(Loc.T(
                    "<color=#FF6666>⚠️ Bu yerda allaqachon tuzoq bor! Boshqa joyga qo'ying.</color>",
                    "<color=#FF6666>⚠️ There is already a trap here! Place it somewhere else.</color>",
                    "<color=#FF6666>⚠️ Здесь уже есть ловушка! Поставьте в другом месте.</color>"
                ), 2.2f);
                return false;
            }
        }

        if (activeTraps.Count >= 16)
        {
            if (activeTraps[0] != null) Destroy(activeTraps[0].gameObject);
            activeTraps.RemoveAt(0);
        }

        BuildSpikeTrap(placePos, Quaternion.LookRotation(fwd));
        return true;
    }

    private static IslandSpikeTrap BuildSpikeTrap(Vector3 placePos, Quaternion rot)
    {
        if (s_trapWoodMat == null || s_trapTipMat == null)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");
            s_trapWoodMat = new Material(urpLit) { name = "SpikeTrap_Wood_Mat", color = new Color(0.42f, 0.26f, 0.12f) };
            s_trapWoodMat.enableInstancing = true;
            s_trapTipMat = new Material(urpLit) { name = "SpikeTrap_Tip_Mat", color = new Color(0.65f, 0.14f, 0.10f) };
            s_trapTipMat.enableInstancing = true;
        }
        Material woodMat = s_trapWoodMat;
        Material tipMat = s_trapTipMat;

        GameObject trapRoot = new GameObject("Himoya_Tikanli_Tuzoq");
        trapRoot.transform.SetPositionAndRotation(placePos, rot);

        // Mustahkam asosiy yog'och to'sin:
        GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Cube);
        beam.transform.SetParent(trapRoot.transform, false);
        beam.transform.localPosition = new Vector3(0f, 0.18f, 0f);
        beam.transform.localScale = new Vector3(2.2f, 0.28f, 0.55f);
        beam.GetComponent<Renderer>().sharedMaterial = woodMat;
        Destroy(beam.GetComponent<Collider>());

        // 5 ta oldinga qaratilgan o'tkir qoziq:
        for (int i = -2; i <= 2; i++)
        {
            GameObject spike = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            spike.transform.SetParent(trapRoot.transform, false);
            spike.transform.localPosition = new Vector3(i * 0.42f, 0.52f, 0.18f);
            spike.transform.localRotation = Quaternion.Euler(42f, 0f, 0f);
            spike.transform.localScale = new Vector3(0.085f, 0.58f, 0.085f);
            spike.GetComponent<Renderer>().sharedMaterial = (i % 2 == 0) ? tipMat : woodMat;
            Destroy(spike.GetComponent<Collider>());
        }

        IslandSpikeTrap trapComp = trapRoot.AddComponent<IslandSpikeTrap>();
        activeTraps.Add(trapComp);
        return trapComp;
    }

    private static Texture2D MakeTex(Color c) => IslandUiShared.MakeTex(c);

    private void EnsureStyles()
    {
        if (titleStyle != null) return;
        panelBgTex = MakeTex(new Color(0.07f, 0.10f, 0.14f, 0.95f));
        btnTex = MakeTex(new Color(0.17f, 0.23f, 0.30f, 0.98f));
        btnHoverTex = MakeTex(new Color(0.84f, 0.46f, 0.12f, 1.0f));

        titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 21,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        titleStyle.normal.textColor = new Color(1f, 0.86f, 0.42f);

        buttonStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft,
            padding = new RectOffset(16, 16, 6, 6)
        };
        buttonStyle.normal.background = btnTex;
        buttonStyle.hover.background = btnHoverTex;
        buttonStyle.active.background = btnHoverTex;
        buttonStyle.normal.textColor = Color.white;
        buttonStyle.hover.textColor = Color.white;

        hintStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            alignment = TextAnchor.MiddleCenter
        };
        hintStyle.normal.textColor = new Color(0.75f, 0.84f, 0.92f);

        spearHudStyle = new GUIStyle(GUI.skin.box)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            richText = true
        };
        spearHudStyle.normal.textColor = new Color(1f, 0.94f, 0.72f);

        slotBgTex = MakeTex(new Color(0.06f, 0.09f, 0.13f, 0.86f));
        slotStyle = new GUIStyle(GUI.skin.box)
        {
            fontSize = 11,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            richText = true
        };
        slotStyle.normal.background = slotBgTex;
        slotStyle.normal.textColor = Color.white;
    }

    void OnGUI()
    {
        if (IslandDemoMenuManager.IsMenuOpen || IslandWorldMap.IsMapOpen || player == null) return;
        if (player.isOnShipDeck || player.isIntroCutsceneActive) return;
        if (!isCraftOpen) return;
        EnsureStyles();

        GUI.depth = -60;
        bool isMobCraft = IslandMobileControls.IsMobileUIActive;
        float w = isMobCraft ? Mathf.Min(Screen.width - 36f, 680f) : 540f;
        float h = isMobCraft ? Mathf.Min(Screen.height - 36f, 440f) : 405f;
        Rect box = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
        GUI.DrawTexture(box, panelBgTex);

        string craftTitle = Loc.T("🛠  YASASH MENYUSI [K]", "🛠  CRAFTING MENU [K]", "🛠  МЕНЮ КРАФТА [K]");
        GUI.Label(new Rect(box.x, box.y + 12f, w, 36f),
            isMobCraft ? IslandMobileControls.CleanMobileText(craftTitle) : craftTitle, titleStyle);
        GUI.Label(new Rect(box.x, box.y + 46f, w, 24f),
            Loc.T($"Resurslar:  🪵 Yog'och: {player.woodCount}  |  🪨 Tosh: {player.stoneCount}  |  🏹 Nayza: {spearCount}  |  🪤 Tuzoq: {trapCount}",
                  $"Resources:  🪵 Wood: {player.woodCount}  |  🪨 Stone: {player.stoneCount}  |  🏹 Spears: {spearCount}  |  🪤 Traps: {trapCount}",
                  $"Ресурсы:  🪵 Дерево: {player.woodCount}  |  🪨 Камень: {player.stoneCount}  |  🏹 Копья: {spearCount}  |  🪤 Ловушки: {trapCount}"),
            hintStyle);

        float bx = box.x + 28f;
        float bw = w - 56f;
        float btnH = isMobCraft ? 54f : 50f;

        // 1. 3x Jangovar Nayza:
        string b1 = Loc.T("🏹  3x Jangovar Nayza yasash  —  (2 Yog'och + 1 Tosh)  ->  [O'ng Klik] bilan oting",
                          "🏹  Craft 3x Combat Spears  —  (2 Wood + 1 Stone)  ->  Throw with [RMB]",
                          "🏹  Создать 3x Копья  —  (2 Дерева + 1 Камень)  ->  Бросок на [ПКМ]");
        if (GUI.Button(new Rect(bx, box.y + 84f, bw, btnH), isMobCraft ? IslandMobileControls.CleanMobileText(b1) : b1, buttonStyle))
        {
            if (player.woodCount >= 2 && player.stoneCount >= 1)
            {
                player.woodCount -= 2; player.stoneCount -= 1;
                spearCount += 3;
                PlayCraftSfx();
                player.ShowNotification(Loc.T($"<color=#7CFC00>🏹 3 ta Nayza yasaldi! [O'ng Klik] bilan oting (Jami: {spearCount})</color>", $"<color=#7CFC00>🏹 Crafted 3 Spears! Throw with [RMB] (Total: {spearCount})</color>", $"<color=#7CFC00>🏹 Создано 3 копья! Бросок на [ПКМ] (Всего: {spearCount})</color>"), 3.5f);
            }
            else player.ShowNotification(Loc.T("<color=#FF6666>⚠️ 2 Yog'och va 1 Tosh yetmaydi!</color>", "<color=#FF6666>⚠️ Need 2 Wood and 1 Stone!</color>", "<color=#FF6666>⚠️ Нужно 2 Дерева и 1 Камень!</color>"), 2.5f);
        }

        // 2. Tikanli Himoya Tuzog'i:
        string b2 = Loc.T("🪤  1x Tikanli Himoya Tuzog'i yasash  —  (3 Yog'och + 2 Tosh)  ->  [X] bilan o'rnating",
                          "🪤  Craft 1x Spike Defense Trap  —  (3 Wood + 2 Stone)  ->  Place with [X]",
                          "🪤  Создать 1x Шипастую ловушку  —  (3 Дерева + 2 Камня)  ->  Ставить на [X]");
        if (GUI.Button(new Rect(bx, box.y + 144f, bw, btnH), isMobCraft ? IslandMobileControls.CleanMobileText(b2) : b2, buttonStyle))
        {
            if (player.woodCount >= 3 && player.stoneCount >= 2)
            {
                player.woodCount -= 3; player.stoneCount -= 2;
                trapCount += 1;
                PlayCraftSfx();
                player.ShowNotification(Loc.T($"<color=#7CFC00>🪤 Tikanli Tuzoq sumkaga qo'shildi ({trapCount} ta)! Kerakli joyda [X] bosib o'rnating!</color>", $"<color=#7CFC00>🪤 Spike Trap added ({trapCount})! Press [X] to place!</color>", $"<color=#7CFC00>🪤 Ловушка добавлена ({trapCount})! Нажмите [X], чтобы поставить!</color>"), 4.0f);
            }
            else player.ShowNotification(Loc.T("<color=#FF6666>⚠️ 3 Yog'och va 2 Tosh yetmaydi!</color>", "<color=#FF6666>⚠️ Need 3 Wood and 2 Stone!</color>", "<color=#FF6666>⚠️ Нужно 3 Дерева и 2 Камня!</color>"), 2.5f);
        }

        // 3. Dorivor Malham:
        string b3 = Loc.T("🌿  2x Dorivor Malham [Q] yasash  —  (2 Yog'och + 1 Pishgan Baliq)",
                          "🌿  Craft 2x Healing Herbs [Q]  —  (2 Wood + 1 Grilled Fish)",
                          "🌿  Создать 2x Лечебные травы [Q]  —  (2 Дерева + 1 Жареная рыба)");
        if (GUI.Button(new Rect(bx, box.y + 204f, bw, btnH), isMobCraft ? IslandMobileControls.CleanMobileText(b3) : b3, buttonStyle))
        {
            int cf = IslandSurvivalVitals.Instance != null ? IslandSurvivalVitals.Instance.cookedFishCount : 0;
            if (player.woodCount >= 2 && cf >= 1)
            {
                player.woodCount -= 2;
                IslandSurvivalVitals.Instance.cookedFishCount -= 1;
                player.healingHerbs += 2;
                PlayCraftSfx();
                player.ShowNotification(Loc.T("<color=#7CFC00>🌿 2 ta Dorivor Malham yasaldi! [Q] bilan ishlating!</color>", "<color=#7CFC00>🌿 Crafted 2 Healing Herbs! Press [Q] to heal!</color>", "<color=#7CFC00>🌿 Создано 2 лекарства! Нажмите [Q] для лечения!</color>"), 3.2f);
            }
            else player.ShowNotification(Loc.T("<color=#FF6666>⚠️ 2 Yog'och va 1 Qovurilgan Baliq kerak!</color>", "<color=#FF6666>⚠️ Need 2 Wood and 1 Grilled Fish!</color>", "<color=#FF6666>⚠️ Нужно 2 Дерева и 1 Жареная рыба!</color>"), 2.5f);
        }

        // 4. Qurolni o'tkirlash:
        if (GUI.Button(new Rect(bx, box.y + 264f, bw, btnH),
            Loc.T($"⚔️  Bolta va Nayzani O'tkirlash (+15 Kuchi | Hozir: +{player.axeBonusDamage})  —  (3 Yog'och + 4 Tosh)",
                  $"⚔️  Sharpen Axe & Spears (+15 DMG | Current: +{player.axeBonusDamage})  —  (3 Wood + 4 Stone)",
                  $"⚔️  Заточить топор и копья (+15 Урона | Сейчас: +{player.axeBonusDamage})  —  (3 Дерева + 4 Камня)"), buttonStyle))
        {
            if (player.woodCount >= 3 && player.stoneCount >= 4)
            {
                player.woodCount -= 3; player.stoneCount -= 4;
                player.axeBonusDamage += 15;
                PlayCraftSfx();
                player.ShowNotification(Loc.T($"<color=#FFD700>⚔️ Qurollaringiz o'tkirlandi! Jami bonus kuch: +{player.axeBonusDamage}</color>", $"<color=#FFD700>⚔️ Weapons sharpened! Bonus damage: +{player.axeBonusDamage}</color>", $"<color=#FFD700>⚔️ Оружие заточено! Бонусный урон: +{player.axeBonusDamage}</color>"), 4.0f);
            }
            else player.ShowNotification(Loc.T("<color=#FF6666>⚠️ 3 Yog'och va 4 Tosh yetmaydi!</color>", "<color=#FF6666>⚠️ Need 3 Wood and 4 Stone!</color>", "<color=#FF6666>⚠️ Нужно 3 Дерева и 4 Камня!</color>"), 2.5f);
        }

        float closeW = isMobCraft ? 210f : 180f;
        float closeH = isMobCraft ? 48f : 40f;
        string closeLbl = Loc.T("✖  YOPISH [K]", "✖  CLOSE [K]", "✖  ЗАКРЫТЬ [K]");
        if (GUI.Button(new Rect(box.x + (w - closeW) * 0.5f, box.y + h - closeH - 16f, closeW, closeH),
            isMobCraft ? IslandMobileControls.CleanMobileText(closeLbl) : closeLbl, buttonStyle))
        {
            SetCraftOpen(false);
        }
    }

    private void PlayCraftSfx()
    {
        if (sfxSource != null && craftClip != null)
        {
            sfxSource.pitch = 1.08f;
            sfxSource.PlayOneShot(craftClip, 0.8f * IslandDemoMenuManager.SfxVolume);
        }
    }
}

public class ThrownSpearProjectile : MonoBehaviour
{
    private const float STUCK_DESPAWN_SECONDS = 25.0f;
    private Vector3 velocity;
    private int damage;
    private FirstPersonPlayerController owner;
    private bool stuck = false;
    private bool isCollected = false;
    private float lifeTimer = 0f;
    private float stuckTimer = 0f;

    // Hayvonga yoki tushgan ulkan go'shtga sanchilib turish holati:
    private Transform impaledTarget = null;
    private Vector3 impaledLocalPos = Vector3.zero;
    private Quaternion impaledLocalRot = Quaternion.identity;
    private bool wasImpaledInTarget = false;

    public void Launch(Vector3 dir, float speed, int dmg, FirstPersonPlayerController playerOwner)
    {
        velocity = dir.normalized * speed;
        damage = dmg;
        owner = playerOwner;
    }

    /// <summary>
    /// Pool'dan olingan (yoki yangi) nayzani qayta otish uchun 100% tozalash:
    /// </summary>
    public void PrepareForLaunch(Vector3 pos, Quaternion rot)
    {
        transform.SetParent(null, false);
        transform.localScale = Vector3.one;
        transform.SetPositionAndRotation(pos, rot);

        velocity = Vector3.zero;
        damage = 0;
        owner = null;
        stuck = false;
        isCollected = false;
        lifeTimer = 0f;
        stuckTimer = 0f;
        impaledTarget = null;
        wasImpaledInTarget = false;

        if (TryGetComponent(out Collider col)) col.enabled = true;
        if (TryGetComponent(out Rigidbody rb))
        {
            if (!rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            rb.isKinematic = true;
        }

        enabled = true;
        gameObject.SetActive(true);
    }

    public void ResetForPool()
    {
        velocity = Vector3.zero;
        owner = null;
        stuck = false;
        isCollected = false;
        lifeTimer = 0f;
        stuckTimer = 0f;
        impaledTarget = null;
        wasImpaledInTarget = false;
        transform.SetParent(null, false);
        gameObject.SetActive(false);
    }

    private void ReturnToPool()
    {
        IslandWeaponAndCraftSystem.ReturnSpearToPool(this);
    }

    private void StickAtPoint(Vector3 pos, Quaternion rot)
    {
        impaledTarget = null;
        wasImpaledInTarget = false;
        transform.position = pos;
        transform.rotation = rot;
        stuck = true;
        stuckTimer = 0f;
    }

    /// <summary>
    /// Nayzani kiyik yoki to'ng'iz tanasiga haqiqiy sanchib qo'yish (qochganda ham tanasida sanchilib ketadi!):
    /// </summary>
    public void StickIntoAnimal(IslandWildAnimalAI animal, Vector3 hitPoint, Vector3 moveDir)
    {
        if (animal == null)
        {
            DropNearGround(hitPoint, moveDir);
            return;
        }

        Vector3 dir = moveDir.sqrMagnitude > 0.001f ? moveDir.normalized : transform.forward;
        Vector3 bodyCenter = animal.transform.position + Vector3.up * (animal.species == IslandWildAnimalAI.AnimalSpecies.Deer ? 0.92f : 0.56f);
        Vector3 surfaceAnchor = Vector3.Lerp(hitPoint, bodyCenter, 0.38f);
        // 1.95m nayzaning tig'i +0.97m da joylashgan: markazni 0.62m orqaga qo'ysak, 0.35m tig' tanaga kirib sanchilib turadi!
        Vector3 spearCenterWorld = surfaceAnchor - dir * 0.62f;
        Quaternion spearRotWorld = Quaternion.LookRotation(dir);

        impaledTarget = animal.transform;
        impaledLocalPos = impaledTarget.InverseTransformPoint(spearCenterWorld);
        impaledLocalRot = Quaternion.Inverse(impaledTarget.rotation) * spearRotWorld;
        wasImpaledInTarget = true;

        transform.SetPositionAndRotation(spearCenterWorld, spearRotWorld);
        stuck = true;
        stuckTimer = 0f;
        animal.RegisterImpaledSpear(this);
    }

    /// <summary>
    /// Hayvon o'lib ulkan go'shtga aylanganda sanchilgan nayzani shu ulkan go'sht ustiga o'tkazish:
    /// </summary>
    public void TransferImpaledAnchorToMeat(Transform meatRoot)
    {
        if (meatRoot == null || isCollected || !gameObject.activeInHierarchy) return;

        Vector3 tiltDir = (transform.forward + Vector3.down * 0.55f).normalized;
        if (tiltDir.y > -0.25f) tiltDir = new Vector3(tiltDir.x, -0.55f, tiltDir.z).normalized;
        Vector3 meatAnchor = meatRoot.position + Vector3.up * 0.26f;
        Vector3 spearCenterWorld = meatAnchor - tiltDir * 0.68f;
        Quaternion spearRotWorld = Quaternion.LookRotation(tiltDir);

        impaledTarget = meatRoot;
        impaledLocalPos = meatRoot.InverseTransformPoint(spearCenterWorld);
        impaledLocalRot = Quaternion.Inverse(meatRoot.rotation) * spearRotWorld;
        wasImpaledInTarget = true;
        stuckTimer = 0f;
        transform.SetPositionAndRotation(spearCenterWorld, spearRotWorld);
    }

    public void DetachFromHarvestedMeat()
    {
        if (isCollected || !gameObject.activeInHierarchy) return;
        impaledTarget = null;
        wasImpaledInTarget = false;
        DropNearGround(transform.position + Vector3.up * 0.15f, transform.forward);
    }

    private void DropNearGround(Vector3 impactPoint, Vector3 moveDir)
    {
        Vector3 p = impactPoint;
        // Avval pastdagi pol / ko'prik colliderini tekshirish:
        if (Physics.Raycast(impactPoint + Vector3.up * 0.6f, Vector3.down, out RaycastHit floorHit, 6.0f, ~0, QueryTriggerInteraction.Ignore) &&
            floorHit.collider.GetComponentInParent<IslandMonsterAI>() == null &&
            floorHit.collider.GetComponentInParent<IslandWildAnimalAI>() == null &&
            floorHit.collider.GetComponentInParent<FirstPersonPlayerController>() == null)
        {
            p.y = floorHit.point.y + 0.22f;
        }
        else
        {
            Terrain t = Terrain.activeTerrain;
            if (t == null) t = FindAnyObjectByType<Terrain>();
            if (t != null)
            {
                float gy = t.SampleHeight(p) + t.transform.position.y;
                p.y = Mathf.Max(gy + 0.18f, Mathf.Min(p.y, gy + 0.65f));
            }
        }
        Quaternion rot = Quaternion.LookRotation(new Vector3(moveDir.x, -0.55f, moveDir.z).normalized);
        StickAtPoint(p, rot);
    }

    void Update()
    {
        if (stuck)
        {
            if (isCollected) return;

            if (wasImpaledInTarget)
            {
                if (impaledTarget != null && impaledTarget.gameObject.activeInHierarchy)
                {
                    transform.SetPositionAndRotation(
                        impaledTarget.TransformPoint(impaledLocalPos),
                        impaledTarget.rotation * impaledLocalRot);

                    // Hayvon tirik va qochayotgan paytda sanchilgan nayza yo'qolib qolmasin:
                    IslandWildAnimalAI liveAnimal = impaledTarget.GetComponent<IslandWildAnimalAI>();
                    if (liveAnimal != null && liveAnimal.IsAlive)
                    {
                        stuckTimer = 0f;
                    }
                }
                else
                {
                    wasImpaledInTarget = false;
                    impaledTarget = null;
                    DropNearGround(transform.position, transform.forward);
                }
            }

            stuckTimer += Time.deltaTime;
            if (stuckTimer >= STUCK_DESPAWN_SECONDS)
            {
                ReturnToPool();
                return;
            }

            // O'yinchi tushgan nayza yoniga borib [E] bossa, yana qaytarib sumkaga oladi!
            FirstPersonPlayerController p = owner != null ? owner : FirstPersonPlayerController.Instance;
            if (p != null && !p.isIntroCutsceneActive && !HermitIntroCinematic.isCinematicPlaying &&
                !IslandDemoMenuManager.IsMenuOpen && !IslandWorldMap.IsMapOpen && !IslandWeaponAndCraftSystem.IsCraftMenuOpen)
            {
                float d = Vector3.Distance(p.transform.position, transform.position);
                if (d <= 3.6f)
                {
                    IslandInteractionFocus.RegisterCandidate(
                        "stuck_spear_" + GetEntityId(),
                        Loc.T(
                            "🏹 [E] Nayzani qaytarib olish",
                            "🏹 [E] Pick Up Spear",
                            "🏹 [E] Подобрать копьё"
                        ),
                        transform.position + Vector3.up * 0.2f,
                        3.6f,
                        0.45f,
                        false,
                        d,
                        1.0f,
                        () =>
                        {
                            if (isCollected) return;
                            isCollected = true;
                            if (IslandWeaponAndCraftSystem.Instance != null)
                            {
                                IslandWeaponAndCraftSystem.Instance.spearCount++;
                                int total = IslandWeaponAndCraftSystem.Instance.spearCount;
                                p.ShowNotification(Loc.T(
                                    $"<color=#7CFC00>🏹 Nayzani qaytarib oldingiz! (Jami: {total} ta)</color>",
                                    $"<color=#7CFC00>🏹 Picked up spear! (Total: {total})</color>",
                                    $"<color=#7CFC00>🏹 Копьё подобрано! (Всего: {total})</color>"
                                ), 2.5f);
                                p.ApplyActiveHotbarSlot();
                            }
                            ReturnToPool();
                        });
                }
            }
            return;
        }

        lifeTimer += Time.deltaTime;
        if (lifeTimer > 18f)
        {
            ReturnToPool();
            return;
        }

        float dt = Time.deltaTime;
        velocity.y -= 13.5f * dt; // Tabiiy gravitatsiya yoyi
        Vector3 step = velocity * dt;
        float dist = step.magnitude;

        if (dist > 0.001f)
        {
            // Uchish chog'ida suvdagi baliqqa tegsa darhol ilintirib tutib olish:
            if (owner != null)
            {
                SwimmingFish hitFish = SwimmingFish.FindClosestFish(transform.position, 0.85f);
                if (hitFish != null)
                {
                    hitFish.Catch(owner);
                    StickAtPoint(hitFish.transform.position, transform.rotation);
                    return;
                }
            }

            if (Physics.Raycast(transform.position, step.normalized, out RaycastHit hit, dist + 0.25f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (owner != null && (hit.collider.transform == owner.transform || hit.collider.transform.IsChildOf(owner.transform)))
                {
                    transform.position += step;
                    return;
                }

                // 1. Oddiy zombiga tegsa (zarba beradi va yerga sanchilib qoladi -> [E] bilan olish mumkin!):
                IslandMonsterAI monster = hit.collider.GetComponentInParent<IslandMonsterAI>();
                if (monster != null && monster.currentState != IslandMonsterAI.MonsterState.Dead)
                {
                    monster.TakeDamage(damage, hit.point, hit.normal);
                    IslandSurvivalVitals.NotifyCombatEvent(0.85f);
                    DropNearGround(hit.point, step.normalized);
                    return;
                }

                // 2. Yovvoyi hayvonga (Kiyik / To'ng'iz) tegsa — tanasiga sanchilib qoladi!
                IslandWildAnimalAI wildAnimal = hit.collider.GetComponentInParent<IslandWildAnimalAI>();
                if (wildAnimal != null && wildAnimal.IsAlive)
                {
                    StickIntoAnimal(wildAnimal, hit.point, step.normalized);
                    wildAnimal.TakeDamage(damage, hit.point, hit.normal, owner);
                    return;
                }

                // 3. Akulaga tegsa:
                OceanReefShark shark = hit.collider.GetComponentInParent<OceanReefShark>();
                if (shark != null && owner != null)
                {
                    shark.TakeAxeHit(damage, owner);
                    DropNearGround(hit.point, step.normalized);
                    return;
                }

                // Yerga, daraxtga yoki toshga sanchilib qolish (keyin borib [E] bilan olish mumkin!):
                StickAtPoint(hit.point - step.normalized * 0.18f, transform.rotation);
                return;
            }
            else if (Physics.SphereCast(transform.position, 0.22f, step.normalized, out RaycastHit animalHit, dist + 0.30f, ~0, QueryTriggerInteraction.Ignore))
            {
                IslandWildAnimalAI wildAnimal = animalHit.collider.GetComponentInParent<IslandWildAnimalAI>();
                if (wildAnimal != null && wildAnimal.IsAlive)
                {
                    StickIntoAnimal(wildAnimal, animalHit.point, step.normalized);
                    wildAnimal.TakeDamage(damage, animalHit.point, animalHit.normal, owner);
                    return;
                }
            }

            transform.position += step;
            if (velocity.sqrMagnitude > 0.1f)
            {
                transform.rotation = Quaternion.LookRotation(velocity.normalized);
            }
        }
    }
}

public class IslandSpikeTrap : MonoBehaviour
{
    private int remainingUses = 5;
    private float tickTimer = 0f;

    public int RemainingUses { get { return remainingUses; } set { remainingUses = value; } }
    public float RemainingLifetime { get { return lifetime; } set { lifetime = value; } }

    void OnDestroy()
    {
        IslandWeaponAndCraftSystem.UnregisterTrap(this);
    }
    private float lifetime = 50f; // 50 soniyadan keyin avtomatik yo'qoladi!

    void Update()
    {
        lifetime -= Time.deltaTime;
        if (lifetime <= 0f)
        {
            Destroy(gameObject);
            return;
        }

        // O'yinchi yaqin kelib [E] bossa ham tuzoqni darhol olib tashlashi mumkin:
        FirstPersonPlayerController p = FirstPersonPlayerController.Instance;
        if (p != null && !p.isIntroCutsceneActive && !IslandDemoMenuManager.IsMenuOpen && !IslandWorldMap.IsMapOpen)
        {
            float trapDist = Vector3.Distance(p.transform.position, transform.position);
            if (trapDist <= 3.0f)
            {
                IslandInteractionFocus.RegisterCandidate(
                    "spike_trap_" + GetEntityId(),
                    Loc.T(
                        "🪤 [E] Tuzoqni olib tashlash",
                        "🪤 [E] Pick Up Trap",
                        "🪤 [E] Забрать ловушку"
                    ),
                    transform.position + Vector3.up * 0.25f,
                    3.0f,
                    0.45f,
                    false,
                    trapDist,
                    0.6f,
                    () =>
                    {
                        if (IslandWeaponAndCraftSystem.Instance != null) IslandWeaponAndCraftSystem.Instance.trapCount++;
                        p.ShowNotification(Loc.T(
                            "<color=#7CFC00>🪤 Tuzoq olib tashlandi va sumkaga qaytarildi!</color>",
                            "<color=#7CFC00>🪤 Trap picked up and returned to bag!</color>",
                            "<color=#7CFC00>🪤 Ловушка снята и убрана в сумку!</color>"
                        ), 2.2f);
                        Destroy(gameObject);
                    });
            }
        }

        tickTimer -= Time.deltaTime;
        if (tickTimer > 0f) return;
        tickTimer = 0.55f;

        Vector3 myPos = transform.position;

        // Oddiy zombilar tuzoqqa kirganda zarba berish:
        var monsters = IslandMonsterAI.AllActiveMonsters;
        for (int i = 0; i < monsters.Count; i++)
        {
            IslandMonsterAI m = monsters[i];
            if (m == null || !m.IsActiveAndVisible) continue;
            if (Vector3.Distance(myPos, m.transform.position) <= 1.85f)
            {
                m.TakeDamage(48, m.transform.position + Vector3.up * 0.7f, Vector3.up);
                remainingUses--;
                if (remainingUses <= 0)
                {
                    Destroy(gameObject);
                    return;
                }
            }
        }
    }
}
