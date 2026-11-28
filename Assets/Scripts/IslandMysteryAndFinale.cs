using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sirli Orol Tarixi (5 ta Kundalik Xati) va Katta Final — Qutqaruv Kemasi Kelishi!
/// - Orolning 5 ta muhim joyida qadimiy sirli kundalik xatlari joylashtiriladi (Xaritada [M] "📜" ko'rinadi).
/// - Har bir xatni [E] bilan o'qiganda orol qarg'ishining siri ochiladi va +10 Qurol Kuchi + 1 Malham beriladi.
/// - Barcha 3 ta Tog' Devi mag'lub etilib, Tog' cho'qqisidagi Mayoq yoqilganda:
///   Uzoqdan HAQIQIY QUTQARUV KEMASI signal chalib sohilga suzib keladi -> [E] bilan chiqib oroldan qutulasiz!
/// </summary>
public class IslandMysteryAndFinale : MonoBehaviour
{
    public static IslandMysteryAndFinale Instance { get; private set; }
    public static bool IsReadingNote => Instance != null && Instance.activeNote != null;

    public static readonly List<MysteryDiaryNote> AllNotes = new List<MysteryDiaryNote>();
    public int notesReadCount = 0;

    public bool rescueShipArrived = false;
    public GameObject rescueShipObj;

    private bool initialized = false;
    private bool victoryTriggered = false;
    private MysteryDiaryNote activeNote;
    private FirstPersonPlayerController player;
    private AudioSource finaleAudio;
    private AudioClip paperClip;
    private AudioClip hornClip;

    private Vector3 rescueStartPos;
    private Vector3 rescueDockPos;
    private float rescueSailProgress = 0f;

    private Texture2D parchmentTex;
    private Texture2D parchmentRightTex;
    private Texture2D darkBgTex;
    private Texture2D btnTex;
    private Texture2D btnHoverTex;
    private Texture2D borderOuterTex;
    private Texture2D borderGoldTex;
    private Texture2D borderHairlineTex;
    private Texture2D headerBgTex;
    private Texture2D badgeBgTex;
    private Texture2D spineShadowTex;
    private Texture2D photoFrameTex;
    private Texture2D tipBoxBgTex;
    private Texture2D[] diaryImages = new Texture2D[5];
    private GUIStyle titleStyle;
    private GUIStyle eyebrowStyle;
    private GUIStyle bodyStyle;
    private GUIStyle captionStyle;
    private GUIStyle tipStyle;
    private GUIStyle btnStyle;
    private GUIStyle badgeStyle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;
        GameObject obj = new GameObject("IslandMysteryAndFinale");
        obj.AddComponent<IslandMysteryAndFinale>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        finaleAudio = gameObject.AddComponent<AudioSource>();
        finaleAudio.spatialBlend = 0f;
        finaleAudio.volume = 0.9f;
        paperClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_PaperRustle.ogg")
                 ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/HitSound.wav");
        hornClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_ShipFoghorn.ogg")
                ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/ThunderRumble.wav");
    }

    void Update()
    {
        if (IslandDemoMenuManager.IsMenuOpen) return;

        if (player == null)
        {
            player = FirstPersonPlayerController.Instance;
            if (player == null) player = FindAnyObjectByType<FirstPersonPlayerController>();
            return;
        }

        if (!initialized && Terrain.activeTerrain != null)
        {
            initialized = true;
            SpawnFiveMysteryNotes(Terrain.activeTerrain);
        }

        // Xat o'qilayotganda [E] yoki [ESC] bilan yopish:
        if (activeNote != null)
        {
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.E))
            {
                if (Input.GetKeyDown(KeyCode.E)) IslandInteractionFocus.ConsumeThisFrame();
                CloseNote();
            }
            return;
        }

        if (player.isOnShipDeck || player.isIntroCutsceneActive) return;

        // 1. Yaqindagi Sirli Kundalikni tekshirish:
        for (int i = 0; i < AllNotes.Count; i++)
        {
            MysteryDiaryNote note = AllNotes[i];
            if (note == null) continue;
            float noteDist = Vector3.Distance(player.transform.position, note.transform.position);
            if (noteDist <= 3.0f)
            {
                MysteryDiaryNote capturedNote = note;
                string tag = capturedNote.hasBeenRead
                    ? Loc.T("(O'qilgan)", "(Read)", "(Прочитано)")
                    : Loc.T("(YANGI!)", "(NEW!)", "(НОВОЕ!)");
                string locTitle = Loc.TranslateDiaryTitle(capturedNote.noteId);
                IslandInteractionFocus.RegisterCandidate(
                    "mystery_note_" + capturedNote.GetEntityId(),
                    Loc.T(
                        $"📜 [E] Sirli Kundalik #{capturedNote.noteId}: {locTitle} {tag}",
                        $"📜 [E] Mystery Diary #{capturedNote.noteId}: {locTitle} {tag}",
                        $"📜 [E] Тайный дневник #{capturedNote.noteId}: {locTitle} {tag}"
                    ),
                    capturedNote.transform.position + Vector3.up * 0.25f,
                    3.0f,
                    0.45f,
                    false,
                    noteDist,
                    0.8f,
                    () => OpenNote(capturedNote));
            }
        }

        // 2. KATTA FINAL SHARTINI TEKSHIRISH (Cho'qqidagi Qutqaruv Mayoqi yoqilgan!):
        if (MountainZiplineSystem.Instance != null && MountainZiplineSystem.Instance.enableRescueBeacon &&
            !rescueShipArrived && IslandQuestSystem.Instance != null)
        {
            var qs = IslandQuestSystem.Instance.quests;
            bool beaconLit = (qs != null && qs.Count >= 4 && qs[3].isCompleted);
            if (beaconLit)
            {
                SummonRescueShip();
            }
        }

        // 3. Qutqaruv Kemasi sohilga suzib kelishi va qochish:
        if (rescueShipArrived && rescueShipObj != null && !victoryTriggered)
        {
            if (rescueSailProgress < 1.0f)
            {
                rescueSailProgress = Mathf.MoveTowards(rescueSailProgress, 1.0f, Time.deltaTime * 0.045f);
                float smooth = Mathf.SmoothStep(0f, 1f, rescueSailProgress);
                rescueShipObj.transform.position = Vector3.Lerp(rescueStartPos, rescueDockPos, smooth);
                rescueShipObj.transform.position += Vector3.up * (Mathf.Sin(Time.time * 1.4f) * 0.45f);
            }
            else
            {
                rescueShipObj.transform.position = rescueDockPos + Vector3.up * (Mathf.Sin(Time.time * 1.4f) * 0.35f);
            }

            float distShip = Vector3.Distance(player.transform.position, rescueShipObj.transform.position);
            if (distShip <= 24.0f)
            {
                IslandInteractionFocus.RegisterCandidate(
                    "rescue_ship",
                    Loc.T(
                        "🚢 [E] QUTQARUV KEMASIGA CHIQIB OROLDAN QOCHISH! (FINAL)",
                        "🚢 [E] BOARD THE RESCUE SHIP & ESCAPE THE ISLAND! (FINALE)",
                        "🚢 [E] СЕСТЬ НА СПАСАТЕЛЬНЫЙ КОРАБЛЬ И СБЕЖАТЬ! (ФИНАЛ)"
                    ),
                    rescueShipObj.transform.position + Vector3.up * 2.5f,
                    24.0f,
                    0.3f,
                    false,
                    distShip,
                    2.0f,
                    () =>
                    {
                        victoryTriggered = true;
                        if (IslandDemoMenuManager.Instance != null)
                        {
                            IslandDemoMenuManager.Instance.SetMenuState(IslandDemoMenuManager.MenuState.DemoComplete);
                        }
                        player.ShowNotification(Loc.T(
                            "<color=#FFD700>🏆 TABRIKLAYMIZ! Siz la'natlangan oroldan muvaffaqiyatli qutuldingiz!</color>",
                            "<color=#FFD700>🏆 CONGRATULATIONS! You successfully escaped the cursed island!</color>",
                            "<color=#FFD700>🏆 ПОЗДРАВЛЯЕМ! Вы успешно выбрались с проклятого острова!</color>"
                        ), 8.0f);
                    });
            }
        }
    }

    private void SpawnFiveMysteryNotes(Terrain terrain)
    {
        AllNotes.Clear();
        Vector3 campPos = (IslandHermitCamp.Instance != null) ? IslandHermitCamp.Instance.transform.position : new Vector3(745f, 5f, 985f);
        Vector3 summitPos = (MountainZiplineSystem.Instance != null) ? MountainZiplineSystem.Instance.summitStationPos : new Vector3(450f, 45f, 450f);
        Vector3 baseZip = (MountainZiplineSystem.Instance != null) ? MountainZiplineSystem.Instance.baseStationPos : new Vector3(710f, 10f, 850f);
        Vector3 tPos = terrain.transform.position;

        Vector3[] positions = new Vector3[]
        {
            new Vector3(782f, 0f, 1068f),                    // 1. Sohil / Siniq kema yonida
            campPos + new Vector3(-10f, 0f, 9f),             // 2. Oqsoqol uyi atrofida
            new Vector3(715f, 0f, 972f),                     // 3. Tashlandiq qishloq xarobasida
            baseZip + new Vector3(8f, 0f, -6f),              // 4. Zipline stansiyasi yonida
            summitPos + new Vector3(-5f, 0f, 5f)             // 5. Eng katta tog' cho'qqisida
        };

        string[] titles = new string[]
        {
            "Kapitanning Oxirgi Xati (1894)",
            "Qosim Oqsoqolning Sirli Yozuvi",
            "Tashlandiq Qishloq Fojiasi",
            "Havo Tadqiqotchisining Xaritasi",
            "Qutqaruv Kemasi Sirlari"
        };

        string[] contents = new string[]
        {
            "\"Kemamiz qora bulutli bo'ronda qoyalarga urildi. Bu orol oddiy emas — har tun qorong'ulik tushishi bilan o'rmondan dahshatli maxluqlar chiqadi. Olov yoqib turing! Olov o'chsa, ular darhol yaqinlashadi...\"",
            "\"15 yil davomida bu orolning sirini o'rgandim. Tungi zombilarni uzoqdan ko'rish uchun Oqsoqol do'konidan ([B]) qo'riqlash mash'alalari, nayzalar va tikanli tuzoqlar olib orol chetlariga o'rnating!\"",
            "\"Qishlog'imiz Qonli Tun (har 3-tun) kechasida vayron bo'ldi. Osmon qip-qizil tusga kirganda maxluqlar yanada quturadi. Faqat gulxanni katta qilib o'tin tashlaganlar va tuzoq qo'yganlar omon qoldi!\"",
            "\"Orol juda katta, piyoda aylanish xavfli. O'rmon etagidagi Zipline trosi bilan tog' cho'qqisiga chiqing va Oqsoqolda tilla tanga evaziga parashyut tezligini kuchaytirib havodan tez harakatlaning!\"",
            "\"OROLDAN QOCHISH SIRI: Tog' cho'qqisidagi qadimiy Qutqaruv Mayoqi hozircha so'ngan va qulflangan. Orolni o'rganing, mustahkam baza quring — mayoq keyingi bobda ishga tushadi!\""
        };

        string[] captions = new string[]
        {
            "1894-yil  •  Halokat sohili arxivi",
            "Qosim Oqsoqol qarorgohi chizmasi",
            "Qonli Tun xronikasi  •  Qishloq xarobasi",
            "Tog' Zipline trosi va Parashyut xaritasi",
            "G'arbiy ko'rfaz  •  Qutqaruv signali"
        };

        string[] hints = new string[]
        {
            "Maslahat: Kech tushgach gulxanga o'tin tashlang — olov maxluqlarni uzoqda ushlab turadi.",
            "Maslahat: Oqsoqol do'konidan ([B]) mash'ala va tuzoqlar olib lagerni himoya qiling.",
            "Maslahat: Har 3-tun Qonli Tun bo'ladi — gulxanni kattalashtirib tayyor turing.",
            "Maslahat: Tilla tangalar yig'ib Oqsoqol do'konida ([B] → Tilla Savdo) parashyutni Lv.4 gacha tezlashtiring!",
            "Maslahat: Qutqaruv mayoqi hozircha o'chirilgan (keyingi yangilanishda ochiladi). Orolni bemalol kashf eting!"
        };

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) urpLit = Shader.Find("Standard");
        Material paperMat = new Material(urpLit);
        paperMat.color = new Color(0.96f, 0.90f, 0.72f);
        paperMat.EnableKeyword("_EMISSION");
        paperMat.SetColor("_EmissionColor", new Color(0.95f, 0.78f, 0.35f) * 0.75f);

        Material postMat = new Material(urpLit);
        postMat.color = new Color(0.38f, 0.24f, 0.12f);

        for (int i = 0; i < 5; i++)
        {
            Vector3 p = positions[i];
            p.y = terrain.SampleHeight(p) + tPos.y + 0.05f;

            GameObject root = new GameObject($"Sirli_Kundalik_{i + 1}");
            root.transform.position = p;

            // Kichik yog'och qoziq ustida yaltirab turuvchi qadimiy maktub:
            GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            post.transform.SetParent(root.transform, false);
            post.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            post.transform.localScale = new Vector3(0.10f, 0.45f, 0.10f);
            post.GetComponent<Renderer>().material = postMat;
            Destroy(post.GetComponent<Collider>());

            GameObject scroll = GameObject.CreatePrimitive(PrimitiveType.Cube);
            scroll.transform.SetParent(root.transform, false);
            scroll.transform.localPosition = new Vector3(0f, 0.95f, 0f);
            scroll.transform.localRotation = Quaternion.Euler(22f, i * 45f, 0f);
            scroll.transform.localScale = new Vector3(0.42f, 0.03f, 0.56f);
            scroll.GetComponent<Renderer>().material = paperMat;
            Destroy(scroll.GetComponent<Collider>());

            MysteryDiaryNote note = root.AddComponent<MysteryDiaryNote>();
            note.noteId = i + 1;
            note.noteTitle = titles[i];
            note.noteBody = contents[i];
            note.noteCaption = captions[i];
            note.noteHint = hints[i];
            AllNotes.Add(note);
        }
    }

    private void OpenNote(MysteryDiaryNote note)
    {
        activeNote = note;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (!note.hasBeenRead)
        {
            note.hasBeenRead = true;
            notesReadCount++;
            if (player != null)
            {
                player.axeBonusDamage += 10;
                player.healingHerbs += 1;
                player.ShowNotification(Loc.T(
                    $"<color=#FFD700>📜 Sirli Kundalik topildi ({notesReadCount}/5)! +10 Qurol Kuchi, +1 Malham!</color>",
                    $"<color=#FFD700>📜 Mystery Diary found ({notesReadCount}/5)! +10 Weapon Damage, +1 Healing Herb!</color>",
                    $"<color=#FFD700>📜 Найден тайный дневник ({notesReadCount}/5)! +10 к силе оружия, +1 трава!</color>"
                ), 4.5f);
            }
        }
        if (finaleAudio != null && paperClip != null)
        {
            finaleAudio.pitch = Random.Range(0.95f, 1.05f);
            finaleAudio.PlayOneShot(paperClip, 0.85f * IslandDemoMenuManager.SfxVolume);
        }
    }

    private void CloseNote()
    {
        activeNote = null;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    public void ResetFinaleState()
    {
        rescueShipArrived = false;
        victoryTriggered = false;
        notesReadCount = 0;
        activeNote = null;
        rescueSailProgress = 0f;
        if (rescueShipObj != null)
        {
            Destroy(rescueShipObj);
            rescueShipObj = null;
        }
        for (int i = 0; i < AllNotes.Count; i++)
        {
            if (AllNotes[i] != null) AllNotes[i].hasBeenRead = false;
        }
    }

    private void ComputeOppositeCoastRescuePositions(out Vector3 dockPos, out Vector3 startPos)
    {
        Terrain terrain = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        Vector3 wreckPos = (ShipwreckIntroManager.Instance != null && ShipwreckIntroManager.Instance.shipObject != null)
            ? ShipwreckIntroManager.Instance.shipObject.transform.position
            : new Vector3(830f, 1.35f, 1170f);

        // Siniq kema Shimoli-Sharqda (830, 1170) joylashgan; Qutqaruv Kemasi qarama-qarshi G'arbiy/Janubi-G'arbiy ochiq ko'rfazga keladi!
        Vector3 seaDir = new Vector3(-0.88f, 0f, -0.47f).normalized;

        if (terrain != null && terrain.terrainData != null)
        {
            Vector3 tPos = terrain.transform.position;
            Vector3 tSize = terrain.terrainData.size;
            Vector3 probe = new Vector3(tPos.x + tSize.x * 0.5f, 0f, tPos.z + tSize.z * 0.5f);
            Vector3 shorePoint = probe;

            for (int step = 0; step < 140; step++)
            {
                Vector3 next = probe + seaDir * 12f;
                float h = terrain.SampleHeight(next) + tPos.y;
                float distWreck = Vector2.Distance(new Vector2(next.x, next.z), new Vector2(wreckPos.x, wreckPos.z));
                probe = next;
                if (h < -0.6f && distWreck >= 420f)
                {
                    shorePoint = next;
                    break;
                }
            }

            dockPos = shorePoint + seaDir * 24f;
            dockPos.y = 1.6f;
            startPos = dockPos + seaDir * 290f;
            startPos.y = 1.6f;
            return;
        }

        dockPos = new Vector3(-920f, 1.6f, -180f);
        startPos = new Vector3(-1210f, 1.6f, -335f);
    }

    public void SummonRescueShip()
    {
        if (MountainZiplineSystem.Instance == null || !MountainZiplineSystem.Instance.enableRescueBeacon) return;
        if (rescueShipArrived) return;
        rescueShipArrived = true;

        if (finaleAudio != null && hornClip != null)
        {
            finaleAudio.pitch = 1.0f;
            finaleAudio.PlayOneShot(hornClip, 1.0f * IslandDemoMenuManager.SfxVolume);
        }

        // Qutqaruv kemasini siniq kemadan mutlaqo uzoq, orolning boshqa (G'arbiy) sohiliga suzib keluvchi qilib yaratish:
        ComputeOppositeCoastRescuePositions(out rescueDockPos, out rescueStartPos);

        GameObject shipSrc = (ShipwreckIntroManager.Instance != null) ? ShipwreckIntroManager.Instance.shipObject : null;
        if (shipSrc != null)
        {
            rescueShipObj = Instantiate(shipSrc, rescueStartPos, Quaternion.LookRotation(rescueDockPos - rescueStartPos));
            rescueShipObj.name = "Qutqaruv_Kemasi_Finale";
            // Eski cho'kish/fizika skriptlari va takroriy interaktiv sandiqlarni o'chiramiz:
            ShipFloatingPhysics fp = rescueShipObj.GetComponent<ShipFloatingPhysics>();
            if (fp != null) Destroy(fp);
            foreach (var chest in rescueShipObj.GetComponentsInChildren<ShipwreckChestInteractable>(true))
            {
                Destroy(chest);
            }
            foreach (var col in rescueShipObj.GetComponentsInChildren<Collider>(true))
            {
                if (col.isTrigger) Destroy(col);
            }
        }
        else
        {
            rescueShipObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rescueShipObj.name = "Qutqaruv_Kemasi_Finale";
            rescueShipObj.transform.position = rescueStartPos;
            rescueShipObj.transform.localScale = new Vector3(10f, 6f, 24f);
        }

        // Yorqin oltin qutqaruv projektor chirog'i (butun oroldan ko'rinadi!):
        GameObject beacon = new GameObject("Rescue_Ship_Beacon");
        beacon.transform.SetParent(rescueShipObj.transform, false);
        beacon.transform.localPosition = new Vector3(0f, 14f, 0f);
        Light rl = beacon.AddComponent<Light>();
        rl.type = LightType.Point;
        rl.color = new Color(1.0f, 0.88f, 0.40f);
        rl.range = 90f;
        rl.intensity = 10f;
        rl.shadows = LightShadows.None;

        if (player != null)
        {
            player.ShowNotification(Loc.T(
                "<color=#FFD700>🚢 <b>QUTQARUV KEMASI G'ARBIY SOHILGA YETIB KELMOQDA!</b> Xaritada [M] ko'ring va sohilga tushib [E] bilan oroldan qoching!</color>",
                "<color=#FFD700>🚢 <b>RESCUE SHIP ARRIVING AT THE WEST SHORE!</b> Check [M] map and press [E] at the shore to escape!</color>",
                "<color=#FFD700>🚢 <b>СПАСАТЕЛЬНЫЙ КОРАБЛЬ ПРИБЫВАЕТ К ЗАПАДНОМУ БЕРЕГУ!</b> Откройте карту [M] и сбегите на берегу [E]!</color>"
            ), 9.0f);
        }
    }

    private static Texture2D MakeTex(Color c) => IslandUiShared.MakeTex(c);

    private void EnsureStyles()
    {
        if (titleStyle != null && spineShadowTex != null && diaryImages[0] != null) return;
        darkBgTex = MakeTex(new Color(0.02f, 0.025f, 0.04f, 0.85f));
        borderOuterTex = MakeTex(new Color(0.18f, 0.10f, 0.05f, 1.0f));
        borderGoldTex = MakeTex(new Color(0.82f, 0.63f, 0.26f, 0.96f));
        borderHairlineTex = MakeTex(new Color(0.55f, 0.39f, 0.16f, 0.72f));
        parchmentTex = MakeTex(new Color(0.93f, 0.87f, 0.73f, 0.99f));
        parchmentRightTex = MakeTex(new Color(0.91f, 0.85f, 0.70f, 0.99f));
        headerBgTex = MakeTex(new Color(0.84f, 0.76f, 0.58f, 0.96f));
        badgeBgTex = MakeTex(new Color(0.48f, 0.14f, 0.11f, 0.96f));
        spineShadowTex = MakeTex(new Color(0.16f, 0.09f, 0.04f, 0.28f));
        photoFrameTex = MakeTex(new Color(0.28f, 0.17f, 0.08f, 1.0f));
        tipBoxBgTex = MakeTex(new Color(0.85f, 0.77f, 0.58f, 0.90f));
        btnTex = MakeTex(new Color(0.68f, 0.36f, 0.11f, 0.98f));
        btnHoverTex = MakeTex(new Color(0.84f, 0.48f, 0.16f, 1.0f));

        for (int i = 0; i < 5; i++)
        {
            if (diaryImages[i] == null)
            {
                diaryImages[i] = Resources.Load<Texture2D>($"DiaryImages/diary_{i + 1}");
            }
        }

        eyebrowStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        eyebrowStyle.normal.textColor = new Color(0.48f, 0.31f, 0.14f);

        titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 20,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.UpperLeft,
            wordWrap = true
        };
        titleStyle.normal.textColor = new Color(0.34f, 0.12f, 0.07f);

        bodyStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 15,
            wordWrap = true,
            alignment = TextAnchor.UpperLeft
        };
        bodyStyle.normal.textColor = new Color(0.16f, 0.10f, 0.05f);

        captionStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            fontStyle = FontStyle.Italic,
            alignment = TextAnchor.MiddleCenter,
            wordWrap = true
        };
        captionStyle.normal.textColor = new Color(0.32f, 0.21f, 0.10f);

        tipStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            wordWrap = true,
            alignment = TextAnchor.UpperLeft
        };
        tipStyle.normal.textColor = new Color(0.30f, 0.18f, 0.07f);

        badgeStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        badgeStyle.normal.textColor = new Color(0.99f, 0.90f, 0.62f);

        btnStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold
        };
        btnStyle.normal.background = btnTex;
        btnStyle.hover.background = btnHoverTex;
        btnStyle.active.background = btnHoverTex;
        btnStyle.normal.textColor = Color.white;
        btnStyle.hover.textColor = Color.white;
    }

    private void DrawFrameCorners(Rect r, float len, float thick, Texture2D tex)
    {
        // Top-Left
        GUI.DrawTexture(new Rect(r.x, r.y, len, thick), tex);
        GUI.DrawTexture(new Rect(r.x, r.y, thick, len), tex);
        // Top-Right
        GUI.DrawTexture(new Rect(r.xMax - len, r.y, len, thick), tex);
        GUI.DrawTexture(new Rect(r.xMax - thick, r.y, thick, len), tex);
        // Bottom-Left
        GUI.DrawTexture(new Rect(r.x, r.yMax - thick, len, thick), tex);
        GUI.DrawTexture(new Rect(r.x, r.yMax - len, thick, len), tex);
        // Bottom-Right
        GUI.DrawTexture(new Rect(r.xMax - len, r.yMax - thick, len, thick), tex);
        GUI.DrawTexture(new Rect(r.xMax - thick, r.yMax - len, thick, len), tex);
    }

    private void DrawOutlineBox(Rect r, float thick, Texture2D tex)
    {
        GUI.DrawTexture(new Rect(r.x, r.y, r.width, thick), tex);
        GUI.DrawTexture(new Rect(r.x, r.yMax - thick, r.width, thick), tex);
        GUI.DrawTexture(new Rect(r.x, r.y, thick, r.height), tex);
        GUI.DrawTexture(new Rect(r.xMax - thick, r.y, thick, r.height), tex);
    }

    void OnGUI()
    {
        if (activeNote == null) return;
        EnsureStyles();
        GUI.depth = -75;

        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), darkBgTex);

        // Ikki sahifali ochilgan qadimiy Kundalik kitobi (Open 2-Page Vintage Explorer's Journal):
        float w = Mathf.Min(Screen.width - 40f, 840f);
        float h = Mathf.Min(Screen.height - 40f, 460f);
        Rect book = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);

        // Yumshoq tashqi soya:
        GUI.DrawTexture(new Rect(book.x + 10f, book.y + 10f, w, h), darkBgTex);

        // Charm muqova + Oltin hoshiyalar:
        GUI.DrawTexture(book, borderOuterTex);
        DrawOutlineBox(book, 2f, borderGoldTex);

        Rect pages = new Rect(book.x + 10f, book.y + 10f, w - 20f, h - 20f);
        float halfW = pages.width * 0.5f;
        Rect leftPage = new Rect(pages.x, pages.y, halfW, pages.height);
        Rect rightPage = new Rect(pages.x + halfW, pages.y, halfW, pages.height);

        GUI.DrawTexture(leftPage, parchmentTex);
        GUI.DrawTexture(rightPage, parchmentRightTex);
        DrawOutlineBox(pages, 2f, borderGoldTex);
        DrawFrameCorners(pages, 24f, 4f, borderGoldTex);

        // Markaziy kitob bukilmasi (Book Spine Shadow):
        float cx = pages.x + halfW;
        GUI.DrawTexture(new Rect(cx - 18f, pages.y, 36f, pages.height), spineShadowTex);
        GUI.DrawTexture(new Rect(cx - 7f, pages.y, 14f, pages.height), spineShadowTex);
        GUI.DrawTexture(new Rect(cx - 1f, pages.y, 2f, pages.height), photoFrameTex);

        // === CHAP SAHIFA: ILUSTRATSIYA RASMI VA IZOH ===
        GetLocalizedDiary(activeNote.noteId, out string locTitle, out string locBody, out string locCaption, out string locHint);

        float imgPad = 24f;
        float imgW = leftPage.width - imgPad * 2f;
        float imgH = leftPage.height - 96f;
        Rect frameOuter = new Rect(leftPage.x + imgPad - 6f, leftPage.y + 24f, imgW + 12f, imgH + 12f);
        GUI.DrawTexture(frameOuter, photoFrameTex);
        DrawOutlineBox(frameOuter, 2f, borderGoldTex);

        Rect imgRect = new Rect(frameOuter.x + 6f, frameOuter.y + 6f, imgW, imgH);
        int imgIdx = Mathf.Clamp(activeNote.noteId - 1, 0, diaryImages.Length - 1);
        Texture2D artTex = diaryImages[imgIdx];
        if (artTex != null)
        {
            GUI.DrawTexture(imgRect, artTex, ScaleMode.ScaleAndCrop, false);
        }
        else
        {
            GUI.DrawTexture(imgRect, headerBgTex);
        }
        DrawOutlineBox(imgRect, 1f, borderHairlineTex);
        DrawFrameCorners(imgRect, 16f, 3f, borderGoldTex);

        // Rasm ostidagi gravirovka izohi:
        Rect capRect = new Rect(leftPage.x + 20f, frameOuter.yMax + 10f, leftPage.width - 40f, 44f);
        GUI.DrawTexture(new Rect(capRect.x + 30f, capRect.y - 2f, capRect.width - 60f, 1f), borderHairlineTex);
        GUI.Label(capRect, !string.IsNullOrEmpty(locCaption) ? locCaption : Loc.T("Sirli Orol xronikasi", "Mystery Island Chronicle", "Хроника таинственного острова"), captionStyle);

        // === O'NG SAHIFA: MATN, MASLAHAT VA YOPISH ===
        float rx = rightPage.x + 26f;
        float rw = rightPage.width - 50f;
        float ry = rightPage.y + 20f;

        GUI.Label(new Rect(rx, ry, rw - 72f, 20f),
            Loc.T("SIRLI OROL KUNDALIGI", "MYSTERY ISLAND JOURNAL", "ДНЕВНИК ТАИНСТВЕННОГО ОСТРОВА"), eyebrowStyle);

        Rect badgeRect = new Rect(rightPage.xMax - 84f, ry - 2f, 60f, 26f);
        GUI.DrawTexture(badgeRect, badgeBgTex);
        DrawOutlineBox(badgeRect, 1f, borderGoldTex);
        GUI.Label(badgeRect, $"{notesReadCount} / 5", badgeStyle);

        GUI.Label(new Rect(rx, ry + 22f, rw, 56f),
            Loc.T($"KUNDALIK #{activeNote.noteId}: {locTitle}", $"DIARY #{activeNote.noteId}: {locTitle}", $"ДНЕВНИК #{activeNote.noteId}: {locTitle}"),
            titleStyle);
        GUI.DrawTexture(new Rect(rx, ry + 82f, rw, 2f), borderGoldTex);

        // Kundalik hikoyasi:
        GUI.Label(new Rect(rx, ry + 94f, rw, rightPage.height - 236f), locBody, bodyStyle);

        // Pastki maslahat qutisi:
        if (!string.IsNullOrEmpty(locHint))
        {
            Rect tipRect = new Rect(rx, rightPage.yMax - 122f, rw, 54f);
            GUI.DrawTexture(tipRect, tipBoxBgTex);
            DrawOutlineBox(tipRect, 1f, borderHairlineTex);
            GUI.Label(new Rect(tipRect.x + 10f, tipRect.y + 6f, tipRect.width - 20f, tipRect.height - 12f),
                locHint, tipStyle);
        }

        // Oltin hoshiyali Yopish tugmasi:
        Rect btnRect = new Rect(rightPage.x + (rightPage.width - 200f) * 0.5f, rightPage.yMax - 54f, 200f, 38f);
        DrawOutlineBox(new Rect(btnRect.x - 2f, btnRect.y - 2f, btnRect.width + 4f, btnRect.height + 4f), 2f, borderGoldTex);
        if (GUI.Button(btnRect, Loc.T("YOPISH [E / ESC]", "CLOSE [E / ESC]", "ЗАКРЫТЬ [E / ESC]"), btnStyle))
        {
            CloseNote();
        }
    }

    private static void GetLocalizedDiary(int noteId, out string title, out string body, out string caption, out string hint)
    {
        switch (noteId)
        {
            case 1:
                title = Loc.TranslateDiaryTitle(1);
                body = Loc.T(
                    "\"Kemamiz qora bulutli bo'ronda qoyalarga urildi. Bu orol oddiy emas — har tun qorong'ulik tushishi bilan o'rmondan dahshatli maxluqlar chiqadi. Olov yoqib turing! Olov o'chsa, ular darhol yaqinlashadi...\"",
                    "\"Our ship crashed onto the reefs in a black storm. This is no ordinary island — every night as darkness falls, terrifying monsters emerge from the woods. Keep the fire burning! When flames die, they close in...\"",
                    "\"Наш корабль разбился о скалы в чёрную бурю. Этот остров проклят — с наступлением темноты из леса выходят ужасные чудовища. Поддерживайте огонь! Стоит костру погаснуть, они сразу приблизятся...\"");
                caption = Loc.T("1894-yil  •  Halokat sohili arxivi", "Year 1894  •  Shipwreck Coast Archive", "1894 год  •  Архив берега крушения");
                hint = Loc.T(
                    "Maslahat: Kech tushgach gulxanga o'tin tashlang — olov maxluqlarni uzoqda ushlab turadi.",
                    "Tip: Feed firewood into your campfire at dusk — bright flames keep monsters away.",
                    "Совет: Подбрасывайте дрова в костёр ночью — яркое пламя отпугивает монстров.");
                break;
            case 2:
                title = Loc.TranslateDiaryTitle(2);
                body = Loc.T(
                    "\"15 yil davomida bu orolning sirini o'rgandim. Tungi zombilarni uzoqdan ko'rish uchun Oqsoqol do'konidan ([B]) qo'riqlash mash'alalari, nayzalar va tikanli tuzoqlar olib orol chetlariga o'rnating!\"",
                    "\"For 15 years I studied this island's curse. Visit the Hermit's Shop ([B]) for perimeter standing torches, spears, and spike traps to spot and stop night zombies!\"",
                    "\"15 лет я изучал тайны этого острова. Купите в лавке Старейшины ([B]) сторожевые факелы, копья и шипастые ловушки для защиты периметра!\"");
                caption = Loc.T("Qosim Oqsoqol qarorgohi chizmasi", "Elder Kasim's Outpost Sketch", "Чертёж лагеря старейшины Касима");
                hint = Loc.T(
                    "Maslahat: Oqsoqol do'konidan ([B]) mash'ala va tuzoqlar olib lagerni himoya qiling.",
                    "Tip: Buy standing torches, wall torches, and traps from the Hermit ([B]) to fortify camp.",
                    "Совет: Покупайте факелы и ловушки у Старейшины ([B]) для защиты лагеря.");
                break;
            case 3:
                title = Loc.TranslateDiaryTitle(3);
                body = Loc.T(
                    "\"Qishlog'imiz Qonli Tun (har 3-tun) kechasida vayron bo'ldi. Osmon qip-qizil tusga kirganda maxluqlar yanada quturadi. Faqat gulxanni katta qilib o'tin tashlaganlar va tuzoq qo'yganlar omon qoldi!\"",
                    "\"Our village fell on a Blood Moon (every 3rd night). When the sky turns crimson, monsters grow ferocious. Only those who stoked roaring campfires and set traps survived!\"",
                    "\"Наша деревня пала в Кровавую луну (каждую 3-ю ночь). Когда небо багровеет, твари свирепеют. Выжили лишь те, кто разжёг большой костёр и расставил ловушки!\"");
                caption = Loc.T("Qonli Tun xronikasi  •  Qishloq xarobasi", "Blood Moon Chronicle  •  Village Ruins", "Хроника Кровавой луны  •  Руины деревни");
                hint = Loc.T(
                    "Maslahat: Har 3-tun Qonli Tun bo'ladi — gulxanni kattalashtirib tayyor turing.",
                    "Tip: Every 3rd night is a Blood Moon — stoke your campfire to Lv.3–4 before dusk.",
                    "Совет: Каждая 3-я ночь — Кровавая луна. Заранее усильте костёр и подготовьте копья.");
                break;
            case 4:
                title = Loc.TranslateDiaryTitle(4);
                body = Loc.T(
                    "\"Orol juda katta, piyoda aylanish xavfli. O'rmon etagidagi Zipline trosi bilan tog' cho'qqisiga chiqing va Oqsoqolda tilla tanga evaziga Havo Shari va parashyut tezligini kuchaytiring!\"",
                    "\"This island is vast and dangerous on foot. Ride the forest Zipline up the peak, and trade gold with the Hermit to upgrade your Hot-Air Balloon speed up to Lv.4!\"",
                    "\"Остров огромен и опасен для пеших прогулок. Поднимитесь на гору по зиплайну и улучшите у Старейшины скорость воздушного шара до Lv.4 за золото!\"");
                caption = Loc.T("Tog' Zipline trosi va Parashyut xaritasi", "Mountain Zipline & Sky Chart", "Карта зиплайна и воздушных полётов");
                hint = Loc.T(
                    "Maslahat: Tilla tangalar yig'ib Oqsoqol do'konida ([B] → Tilla Savdo) Havo Sharini kuchaytiring!",
                    "Tip: Collect gold coins and upgrade your Hot-Air Balloon in [B] → Gold Shop!",
                    "Совет: Собирайте золотые монеты и улучшайте воздушный шар в лавке ([B])!");
                break;
            default:
                title = Loc.TranslateDiaryTitle(5);
                body = Loc.T(
                    "\"OROLDAN QOCHISH SIRI: Tog' cho'qqisidagi qadimiy Qutqaruv Mayoqi hozircha so'ngan va qulflangan. Orolni o'rganing, mustahkam baza quring — mayoq keyingi bobda ishga tushadi!\"",
                    "\"SECRET OF ESCAPE: The ancient Rescue Beacon atop the mountain peak is currently dormant and sealed. Explore the island and build your stronghold — the beacon unlocks in a future chapter!\"",
                    "\"ТАЙНА СПАСЕНИЯ: Древний спасательный маяк на вершине горы сейчас погашен и запечатан. Исследуйте остров и стройте базу — маяк откроется в следующей главе!\"");
                caption = Loc.T("G'arbiy ko'rfaz  •  Qutqaruv signali", "Western Cove  •  Rescue Signal", "Западная бухта  •  Сигнал спасения");
                hint = Loc.T(
                    "Maslahat: Qutqaruv mayoqi hozircha o'chirilgan (keyingi yangilanishda ochiladi). Orolni bemalol kashf eting!",
                    "Tip: Rescue Beacon is currently disabled for the next update. Enjoy sandbox survival freely!",
                    "Совет: Спасательный маяк временно отключён до следующего обновления. Наслаждайтесь выживанием!");
                break;
        }
    }
}

public class MysteryDiaryNote : MonoBehaviour
{
    public int noteId;
    public string noteTitle;
    public string noteBody;
    public string noteCaption;
    public string noteHint;
    public bool hasBeenRead = false;
}
