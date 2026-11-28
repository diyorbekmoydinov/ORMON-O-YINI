using System.Collections;
using UnityEngine;

/// <summary>
/// Orol resurslari (Yog'och g'o'lasi, tosh, mevalar).
/// O'yinchi [E] tugmasi bilan yig'ib olishi mumkin.
/// </summary>
public class CollectibleResource : MonoBehaviour
{
    public enum ResourceType
    {
        Wood,   // Yog'och
        Stone,  // Tosh
        Food,   // Oziq-ovqat
        Flint   // Chaqmoqtosh (Olov yoqish uchun)
    }

    [Header("Resurs Sozlamalari")]
    public ResourceType resourceType = ResourceType.Wood;
    public string resourceName = "Yog'och G'o'lasi";
    public int amount = 1;

    private bool isCollected = false;

    public bool Collect(FirstPersonPlayerController player)
    {
        if (isCollected) return false;

        if (player != null)
        {
            int added = player.TryAddResource(resourceType, amount, resourceName);
            if (added <= 0) return false;
            if (added < amount)
            {
                amount -= added;
                return true;
            }
        }

        isCollected = true;
        StartCoroutine(CollectAnimationRoutine(player != null ? player.transform.position : transform.position));
        return true;
    }

    IEnumerator CollectAnimationRoutine(Vector3 targetPos)
    {
        // O'yinchiga qarab kichik uchib borish va yo'qolish effekti:
        Collider col = GetComponent<Collider>();
        if (col != null) col.enabled = false;

        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null) rb.isKinematic = true;

        Vector3 startPos = transform.position;
        Vector3 startScale = transform.localScale;
        float elapsed = 0f;
        float dur = 0.18f;

        while (elapsed < dur)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / dur;
            transform.position = Vector3.Lerp(startPos, targetPos + Vector3.up * 1.2f, t * t);
            transform.localScale = Vector3.Lerp(startScale, Vector3.zero, t);
            yield return null;
        }

        Destroy(gameObject);
    }
}
