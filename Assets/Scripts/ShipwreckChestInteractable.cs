using System.Collections;
using UnityEngine;

/// <summary>
/// Halokatga uchragan kema xazina sandig'i.
/// Orol sohilidagi qoldiqlar orasida to'lqinlar yuvib turgan joyda yotadi.
/// O'yinchi [E] bilan ochganda qopqog'i ochilib, oltin tangalar, yog'och, oziq-ovqat va malham beradi.
/// </summary>
public class ShipwreckChestInteractable : MonoBehaviour
{
    public bool isOpened = false;
    public string promptText = "[E] Halokatga Uchragan Kema Sandig'ini Ochish";

    public string GetPromptText()
    {
        if (isOpened)
        {
            return Loc.T(
                "<color=#888888>(Kema sandig'i ochilgan)</color>",
                "<color=#888888>(Shipwreck chest already opened)</color>",
                "<color=#888888>(Сундук корабля уже открыт)</color>"
            );
        }
        return Loc.T(
            "[E] Halokatga Uchragan Kema Sandig'ini Ochish",
            "[E] Open Shipwreck Treasure Chest",
            "[E] Открыть сундук с сокровищами"
        );
    }

    [Header("Mukofotlar")]
    public int goldReward = 35;
    public int woodReward = 6;
    public int foodReward = 2;
    public int herbsReward = 1;

    private AudioSource audioSource;
    private Transform lidPivot;
    private Light interiorLight;

    void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.spatialBlend = 1.0f;
        audioSource.playOnAwake = false;
        audioSource.maxDistance = 15f;
    }

    void Start()
    {
        lidPivot = transform.Find("Chest_Lid_Pivot") ?? transform.Find("Lid") ?? transform.Find("Top") ?? transform.Find("Chest_Lid");
    }

    public void OpenChest(FirstPersonPlayerController player)
    {
        if (isOpened || player == null) return;
        isOpened = true;

        player.goldCoins += goldReward;
        player.woodCount += woodReward;
        player.fishCount += foodReward;
        player.healingHerbs += herbsReward;

        StartCoroutine(AnimateLidOpen());
        PlayOpenSound();

        player.ShowNotification(Loc.T(
            $"<color=#FFD700>💎 <b>KEMA XAZINASI OCHILDI!</b></color>\n+{goldReward} Oltin Tanga, +{woodReward} Yog'och, +{foodReward} Oziq-ovqat, +{herbsReward} Dorivor Malham olindi!",
            $"<color=#FFD700>💎 <b>SHIPWRECK TREASURE OPENED!</b></color>\n+{goldReward} Gold Coins, +{woodReward} Wood, +{foodReward} Food, +{herbsReward} Healing Herbs!",
            $"<color=#FFD700>💎 <b>СОКРОВИЩЕ КОРАБЛЯ ОТКРЫТО!</b></color>\n+{goldReward} Золота, +{woodReward} Дерева, +{foodReward} Еды, +{herbsReward} Трав!"
        ), 5.0f);

        promptText = GetPromptText();
    }

    private IEnumerator AnimateLidOpen()
    {
        if (interiorLight != null) interiorLight.intensity = 4.0f;
        if (lidPivot != null)
        {
            Quaternion startRot = lidPivot.localRotation;
            Quaternion endRot = Quaternion.Euler(-108f, 0f, 0f);
            float t = 0f;
            while (t < 0.45f)
            {
                t += Time.deltaTime;
                float ease = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / 0.45f), 3f);
                lidPivot.localRotation = Quaternion.Slerp(startRot, endRot, ease);
                yield return null;
            }
            lidPivot.localRotation = endRot;
        }
        yield return new WaitForSeconds(0.25f);

        Vector3 startScale = transform.localScale;
        float fadeT = 0f;
        while (fadeT < 0.25f)
        {
            fadeT += Time.deltaTime;
            float u = Mathf.Clamp01(fadeT / 0.25f);
            transform.localScale = Vector3.Lerp(startScale, startScale * 0.05f, u);
            yield return null;
        }
        Destroy(gameObject);
    }

    private void PlayOpenSound()
    {
        if (audioSource == null) return;
        AudioClip clip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_ChestOpen.ogg")
                      ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Wood_1.wav");
        if (clip != null)
        {
            audioSource.pitch = 1.0f;
            audioSource.PlayOneShot(clip, 0.95f * IslandDemoMenuManager.SfxVolume);
        }
    }
}
