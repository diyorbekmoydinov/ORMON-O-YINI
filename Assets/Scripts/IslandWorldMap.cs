using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Orolning INTERAKTIV JONLI 3D SUN'IY YO'LDOSH XARITASI ([M] tugmasi).
/// - Sichqoncha bilan to'liq boshqariladi:
///   • Chap tugma bilan surish (LMB Drag) — xaritani istalgan joyga siljitish
///   • O'ng tugma bosish (RMB Click) — aynan shu nuqtaga 📍 LOKATSIYA (GPS Waypoint + 3D osmon nuri + masofa) tashlash!
///   • O'ng tugma bilan sudrash (RMB Drag) yoki [Q]/[E] — xaritani 360° aylantirish (burish)
///   • Sichqoncha g'ildiragi (Scroll) yoki [+]/[-] — 1x dan 14x gacha yaqinlashtirish (uylar va zombilarni yaqindan ko'rish!)
///   • 2D Tepadan <-> 3D Qiya Dron ko'rinishi tugmasi!
/// - Xarita yopiqligida kamera to'liq o'chadi (0% FPS sarfi), lekin tashlangan 📍 Lokatsiya nuri va masofasi ko'rinib turadi!
/// </summary>
public class IslandWorldMap : MonoBehaviour
{
    public static IslandWorldMap Instance { get; private set; }
    public static bool IsMapOpen => Instance != null && Instance.isMapOpen;

    public bool isMapOpen = false;
    public float zoomLevel = 1.0f;       // 1.0x (butun orol) .. 14.0x (juda yaqin)
    public float mapYawAngle = 0f;       // Xarita burilish burchagi (0° = Shimol tepada)
    public bool is3DTiltView = false;    // False = 90° tepadan, True = 58° 3D qiya dron ko'rinishi

    // 📍 Tashlangan GPS Lokatsiya (Waypoint):
    public bool hasWaypoint = false;
    public Vector3 waypointWorldPos;
    private GameObject waypointBeamObj;

    private Camera mapCam;
    private RenderTexture mapRT;
    private Terrain cachedTerrain;
    private Vector3 islandCenter;
    private Vector3 panFocusPos;
    private float baseOrthoSize = 620f;
    private bool cameraReady = false;

    // Sichqoncha boshqaruvi (Pan / Rotate / Waypoint Click):
    private bool isPanningLMB = false;
    private bool isRotatingRMB = false;
    private Vector2 rmbDownPos;
    private float rmbDragDist = 0f;
    private Vector2 lastMouseGuiPos;
    private Rect lastMapRect;

    private Texture2D overlayBgTex;
    private Texture2D frameBgTex;
    private Texture2D markerDotTex;
    private Texture2D btnTex;
    private Texture2D btnHoverTex;
    private Texture2D accentBtnTex;

    private GUIStyle titleStyle;
    private GUIStyle legendStyle;
    private GUIStyle markerLabelStyle;
    private GUIStyle compassStyle;
    private GUIStyle hintBadgeStyle;
    private GUIStyle controlBarStyle;
    private GUIStyle mapBtnStyle;
    private GUIStyle mapAccentBtnStyle;
    private GUIStyle waypointHudStyle;

    private readonly List<Transform> cachedHouses = new List<Transform>();

    // Xaritani tuman/zulmatdan xoli tiniq ko'rsatish uchun vaqtinchalik holat:
    private bool savedFogEnabled;
    private float savedAmbientIntensity;
    private Color savedAmbientLight;
    private Color savedAmbientSky;
    private Color savedAmbientEquator;
    private Color savedAmbientGround;
    private float savedBasemapDist = -1f;
    private float savedTreeDist = -1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandWorldMap");
        obj.AddComponent<IslandWorldMap>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        RenderPipelineManager.beginCameraRendering += OnBeginMapCameraRendering;
        RenderPipelineManager.endCameraRendering += OnEndMapCameraRendering;
    }

    void OnDestroy()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginMapCameraRendering;
        RenderPipelineManager.endCameraRendering -= OnEndMapCameraRendering;
        RestoreTerrainDistances();
        if (mapRT != null)
        {
            mapRT.Release();
            Destroy(mapRT);
        }
    }

    private void OnBeginMapCameraRendering(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam != mapCam) return;
        savedFogEnabled = RenderSettings.fog;
        savedAmbientIntensity = RenderSettings.ambientIntensity;
        savedAmbientLight = RenderSettings.ambientLight;
        savedAmbientSky = RenderSettings.ambientSkyColor;
        savedAmbientEquator = RenderSettings.ambientEquatorColor;
        savedAmbientGround = RenderSettings.ambientGroundColor;

        RenderSettings.fog = false;
        if (IslandRealismEnhancer.Instance != null)
        {
            IslandRealismEnhancer.Instance.SetOceanFogWallVisible(false);
        }
        if (DayNightAtmosphereController.Instance != null && DayNightAtmosphereController.Instance.IsNight)
        {
            RenderSettings.ambientIntensity = Mathf.Max(savedAmbientIntensity, 0.72f);
            RenderSettings.ambientSkyColor = Color.Lerp(savedAmbientSky, new Color(0.28f, 0.36f, 0.52f), 0.75f);
            RenderSettings.ambientEquatorColor = Color.Lerp(savedAmbientEquator, new Color(0.22f, 0.28f, 0.42f), 0.75f);
            RenderSettings.ambientGroundColor = Color.Lerp(savedAmbientGround, new Color(0.12f, 0.15f, 0.22f), 0.75f);
            RenderSettings.ambientLight = RenderSettings.ambientEquatorColor;
        }
    }

    private void OnEndMapCameraRendering(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam != mapCam) return;
        RenderSettings.fog = savedFogEnabled;
        RenderSettings.ambientIntensity = savedAmbientIntensity;
        RenderSettings.ambientLight = savedAmbientLight;
        RenderSettings.ambientSkyColor = savedAmbientSky;
        RenderSettings.ambientEquatorColor = savedAmbientEquator;
        RenderSettings.ambientGroundColor = savedAmbientGround;
        if (IslandRealismEnhancer.Instance != null)
        {
            IslandRealismEnhancer.Instance.SetOceanFogWallVisible(true);
        }
    }

    void Update()
    {
        if (IslandDemoMenuManager.IsMenuOpen || IslandDreamArenaSystem.IsDreamActive)
        {
            if (isMapOpen) SetMapOpen(false);
            return;
        }

        if (Input.GetKeyDown(KeyCode.M))
        {
            SetMapOpen(!isMapOpen);
        }
        else if (isMapOpen && Input.GetKeyDown(KeyCode.Escape))
        {
            SetMapOpen(false);
        }

        // Tashlangan GPS Lokatsiyaga yetib kelganini tekshirish (xarita yopiq bo'lganda ham!):
        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        if (hasWaypoint && player != null && !player.isOnShipDeck)
        {
            float flatDist = Vector2.Distance(
                new Vector2(player.transform.position.x, player.transform.position.z),
                new Vector2(waypointWorldPos.x, waypointWorldPos.z));
            if (flatDist <= 11.0f)
            {
                ClearWaypoint();
                player.ShowNotification(Loc.T(
                    "<color=#7CFC00>📍 Belilangan lokatsiyaga yetib keldingiz!</color>",
                    "<color=#7CFC00>📍 You have reached the marked location!</color>",
                    "<color=#7CFC00>📍 Вы прибыли к отмеченной точке!</color>"
                ), 3.5f);
            }
        }

        if (!isMapOpen) return;

        // Klaviatura orqali ham qulay Zoom va Burish:
        float scroll = Input.GetAxis("Mouse ScrollWheel");
        if (Mathf.Abs(scroll) > 0.001f)
        {
            zoomLevel = Mathf.Clamp(zoomLevel * (1f + scroll * 1.4f), 1.0f, 14.0f);
        }
        if (Input.GetKey(KeyCode.Equals) || Input.GetKey(KeyCode.KeypadPlus))
        {
            zoomLevel = Mathf.Clamp(zoomLevel + Time.unscaledDeltaTime * 3.5f, 1.0f, 14.0f);
        }
        if (Input.GetKey(KeyCode.Minus) || Input.GetKey(KeyCode.KeypadMinus))
        {
            zoomLevel = Mathf.Clamp(zoomLevel - Time.unscaledDeltaTime * 3.5f, 1.0f, 14.0f);
        }
        if (Input.GetKey(KeyCode.Q)) mapYawAngle -= 70f * Time.unscaledDeltaTime;
        if (Input.GetKey(KeyCode.E)) mapYawAngle += 70f * Time.unscaledDeltaTime;

        if (Input.GetKeyDown(KeyCode.Space) && player != null)
        {
            CenterOnPlayer(player);
        }

        UpdateLiveSatelliteCamera();
    }

    public void SetMapOpen(bool open)
    {
        isMapOpen = open;
        isPanningLMB = false;
        isRotatingRMB = false;

        if (open)
        {
            EnsureSatelliteCamera();
            ScanIslandHouses();
            BoostTerrainDistancesForMap();
            if (mapCam != null) mapCam.enabled = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            UpdateLiveSatelliteCamera();
        }
        else
        {
            if (mapCam != null) mapCam.enabled = false;
            RestoreTerrainDistances();
            if (!IslandDemoMenuManager.IsMenuOpen && !IslandWeaponAndCraftSystem.IsCraftMenuOpen && !IslandMysteryAndFinale.IsReadingNote)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }
    }

    private void BoostTerrainDistancesForMap()
    {
        if (cachedTerrain == null) cachedTerrain = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (cachedTerrain == null) return;
        if (savedBasemapDist < 0f)
        {
            savedBasemapDist = cachedTerrain.basemapDistance;
            savedTreeDist = cachedTerrain.treeDistance;
        }
        cachedTerrain.basemapDistance = 2000f;
        cachedTerrain.treeDistance = 2000f;
    }

    private void RestoreTerrainDistances()
    {
        if (cachedTerrain != null && savedBasemapDist >= 0f)
        {
            cachedTerrain.basemapDistance = savedBasemapDist;
            cachedTerrain.treeDistance = savedTreeDist;
        }
        savedBasemapDist = -1f;
        savedTreeDist = -1f;
    }

    private void FocusOnWildlifeZone()
    {
        if (IslandWildAnimalsSystem.Instance != null)
        {
            Vector3 wc = IslandWildAnimalsSystem.Instance.WildlifeZoneCenter;
            panFocusPos = new Vector3(wc.x, 0f, wc.z);
        }
        else
        {
            panFocusPos = islandCenter - new Vector3(160f, 0f, 160f);
        }
        zoomLevel = 2.6f;
    }

    private void FocusOnZombieHorrorZone()
    {
        if (IslandZombieHorrorZone.Instance != null && IslandZombieHorrorZone.Instance.ZoneReady)
        {
            Vector3 zc = IslandZombieHorrorZone.Instance.ZoneCenter;
            panFocusPos = new Vector3(zc.x, 0f, zc.z);
            SetWaypointAt(IslandZombieHorrorZone.Instance.EntranceGatePos);
            zoomLevel = 3.2f;
        }
    }

    private void CenterOnPlayer(FirstPersonPlayerController player)
    {
        if (player == null) return;
        panFocusPos = new Vector3(player.transform.position.x, 0f, player.transform.position.z);
        if (zoomLevel < 3.0f) zoomLevel = 4.5f;
    }

    private void ResetFullIslandView()
    {
        panFocusPos = islandCenter;
        zoomLevel = 1.0f;
        mapYawAngle = 0f;
        is3DTiltView = false;
    }

    private void SetWaypointAt(Vector3 worldPos)
    {
        if (cachedTerrain != null)
        {
            worldPos.y = cachedTerrain.SampleHeight(worldPos) + cachedTerrain.transform.position.y;
        }
        waypointWorldPos = worldPos;
        hasWaypoint = true;

        if (waypointBeamObj == null)
        {
            CreateWaypointSkyBeam();
        }
        waypointBeamObj.SetActive(true);
        waypointBeamObj.transform.position = new Vector3(worldPos.x, worldPos.y, worldPos.z);

        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        if (player != null)
        {
            int d = Mathf.RoundToInt(Vector3.Distance(player.transform.position, worldPos));
            player.ShowNotification(Loc.T(
                $"<color=#33FFFF>📍 Lokatsiya belgilandi! Masofa: {d} metr (Osmondagi yorqin nurga qarab boring!)</color>",
                $"<color=#33FFFF>📍 Waypoint set! Distance: {d} m (Follow the bright sky beam!)</color>",
                $"<color=#33FFFF>📍 Точка отмечена! Дистанция: {d} м (Идите к яркому лучу в небе!)</color>"
            ), 4.0f);
        }
    }

    public void ClearWaypoint()
    {
        hasWaypoint = false;
        if (waypointBeamObj != null) waypointBeamObj.SetActive(false);
    }

    private void CreateWaypointSkyBeam()
    {
        waypointBeamObj = new GameObject("GPS_Lokatsiya_Osmon_Nuri");

        Shader s = IslandAssetRegistry.FindTransparentShader();
        if (s == null) return;

        Material beamMat = new Material(s);
        beamMat.color = new Color(0.10f, 0.95f, 1.0f, 0.42f);
        if (beamMat.HasProperty("_BaseColor")) beamMat.SetColor("_BaseColor", beamMat.color);
        if (beamMat.HasProperty("_UseVertexColor")) beamMat.SetFloat("_UseVertexColor", 0f);
        if (beamMat.HasProperty("_SrcBlend")) beamMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (beamMat.HasProperty("_DstBlend")) beamMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (beamMat.HasProperty("_ZWrite")) beamMat.SetInt("_ZWrite", 0);
        beamMat.renderQueue = 3050;

        // Osmonga qarab ko'tarilgan 200 metrli yorqin GPS nuri:
        GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pillar.name = "GPS_Beam_Pillar";
        pillar.transform.SetParent(waypointBeamObj.transform, false);
        pillar.transform.localPosition = new Vector3(0f, 100f, 0f);
        pillar.transform.localScale = new Vector3(1.1f, 100f, 1.1f);
        pillar.GetComponent<Renderer>().material = beamMat;
        Destroy(pillar.GetComponent<Collider>());

        // Yerdagi yorqin halqa belgisi:
        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ring.name = "GPS_Ground_Ring";
        ring.transform.SetParent(waypointBeamObj.transform, false);
        ring.transform.localPosition = new Vector3(0f, 0.35f, 0f);
        ring.transform.localScale = new Vector3(4.5f, 0.25f, 4.5f);
        ring.GetComponent<Renderer>().material = beamMat;
        Destroy(ring.GetComponent<Collider>());
    }

    private void EnsureSatelliteCamera()
    {
        if (cameraReady && mapCam != null && mapRT != null) return;

        cachedTerrain = Terrain.activeTerrain;
        if (cachedTerrain == null) cachedTerrain = FindAnyObjectByType<Terrain>();

        if (cachedTerrain != null && cachedTerrain.terrainData != null)
        {
            Vector3 tPos = cachedTerrain.transform.position;
            Vector3 tSize = cachedTerrain.terrainData.size;
            islandCenter = new Vector3(tPos.x + tSize.x * 0.5f, 0f, tPos.z + tSize.z * 0.5f);
            baseOrthoSize = Mathf.Max(tSize.x, tSize.z) * 0.48f;
        }
        else
        {
            islandCenter = new Vector3(450f, 0f, 650f);
            baseOrthoSize = 620f;
        }

        panFocusPos = islandCenter;

        int rtW = Mathf.Clamp(Screen.width, 1280, 1920);
        int rtH = Mathf.Clamp(Screen.height, 720, 1080);
        mapRT = new RenderTexture(rtW, rtH, 24, RenderTextureFormat.ARGB32);
        mapRT.name = "Island_Live_Satellite_RT";
        mapRT.filterMode = FilterMode.Bilinear;
        mapRT.anisoLevel = 4;
        mapRT.Create();

        GameObject camObj = new GameObject("Island_Satellite_Map_Cam");
        camObj.transform.SetParent(transform, false);
        mapCam = camObj.AddComponent<Camera>();
        mapCam.orthographic = true;
        mapCam.orthographicSize = baseOrthoSize;
        mapCam.aspect = (float)Screen.width / Mathf.Max(1f, Screen.height);
        mapCam.nearClipPlane = 5f;
        mapCam.farClipPlane = 2400f;
        mapCam.clearFlags = CameraClearFlags.SolidColor;
        mapCam.backgroundColor = new Color(0.03f, 0.17f, 0.30f, 1f);
        mapCam.targetTexture = mapRT;
        mapCam.depth = -10;
        mapCam.enabled = false;
        mapCam.cullingMask = ~0;

        cameraReady = true;
    }

    private void UpdateLiveSatelliteCamera()
    {
        if (mapCam == null) return;

        float curOrtho = Mathf.Clamp(baseOrthoSize / Mathf.Max(1f, zoomLevel), 32f, baseOrthoSize);
        mapCam.orthographicSize = curOrtho;

        if (!is3DTiltView)
        {
            // 90° to'g'ri tepadan (360° erkin buriladi):
            mapCam.transform.position = new Vector3(panFocusPos.x, 850f, panFocusPos.z);
            mapCam.transform.rotation = Quaternion.Euler(90f, mapYawAngle, 0f);
        }
        else
        {
            // 58° 3D Qiya Dron ko'rinishi (tog'lar, uylar va daraxtlarni hajmli 3D ko'rish!):
            float dist = 720f;
            Quaternion yawRot = Quaternion.Euler(0f, mapYawAngle, 0f);
            Vector3 backOffset = yawRot * new Vector3(0f, 0f, -dist * Mathf.Cos(58f * Mathf.Deg2Rad));
            mapCam.transform.position = new Vector3(panFocusPos.x + backOffset.x, dist * Mathf.Sin(58f * Mathf.Deg2Rad), panFocusPos.z + backOffset.z);
            mapCam.transform.rotation = Quaternion.Euler(58f, mapYawAngle, 0f);
        }
    }

    private void ScanIslandHouses()
    {
        if (cachedHouses.Count > 0) return; // Allaqachon topilgan bo'lsa, qayta og'ir qidiruv o'tkazilmaydi

        GameObject village = GameObject.Find("Orol_Tashlandiq_Qishlogi");
        if (village != null)
        {
            for (int i = 0; i < village.transform.childCount; i++)
            {
                Transform ch = village.transform.GetChild(i);
                if (ch != null && ch.gameObject.activeInHierarchy)
                {
                    cachedHouses.Add(ch);
                }
            }
        }

        if (cachedHouses.Count == 0)
        {
            GameObject[] allObjs = FindObjectsByType<GameObject>();
            for (int i = 0; i < allObjs.Length; i++)
            {
                GameObject go = allObjs[i];
                if (go == null || !go.activeInHierarchy) continue;
                string n = go.name;
                if (n.Contains("Qishloq_Uyi") || n.Contains("Biskupin") || n.Contains("Minora") || n.Contains("Orol_Uyi"))
                {
                    cachedHouses.Add(go.transform);
                }
            }
        }
    }

    private void HandleMapMouseEvents(Rect mapRect)
    {
        Event e = Event.current;
        if (e == null || mapCam == null) return;

        Vector2 mp = e.mousePosition;
        bool inside = mapRect.Contains(mp);

        if (e.type == EventType.MouseDown && inside)
        {
            if (e.button == 0)
            {
                isPanningLMB = true;
                lastMouseGuiPos = mp;
                e.Use();
            }
            else if (e.button == 1)
            {
                isRotatingRMB = true;
                rmbDownPos = mp;
                rmbDragDist = 0f;
                lastMouseGuiPos = mp;
                e.Use();
            }
        }
        else if (e.type == EventType.MouseDrag)
        {
            if (isPanningLMB)
            {
                Vector2 deltaPx = mp - lastMouseGuiPos;
                lastMouseGuiPos = mp;

                // Ekran pikselini dunyo metriga aniq o'tkazish (burilish burchagi bilan!):
                float worldPerPixel = (mapCam.orthographicSize * 2f) / Mathf.Max(1f, mapRect.height);
                Vector3 right = mapCam.transform.right; right.y = 0f; right.Normalize();
                Vector3 up = mapCam.transform.up; up.y = 0f;
                if (up.sqrMagnitude < 0.01f) up = Vector3.Cross(right, Vector3.down);
                up.Normalize();

                panFocusPos -= right * (deltaPx.x * worldPerPixel);
                panFocusPos += up * (deltaPx.y * worldPerPixel);

                // Orol chegarasidan chiqib ketmaslik:
                panFocusPos.x = Mathf.Clamp(panFocusPos.x, islandCenter.x - baseOrthoSize, islandCenter.x + baseOrthoSize);
                panFocusPos.z = Mathf.Clamp(panFocusPos.z, islandCenter.z - baseOrthoSize, islandCenter.z + baseOrthoSize);
                e.Use();
            }
            else if (isRotatingRMB)
            {
                Vector2 deltaPx = mp - lastMouseGuiPos;
                lastMouseGuiPos = mp;
                rmbDragDist += deltaPx.magnitude;
                mapYawAngle += deltaPx.x * 0.45f;
                e.Use();
            }
        }
        else if (e.type == EventType.MouseUp)
        {
            if (e.button == 0 && isPanningLMB)
            {
                isPanningLMB = false;
                e.Use();
            }
            else if (e.button == 1 && isRotatingRMB)
            {
                isRotatingRMB = false;
                // Agar o'ng tugma sudralmasdan bosilgan bo'lsa -> aynan o'sha nuqtaga 📍 LOKATSIYA TASHLASH!
                if (rmbDragDist < 8f && inside)
                {
                    if (TryScreenMapPixelToWorld(mp, mapRect, out Vector3 worldSpot))
                    {
                        SetWaypointAt(worldSpot);
                    }
                }
                e.Use();
            }
        }
    }

    private bool TryScreenMapPixelToWorld(Vector2 guiPos, Rect mapRect, out Vector3 worldPos)
    {
        worldPos = Vector3.zero;
        if (mapCam == null) return false;

        float vpX = Mathf.Clamp01((guiPos.x - mapRect.x) / Mathf.Max(1f, mapRect.width));
        float vpY = Mathf.Clamp01(1.0f - (guiPos.y - mapRect.y) / Mathf.Max(1f, mapRect.height));

        Ray ray = mapCam.ViewportPointToRay(new Vector3(vpX, vpY, 0f));
        if (Physics.Raycast(ray, out RaycastHit hit, 2500f, ~0, QueryTriggerInteraction.Ignore))
        {
            worldPos = hit.point;
            return true;
        }

        // Yerga tushuvchi matematik kesishma (zaxira):
        if (Mathf.Abs(ray.direction.y) > 0.01f)
        {
            float t = (0f - ray.origin.y) / ray.direction.y;
            if (t > 0f)
            {
                worldPos = ray.origin + ray.direction * t;
                return true;
            }
        }
        return false;
    }

    private void EnsureStyles()
    {
        if (titleStyle != null) return;

        overlayBgTex = MakeTex(new Color(0.02f, 0.04f, 0.06f, 0.84f));
        frameBgTex = MakeTex(new Color(0.08f, 0.11f, 0.15f, 0.97f));
        markerDotTex = MakeTex(Color.white);
        btnTex = MakeTex(new Color(0.17f, 0.23f, 0.30f, 0.96f));
        btnHoverTex = MakeTex(new Color(0.28f, 0.38f, 0.48f, 1.0f));
        accentBtnTex = MakeTex(new Color(0.84f, 0.46f, 0.12f, 0.98f));

        titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        titleStyle.normal.textColor = new Color(1.0f, 0.86f, 0.45f);

        legendStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, wordWrap = true, richText = true };
        legendStyle.normal.textColor = new Color(0.92f, 0.95f, 0.98f);

        markerLabelStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        markerLabelStyle.normal.textColor = Color.white;

        compassStyle = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        compassStyle.normal.textColor = new Color(1f, 0.92f, 0.55f);

        hintBadgeStyle = new GUIStyle(GUI.skin.box) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, richText = true };
        hintBadgeStyle.normal.textColor = new Color(1f, 0.92f, 0.65f);

        controlBarStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, richText = true };
        controlBarStyle.normal.textColor = new Color(0.80f, 0.92f, 1.0f);

        mapBtnStyle = new GUIStyle(GUI.skin.button) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        mapBtnStyle.normal.background = btnTex;
        mapBtnStyle.hover.background = btnHoverTex;
        mapBtnStyle.active.background = btnHoverTex;
        mapBtnStyle.normal.textColor = Color.white;
        mapBtnStyle.hover.textColor = new Color(1f, 0.94f, 0.70f);

        mapAccentBtnStyle = new GUIStyle(mapBtnStyle);
        mapAccentBtnStyle.normal.background = accentBtnTex;

        waypointHudStyle = new GUIStyle(GUI.skin.box) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, richText = true };
        waypointHudStyle.normal.textColor = new Color(0.35f, 1.0f, 1.0f);
    }

    private static Texture2D MakeTex(Color c) => IslandUiShared.MakeTex(c);

    private bool WorldToMapPixel(Vector3 worldPos, Rect mapRect, out Vector2 pixel)
    {
        pixel = mapRect.center;
        if (mapCam == null) return false;

        Vector3 vp = mapCam.WorldToViewportPoint(worldPos);
        if (vp.z < 0f || vp.x < 0.01f || vp.x > 0.99f || vp.y < 0.01f || vp.y > 0.99f) return false;

        pixel = new Vector2(
            mapRect.x + vp.x * mapRect.width,
            mapRect.y + (1.0f - vp.y) * mapRect.height
        );
        return true;
    }

    private void DrawMapMarker(Rect mapRect, Vector3 worldPos, Color color, float size, string label)
    {
        if (!WorldToMapPixel(worldPos, mapRect, out Vector2 p)) return;
        Color prev = GUI.color;

        GUI.color = new Color(0f, 0f, 0f, 0.85f);
        GUI.DrawTexture(new Rect(p.x - size * 0.5f - 1.5f, p.y - size * 0.5f - 1.5f, size + 3f, size + 3f), markerDotTex);

        GUI.color = color;
        GUI.DrawTexture(new Rect(p.x - size * 0.5f, p.y - size * 0.5f, size, size), markerDotTex);
        GUI.color = prev;

        if (!string.IsNullOrEmpty(label))
        {
            GUI.color = Color.black;
            GUI.Label(new Rect(p.x - 69f, p.y + size * 0.5f + 1f, 140f, 18f), label, markerLabelStyle);
            GUI.color = color;
            GUI.Label(new Rect(p.x - 70f, p.y + size * 0.5f, 140f, 18f), label, markerLabelStyle);
            GUI.color = prev;
        }
    }

    void OnGUI()
    {
        if (IslandDemoMenuManager.IsMenuOpen) return;
        EnsureStyles();

        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        if (player == null) return;

        // Xarita yopiq paytida (ekranni toza saqlash — faqat tashlangan 📍 Lokatsiya bo'lsa ko'rinadi):
        if (!isMapOpen)
        {
            if (IslandZombieHorrorZone.IsCinemaHudHidden) return;
            if (!player.isIntroCutsceneActive && hasWaypoint && !player.isOnShipDeck)
            {
                Vector3 toWp = waypointWorldPos - player.transform.position;
                toWp.y = 0f;
                float dist = toWp.magnitude;
                Vector3 fwd = player.transform.forward; fwd.y = 0f; fwd.Normalize();
                float angle = Vector3.SignedAngle(fwd, toWp.normalized, Vector3.up);
                string dirArrow = Mathf.Abs(angle) < 22f ? Loc.T("⬆ OLDINDA", "⬆ AHEAD", "⬆ ВПЕРЕДИ")
                                : (angle >= 22f && angle < 135f ? Loc.T("➡ O'NGDA", "➡ RIGHT", "➡ СПРАВА")
                                : (angle <= -22f && angle > -135f ? Loc.T("⬅ CHAPDA", "⬅ LEFT", "⬅ СЛЕВА") : Loc.T("⬇ ORQADA", "⬇ BEHIND", "⬇ СЗАДИ")));

                float bw = 320f;
                GUI.Box(new Rect((Screen.width - bw) * 0.5f, 16f, bw, 30f),
                    $"📍 {Loc.T("LOKATSIYA:", "WAYPOINT:", "МЕТКА:")} <b>{Mathf.RoundToInt(dist)}m</b>  ({dirArrow})", waypointHudStyle);
            }
            return;
        }

        GUI.depth = -50;

        // 100% TO'LIQ EKRAN XARITA (Full-Screen Edge-to-Edge Live Satellite Map!):
        Rect mapRect = new Rect(0f, 0f, Screen.width, Screen.height);
        lastMapRect = mapRect;
        if (mapCam != null)
        {
            mapCam.aspect = (float)Screen.width / Mathf.Max(1f, Screen.height);
        }

        // Sichqoncha bilan surish, aylantirish va 📍 lokatsiya tashlash hodisalarini qayta ishlash:
        HandleMapMouseEvents(mapRect);

        if (mapRT != null)
        {
            GUI.DrawTexture(mapRect, mapRT, ScaleMode.StretchToFill, false);
        }

        // Yuqori shaffof sarlavha va tezkor boshqaruv paneli:
        bool isMob = IslandMobileControls.IsMobileUIActive;
        float ms = isMob ? Mathf.Clamp(Screen.height / 540f, 1.0f, 1.85f) : 1.0f;
        float barH = 46f * ms;
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, barH), overlayBgTex);
        string viewTag = is3DTiltView
            ? Loc.T("3D QIYA KO'RINISH", "3D TILT VIEW", "3D НАКЛОН")
            : Loc.T("2D SUN'IY YO'LDOSH", "2D SATELLITE", "2D СПУТНИК");
        GUI.Label(new Rect(0f, 4f * ms, Screen.width, barH - 8f * ms),
            $"🛰️  {Loc.T("JONLI XARITA", "LIVE MAP", "ЖИВАЯ КАРТА")} — {viewTag} ({zoomLevel:F1}x  |  {Loc.T("Burilish:", "Angle:", "Угол:")} {Mathf.Repeat(mapYawAngle, 360f):F0}°)", titleStyle);

        // Yuqori chap burchakdagi boshqaruv tugmalari:
        float bx = isMob ? Screen.safeArea.x + 14f : 14f;
        float by = barH + 10f * ms;
        float bh = 30f * ms;
        float gap = 5f * ms;
        if (GUI.Button(new Rect(bx, by, 34f * ms, bh), "+", mapAccentBtnStyle))
            zoomLevel = Mathf.Clamp(zoomLevel * 1.35f, 1.0f, 14.0f);
        if (GUI.Button(new Rect(bx + 39f * ms, by, 34f * ms, bh), "-", mapBtnStyle))
            zoomLevel = Mathf.Clamp(zoomLevel / 1.35f, 1.0f, 14.0f);
        if (GUI.Button(new Rect(bx + 78f * ms, by, 36f * ms, bh), "↺", mapBtnStyle))
            mapYawAngle -= 30f;
        if (GUI.Button(new Rect(bx + 119f * ms, by, 36f * ms, bh), "↻", mapBtnStyle))
            mapYawAngle += 30f;
        if (GUI.Button(new Rect(bx + 160f * ms, by, 124f * ms, bh), is3DTiltView ? Loc.T("🗺️ 2D Tepadan", "🗺️ 2D Top", "🗺️ 2D Сверху") : Loc.T("🏔️ 3D Qiya", "🏔️ 3D Tilt", "🏔️ 3D Вид"), mapAccentBtnStyle))
            is3DTiltView = !is3DTiltView;

        float row2Y = by + bh + gap;
        if (GUI.Button(new Rect(bx, row2Y, 152f * ms, bh), Loc.T("🎯 Mening Joyimga", "🎯 Center on Me", "🎯 На меня"), mapAccentBtnStyle))
            CenterOnPlayer(player);
        if (GUI.Button(new Rect(bx + 158f * ms, row2Y, 118f * ms, bh), Loc.T("🌍 Butun Orol", "🌍 Full Island", "🌍 Весь остров"), mapBtnStyle))
            ResetFullIslandView();
        if (GUI.Button(new Rect(bx + 282f * ms, row2Y, 142f * ms, bh), Loc.T("🦌 Yovvoyi Hudud", "🦌 Wildlife Zone", "🦌 Дикая зона"), mapAccentBtnStyle))
            FocusOnWildlifeZone();
        if (IslandZombieHorrorZone.Instance != null && IslandZombieHorrorZone.Instance.ZoneReady)
        {
            if (GUI.Button(new Rect(bx + 430f * ms, row2Y, 166f * ms, bh), Loc.T("💀 Zombilar Zonasi", "💀 Zombie Zone", "💀 Зона Зомби"), mapAccentBtnStyle))
                FocusOnZombieHorrorZone();
        }
        if (hasWaypoint && GUI.Button(new Rect(bx, row2Y + bh + gap, 178f * ms, bh), Loc.T("❌ Lokatsiyani O'chirish", "❌ Clear Waypoint", "❌ Убрать метку"), mapBtnStyle))
            ClearWaypoint();

        // Yuqori o'ng burchakda Yopish tugmasi (telefonda [M] siz va kattaroq):
        float closeW = isMob ? 132f * ms : 126f;
        float closeH = isMob ? 36f * ms : 30f;
        string closeTxt = isMob
            ? Loc.T("✖ YOPISH", "✖ CLOSE", "✖ ЗАКРЫТЬ")
            : Loc.T("✖ Yopish [M]", "✖ Close [M]", "✖ Закрыть [M]");
        if (GUI.Button(new Rect(Screen.width - closeW - 14f, (barH - closeH) * 0.5f, closeW, closeH), closeTxt, mapAccentBtnStyle))
        {
            SetMapOpen(false);
        }

        // 1. Qishloq Uylari:
        for (int i = 0; i < cachedHouses.Count; i++)
        {
            if (cachedHouses[i] != null)
                DrawMapMarker(mapRect, cachedHouses[i].position, new Color(0.95f, 0.72f, 0.35f), 8f, i == 0 ? Loc.T("🏰 Qishloq", "🏰 Village", "🏰 Деревня") : "");
        }

        // 2. Oqsoqol Uyi + Oqsoqol + It:
        if (IslandHermitCamp.Instance != null)
        {
            DrawMapMarker(mapRect, IslandHermitCamp.Instance.transform.position, new Color(1.0f, 0.88f, 0.22f), 11f, Loc.T("🏠 Oqsoqol Uyi", "🏠 Hermit Cabin", "🏠 Дом Старейшины"));
            if (IslandHermitCamp.Instance.hermitObject != null)
                DrawMapMarker(mapRect, IslandHermitCamp.Instance.hermitObject.transform.position, new Color(0.45f, 1.0f, 0.65f), 7f, zoomLevel >= 2.2f ? Loc.T("👴 Oqsoqol", "👴 Hermit", "👴 Старейшина") : "");
            if (IslandHermitCamp.Instance.dogComponent != null)
                DrawMapMarker(mapRect, IslandHermitCamp.Instance.dogComponent.transform.position, new Color(0.90f, 0.70f, 0.45f), 6f, zoomLevel >= 2.5f ? Loc.T("🐕 It", "🐕 Dog", "🐕 Пёс") : "");
        }

        // 3. Siniq Kema:
        if (ShipwreckIntroManager.Instance != null && ShipwreckIntroManager.Instance.shipObject != null)
            DrawMapMarker(mapRect, ShipwreckIntroManager.Instance.shipObject.transform.position, new Color(0.45f, 0.88f, 1.0f), 10f, Loc.T("⛵ Kema", "⛵ Shipwreck", "⛵ Корабль"));

        // 4. Zipline va Cho'qqi:
        if (MountainZiplineSystem.Instance != null)
        {
            DrawMapMarker(mapRect, MountainZiplineSystem.Instance.baseStationPos, new Color(0.55f, 1.0f, 0.55f), 8f, "⚡ Zipline");
            DrawMapMarker(mapRect, MountainZiplineSystem.Instance.summitStationPos, Color.white, 9f, Loc.T("🏔️ Cho'qqi", "🏔️ Summit", "🏔️ Вершина"));
        }

        // 5. Havo Shari:
        if (IslandHotAirBalloon.Instance != null)
            DrawMapMarker(mapRect, IslandHotAirBalloon.Instance.transform.position, new Color(1.0f, 0.42f, 0.85f), 12f, Loc.T("🎈 Havo Shari", "🎈 Balloon", "🎈 Шар"));

        // 5.5. Qutqaruv Kemasi:
        if (IslandMysteryAndFinale.Instance != null && IslandMysteryAndFinale.Instance.rescueShipArrived && IslandMysteryAndFinale.Instance.rescueShipObj != null)
        {
            float pulseShip = 11.5f + Mathf.Sin(Time.unscaledTime * 5.0f) * 2.5f;
            DrawMapMarker(mapRect, IslandMysteryAndFinale.Instance.rescueShipObj.transform.position, new Color(0.25f, 1.0f, 0.72f), pulseShip, Loc.T("🚢 Qutqaruv Kemasi", "🚢 Rescue Ship", "🚢 Спасат. корабль"));
        }

        // 5.8. LA'NATLANGAN ZOMBILAR ZONASI (Har doim xaritada ko'rinadi!):
        if (IslandZombieHorrorZone.Instance != null && IslandZombieHorrorZone.Instance.ZoneReady)
        {
            float zPulse = 14.0f + Mathf.Sin(Time.unscaledTime * 5.2f) * 3.0f;
            DrawMapMarker(mapRect, IslandZombieHorrorZone.Instance.ZoneCenter, new Color(1.0f, 0.14f, 0.14f), zPulse,
                Loc.T("💀 ZOMBILAR ZONASI", "💀 ZOMBIE ZONE", "💀 ЗОНА ЗОМБИ"));
        }

        // 6. MAHLUQLAR (FAQAT KECHKI PAYT HUJUM QILGANDA KO'RINADI!):
        int attackingMonsters = 0;
        bool isNightTime = DayNightAtmosphereController.Instance != null && DayNightAtmosphereController.Instance.IsNight;
        {
            var allMonsters = IslandMonsterAI.AllActiveMonsters;
            for (int i = 0; i < allMonsters.Count; i++)
            {
                IslandMonsterAI m = allMonsters[i];
                if (m == null || !m.IsActiveAndVisible) continue;

                bool isAttacking = (m.currentState == IslandMonsterAI.MonsterState.Chase
                                 || m.currentState == IslandMonsterAI.MonsterState.Attack
                                 || m.currentState == IslandMonsterAI.MonsterState.HeadlessFrenzy);
                if (!isAttacking) continue;

                attackingMonsters++;
                float mPulse = 12.5f + Mathf.Sin(Time.unscaledTime * 7.5f + i) * 3.0f;
                string mLabel = (m.currentState == IslandMonsterAI.MonsterState.Attack)
                    ? Loc.T("⚠️ HUJUM!", "⚠️ ATTACK!", "⚠️ АТАКА!")
                    : Loc.T("⚠️ TA'QIB", "⚠️ CHASE", "⚠️ ПОГОНЯ");
                DrawMapMarker(mapRect, m.transform.position, new Color(1.0f, 0.08f, 0.08f), mPulse, mLabel);
            }
        }

        // Tungi hujum paytida yuqori ogohlantirish:
        if (isNightTime && attackingMonsters > 0)
        {
            GUI.Label(new Rect(mapRect.x + 310f, mapRect.y + 48f, mapRect.width - 600f, 26f),
                Loc.T($"<color=#FF4444>🌙 <b>TUNGI HUJUM:</b> {attackingMonsters} ta mahluq hujum qilmoqda!</color>",
                      $"<color=#FF4444>🌙 <b>NIGHT ATTACK:</b> {attackingMonsters} monsters attacking!</color>",
                      $"<color=#FF4444>🌙 <b>НОЧНАЯ АТАКА:</b> Нападает монстров: {attackingMonsters}!</color>"),
                hintBadgeStyle);
        }

        // 6.5. OROLNING NARGI TOMONIDAGI JONLI TO'NG'IZ VA KIYIKLAR:
        int aliveDeer = 0;
        int aliveBoar = 0;
        var wildAnimals = IslandWildAnimalAI.AllActiveAnimals;
        for (int i = 0; i < wildAnimals.Count; i++)
        {
            IslandWildAnimalAI a = wildAnimals[i];
            if (a == null || !a.IsAlive) continue;

            bool isDeer = (a.species == IslandWildAnimalAI.AnimalSpecies.Deer);
            if (isDeer) aliveDeer++;
            else aliveBoar++;

            Color aCol = isDeer ? new Color(0.95f, 0.80f, 0.30f) : new Color(0.92f, 0.48f, 0.18f);
            float aSize = a.IsFleeing ? (10.0f + Mathf.Sin(Time.unscaledTime * 8f + i) * 2.0f) : 7.5f;
            string aLabel = a.IsFleeing
                ? (isDeer ? Loc.T("🦌 Qochmoqda!", "🦌 Fleeing!", "🦌 Убегает!") : Loc.T("🐗 Qochmoqda!", "🐗 Fleeing!", "🐗 Убегает!"))
                : (zoomLevel >= 1.55f ? (isDeer ? Loc.T("🦌 Kiyik", "🦌 Deer", "🦌 Олень") : Loc.T("🐗 To'ng'iz", "🐗 Boar", "🐗 Кабан")) : "");

            Vector3 vel = a.CurrentVelocity;
            vel.y = 0f;
            if (vel.sqrMagnitude > 0.25f && WorldToMapPixel(a.transform.position, mapRect, out Vector2 aPx))
            {
                Vector3 ahead = a.transform.position + vel.normalized * (24f / Mathf.Max(1f, zoomLevel));
                if (WorldToMapPixel(ahead, mapRect, out Vector2 dirPx))
                {
                    Vector2 step = (dirPx - aPx).normalized * 9f;
                    Color prevC = GUI.color;
                    GUI.color = new Color(aCol.r, aCol.g, aCol.b, 0.85f);
                    GUI.DrawTexture(new Rect(aPx.x + step.x - 2f, aPx.y + step.y - 2f, 4f, 4f), markerDotTex);
                    GUI.color = prevC;
                }
            }

            DrawMapMarker(mapRect, a.transform.position, aCol, aSize, aLabel);
        }

        // 7. Gulxanlar, Mash'alalar, Kundaliklar, Xazinalar:
        for (int i = 0; i < Campfire.AllCampfires.Count; i++)
        {
            Campfire cf = Campfire.AllCampfires[i];
            if (cf != null && cf.isLit)
                DrawMapMarker(mapRect, cf.transform.position, new Color(1.0f, 0.58f, 0.10f), 8f, zoomLevel >= 2.2f ? "🔥" : "");
        }
        int placedTorches = 0;
        for (int i = 0; i < IslandStandingTorchSystem.AllPlacedTorches.Count; i++)
        {
            StandingPerimeterTorch st = IslandStandingTorchSystem.AllPlacedTorches[i];
            if (st != null)
            {
                placedTorches++;
                DrawMapMarker(mapRect, st.transform.position, new Color(1.0f, 0.72f, 0.15f), 9f, zoomLevel >= 1.6f ? Loc.T("🔥 Mash'ala", "🔥 Torch", "🔥 Факел") : "");
            }
        }
        for (int i = 0; i < IslandMysteryAndFinale.AllNotes.Count; i++)
        {
            MysteryDiaryNote dn = IslandMysteryAndFinale.AllNotes[i];
            if (dn != null && !dn.hasBeenRead)
                DrawMapMarker(mapRect, dn.transform.position, new Color(1.0f, 0.90f, 0.58f), 7f, zoomLevel >= 2.0f ? $"📜 #{dn.noteId}" : "");
        }

        int unopenedChests = 0;
        var chests = AncientLootChest.AllChests;
        string goldWord = Loc.T("Tilla", "Gold", "Зол.");
        for (int i = 0; i < chests.Count; i++)
        {
            if (chests[i] != null && !chests[i].isOpened)
            {
                unopenedChests++;
                float chPulse = 8.5f + Mathf.Sin(Time.unscaledTime * 4.5f + i) * 1.5f;
                string chLabel = zoomLevel >= 1.55f ? $"💰 {chests[i].goldReward} {goldWord}" : "";
                DrawMapMarker(mapRect, chests[i].transform.position, new Color(1.0f, 0.88f, 0.22f), chPulse, chLabel);
            }
        }

        // 8b. Havo Ta'minoti Sandiqlari:
        for (int i = 0; i < IslandAirDropSystem.ActiveCratePositions.Count; i++)
        {
            Vector3 cratePos = IslandAirDropSystem.ActiveCratePositions[i];
            float dropDist = Vector3.Distance(player.transform.position, cratePos);
            float dropPulse = 14f + Mathf.Sin(Time.unscaledTime * 7f) * 3f;
            DrawMapMarker(mapRect, cratePos, new Color(1.0f, 0.25f, 0.20f), dropPulse, $"📦 {Loc.T("TA'MINOT", "AIR DROP", "СНАБЖ.")} ({Mathf.RoundToInt(dropDist)}m)");
        }

        for (int i = 0; i < IslandCargoStorage.AllStorageBoxes.Count; i++)
        {
            IslandCargoStorage cs = IslandCargoStorage.AllStorageBoxes[i];
            if (cs != null)
                DrawMapMarker(mapRect, cs.transform.position, new Color(0.35f, 0.85f, 0.40f), 9f, zoomLevel >= 1.5f ? Loc.T("📦 Sandiq", "📦 Chest", "📦 Сундук") : "");
        }

        // 9. TASHLANGAN 📍 GPS LOKATSIYA BELGISI:
        if (hasWaypoint)
        {
            float wpPulse = 12f + Mathf.Sin(Time.unscaledTime * 6f) * 3f;
            float wpDist = Vector3.Distance(player.transform.position, waypointWorldPos);
            DrawMapMarker(mapRect, waypointWorldPos, new Color(0.15f, 1.0f, 0.95f), wpPulse, $"📍 {Loc.T("LOKATSIYA", "WAYPOINT", "МЕТКА")} ({Mathf.RoundToInt(wpDist)}m)");
        }

        // 10. O'YINCHI:
        if (WorldToMapPixel(player.transform.position, mapRect, out Vector2 pPx))
        {
            float pulsePhase = Mathf.Repeat(Time.unscaledTime * 0.55f, 1.0f);
            float pulseRad = Mathf.Lerp(14f, 44f, pulsePhase);
            Color prevR = GUI.color;
            GUI.color = new Color(0.18f, 0.95f, 1.0f, (1f - pulsePhase) * 0.65f);
            for (int seg = 0; seg < 24; seg++)
            {
                float ang = (seg / 24f) * Mathf.PI * 2f;
                GUI.DrawTexture(new Rect(pPx.x + Mathf.Cos(ang) * pulseRad - 1.2f, pPx.y + Mathf.Sin(ang) * pulseRad - 1.2f, 2.4f, 2.4f), markerDotTex);
            }
            GUI.color = prevR;

            Vector3 fwd = player.transform.forward;
            Vector3 aheadWorld = player.transform.position + new Vector3(fwd.x, 0f, fwd.z).normalized * (45f / zoomLevel);
            if (WorldToMapPixel(aheadWorld, mapRect, out Vector2 dirPx))
            {
                Vector2 step = (dirPx - pPx).normalized * 16f;
                Color prev = GUI.color;
                GUI.color = new Color(0.20f, 1.0f, 1.0f);
                GUI.DrawTexture(new Rect(pPx.x + step.x - 3f, pPx.y + step.y - 3f, 6f, 6f), markerDotTex);
                GUI.color = prev;
            }
            DrawMapMarker(mapRect, player.transform.position, new Color(0.15f, 0.95f, 1.0f), 12f, Loc.T("🧭 SIZ", "🧭 YOU", "🧭 ВЫ"));
        }

        // Chap pastki burchakda aylanuvchi jonli kompas:
        float compX = 46f;
        float compY = Screen.height - 90f;
        GUI.DrawTexture(new Rect(compX - 30f, compY - 30f, 60f, 60f), overlayBgTex);
        float northRad = -mapYawAngle * Mathf.Deg2Rad;
        Vector2 nOff = new Vector2(Mathf.Sin(northRad), -Mathf.Cos(northRad)) * 20f;
        GUI.Label(new Rect(compX + nOff.x - 10f, compY + nOff.y - 10f, 20f, 20f), "<color=#FF5555>N</color>", compassStyle);
        GUI.Label(new Rect(compX - nOff.x - 10f, compY - nOff.y - 10f, 20f, 20f), "S", compassStyle);
        Vector2 eOff = new Vector2(Mathf.Cos(northRad), Mathf.Sin(northRad)) * 20f;
        GUI.Label(new Rect(compX + eOff.x - 10f, compY + eOff.y - 10f, 20f, 20f), "E", compassStyle);
        GUI.Label(new Rect(compX - eOff.x - 10f, compY - eOff.y - 10f, 20f, 20f), "W", compassStyle);

        // Pastki shaffof boshqaruv qo'llanmasi:
        GUI.DrawTexture(new Rect(0f, Screen.height - 44f, Screen.width, 44f), overlayBgTex);
        GUI.Label(new Rect(12f, Screen.height - 42f, Screen.width - 24f, 40f),
            Loc.T("🖱 <b>Chap tugma (Surish)</b> Xaritani siljitish  •  <b>O'ng tugma (Bosish)</b> 📍 Lokatsiya tashlash  •  <b>O'ng tugma (Sudrash) / [Q][E]</b> 360° Burish  •  <b>Scroll / [+][-]</b> Yaqinlashtirish  •  <b>[M]</b> Yopish",
                  "🖱 <b>LMB Drag</b> Pan Map  •  <b>RMB Click</b> 📍 Drop Waypoint  •  <b>RMB Drag / [Q][E]</b> Rotate 360°  •  <b>Scroll / [+][-]</b> Zoom  •  <b>[M]</b> Close",
                  "🖱 <b>ЛКМ</b> Сдвиг карты  •  <b>ПКМ (Клик)</b> 📍 Поставить метку  •  <b>ПКМ (Тащить) / [Q][E]</b> Поворот 360°  •  <b>Колесо / [+][-]</b> Масштаб  •  <b>[M]</b> Закрыть"),
            controlBarStyle);

        // O'ng yuqori burchakda ixcham shaffof Jonli Radar Legend:
        float rw = 266f;
        float rh = 328f;
        float rx = Screen.width - rw - 16f;
        float ry = 56f;
        GUI.DrawTexture(new Rect(rx - 8f, ry - 6f, rw + 16f, rh + 12f), overlayBgTex);

        string monsterStatus = !isNightTime
            ? Loc.T("<color=#88AA99>Kunduzi (Yashiringan)</color>", "<color=#88AA99>Daytime (Hidden)</color>", "<color=#88AA99>Днём (Скрыты)</color>")
            : (attackingMonsters > 0
                ? Loc.T($"<color=#FF4444>{attackingMonsters} ta hujumda!</color>", $"<color=#FF4444>{attackingMonsters} attacking!</color>", $"<color=#FF4444>{attackingMonsters} в атаке!</color>")
                : Loc.T("<color=#88CCAA>Tinch</color>", "<color=#88CCAA>Calm</color>", "<color=#88CCAA>Спокойно</color>"));

        string legendText = Loc.T(
            "<color=#FFD700><b>JONLI RADAR BELGILARI:</b></color>\n" +
            "<color=#26F2FF>■</color> <b>SIZ</b> & <b>📍 Lokatsiya (O'ng klik)</b>\n" +
            "<color=#F2CC4D>■</color> <b>🦌 Kiyiklar:</b> " + aliveDeer + " ta (Har.da)\n" +
            "<color=#EB7A2E>■</color> <b>🐗 To'ng'izlar:</b> " + aliveBoar + " ta (Har.da)\n" +
            "<color=#FF3326>■</color> <b>⚠️ Kechki Hujum:</b> " + monsterStatus + "\n" +
            "<color=#FFB826>■</color> <b>🔥 Mash'alalar:</b> " + placedTorches + " ta\n" +
            "<color=#FF6BD9>■</color> <b>🎈 Havo Shari</b>\n" +
            "<color=#FFE038>■</color> <b>🏠 Oqsoqol Uyi / 🏰 Qishloq</b>\n" +
            "<color=#73E0FF>■</color> <b>⛵ Siniq Kema</b>\n" +
            "<color=#40FFB8>■</color> <b>🚢 Qutqaruv Kemasi</b>\n" +
            "<color=#8CFF8C>■</color> <b>⚡ Zipline / 🏔️ Cho'qqi</b>\n" +
            "<color=#FF941A>■</color> <b>🔥 Gulxanlar</b>\n" +
            $"<color=#FFE694>■</color> <b>📜 Kundalik</b>  <color=#FFE038>■</color> <b>💰 Tilla:</b> {unopenedChests} ta\n\n" +
            $"<color=#AABBCC>X: {player.transform.position.x:F0}  Z: {player.transform.position.z:F0}  Y: {player.transform.position.y:F1}m</color>",
            "<color=#FFD700><b>LIVE RADAR LEGEND:</b></color>\n" +
            "<color=#26F2FF>■</color> <b>YOU</b> & <b>📍 Waypoint (RMB)</b>\n" +
            "<color=#F2CC4D>■</color> <b>🦌 Deer:</b> " + aliveDeer + " (Active)\n" +
            "<color=#EB7A2E>■</color> <b>🐗 Boars:</b> " + aliveBoar + " (Active)\n" +
            "<color=#FF3326>■</color> <b>⚠️ Night Threat:</b> " + monsterStatus + "\n" +
            "<color=#FFB826>■</color> <b>🔥 Torches:</b> " + placedTorches + "\n" +
            "<color=#FF6BD9>■</color> <b>🎈 Hot-Air Balloon</b>\n" +
            "<color=#FFE038>■</color> <b>🏠 Hermit / 🏰 Village</b>\n" +
            "<color=#73E0FF>■</color> <b>⛵ Shipwreck</b>\n" +
            "<color=#40FFB8>■</color> <b>🚢 Rescue Ship</b>\n" +
            "<color=#8CFF8C>■</color> <b>⚡ Zipline / 🏔️ Summit</b>\n" +
            "<color=#FF941A>■</color> <b>🔥 Campfires</b>\n" +
            $"<color=#FFE694>■</color> <b>📜 Diaries</b>  <color=#FFE038>■</color> <b>💰 Chests:</b> {unopenedChests}\n\n" +
            $"<color=#AABBCC>X: {player.transform.position.x:F0}  Z: {player.transform.position.z:F0}  Y: {player.transform.position.y:F1}m</color>",
            "<color=#FFD700><b>ЛЕГЕНДА РАДАРА:</b></color>\n" +
            "<color=#26F2FF>■</color> <b>ВЫ</b> и <b>📍 Метка (ПКМ)</b>\n" +
            "<color=#F2CC4D>■</color> <b>🦌 Олени:</b> " + aliveDeer + " (Живые)\n" +
            "<color=#EB7A2E>■</color> <b>🐗 Кабаны:</b> " + aliveBoar + " (Живые)\n" +
            "<color=#FF3326>■</color> <b>⚠️ Угроза ночью:</b> " + monsterStatus + "\n" +
            "<color=#FFB826>■</color> <b>🔥 Факелы:</b> " + placedTorches + "\n" +
            "<color=#FF6BD9>■</color> <b>🎈 Воздушный шар</b>\n" +
            "<color=#FFE038>■</color> <b>🏠 Старейшина / 🏰 Деревня</b>\n" +
            "<color=#73E0FF>■</color> <b>⛵ Обломки корабля</b>\n" +
            "<color=#40FFB8>■</color> <b>🚢 Спасательный корабль</b>\n" +
            "<color=#8CFF8C>■</color> <b>⚡ Зиплайн / 🏔️ Вершина</b>\n" +
            "<color=#FF941A>■</color> <b>🔥 Костры</b>\n" +
            $"<color=#FFE694>■</color> <b>📜 Дневники</b>  <color=#FFE038>■</color> <b>💰 Сундуки:</b> {unopenedChests}\n\n" +
            $"<color=#AABBCC>X: {player.transform.position.x:F0}  Z: {player.transform.position.z:F0}  Y: {player.transform.position.y:F1}м</color>");

        GUI.Label(new Rect(rx, ry, rw, rh), legendText, legendStyle);
    }
}
