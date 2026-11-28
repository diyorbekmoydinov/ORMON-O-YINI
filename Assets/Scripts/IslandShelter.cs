using UnityEngine;

/// <summary>
/// Orol Boshpanasi (Chayla / Survival Shelter).
/// - 6 ta yog'ochdan yasaladi.
/// - 4 ta yog'och ustun, qiya yog'och tomi va ichida qulay yotish joyi.
/// - O'yinchi ichkariga kirib [E] bosganda dam oladi va joni (HP) to'liq tiklanadi.
/// </summary>
public class IslandShelter : MonoBehaviour
{
    public float restDistance = 2.5f;
    public bool isExistingProp = false;
    public bool isHermitBed = false;
    public string interactPrompt = "[E] Boshpanada Dam Olish (Jon to'liq tiklanadi)";
    public string notificationMessage = "<color=#7CFC00>🏕️ Boshpanada dam oldingiz! Joningiz to'liq tiklandi (100%)!</color>";

    public string GetInteractPrompt()
    {
        if (isHermitBed)
        {
            return Loc.T(
                "[E] Yangi Shinam Jihozlarda Dam Olish (Jon 100% tiklanadi)",
                "[E] Rest on Cozy Furniture (Full 100% Health Restore)",
                "[E] Отдохнуть на уютной кровати (Здоровье 100%)"
            );
        }
        return Loc.T(
            "[E] Boshpanada Dam Olish (Jon to'liq tiklanadi)",
            "[E] Rest in Shelter (Full Health Restore)",
            "[E] Отдохнуть в укрытии (Полное здоровье)"
        );
    }

    void Start()
    {
        if (!isExistingProp)
        {
            BuildVisualShelter();
        }
    }

    void BuildVisualShelter()
    {
        Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Diffuse");

        Material woodMat = new Material(s);
        woodMat.color = new Color(0.46f, 0.30f, 0.16f);

        Material thatchMat = new Material(s);
        thatchMat.color = new Color(0.65f, 0.52f, 0.30f);

        Texture2D barkTex = IslandAssetRegistry.Load<Texture2D>("Assets/ForestVision/Materials/Barks/Textures/Barks_1.png");
        if (barkTex != null) woodMat.mainTexture = barkTex;

        // 1. 4 ta burchak ustunlari (Support Pillars):
        Vector3[] pillarOffsets = new Vector3[]
        {
            new Vector3(-1.3f, 1.25f, -1.3f),
            new Vector3(1.3f, 1.25f, -1.3f),
            new Vector3(-1.3f, 1.25f, 1.3f),
            new Vector3(1.3f, 1.25f, 1.3f)
        };

        for (int i = 0; i < pillarOffsets.Length; i++)
        {
            GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pillar.name = $"Ustun_{i + 1}";
            pillar.transform.SetParent(transform);
            pillar.transform.localPosition = pillarOffsets[i];
            pillar.transform.localScale = new Vector3(0.26f, 1.25f, 0.26f);
            pillar.GetComponent<Renderer>().material = woodMat;
        }

        // 2. Qiya tom (Pitched Gable Roof):
        // Chap tom paneli:
        GameObject leftRoof = GameObject.CreatePrimitive(PrimitiveType.Cube);
        leftRoof.name = "Tom_Chap";
        leftRoof.transform.SetParent(transform);
        leftRoof.transform.localPosition = new Vector3(-0.85f, 2.7f, 0f);
        leftRoof.transform.localRotation = Quaternion.Euler(0f, 0f, 32f);
        leftRoof.transform.localScale = new Vector3(1.85f, 0.10f, 3.2f);
        leftRoof.GetComponent<Renderer>().material = thatchMat;

        // O'ng tom paneli:
        GameObject rightRoof = GameObject.CreatePrimitive(PrimitiveType.Cube);
        rightRoof.name = "Tom_Ong";
        rightRoof.transform.SetParent(transform);
        rightRoof.transform.localPosition = new Vector3(0.85f, 2.7f, 0f);
        rightRoof.transform.localRotation = Quaternion.Euler(0f, 0f, -32f);
        rightRoof.transform.localScale = new Vector3(1.85f, 0.10f, 3.2f);
        rightRoof.GetComponent<Renderer>().material = thatchMat;

        // 3. Orqa himoya devori:
        GameObject backWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        backWall.name = "Orqa_Devor";
        backWall.transform.SetParent(transform);
        backWall.transform.localPosition = new Vector3(0f, 1.2f, 1.3f);
        backWall.transform.localScale = new Vector3(2.6f, 2.2f, 0.12f);
        backWall.GetComponent<Renderer>().material = woodMat;

        // 4. Dam olish to'shagi (Bed inside):
        GameObject bed = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bed.name = "Dam_Olish_Toshagi";
        bed.transform.SetParent(transform);
        bed.transform.localPosition = new Vector3(0f, 0.18f, 0.35f);
        bed.transform.localScale = new Vector3(1.6f, 0.25f, 1.8f);
        Material bedMat = new Material(s);
        bedMat.color = new Color(0.75f, 0.65f, 0.40f);
        bed.GetComponent<Renderer>().material = bedMat;
    }

    public void Rest(FirstPersonPlayerController player)
    {
        if (player != null)
        {
            player.playerHealth = player.maxPlayerHealth;
            string msg = isHermitBed
                ? Loc.T(
                    "<color=#7CFC00>🛏️ Shinam xonada dam oldingiz! Joningiz to'liq tiklandi (100%)!</color>",
                    "<color=#7CFC00>🛏️ Rested in the cozy cabin! Your health is fully restored (100%)!</color>",
                    "<color=#7CFC00>🛏️ Вы отдохнули в уютной хижине! Здоровье полностью восстановлено (100%)!</color>"
                )
                : Loc.T(
                    "<color=#7CFC00>🏕️ Boshpanada dam oldingiz! Joningiz to'liq tiklandi (100%)!</color>",
                    "<color=#7CFC00>🏕️ Rested in the shelter! Your health is fully restored (100%)!</color>",
                    "<color=#7CFC00>🏕️ Вы отдохнули в укрытии! Здоровье полностью восстановлено (100%)!</color>"
                );
            player.ShowNotification(msg, 3.0f);
        }
    }
}
