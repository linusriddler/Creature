

using UnityEngine;
using System.Collections.Generic;

public class SpawnManager : MonoBehaviour
{
    [Header("Encounter Pool")]
    public List<BaseCreatureData> encounterPool =
        new List<BaseCreatureData>();

    [Header("Spawn Points")]
    public Transform playerSpawnLocation;
    public Transform enemySpawnLocation;

    // SHARED SPAWN FUNCTION
    private ActiveCreature CreateCreature(BaseCreatureData species, Transform spawnPoint,string namePrefix)
    {
        if (species == null || spawnPoint == null)
        {
            Debug.LogError("Missing species or spawn point!");
            return null;
        }

        if (species.creaturePrefab == null)
        {
            Debug.LogError(
                $"No prefab assigned for {species.speciesName}!"
            );
            return null;
        }

        // Spawn point determines the arena orientation.
        // Species rotation corrects the prefab's own orientation.
        Quaternion finalRotation =
            spawnPoint.rotation *
            Quaternion.Euler(species.spawnRotation);

        GameObject creatureObject = Instantiate(
            species.creaturePrefab,
            spawnPoint.position,
            finalRotation
        );

        creatureObject.name =
            $"{namePrefix}_{species.speciesName}";

        ActiveCreature creature =
            creatureObject.GetComponent<ActiveCreature>();

        if (creature == null)
        {
            creature =
                creatureObject.AddComponent<ActiveCreature>();
        }

        return creature;
    }

    // SPAWN PLAYER CREATURE
    public ActiveCreature SpawnPlayerCreature(BaseCreatureData fallbackSpecies, int fallbackLevel)
    {
        GameSession session = GameSession.Instance;

        // Normal gameplay: retrieve the owned creature.
        if (session != null)
        {
            CreatureInstanceData savedCreature =
                session.GetActiveCreature();

            if (savedCreature == null ||
                savedCreature.species == null)
            {
                Debug.LogError("No active creature saved in GameSession!");
                return null;
            }

            ActiveCreature creature = CreateCreature( savedCreature.species, playerSpawnLocation, "Player" );

            if (creature == null)
                return null;

            // Restore level, health, XP and known moves.
            if (!session.LoadActiveCreature(creature))
            {
                Destroy(creature.gameObject);
                return null;
            }

            Debug.Log($"Spawned player's {creature.baseData.speciesName} " + $"at Level {creature.currentLevel}!");

            return creature;
        }

        // Fallback when directly testing a battle scene.
        ActiveCreature testCreature = CreateCreature(
            fallbackSpecies,
            playerSpawnLocation,
            "Player"
        );

        if (testCreature != null)
        {
            testCreature.Initialize(
                fallbackSpecies,
                fallbackLevel
            );
        }

        return testCreature;
    }

    // SPAWN RANDOM ENEMY
    public ActiveCreature GenerateRandomEncounter(
        int minLevel,
        int maxLevel)
    {
        List<BaseCreatureData> validPool =
            encounterPool.FindAll(
                species => species != null &&
                species.creaturePrefab != null
            );

        if (validPool.Count == 0)
        {
            Debug.LogError(
                "No valid enemy prefabs in encounter pool!"
            );
            return null;
        }

        BaseCreatureData chosenSpecies =
            validPool[Random.Range(0, validPool.Count)];

        int minimum = Mathf.Clamp(
            minLevel, 1, CombatBalance.MaxLevel
        );

        int maximum = Mathf.Clamp(
            maxLevel, minimum, CombatBalance.MaxLevel
        );

        int level = Random.Range(minimum, maximum + 1);

        ActiveCreature enemy = CreateCreature(
            chosenSpecies,
            enemySpawnLocation,
            "Wild"
        );

        if (enemy != null)
        {
            enemy.Initialize(chosenSpecies, level);

            Debug.Log(
                $"Wild Level {level} " +
                $"{chosenSpecies.speciesName} appeared!"
            );
        }

        return enemy;
    }
}
