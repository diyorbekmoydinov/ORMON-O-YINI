using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

public enum GameLanguage
{
    Uzbek = 0,
    English = 1,
    Russian = 2
}

/// <summary>
/// 3-Tilli Markaziy Lokalizatsiya Tizimi (O'zbekcha / English / Русский):
/// - PlayerPrefs orqali tanlangan tilni avtomatik saqlaydi.
/// - Loc.T(uz, en, ru): Barcha menyular, HUD, bildirishnomalar, [E] fokus va muloqotlar uchun.
/// - Loc.Auto(uzText): Aniq kinematik subtitrlar va statik promptlar lug'ati (aralash yarim-tarjima bo'lmaydi!).
/// </summary>
public static class Loc
{
    private const string PREFS_LANG_KEY = "IslandDemo_Language";

    private static bool loaded = false;
    private static GameLanguage currentLanguage = GameLanguage.Uzbek;

    public static event Action<GameLanguage> OnLanguageChanged;

    public static GameLanguage CurrentLanguage
    {
        get
        {
            if (!loaded)
            {
                loaded = true;
                int raw = PlayerPrefs.GetInt(PREFS_LANG_KEY, 0);
                currentLanguage = (GameLanguage)Mathf.Clamp(raw, 0, 2);
            }
            return currentLanguage;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        loaded = false;
        currentLanguage = GameLanguage.Uzbek;
        OnLanguageChanged = null;
    }

    public static void SetLanguage(GameLanguage lang)
    {
        if (CurrentLanguage == lang && loaded) return;
        currentLanguage = lang;
        loaded = true;
        PlayerPrefs.SetInt(PREFS_LANG_KEY, (int)lang);
        PlayerPrefs.Save();
        OnLanguageChanged?.Invoke(lang);
    }

    public static string SanitizeUiText(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;

        StringBuilder sb = new StringBuilder(input.Length);
        bool justSkippedSymbol = false;

        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];

            if (char.IsSurrogate(c) || c == '\uFE0F' || c == '\uFE0E' || c == '\u200D' || c == '\u200B')
            {
                justSkippedSymbol = true;
                continue;
            }

            bool isUnsupportedBmpSymbol =
                (c >= '\u2194' && c <= '\u21FF') ||
                (c >= '\u2300' && c <= '\u23FF') ||
                (c >= '\u2B00' && c <= '\u2BFF') ||
                (c >= '\u2600' && c <= '\u27BF' && c != '\u2715');

            if (isUnsupportedBmpSymbol)
            {
                justSkippedSymbol = true;
                continue;
            }

            if (justSkippedSymbol && c == ' ')
            {
                justSkippedSymbol = false;
                continue;
            }

            justSkippedSymbol = false;
            sb.Append(c);
        }

        return sb.ToString();
    }

    public static string T(string uz, string en, string ru)
    {
        switch (CurrentLanguage)
        {
            case GameLanguage.English: return SanitizeUiText(en);
            case GameLanguage.Russian: return SanitizeUiText(ru);
            default: return SanitizeUiText(uz);
        }
    }

    public static string GetLanguageNativeName(GameLanguage lang)
    {
        switch (lang)
        {
            case GameLanguage.English: return "ENGLISH";
            case GameLanguage.Russian: return "РУССКИЙ";
            default: return "O'ZBEKCHA";
        }
    }

    private struct ExactEntry
    {
        public string en;
        public string ru;
        public ExactEntry(string en, string ru) { this.en = en; this.ru = ru; }
    }

    // Faqat aniq to'liq satrlar (Subtitrlar & kinematik xabarlar — so'zma-so'z aralash almashtirish YO'Q):
    private static readonly Dictionary<string, ExactEntry> ExactMap = new Dictionary<string, ExactEntry>(48)
    {
        // --- Kema sayohati & halokat kinematikasi ---
        ["⚡ <b>BO'RON KEMA SARI BOSTIRIB KELMOQDA!</b>"] = new ExactEntry(
            "⚡ <b>A STORM IS CHARGING TOWARD THE SHIP!</b>",
            "⚡ <b>ШТОРМ НАДВИГАЕТСЯ НА КОРАБЛЬ!</b>"),
        ["🏝️ <b>Orol qirg'og'i ko'rindi!</b> Bo'ron to'lqinlari kemani sohilga yo'naltirmoqda..."] = new ExactEntry(
            "🏝️ <b>Island shore spotted!</b> Storm waves are driving the ship toward the beach...",
            "🏝️ <b>Показался берег острова!</b> Штормовые волны несут корабль к мелководью..."),
        ["⛵ <b>SOKIN OKEAN SAYOHATI</b>\n[W, A, S, D] Palubada yurish | Shturval oldida <b>[E]</b> Kema boshqaruvi | <b>[B] Bo'ronga o'tish</b>"] = new ExactEntry(
            "⛵ <b>CALM OCEAN VOYAGE</b>\n[W, A, S, D] Walk on Deck | Stand at Helm <b>[E]</b> Steer Ship | <b>[B] Trigger Storm</b>",
            "⛵ <b>СПОКОЙНОЕ ПЛАВАНИЕ</b>\n[W, A, S, D] Ходить по палубе | У штурвала <b>[E]</b> Управлять | <b>[B] Вызвать шторм</b>"),
        ["☁️ <b>OSMON QORAYMOQDA!</b> Qora bo'ron bulutlari kema ustiga bostirib kelmoqda..."] = new ExactEntry(
            "☁️ <b>THE SKY IS DARKENING!</b> Black storm clouds are rolling over the ship...",
            "☁️ <b>НЕБО ТЕМНЕЕТ!</b> Чёрные штормовые тучи накрывают корабль..."),
        ["☁️ <b>OSMONNI QOP-QORA BULUTLAR QOPLAMOQDA!</b>"] = new ExactEntry(
            "☁️ <b>PITCH-BLACK STORM CLOUDS ARE BLANKETING THE SKY!</b>",
            "☁️ <b>ЧЁРНЫЕ ГРОЗОВЫЕ ТУЧИ ЗАТЯГИВАЮТ ВСЁ НЕБО!</b>"),
        ["⛈️ <b>BO'RON SHIDDATI KUCHAYMOQDA!</b> Qora dovul kemani noma'lum orol tomon haydamoqda..."] = new ExactEntry(
            "⛈️ <b>THE TEMPEST INTENSIFIES!</b> Dark gale winds drive the ship toward an uncharted island...",
            "⛈️ <b>БУРЯ УСИЛИВАЕТСЯ!</b> Ураганный ветер гонит судно к неизвестному острову..."),
        ["⚠️ <b>VAHIMALI BO'RON TO'LQINLARI SHTURVALNI YULIB KETDI!</b>\n<color=#FF5555>Kema boshqaruvi butunlay yo'qoldi!</color> Ulkan to'lqinlar kemani qirg'oq qoyalariga surmoqda!"] = new ExactEntry(
            "⚠️ <b>MONSTROUS STORM WAVES TORE THE HELM LOOSE!</b>\n<color=#FF5555>Ship steering is completely lost!</color> Giant swells are slamming us onto the rocky reefs!",
            "⚠️ <b>ГИГАНТСКИЕ ВОЛНЫ СОРВАЛИ ШТУРВАЛ!</b>\n<color=#FF5555>Управление кораблём потеряно!</color> Волны несут судно прямо на прибрежные рифы!"),
        ["💥 <b>XAVF! OROLNING QOYALI RIFI! KEMA QURUQLIKKA URILDI!</b>"] = new ExactEntry(
            "💥 <b>IMPACT! ROCKY ISLAND REEF! THE SHIP HAS RUN AGROUND!</b>",
            "💥 <b>ОПАСНОСТЬ! КАМЕНИСТЫЙ РИФ! КОРАБЛЬ СЕЛ НА МЕЛЬ!</b>"),
        ["🌊 <b>Ulkan to'lqin palubani yuvib ketdi! Qattiq zarbadan hushdan ketdingiz...</b>"] = new ExactEntry(
            "🌊 <b>A towering wave swept across the deck! The impact knocked you unconscious...</b>",
            "🌊 <b>Огромная волна смыла вас с палубы! Вы потеряли сознание от удара...</b>"),
        ["... (Kema orol qoyalariga urilib parchalandi. Siz sohil qumida hushdan ketdingiz) ..."] = new ExactEntry(
            "... (The ship shattered against the reefs. You lie unconscious on the sandy shore) ...",
            "... (Корабль разбился о рифы. Вы лежите без сознания на песчаном берегу) ..."),
        ["... (Mayin to'lqin shovqini... og'ir nafas olish) ..."] = new ExactEntry(
            "... (Gentle surf roaring... heavy breathing) ...",
            "... (Шум прибоя... тяжёлое дыхание) ..."),
        ["👁️ 'Ko'zlarim... og'riyapti... Men qayerdaman?'"] = new ExactEntry(
            "👁️ 'My eyes... ache... Where am I?'",
            "👁️ «Глаза болят... Где я?»"),
        ["🏝️ 'Sohil qumi... Bo'ron to'xtabdimi?!'"] = new ExactEntry(
            "🏝️ 'Sand beneath me... Has the storm finally passed?!'",
            "🏝️ «Песок... Неужели шторм наконец утих?!»"),
        ["👀 'Kema... Kema sohil qoyalariga urilib parchalanibdi!'"] = new ExactEntry(
            "👀 'The ship... Our ship wrecked against the coastal rocks!'",
            "👀 «Корабль... Он разбился о прибрежные скалы!»"),
        ["🏝️ 'Men tirikman! Sohil ortidagi tepalikda yog'och kulba va tutun ko'rinmoqda...'"] = new ExactEntry(
            "🏝️ 'I'm alive! Up on the hill beyond the beach, there's a wooden cabin with smoke rising...'",
            "🏝️ «Я жив! На холме за берегом видна деревянная хижина и дымок...»"),

        // --- Oqsoqol kinematikasi subtitrlari ---
        ["<color=#87CEEB>🏡 Shinam Yog'och Kulba: Sovuq okean va dahshatli bo'ron nihoyat ortda qoldi...</color>"] = new ExactEntry(
            "<color=#87CEEB>🏡 Cozy Timber Cabin: The freezing ocean and terrible storm are finally behind you...</color>",
            "<color=#87CEEB>🏡 Уютная деревянная хижина: Ледяной океан и ужасный шторм наконец позади...</color>"),
        ["<color=#FFD700>🔥 Kaminning iliq nafasi va xavfsiz boshpana. Nihoyat bir nafas rostlash mumkin...</color>"] = new ExactEntry(
            "<color=#FFD700>🔥 Warm hearth glow and safe shelter. At last, a moment to catch your breath...</color>",
            "<color=#FFD700>🔥 Тепло очага и надёжное укрытие. Наконец можно перевести дух...</color>"),
        ["<color=#FF4500>⚠️ VAHIMA: Kulba eshigi ortidan og'ir qadam tovushlari va dahshatli o'kirish eshitilmoqda! Xavf yaqinlashmoqda!</color>"] = new ExactEntry(
            "<color=#FF4500>⚠️ DANGER: Heavy footsteps and a terrifying roar echo outside the cabin door! Something is coming!</color>",
            "<color=#FF4500>⚠️ ТРЕВОГА: За дверью хижины слышны тяжёлые шаги и жуткий рёв! Опасность близко!</color>"),
        ["<color=#FF2222>💀 QONXO'R MAXLUQ: U o'rmon qa'ridan sizning izingizdan kelgan! Qochishga joy yo'q!</color>"] = new ExactEntry(
            "<color=#FF2222>💀 BLOODTHIRSTY FIEND: It tracked your scent straight from the deep forest! Nowhere to run!</color>",
            "<color=#FF2222>💀 КРОВОЖАДНОЕ ЧУДОВИЩЕ: Оно пришло за вами из глубины леса! Бежать некуда!</color>"),
        ["<color=#FFD700>👴 Orol Oqsoqoli:</color> <b>'Hax! Qonxo'r iblis! Mening boshpanamga va musofirga teginishga qanday jur'at etding?!'</b>"] = new ExactEntry(
            "<color=#FFD700>👴 Island Hermit:</color> <b>'Ha! Vile demon! How dare you trespass in my shelter and threaten a stranger?!'</b>",
            "<color=#FFD700>👴 Старейшина Острова:</color> <b>«Ах ты тварь! Как смеешь ты вторгаться в мой дом и нападать на гостя?!»</b>"),
        ["<color=#FFD700>👴 Orol Oqsoqoli:</color> 'Nafasingni rostla, musofir! Bu yer xavfsiz boshpana. Dengizdagi dahshatli bo'rondan so'ng zo'rg'a omon qolganga o'xshaysan...'"] = new ExactEntry(
            "<color=#FFD700>👴 Island Hermit:</color> 'Catch your breath, traveler! You are safe here. Looks like you barely survived that fierce storm at sea...'",
            "<color=#FFD700>👴 Старейшина Острова:</color> «Переведи дух, путник! Здесь безопасно. Похоже, ты чудом уцелел после страшного шторма...»"),
        ["<color=#FFD700>👴 Orol Oqsoqoli:</color> 'Mening ismim Qosim oqsoqol. 15 yildirki, mana shu qadimiy orolda yakka-yolg'iz yashab, tirik qolish sirlarini o'rganib kelaman.'"] = new ExactEntry(
            "<color=#FFD700>👴 Island Hermit:</color> 'My name is Elder Kasim. For 15 years I have lived alone on this ancient island, learning the secrets of survival.'",
            "<color=#FFD700>👴 Старейшина Острова:</color> «Меня зовут старик Касим. Уже 15 лет я живу здесь один и изучаю законы выживания на этом острове.»"),
        ["<color=#FFD700>👴 Orol Oqsoqoli:</color> 'Ko'rdingmi? Bu orol shunchaki orol emas — u qadimiy qarg'ish girdobida! Quyosh botib shom tushishi bilanoq, o'rmon qa'ridan mana shunday qonxo'r maxluqlar tiriladi.'"] = new ExactEntry(
            "<color=#FFD700>👴 Island Hermit:</color> 'See that? This is no ordinary island — it lies under an ancient curse! The moment dusk falls, monsters like this crawl out of the woods.'",
            "<color=#FFD700>👴 Старейшина Острова:</color> «Видел? Это не простой остров — на нём древнее проклятие! Как только садится солнце, из леса выходят эти твари.»"),
        ["<color=#FFD700>👴 Orol Oqsoqoli:</color> 'Ularning yagona ashaddiy dushmani — bu <b>MUQADDAS OLOV</b> va mustahkam yog'och boshpana! Olov bor joyga bu maxluqlar aslo yaqinlasha olmaydi.'"] = new ExactEntry(
            "<color=#FFD700>👴 Island Hermit:</color> 'Their one true weakness is <b>SACRED FIRE</b> and sturdy timber walls! Where flames burn bright, they dare not come near.'",
            "<color=#FFD700>👴 Старейшина Острова:</color> «Их главный враг — <b>ОГОНЬ</b> и крепкие деревянные стены! Туда, где горит пламя, чудовища не посмеют сунуться.»"),
        ["<color=#FFD700>👴 Orol Oqsoqoli:</color> 'Mana bu boshlang'ich qurollar, o'tin va mash'alani ol. Bu kulbada xohlagancha yashashing, divanda dam olib kuch to'plashing mumkin!'"] = new ExactEntry(
            "<color=#FFD700>👴 Island Hermit:</color> 'Take these starter supplies, firewood, and a torch. Stay in this cabin whenever you need and rest on the sofa to recover!'",
            "<color=#FFD700>👴 Старейшина Острова:</color> «Возьми эти припасы, дрова и факел. Живи в хижине сколько нужно и отдыхай на диване, чтобы восстановить силы!»"),
    };

    public static string Auto(string uzText)
    {
        if (string.IsNullOrEmpty(uzText)) return uzText;
        if (CurrentLanguage == GameLanguage.Uzbek)
            return SanitizeUiText(uzText);

        if (ExactMap.TryGetValue(uzText, out ExactEntry ex))
            return SanitizeUiText(CurrentLanguage == GameLanguage.English ? ex.en : ex.ru);

        return SanitizeUiText(uzText);
    }

    public static string TranslateDiaryTitle(int noteId)
    {
        switch (noteId)
        {
            case 1: return T("Kapitanning Oxirgi Xati (1894)", "Captain's Final Letter (1894)", "Последнее письмо капитана (1894)");
            case 2: return T("Qosim Oqsoqolning Sirli Yozuvi", "Elder Kasim's Secret Notes", "Тайные записи старейшины Касима");
            case 3: return T("Tashlandiq Qishloq Fojiasi", "Tragedy of the Abandoned Village", "Трагедия заброшенной деревни");
            case 4: return T("Havo Tadqiqotchisining Xaritasi", "Sky Explorer's Chart", "Карта воздушного исследователя");
            case 5: return T("Qutqaruv Kemasi Sirlari", "Secrets of the Rescue Ship", "Тайна спасательного корабля");
            default: return "";
        }
    }

    public static string TranslateResourceName(string rawName)
    {
        if (string.IsNullOrEmpty(rawName) || CurrentLanguage == GameLanguage.Uzbek) return rawName;
        switch (rawName)
        {
            case "Yog'och G'o'lasi":
                return T(rawName, "Wood Log", "Бревно");
            case "Singan Kema Taxtasi":
                return T(rawName, "Shipwreck Plank", "Корабельная доска");
            case "Tosh":
                return T(rawName, "Stone", "Камень");
            case "Orol Toshi":
                return T(rawName, "Island Stone", "Островной камень");
            case "Katta Qoya Toshi":
                return T(rawName, "Large Rock", "Большой камень");
            case "Chaqmoqtosh (Olov yoquvchi)":
                return T(rawName, "Flint (Fire Starter)", "Кремень (Для огня)");
            case "Yog'och":
                return T(rawName, "Wood", "Дерево");
            default:
                return rawName;
        }
    }

    public static string TranslateFishName(string rawName)
    {
        if (string.IsNullOrEmpty(rawName) || CurrentLanguage == GameLanguage.Uzbek) return rawName;
        switch (rawName)
        {
            case "Tropik Koral Baliq":
                return T(rawName, "Tropical Coral Fish", "Коралловая рыба");
            case "Zarhal Koral Baliq":
                return T(rawName, "Golden Clownfish", "Золотая коралловая рыба");
            case "Moviy Lagun Baliq":
                return T(rawName, "Blue Lagoon Tang", "Голубой хирург");
            case "Zumrad Tropik Baliq":
                return T(rawName, "Emerald Reef Fish", "Изумрудная рифовая рыба");
            case "Kumush Sardina":
                return T(rawName, "Silver Sardine", "Серебряная сардина");
        }
        if (rawName.Contains("Baliq") || rawName.Contains("baliq")) return T(rawName, "Island Fish", "Островная рыба");
        return rawName;
    }

    public static string FormatTimeString(float timeOfDay)
    {
        int hour = Mathf.FloorToInt(timeOfDay);
        int minute = Mathf.FloorToInt((timeOfDay - hour) * 60f);
        bool isNight = (timeOfDay < 6.0f || timeOfDay >= 19.2f);
        string label = isNight
            ? T("Tun", "Night", "Ночь")
            : (timeOfDay < 8f
                ? T("Tong", "Dawn", "Рассвет")
                : (timeOfDay > 17f ? T("Shom", "Dusk", "Закат") : T("Kunduz", "Day", "День")));
        return $"{hour:00}:{minute:00} ({label})";
    }
}
