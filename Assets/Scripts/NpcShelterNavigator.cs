using System.Collections.Generic;
using UnityEngine;

public enum NpcShelterPhase
{
    Outside,
    ApproachingDoorOutside,
    CrossingDoorIn,
    InsideHouse,
    ApproachingDoorInside,
    CrossingDoorOut
}

public class NpcShelterTarget
{
    public bool isValid;
    public bool isPlayerHouse;
    public Vector3 outsideDoor;
    public Vector3 doorThreshold;
    public Vector3 insideEntry;
    public float floorY;
    public BuiltInteractiveDoor doorComponent;
    public BuiltStructurePiece ownerPiece;
    public Transform houseRoot;
    public readonly List<Vector3> interiorWalkPoints = new List<Vector3>(8);

    public bool IsStillValid()
    {
        if (!isValid) return false;
        if (isPlayerHouse)
        {
            return ownerPiece != null && IslandBaseBuildingSystem.Instance != null;
        }
        return houseRoot != null && IslandHermitCamp.Instance != null;
    }

    public bool IsSameShelter(NpcShelterTarget other)
    {
        if (other == null || !other.isValid || !isValid) return false;
        if (isPlayerHouse != other.isPlayerHouse) return false;
        if (isPlayerHouse) return ownerPiece == other.ownerPiece;
        return houseRoot == other.houseRoot;
    }

    public bool ContainsWorldPoint(Vector3 worldPos)
    {
        if (isPlayerHouse)
        {
            return IslandBaseBuildingSystem.Instance != null &&
                   IslandBaseBuildingSystem.Instance.TryGetFloorHeightAt(worldPos, out _);
        }
        return IslandHermitCamp.Instance != null &&
               IslandHermitCamp.Instance.IsPointInsideHouse(worldPos);
    }
}

/// <summary>
/// Chol va sodiq it uchun uyga eshik orqali bexato kirish/chiqish va yog'och pol ustida yurish navigatori.
/// </summary>
public static class NpcShelterNavigator
{
    public static bool IsBadWeather()
    {
        if (IslandWeatherSystem.Instance == null) return false;
        return IslandWeatherSystem.Instance.IsRaining ||
               IslandWeatherSystem.Instance.CurrentWeather == IslandWeatherSystem.WeatherType.Rain ||
               IslandWeatherSystem.Instance.CurrentWeather == IslandWeatherSystem.WeatherType.Storm;
    }

    public static int CountNearbyMonsters(Vector3 npcPos, Vector3 campPos, float radius = 18f)
    {
        float radSq = radius * radius;
        int count = 0;
        var monsters = IslandMonsterAI.AllActiveMonsters;
        for (int i = 0; i < monsters.Count; i++)
        {
            IslandMonsterAI m = monsters[i];
            if (m == null || !m.IsActiveAndVisible) continue;
            Vector3 mp = m.transform.position;
            float dNpc = (mp - npcPos).sqrMagnitude;
            float dCamp = (mp - campPos).sqrMagnitude;
            if (dNpc <= radSq || dCamp <= radSq)
            {
                count++;
            }
        }
        return count;
    }

    public static bool HasNearbyMonsterThreat(Vector3 npcPos, Vector3 campPos, float radius = 34f)
    {
        return CountNearbyMonsters(npcPos, campPos, radius) > 0;
    }

    public static bool TryBuildHermitCabinShelter(bool isDog, out NpcShelterTarget target)
    {
        target = null;
        if (IslandHermitCamp.Instance == null || IslandHermitCamp.Instance.houseTransform == null)
            return false;

        Transform houseTr = IslandHermitCamp.Instance.houseTransform;
        float floorWorldY = houseTr.TransformPoint(new Vector3(-1.5f, 0.34f, 0.2f)).y;

        Vector3 outDoor = houseTr.TransformPoint(new Vector3(-2.63f, 0.0f, 4.45f));
        Terrain t = Terrain.activeTerrain;
        if (t != null)
        {
            outDoor.y = t.SampleHeight(outDoor) + t.transform.position.y;
        }

        target = new NpcShelterTarget
        {
            isValid = true,
            isPlayerHouse = false,
            houseRoot = houseTr,
            outsideDoor = outDoor,
            doorThreshold = houseTr.TransformPoint(new Vector3(-2.63f, 0.34f, 2.55f)),
            insideEntry = houseTr.TransformPoint(new Vector3(-2.63f, 0.34f, 1.35f)),
            floorY = floorWorldY,
            doorComponent = null,
            ownerPiece = null
        };

        if (!isDog)
        {
            target.interiorWalkPoints.Add(houseTr.TransformPoint(new Vector3(-1.60f, 0.34f, 0.45f)));
            target.interiorWalkPoints.Add(houseTr.TransformPoint(new Vector3(-0.35f, 0.34f, 0.75f)));
            target.interiorWalkPoints.Add(houseTr.TransformPoint(new Vector3(-2.20f, 0.34f, -0.45f)));
        }
        else
        {
            target.interiorWalkPoints.Add(houseTr.TransformPoint(new Vector3(-3.00f, 0.34f, 0.65f)));
            target.interiorWalkPoints.Add(houseTr.TransformPoint(new Vector3(-1.25f, 0.34f, -0.50f)));
            target.interiorWalkPoints.Add(houseTr.TransformPoint(new Vector3(-0.55f, 0.34f, 0.10f)));
        }

        return true;
    }

    public static Vector3 GetCabinApproachPoint(Vector3 npcPos, NpcShelterTarget shelter)
    {
        if (shelter == null || shelter.isPlayerHouse || shelter.houseRoot == null)
        {
            return (shelter != null) ? shelter.outsideDoor : npcPos;
        }

        Transform houseTr = shelter.houseRoot;
        Vector3 local = houseTr.InverseTransformPoint(npcPos);
        if (local.z < 2.2f)
        {
            float cornerX = (local.x < -1.5f) ? -5.6f : 2.6f;
            Vector3 corner = houseTr.TransformPoint(new Vector3(cornerX, 0f, 3.8f));
            Terrain t = Terrain.activeTerrain;
            if (t != null)
            {
                corner.y = t.SampleHeight(corner) + t.transform.position.y;
            }
            return corner;
        }

        return shelter.outsideDoor;
    }

    public static bool TrySelectBestShelter(Vector3 npcPos, Vector3 playerPos, bool isDog, out NpcShelterTarget target, out bool shouldStayInside)
    {
        target = null;
        shouldStayInside = false;

        Vector3 campPos = (IslandHermitCamp.Instance != null) ? IslandHermitCamp.Instance.transform.position : npcPos;
        bool badWeather = IsBadWeather();
        bool isBloodMoon = IslandSurvivalVitals.IsBloodMoonActive;
        bool isNight = (DayNightAtmosphereController.Instance != null && DayNightAtmosphereController.Instance.IsNight);
        int closeMonsters = CountNearbyMonsters(npcPos, campPos, 18f);
        bool heavyThreat = isBloodMoon || (isNight && closeMonsters >= 2);

        NpcShelterTarget playerShelter = null;
        bool hasPlayerHouse = (IslandBaseBuildingSystem.Instance != null &&
                               IslandBaseBuildingSystem.Instance.TryFindBestPlayerHouseShelter(npcPos, playerPos, 62f, isDog, out playerShelter));

        if (hasPlayerHouse && playerShelter != null)
        {
            bool playerAtBuiltHouse = playerShelter.ContainsWorldPoint(playerPos) ||
                                      Vector3.Distance(playerPos, playerShelter.doorThreshold) <= 15.0f;

            if (isDog && playerAtBuiltHouse)
            {
                target = playerShelter;
                shouldStayInside = true;
                return true;
            }

            if (badWeather || heavyThreat)
            {
                bool hasCabin = TryBuildHermitCabinShelter(isDog, out NpcShelterTarget cabinTarget);
                if (!hasCabin || Vector3.Distance(npcPos, playerShelter.doorThreshold) <= Vector3.Distance(npcPos, cabinTarget.doorThreshold))
                {
                    target = playerShelter;
                    shouldStayInside = true;
                    return true;
                }
                target = cabinTarget;
                shouldStayInside = true;
                return true;
            }
        }

        if (badWeather || heavyThreat)
        {
            if (TryBuildHermitCabinShelter(isDog, out NpcShelterTarget cabinTarget))
            {
                target = cabinTarget;
                shouldStayInside = true;
                return true;
            }
        }

        return false;
    }

    public static bool ShouldIgnoreObstacleCollider(Collider c, Transform selfRoot)
    {
        if (c == null) return true;
        if (c is TerrainCollider) return true;
        if (selfRoot != null && (c.transform == selfRoot || c.transform.IsChildOf(selfRoot))) return true;
        if (c.CompareTag("Player")) return true;
        if (c.GetComponentInParent<IslandMonsterAI>() != null) return true;
        if (c.GetComponentInParent<HermitAutonomousAI>() != null) return true;
        if (c.GetComponentInParent<HermitCompanionDog>() != null) return true;
        if (c.GetComponentInParent<Campfire>() != null) return true;

        string low = c.gameObject.name.ToLower();
        if (low.Contains("ramp") || low.Contains("steps") || low.Contains("deck") || low.Contains("half_slab") ||
            low.Contains("floor") || low.Contains("plank") || low.Contains("stair") || low.Contains("roof") ||
            low.Contains("ceiling") || low.Contains("threshold") || low.Contains("door_frame") ||
            low.Contains("campfire") || low.Contains("grass") || low.Contains("flower"))
        {
            return true;
        }

        BuiltStructurePiece piece = c.GetComponentInParent<BuiltStructurePiece>();
        if (piece != null && (piece.pieceType == IslandBaseBuildingSystem.PieceType.Foundation ||
                              piece.pieceType == IslandBaseBuildingSystem.PieceType.HalfFloor))
        {
            return true;
        }

        BuiltInteractiveDoor door = c.GetComponentInParent<BuiltInteractiveDoor>();
        if (door != null && door.IsOpenForPass)
        {
            return true;
        }

        return false;
    }

    public static bool IsSolidBlockingHit(RaycastHit hit, Vector3 origin, Transform selfRoot, float stepClearance = 0.38f)
    {
        if (ShouldIgnoreObstacleCollider(hit.collider, selfRoot)) return false;
        if (hit.normal.y > 0.52f) return false;
        if (hit.point.y < origin.y + stepClearance) return false;
        return true;
    }

    public static Vector3 ComputeSmartMoveDirection(
        Vector3 origin,
        Vector3 desiredDir,
        float checkDist,
        float capsuleRadius,
        float bottomHeight,
        float topHeight,
        Transform selfRoot,
        ref int turnBias)
    {
        desiredDir.y = 0f;
        if (desiredDir.sqrMagnitude < 0.0001f) return Vector3.zero;
        desiredDir.Normalize();

        if (turnBias == 0) turnBias = 1;
        float b = turnBias;
        float[] testAngles = new float[]
        {
            0f,
            25f * b, -25f * b,
            55f * b, -55f * b,
            85f * b, -85f * b,
            115f * b, -115f * b,
            145f * b, -145f * b,
            180f
        };

        Vector3 p1 = origin + Vector3.up * bottomHeight;
        Vector3 p2 = origin + Vector3.up * topHeight;

        for (int i = 0; i < testAngles.Length; i++)
        {
            float ang = testAngles[i];
            Vector3 cand = (i == 0) ? desiredDir : (Quaternion.Euler(0f, ang, 0f) * desiredDir);
            RaycastHit[] hits = Physics.CapsuleCastAll(p1, p2, capsuleRadius, cand, checkDist, ~0, QueryTriggerInteraction.Ignore);
            bool blocked = false;
            for (int h = 0; h < hits.Length; h++)
            {
                if (IsSolidBlockingHit(hits[h], origin, selfRoot))
                {
                    blocked = true;
                    break;
                }
            }
            if (!blocked)
            {
                if (i > 0 && Mathf.Abs(ang) < 170f)
                {
                    turnBias = (ang >= 0f) ? 1 : -1;
                }
                return cand;
            }
        }

        return Vector3.zero;
    }

    public static float SampleWalkableSurfaceY(Vector3 pos, Transform selfRoot, float currentY)
    {
        float rayStartY = currentY + 1.15f;
        Ray ray = new Ray(new Vector3(pos.x, rayStartY, pos.z), Vector3.down);
        RaycastHit[] hits = Physics.RaycastAll(ray, 2.6f, ~0, QueryTriggerInteraction.Ignore);

        bool foundHit = false;
        float bestY = float.NegativeInfinity;
        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit h = hits[i];
            Collider c = h.collider;
            if (c == null) continue;
            if (selfRoot != null && (c.transform == selfRoot || c.transform.IsChildOf(selfRoot))) continue;
            if (c.CompareTag("Player")) continue;
            if (c.GetComponentInParent<IslandMonsterAI>() != null) continue;
            if (c.GetComponentInParent<HermitAutonomousAI>() != null) continue;
            if (c.GetComponentInParent<HermitCompanionDog>() != null) continue;
            if (h.normal.y < 0.55f) continue;
            if (h.point.y > currentY + 0.85f) continue;

            if (!foundHit || h.point.y > bestY)
            {
                bestY = h.point.y;
                foundHit = true;
            }
        }

        if (IslandHermitCamp.Instance != null && IslandHermitCamp.Instance.TryGetCabinFloorY(pos, out float cabinY))
        {
            if (Mathf.Abs(cabinY - currentY) <= 1.25f && (!foundHit || cabinY > bestY))
            {
                bestY = cabinY;
                foundHit = true;
            }
        }

        if (IslandBaseBuildingSystem.Instance != null && IslandBaseBuildingSystem.Instance.TryGetFloorHeightAt(new Vector3(pos.x, currentY, pos.z), out float builtFloorY))
        {
            if (Mathf.Abs(builtFloorY - currentY) <= 1.25f && (!foundHit || builtFloorY > bestY))
            {
                bestY = builtFloorY;
                foundHit = true;
            }
        }

        if (foundHit) return bestY;

        Terrain t = Terrain.activeTerrain;
        if (t != null)
        {
            return t.SampleHeight(pos) + t.transform.position.y;
        }
        return pos.y;
    }
}
