using UnityEngine;

/// <summary>
/// Personajning To'liq Ovoz Tizimi (Player Foley, Breathing & Surface Audio):
/// - Kema yog'och palubasi va kulba poli ustida: Aniq yog'och qadam tovushlari (Wood)
/// - Orol sohilida: Qum qadam tovushlari (Sand)
/// - Orol o'tloq va o'rmonida: Maysa qadam tovushlari (Grass)
/// - Tosh va qoya ustida: Tosh qadam tovushlari (Stone)
/// - Sayoz va chuqur suvda: Suv sachrash tovushlari (Water)
/// - Har qadam haqiqiy bosib o'tilgan masofaga (stride accumulator) sinxron chalinadi
/// - Sakraganda (Space) va qo'nganda: Haqiqiy odam ovozi + sirt zarbasi
/// - Uzoq yugurganda (Shift): Hansirab nafas olish (sprintFatigue)
/// - Barcha ovozlar IslandAssetRegistry orqali yuklanadi (.exe Build'da 100% ishlaydi!).
/// </summary>
public class PlayerSoundSystem : MonoBehaviour
{
    private AudioSource foleySource;
    private AudioSource stepSource;
    private AudioSource breathSource;

    private AudioClip[] woodSteps;
    private AudioClip[] sandSteps;
    private AudioClip[] grassSteps;
    private AudioClip[] waterSteps;
    private AudioClip[] stoneSteps;
    private AudioClip[] humanJumpClips;

    private AudioClip jumpClip;
    private AudioClip landClip;
    private AudioClip sprintBreathClip;
    private AudioClip hurtClip;
    private AudioClip eatClip;
    private AudioClip throwClip;

    private float strideAccum = 0f;
    private float stepCooldown = 0f;
    private float jumpVoiceCooldown = 0f;
    private float swimTimer = 0f;
    private float sprintFatigue = 0f;
    private bool wasStoppedMoving = true;
    private bool leftFoot = false;
    private bool breathPaused = false;

    private bool wasGrounded = true;
    private bool wasInWater = false;
    private float lastAirVerticalSpeed = 0f;
    private float airborneDuration = 0f;
    private int lastClipIndex = -1;

    public float SprintFatigue => sprintFatigue;

    void Awake()
    {
        AudioListener.pause = false;

        foleySource = gameObject.AddComponent<AudioSource>();
        foleySource.playOnAwake = false;
        foleySource.loop = false;
        foleySource.spatialBlend = 0f;
        foleySource.volume = 1.0f;

        stepSource = gameObject.AddComponent<AudioSource>();
        stepSource.playOnAwake = false;
        stepSource.loop = false;
        stepSource.spatialBlend = 0f;
        stepSource.volume = 1.0f;

        breathSource = gameObject.AddComponent<AudioSource>();
        breathSource.playOnAwake = false;
        breathSource.loop = true;
        breathSource.spatialBlend = 0f;
        breathSource.volume = 0f;

        LoadAllClips();
        if (sprintBreathClip != null) breathSource.clip = sprintBreathClip;
    }

    private void LoadAllClips()
    {
        woodSteps = new AudioClip[]
        {
            IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Step_Wood_1.ogg") ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Wood_1.wav"),
            IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Step_Wood_2.ogg") ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Wood_2.wav"),
            IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Step_Wood_3.ogg") ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Wood_3.wav"),
            IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Step_Wood_4.ogg") ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Wood_4.wav")
        };

        sandSteps = new AudioClip[]
        {
            IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Step_Sand_1.ogg") ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Sand_1.wav"),
            IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Step_Sand_2.ogg") ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Sand_2.wav"),
            IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Step_Sand_3.ogg") ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Sand_3.wav"),
            IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Step_Sand_4.ogg") ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Sand_4.wav")
        };

        grassSteps = new AudioClip[]
        {
            IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Step_Grass_1.ogg") ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Grass_1.wav"),
            IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Step_Grass_2.ogg") ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Grass_2.wav"),
            IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Step_Grass_3.ogg") ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Grass_3.wav"),
            IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Step_Grass_4.ogg") ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Grass_4.wav")
        };

        stoneSteps = new AudioClip[]
        {
            IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Step_Stone_1.ogg") ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Stone_1.wav"),
            IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Step_Stone_2.ogg") ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Stone_2.wav"),
            IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Step_Stone_3.ogg") ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Stone_3.wav"),
            IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Step_Stone_4.ogg") ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Stone_4.wav")
        };

        waterSteps = new AudioClip[]
        {
            IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Step_Water_1.ogg") ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Water_1.wav"),
            IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Step_Water_2.ogg") ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Water_2.wav"),
            IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_Step_Water_3.ogg") ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Footstep_Water_3.wav")
        };

        humanJumpClips = new AudioClip[]
        {
            IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_HumanJump_1.wav"),
            IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_HumanJump_2.wav")
        };

        jumpClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/JumpSound.wav");
        landClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/LandSound.wav");
        sprintBreathClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_SprintBreath.ogg")
                        ?? IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Player_SprintBreath.wav");
        hurtClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/PlayerHitSound.wav");
        eatClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_EatFish.ogg") ?? landClip;
        throwClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_SpearThrow.wav") ?? jumpClip;
    }

    public void UpdateMovementAudio(
        bool isGrounded,
        bool isMoving,
        bool isSprinting,
        bool isCrouching,
        bool isOnShipDeck,
        bool isInWater,
        bool isSwimming,
        float verticalVelocity,
        float horizDistanceMoved = -1f)
    {
        if (IslandDemoMenuManager.IsMenuOpen)
        {
            if (stepSource != null && stepSource.isPlaying)
            {
                stepSource.Stop();
            }
            if (breathSource != null && breathSource.isPlaying)
            {
                breathSource.Pause();
                breathPaused = true;
            }
            return;
        }

        float dt = Time.deltaTime;
        if (jumpVoiceCooldown > 0f) jumpVoiceCooldown -= dt;
        if (horizDistanceMoved < 0f)
        {
            float approxSpeed = isCrouching ? 2.2f : (isSprinting ? 8.5f : 4.5f);
            horizDistanceMoved = isMoving ? approxSpeed * dt : 0f;
        }

        // 1. Havodan yerga tushish yoki suvga sho'ng'ish:
        if (!isGrounded && !isSwimming)
        {
            airborneDuration += dt;
            if (verticalVelocity < lastAirVerticalSpeed)
            {
                lastAirVerticalSpeed = verticalVelocity;
            }
        }
        else if (isGrounded && !wasGrounded && airborneDuration > 0.14f)
        {
            PlayLand(Mathf.Abs(lastAirVerticalSpeed), isOnShipDeck, isInWater);
            airborneDuration = 0f;
            lastAirVerticalSpeed = 0f;
            strideAccum = 0f;
            stepCooldown = 0.22f;
        }
        else if (isGrounded)
        {
            airborneDuration = 0f;
            lastAirVerticalSpeed = 0f;
        }
        wasGrounded = isGrounded;

        if (isInWater && !wasInWater && airborneDuration > 0.10f)
        {
            PlayWaterSplash(0.85f);
            airborneDuration = 0f;
        }
        wasInWater = isInWater;

        // 2. Yugurish charchog'i va hansirab nafas olish (suvda suzganda ham asta tiklanadi):
        UpdateSprintFatigueAndBreathing(dt, isGrounded && !isSwimming, isMoving, isSprinting, horizDistanceMoved);

        // 3. Chuqur suvda suzish:
        if (isSwimming)
        {
            strideAccum = 0f;
            wasStoppedMoving = true;
            if (isMoving)
            {
                swimTimer -= dt;
                if (swimTimer <= 0f)
                {
                    swimTimer = 0.58f;
                    PlayWaterSplash(0.70f);
                }
            }
            else
            {
                swimTimer = Mathf.Min(swimTimer, 0.15f);
            }
            return;
        }

        // 4. Masofaga sinxronlashgan har bir qadam ovozi:
        if (stepCooldown > 0f) stepCooldown -= dt;

        bool actuallyMoving = (isGrounded || isInWater) && isMoving && horizDistanceMoved > 0.002f;
        if (actuallyMoving)
        {
            float strideLen = isInWater ? 1.65f : (isCrouching ? 1.45f : (isSprinting ? 2.85f : 2.15f));
            if (wasStoppedMoving)
            {
                strideAccum = Mathf.Max(strideAccum, strideLen * 0.55f);
                wasStoppedMoving = false;
            }

            strideAccum += Mathf.Min(horizDistanceMoved, strideLen * 0.9f);
            if (strideAccum >= strideLen && stepCooldown <= 0f)
            {
                strideAccum = Mathf.Min(strideAccum - strideLen, strideLen * 0.35f);
                stepCooldown = isCrouching ? 0.52f : (isSprinting ? 0.32f : 0.44f);
                leftFoot = !leftFoot;

                float vol = isInWater
                    ? 0.90f
                    : (isCrouching ? 0.48f : (isSprinting ? 1.0f : (isOnShipDeck ? 0.94f : 0.88f)));
                PlaySurfaceStep(isOnShipDeck, isInWater, vol, isSprinting);
            }
        }
        else
        {
            wasStoppedMoving = true;
            strideAccum = 0f;
        }
    }

    private void UpdateSprintFatigueAndBreathing(float dt, bool canSprint, bool isMoving, bool isSprinting, float horizDistanceMoved)
    {
        bool activeSprint = canSprint && isMoving && isSprinting && horizDistanceMoved > 0.002f;
        if (activeSprint)
        {
            // Faqat juda uzoq to'xtovsiz yugurgandan keyin (~22-25 soniya) hansirash boshlansin:
            sprintFatigue = Mathf.Clamp01(sprintFatigue + 0.032f * dt);
        }
        else
        {
            float recoverRate = (isMoving && horizDistanceMoved > 0.002f) ? 0.16f : 0.26f;
            sprintFatigue = Mathf.Clamp01(sprintFatigue - recoverRate * dt);
        }

        if (breathSource == null || breathSource.clip == null) return;

        FirstPersonPlayerController p = FirstPersonPlayerController.Instance;
        bool suppressed = (p != null && (p.isHeadUnderwater || p.isIntroCutsceneActive));

        float targetVol = 0f;
        float targetPitch = 1.0f;
        if (!suppressed && sprintFatigue >= 0.72f)
        {
            float t = Mathf.InverseLerp(0.72f, 1.0f, sprintFatigue);
            targetVol = Mathf.Lerp(0.15f, 0.75f, t) * IslandDemoMenuManager.SfxVolume;
            targetPitch = Mathf.Lerp(0.95f, 1.12f, t);
        }

        if (targetVol > 0.005f)
        {
            if (!breathSource.isPlaying)
            {
                if (breathPaused)
                {
                    breathSource.UnPause();
                    breathPaused = false;
                }
                else
                {
                    breathSource.Play();
                }
            }
            breathSource.pitch = Mathf.Lerp(breathSource.pitch, targetPitch, dt * 4f);
            breathSource.volume = Mathf.MoveTowards(breathSource.volume, targetVol, dt * 1.4f);
        }
        else
        {
            breathSource.volume = Mathf.MoveTowards(breathSource.volume, 0f, dt * 1.8f);
            if (breathSource.volume <= 0.01f && breathSource.isPlaying)
            {
                breathSource.volume = 0f;
                breathSource.Pause();
                breathPaused = true;
            }
        }
    }

    public void PlayJump(bool isOnShipDeck = false, bool isInWater = false)
    {
        if (foleySource == null) return;

        sprintFatigue = Mathf.Clamp01(sprintFatigue + 0.015f);

        // 1. Haqiqiy odam sakrash kuchanish ovozi (faqat bir marta, takrorlanmasin):
        if (jumpVoiceCooldown <= 0f)
        {
            AudioClip humanVoice = PickHumanJumpClip();
            if (humanVoice != null)
            {
                jumpVoiceCooldown = 0.25f;
                foleySource.pitch = Random.Range(0.94f, 1.08f);
                foleySource.PlayOneShot(humanVoice, 0.58f * IslandDemoMenuManager.SfxVolume);
            }
        }

        // 2. Sakrash effekti (qadam tovushi bilan qo'shilib ketmasligi uchun yakka ovoz):
        if (jumpClip != null)
        {
            foleySource.pitch = Random.Range(0.96f, 1.06f);
            foleySource.PlayOneShot(jumpClip, 0.35f * IslandDemoMenuManager.SfxVolume);
        }
    }

    public void PlayLand(float impactSpeed, bool isOnShipDeck, bool isInWater)
    {
        if (foleySource == null) return;
        float strength = Mathf.Clamp(impactSpeed / 9.5f, 0.45f, 1.0f);

        if (impactSpeed > 7.5f && landClip != null)
        {
            foleySource.pitch = Random.Range(0.90f, 1.05f);
            foleySource.PlayOneShot(landClip, 0.65f * strength * IslandDemoMenuManager.SfxVolume);
        }

        // Qo'ngan sirtga mos kuchli tovush (kema palubasi / qum / maysa / tosh / suv):
        PlaySurfaceStep(isOnShipDeck, isInWater, 0.92f * strength, true);

        // Faqat juda baland qoya/tomdan qattiq tushgandagina qisqa zarba ovozi:
        if (impactSpeed > 14.5f && hurtClip != null)
        {
            foleySource.pitch = Random.Range(0.92f, 1.04f);
            foleySource.PlayOneShot(hurtClip, 0.45f * IslandDemoMenuManager.SfxVolume);
        }
    }

    public void PlayHurt()
    {
        if (foleySource == null || hurtClip == null) return;
        foleySource.pitch = Random.Range(0.92f, 1.06f);
        foleySource.PlayOneShot(hurtClip, 0.95f * IslandDemoMenuManager.SfxVolume);
    }

    public void PlayWaterSplash(float volume)
    {
        if (foleySource == null || waterSteps == null || waterSteps.Length == 0) return;
        int idx = Random.Range(0, waterSteps.Length);
        AudioClip clip = waterSteps[idx];
        if (clip != null)
        {
            foleySource.pitch = Random.Range(0.88f, 1.12f);
            foleySource.PlayOneShot(clip, volume * IslandDemoMenuManager.SfxVolume);
        }
    }

    public void PlayThrow()
    {
        if (foleySource == null) return;
        foleySource.pitch = Random.Range(0.95f, 1.12f);
        AudioClip c = throwClip != null ? throwClip : jumpClip;
        if (c != null) foleySource.PlayOneShot(c, 0.75f * IslandDemoMenuManager.SfxVolume);
    }

    public void PlayEatFish()
    {
        if (foleySource == null) return;
        if (eatClip == null)
        {
            eatClip = IslandAssetRegistry.Load<AudioClip>("Assets/Audio/Real_EatFish.ogg") ?? landClip;
        }
        foleySource.pitch = Random.Range(0.94f, 1.06f);
        if (eatClip != null) foleySource.PlayOneShot(eatClip, 1.0f * IslandDemoMenuManager.SfxVolume);
    }

    private AudioClip PickHumanJumpClip()
    {
        if (humanJumpClips == null || humanJumpClips.Length == 0) return null;
        int start = Random.Range(0, humanJumpClips.Length);
        for (int i = 0; i < humanJumpClips.Length; i++)
        {
            AudioClip c = humanJumpClips[(start + i) % humanJumpClips.Length];
            if (c != null) return c;
        }
        return null;
    }

    private void PlaySurfaceStep(bool isOnShipDeck, bool isInWater, float volume, bool isHeavy)
    {
        AudioSource src = stepSource != null ? stepSource : foleySource;
        if (src == null) return;

        AudioClip[] bank = SelectSurfaceClips(isOnShipDeck, isInWater);
        if (bank == null || bank.Length == 0) return;

        int idx = Random.Range(0, bank.Length);
        if (bank.Length > 1 && idx == lastClipIndex)
        {
            idx = (idx + 1) % bank.Length;
        }
        lastClipIndex = idx;

        AudioClip clip = bank[idx];
        if (clip == null) return;

        float pMin = (bank == woodSteps) ? 0.90f : ((bank == stoneSteps) ? 0.94f : (isHeavy ? 0.88f : 0.94f));
        float pMax = (bank == woodSteps) ? 1.02f : (isHeavy ? 1.02f : 1.10f);
        float footBias = leftFoot ? -0.03f : 0.03f;
        src.Stop();
        src.clip = clip;
        src.volume = Mathf.Clamp01(volume * IslandDemoMenuManager.SfxVolume);
        src.pitch = Mathf.Clamp(Random.Range(pMin, pMax) + footBias, 0.78f, 1.25f);
        src.Play();
    }

    private AudioClip[] SelectSurfaceClips(bool isOnShipDeck, bool isInWater)
    {
        if (isInWater) return waterSteps;
        if (isOnShipDeck) return woodSteps;

        // O'yinchi o'z colliderini chetlab o'tib oyoq ostidagi haqiqiy sirtni aniqlash:
        RaycastHit[] hits = Physics.RaycastAll(transform.position + Vector3.up * 0.55f, Vector3.down, 1.85f, ~0, QueryTriggerInteraction.Ignore);
        RaycastHit bestHit = default;
        bool hasHit = false;
        float bestDist = float.MaxValue;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null) continue;
            if (col.transform == transform || col.transform.IsChildOf(transform)) continue;
            if (hits[i].distance < bestDist)
            {
                bestDist = hits[i].distance;
                bestHit = hits[i];
                hasHit = true;
            }
        }

        if (hasHit)
        {
            Transform hitTr = bestHit.collider.transform;
            string hitName = bestHit.collider.gameObject.name.ToLower();
            Transform rootTr = hitTr.root;
            string rootName = rootTr != null ? rootTr.name.ToLower() : "";

            // A) YOG'OCH TUZILMALAR (Kulba, uy poli, zinapoya, tom, kema qismlari):
            if (rootName.Contains("ship")
                || rootName.Contains("kema")
                || rootName.Contains("colonial")
                || hitName.Contains("floor")
                || hitName.Contains("stair")
                || hitName.Contains("wheel")
                || hitName.Contains("deck")
                || hitName.Contains("wood")
                || hitName.Contains("plank")
                || hitName.Contains("rail")
                || hitName.Contains("small_steps")
                || hitName.Contains("ship_body")
                || hitName.Contains("door")
                || hitName.Contains("hatch")
                || hitName.Contains("gangway")
                || hitName.Contains("trap")
                || hitName.Contains("sofa")
                || hitName.Contains("roof")
                || hitName.Contains("wall")
                || (IslandHermitCamp.Instance != null && IslandHermitCamp.Instance.IsPointInsideHouse(transform.position)))
            {
                return woodSteps;
            }

            // B) TOSH VA QOYALAR:
            if (hitName.Contains("rock")
                || hitName.Contains("stone")
                || hitName.Contains("tosh")
                || hitName.Contains("boulder")
                || hitName.Contains("cliff")
                || hitName.Contains("mountain")
                || hitName.Contains("qoya"))
            {
                return (stoneSteps != null && stoneSteps.Length > 0) ? stoneSteps : sandSteps;
            }

            // C) TERRAIN QATLAMINI TEKSHIRISH (Sand / Grass / Cliff):
            Terrain terrain = bestHit.collider.GetComponent<Terrain>();
            if (terrain != null && terrain.terrainData != null)
            {
                TerrainData td = terrain.terrainData;
                Vector3 tPos = terrain.transform.position;
                float normX = Mathf.Clamp01((bestHit.point.x - tPos.x) / td.size.x);
                float normZ = Mathf.Clamp01((bestHit.point.z - tPos.z) / td.size.z);
                int mapX = Mathf.Clamp((int)(normX * td.alphamapWidth), 0, td.alphamapWidth - 1);
                int mapZ = Mathf.Clamp((int)(normZ * td.alphamapHeight), 0, td.alphamapHeight - 1);

                float[,,] splats = td.GetAlphamaps(mapX, mapZ, 1, 1);
                int bestLayer = 0;
                float maxWeight = 0f;
                for (int l = 0; l < td.alphamapLayers; l++)
                {
                    if (splats[0, 0, l] > maxWeight)
                    {
                        maxWeight = splats[0, 0, l];
                        bestLayer = l;
                    }
                }

                if (bestLayer < td.terrainLayers.Length && td.terrainLayers[bestLayer] != null)
                {
                    string lName = td.terrainLayers[bestLayer].name.ToLower();
                    if (lName.Contains("cliff") || lName.Contains("rock") || lName.Contains("stone"))
                    {
                        return (stoneSteps != null && stoneSteps.Length > 0) ? stoneSteps : sandSteps;
                    }
                    if (lName.Contains("sand") || lName.Contains("beach") || lName.Contains("qum"))
                    {
                        return sandSteps;
                    }
                    if (lName.Contains("grass") || lName.Contains("dirt") || lName.Contains("soil") || lName.Contains("maysa"))
                    {
                        return grassSteps;
                    }
                }
            }

            // D) SOHIL QUMI (Balandlik va nom bo'yicha):
            if (bestHit.point.y < 4.5f || hitName.Contains("sand") || hitName.Contains("beach") || hitName.Contains("qum"))
            {
                return sandSteps;
            }

            // E) TOG' VA BALAND QOYALAR:
            if (bestHit.point.y > 18.0f)
            {
                return (stoneSteps != null && stoneSteps.Length > 0) ? stoneSteps : sandSteps;
            }

            // F) OROL YERI, MAYSA VA O'RMON:
            return grassSteps;
        }

        if (transform.position.y < 4.5f) return sandSteps;
        return grassSteps;
    }
}
