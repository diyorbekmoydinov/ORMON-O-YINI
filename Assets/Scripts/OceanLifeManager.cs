using UnityEngine;

/// <summary>
/// Okean Hayoti Menejeri (Ocean Life & Ecosystem Manager).
/// - Tiniq dengiz suvida 20+ ta turli xil rangdagi tropik baliqlar to'dasini yaratadi.
/// - Chuqur rif qismida yirtqich Akulani (Ocean Reef Shark) joylashtiradi.
/// - O'yin boshlanganda yoki sahnaga kirganda avtomatik ravishda barcha dengiz jonivorlarini uyg'otadi.
/// </summary>
public class OceanLifeManager : MonoBehaviour
{
    public static OceanLifeManager Instance { get; private set; }

    [Header("Baliqlar va Jonivorlar Sozlamalari")]
    public int fishCount = 22;
    public bool spawnShark = true;

    private static readonly string[] speciesList = new string[]
    {
        "Zarhal Koral Baliq",
        "Moviy Lagun Baliq",
        "Zumrad Tropik Baliq",
        "Kumush Sardina"
    };

    private static readonly Color[] bodyColors = new Color[]
    {
        new Color(1.0f, 0.42f, 0.05f), // Zarhal to'q sariq (Clownfish)
        new Color(0.12f, 0.52f, 0.98f), // Moviy (Blue Tang / Dory)
        new Color(0.08f, 0.85f, 0.55f), // Zumrad (Emerald Reef)
        new Color(0.85f, 0.92f, 0.98f)  // Kumush (Silver Sardine)
    };

    private static readonly Color[] finColors = new Color[]
    {
        new Color(1.0f, 0.85f, 0.20f),
        new Color(1.0f, 0.90f, 0.10f),
        new Color(0.20f, 1.00f, 0.80f),
        new Color(0.70f, 0.85f, 0.95f)
    };

    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        PopulateOceanLife();
    }

    /// <summary>
    /// Sahnada Okean Hayoti mavjudligini ta'minlash:
    /// </summary>
    public static void EnsureOceanLife()
    {
        OceanLifeManager existing = Object.FindAnyObjectByType<OceanLifeManager>();
        if (existing == null)
        {
            GameObject lifeRoot = GameObject.Find("Okean_Hayoti_Tizimi");
            if (lifeRoot == null)
            {
                lifeRoot = new GameObject("Okean_Hayoti_Tizimi");
            }
            existing = lifeRoot.AddComponent<OceanLifeManager>();
        }

        existing.PopulateOceanLife();
    }

    public void PopulateOceanLife()
    {
        // 1. Tropik Baliqlar to'dasi:
        Transform fishContainer = transform.Find("Baliqlar_To'dasi");
        if (fishContainer == null)
        {
            GameObject fContainer = new GameObject("Baliqlar_To'dasi");
            fContainer.transform.SetParent(transform);
            fishContainer = fContainer.transform;
        }

        int currentFishCount = fishContainer.childCount;
        if (currentFishCount < fishCount)
        {
            for (int i = currentFishCount; i < fishCount; i++)
            {
                int typeIdx = i % speciesList.Length;
                GameObject fishObj = new GameObject($"Baliq_{speciesList[typeIdx]}_{i + 1}");
                fishObj.transform.SetParent(fishContainer);

                // Lagunada tasodifiy boshlang'ich pozitsiya:
                float rX = SwimmingFish.lagoonCenter.x + Random.Range(-SwimmingFish.lagoonRadius.x * 0.9f, SwimmingFish.lagoonRadius.x * 0.9f);
                float rZ = SwimmingFish.lagoonCenter.y + Random.Range(-SwimmingFish.lagoonRadius.y * 0.9f, SwimmingFish.lagoonRadius.y * 0.9f);
                float rY = Random.Range(SwimmingFish.minDepthY, SwimmingFish.maxDepthY);
                fishObj.transform.position = new Vector3(rX, rY, rZ);

                SwimmingFish fishComp = fishObj.AddComponent<SwimmingFish>();
                fishComp.speciesName = speciesList[typeIdx];
                fishComp.bodyColor = bodyColors[typeIdx];
                fishComp.finColor = finColors[typeIdx];
                fishComp.baseScale = Random.Range(0.48f, 0.68f);
                fishComp.swimSpeed = Random.Range(1.8f, 2.6f);
            }
        }

        // 2. Rif Yirtqich Akulasi (Ocean Reef Shark):
        if (spawnShark)
        {
            OceanReefShark existingShark = Object.FindAnyObjectByType<OceanReefShark>();
            if (existingShark == null)
            {
                GameObject sharkObj = new GameObject("Orol_Yirtqich_Akulasi");
                sharkObj.transform.SetParent(transform);
                sharkObj.transform.position = new Vector3(815f, -1.15f, 1180f);
                sharkObj.AddComponent<OceanReefShark>();
            }
        }
    }
}
