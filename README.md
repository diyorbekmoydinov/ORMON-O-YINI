# 🏝️ Orolda Omon Qolish (Island Survival — Unity 6 URP)

**Orolda Omon Qolish** — Unity 6 (`6000.6.8f1`) va Universal Render Pipeline (`URP 17.6.0`) asosida yaratilgan birinchi shaxs (FPS) omon qolish va ochiq dunyo sarguzasht o‘yini.

> *Open-world first-person survival adventure built with C# & custom URP HLSL shaders in Unity 6.*

---

## ✨ Asosiy Tizimlar (Key Features)

- **⛵ Okean sayohati va kema halokati (`ShipwreckIntroManager`, `ShipFloatingPhysics`, `ShipSailsWindMotion`):**
  - Ochiq dengizda shturval orqali boshqariladigan kema sayohati, dinamik to‘lqin fizikasi, bo‘ron kinematikasi va halokatdan so‘ng sohilda uyg‘onish.
- **🌊 Maxsus URP okean shaderi (`RealisticWaterURP.shader`):**
  - Beer–Lambert suv chuqurligi absorbsiyasi, sayoz suv kaustikasi, osmon va atrof-muhit aks etishi (`GlossyEnvironmentReflection`), ikki qatlamli quyosh jilosi va yumshoq qirg‘oq o‘tishi.
- **🪓 Realistik daraxt kesish va omon qolish (`ChoppableTree`, `Campfire`, `IslandBaseBuildingSystem`, `IslandWeaponAndCraftSystem`):**
  - V-kesim (`V-notch`) o‘yish va qulash fizikasi, kesilgan g‘o‘lalar hosil bo‘lishi, gulxan yoqish, ovqat pishirish, uy qurish, hunarmandchilik, ochlik/chanqoqlik/tana harorati tizimlari.
- **🎈 Orolni o‘rganish va ekotizim (`IslandHotAirBalloon`, `MountainZiplineSystem`, `IslandWildAnimalsSystem`):**
  - Issiqlik fizikasiga ega Havo Shari va Parashyut, Tog‘ Zipline tizimi, yovvoyi kiyik/to‘ng‘iz podalari va dengiz hayoti (`OceanReefShark`, `SwimmingFish`), Oqsoqol va hamroh it AI (`HermitAutonomousAI`, `HermitCompanionDog`).
- **🌿 Protsedural realizm va optimizatsiya (`IslandRealismEnhancer`, `IslandGroundFoliageStreamer`, `IslandPerformanceOptimizer`):**
  - Balandlik va qiyalikka mos geologik relyef splatmapi, tog‘ qarag‘ay o‘rmonlari, dinamik osmon bulut gumbazi, nol-GC 3D maysa/paporotnik hovuzi va **TEZ / STANDART / ULTRA** grafika rejimlari.
- **🌐 3 tilli lokalizatsiya (`IslandLocalization`):** O‘zbek, Ingliz va Rus tillari to‘liq qo‘llab-quvvatlanadi.

---

## 🛠️ Texnologiyalar (Tech Stack)

| Yo‘nalish | Texnologiya |
|---|---|
| **O‘yin dvigateli** | Unity `6000.6.8f1` (Unity 6) |
| **Render tizimi** | Universal Render Pipeline (`URP 17.6.0`), ACES Tonemapping, SSAO |
| **Dasturlash tili** | C# (`59+` maxsus o‘yin va Editor skriptlari) |
| **Shaderlar** | HLSL / ShaderLab (`RealisticWaterURP.shader`, maxsus material sozlamalari) |
| **Kiritish tizimi** | Unity Input System (`1.20.1`) + Classic Input fallback |

---

## 📁 Loyiha Tuzilmasi (Project Structure)

```text
Ormon_Oyini/
├── Assets/
│   ├── Scripts/          # Barcha C# o'yin mexanikasi, AI, UI, fizika va Editor vositalari
│   ├── Shaders/          # Maxsus URP HLSL shaderlar (RealisticWaterURP.shader va b.)
│   ├── Scenes/           # Asosiy sahna (IslandSurvival.unity)
│   ├── Settings/         # URP Pipeline va Renderer sozlamalari (PC_RPAsset, PC_Renderer)
│   ├── Resources/        # UI ikonkalari, kundalik rasmlari va IslandAssetRegistry
│   ├── Audio/            # Atrof-muhit, kema, qurol va tabiat tovushlari
│   ├── Textures/         # Suv normallari va maxsus teksturalar
│   └── Animations/       # Qahramon va harakat animatsiyalari
├── Packages/             # Unity paketlar ro'yxati (manifest.json)
└── ProjectSettings/      # Dvigatel, Input, Quality va Tag sozlamalari
```

---

## 📦 Tashqi 3D Asset Paketlar Haqida Eslatma

Katta hajmli (`5.6+ GB`) uchinchi tomon Unity Asset Store paketlari `.gitignore` orqali repository’dan chiqarib qo‘yilgan (GitHub’ning `100 MB` fayl cheklovi va litsenziya qoidalari sababli):

- `ForestVision` *(daraxtlar, butalar va yer teksturalari)*
- `Free Island Collection` *(orol relyefi)*
- `ZNS3D FREE_VEGETATION_PACK` & `PLANE_TREE` *(o‘simliklar)*
- `Nokobot ColonialShip` *(yelkanli kema va buyumlar)*
- `Medieval_house_lite`, `BookHeadMonster`, `Zombie`, `Survivalist`, `Wild Boar`, `RSG_DogsPack`, `Vefects Free Fire VFX URP`, `UNDERPOLY Hot-Air Balloons`, `Michal Sekela Axes`

Loyihani to‘liq 3D modellar bilan ishga tushirish uchun ushbu paketlarni `Assets/` ichiga qayta import qiling va Unity menyusidan **`Tools → Island → Rebuild Asset Registry`** ni bosing.

---

## 👤 Muallif (Author)

**Diyorbek Moʻydinov**  
*Unity / C# & Software Engineering Learner*
