using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Markaziy [E] tugmasi fokus arbitri.
/// Har kadrda barcha o'zaro ta'sir obyektlari shu yerga nomzod sifatida ro'yxatdan o'tadi;
/// faqat o'yinchi ko'rayotgan (raycast/chiziq bo'yicha) yoki eng yaqin va markazga yaqin
/// bitta obyektning yozuvi ekranga chiqadi va [E] bosilganda faqat o'sha bajariladi.
/// </summary>
[DefaultExecutionOrder(500)]
public sealed class IslandInteractionFocus : MonoBehaviour
{
    public struct Candidate
    {
        public string id;
        public string promptText;
        public Vector3 worldPos;
        public float maxRange;
        public float minDot;
        public bool isRaycastHit;
        public float raycastDistance;
        public float priorityBonus;
        public Action onInteract;
    }

    private static IslandInteractionFocus _instance;
    public static IslandInteractionFocus Instance
    {
        get
        {
            if (_instance == null)
            {
                EnsureExists();
            }
            return _instance;
        }
    }

    private readonly List<Candidate> candidates = new List<Candidate>(32);
    private static int consumedFrame = -1;
    private static string activeWinnerId = string.Empty;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _instance = null;
        consumedFrame = -1;
        activeWinnerId = string.Empty;
    }

    public static void EnsureExists()
    {
        if (_instance != null) return;
        _instance = FindAnyObjectByType<IslandInteractionFocus>();
        if (_instance == null)
        {
            GameObject go = new GameObject("IslandInteractionFocus");
            _instance = go.AddComponent<IslandInteractionFocus>();
        }
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }
        _instance = this;
        consumedFrame = -1;
        activeWinnerId = string.Empty;
    }

    private void OnDestroy()
    {
        if (_instance == this)
        {
            _instance = null;
            consumedFrame = -1;
            activeWinnerId = string.Empty;
        }
    }

    /// <summary>
    /// Shu kadrda [E] allaqachon modal UI yopish yoki transportdan tushish uchun ishlatilganini belgilaydi.
    /// </summary>
    public static void ConsumeThisFrame()
    {
        consumedFrame = Time.frameCount;
    }

    public static bool IsConsumedThisFrame => consumedFrame == Time.frameCount;

    public static string CurrentWinnerId => activeWinnerId;

    public static void RegisterCandidate(
        string id,
        string promptText,
        Vector3 worldPos,
        float maxRange,
        float minDot,
        bool isRaycastHit,
        float raycastDistance,
        float priorityBonus,
        Action onInteract)
    {
        if (string.IsNullOrEmpty(promptText) || IsAnyModalBlocked())
        {
            return;
        }

        IslandInteractionFocus focus = Instance;
        if (focus == null) return;

        focus.candidates.Add(new Candidate
        {
            id = id ?? string.Empty,
            promptText = Loc.SanitizeUiText(promptText),
            worldPos = worldPos,
            maxRange = maxRange,
            minDot = minDot,
            isRaycastHit = isRaycastHit,
            raycastDistance = raycastDistance,
            priorityBonus = priorityBonus,
            onInteract = onInteract
        });
    }

    public static bool IsAnyModalBlocked()
    {
        return IslandDemoMenuManager.IsMenuOpen ||
               IslandWorldMap.IsMapOpen ||
               HermitBarterShop.IsShopOpen ||
               IslandMysteryAndFinale.IsReadingNote ||
               IslandCargoStorage.IsAnyStorageOpen ||
               IslandBackpackUI.IsBackpackOpen ||
               IslandControlsGuideUI.IsGuideOpen ||
               HermitIntroCinematic.isCinematicPlaying;
    }

    private void Update()
    {
        ResolveAndDispatch();
    }

    private void ResolveAndDispatch()
    {
        if (candidates.Count == 0)
        {
            activeWinnerId = string.Empty;
            return;
        }

        FirstPersonPlayerController player = FirstPersonPlayerController.Instance;
        if (player == null || !player.enabled || player.playerHealth <= 0 || player.isIntroCutsceneActive)
        {
            candidates.Clear();
            activeWinnerId = string.Empty;
            return;
        }

        if (IsAnyModalBlocked())
        {
            candidates.Clear();
            activeWinnerId = string.Empty;
            return;
        }

        Camera cam = Camera.main;
        Transform camTr = player.cameraTransform != null ? player.cameraTransform : (cam != null ? cam.transform : null);
        Vector3 camPos = camTr != null ? camTr.position : player.transform.position + Vector3.up * 1.6f;
        Vector3 camFwd = camTr != null ? camTr.forward : player.transform.forward;
        Vector3 playerPos = player.transform.position;

        int bestIdx = -1;
        float bestScore = float.NegativeInfinity;

        for (int i = 0; i < candidates.Count; i++)
        {
            Candidate c = candidates[i];
            float distToPlayer = Vector3.Distance(playerPos, c.worldPos);
            float distToCam = Vector3.Distance(camPos, c.worldPos);

            if (!c.isRaycastHit)
            {
                if (distToPlayer > c.maxRange && distToCam > c.maxRange)
                {
                    continue;
                }
            }

            Vector3 dir = c.worldPos - camPos;
            float mag = dir.magnitude;
            float dot = mag > 0.001f ? Vector3.Dot(camFwd, dir / mag) : 1.0f;

            if (!c.isRaycastHit && distToPlayer > 1.35f && dot < c.minDot)
            {
                continue;
            }

            float score;
            if (c.isRaycastHit)
            {
                score = 100.0f - (c.raycastDistance * 3.0f) + c.priorityBonus;
            }
            else
            {
                float effDist = Mathf.Min(distToPlayer, distToCam);
                score = (dot * 10.0f) - (effDist * 1.6f) + c.priorityBonus;
            }

            if (score > bestScore)
            {
                bestScore = score;
                bestIdx = i;
            }
        }

        if (bestIdx >= 0)
        {
            Candidate winner = candidates[bestIdx];
            activeWinnerId = winner.id;
            player.ApplyFocusPrompt(winner.promptText);

            if (!IsConsumedThisFrame && Input.GetKeyDown(KeyCode.E) && winner.onInteract != null)
            {
                ConsumeThisFrame();
                winner.onInteract.Invoke();
            }
        }
        else
        {
            activeWinnerId = string.Empty;
        }

        candidates.Clear();
    }
}
