using UnityEngine;

/// <summary>
/// Sayoz to'lqinlarda qalqib turuvchi halokat qoldiqlari (bochka va qutilar).
/// To'lqinlar bilan mayin ko'tarilib-tushadi va chayqaladi.
/// </summary>
public class FloatingWreckageBob : MonoBehaviour
{
    private Vector3 basePos;
    private Quaternion baseRot;
    private float phase;

    void Start()
    {
        basePos = transform.position;
        baseRot = transform.rotation;
        phase = Random.Range(0f, 12f);
    }

    void Update()
    {
        float t = Time.time + phase;
        float bobY = Mathf.Sin(t * 1.5f) * 0.12f;
        float roll = Mathf.Sin(t * 1.1f) * 3.5f;
        float pitch = Mathf.Cos(t * 1.3f) * 4.2f;

        transform.position = new Vector3(basePos.x, basePos.y + bobY, basePos.z);
        transform.rotation = baseRot * Quaternion.Euler(pitch, 0f, roll);
    }
}
