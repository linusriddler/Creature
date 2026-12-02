
using System.Collections;
using UnityEngine;

public enum BattleState
{
    START,
    PLAYERTURN,
    ENEMYTURN,
    BUSY,
    FORCEDSWITCH,
    WON,
    LOST,
    ESCAPED
}



public class BattleManager : MonoBehaviour
{
    public BattleState currentState;

    [Header("Combatants")]
    public ActiveCreature playerCreature;
    public ActiveCreature enemyCreature;

    [Header("Setup Templates")]
    public BaseCreatureData playerTemplate;

    [Header("Managers")]
    public SpawnManager spawnManager;

    [Header("Player Settings")]
    [Range(1, 100)]
    public int startingPlayerLevel = 5;

    [Header("Encounter Settings")]
    [Range(1, 100)]
    public int minimumEncounterLevel = 3;

    [Range(1, 100)]
    public int maximumEncounterLevel = 6;

    [Header("Combat Settings")]
    [Range(0f, 1f)]
    public float criticalHitChance = 0.05f;

    public float actionDelay = 0.6f;

    private int forcedSwitchIndex = -1;



    // The move chosen by the player for the current turn.
    private MoveData selectedPlayerMove;

    private void Start()
    {
        SetupBattle();
    }

    private enum PlayerActionChoice
    {
        None,
        Attack,
        Item,
        Switch,
        Run
    }

    private PlayerActionChoice pendingAction =
    PlayerActionChoice.None;

    private int pendingActionIndex = -1;
    private bool escapedBattle = false;





    private void SetupBattle()
    {
        currentState = BattleState.START;

        Debug.Log("--- BATTLE START ---");

        // Validate SpawnManager.
        if (spawnManager == null)
        {
            Debug.LogError("SpawnManager is missing!");
            enabled = false;
            return;
        }

        // Ensure a healthy team member is selected.
        if (GameSession.Instance != null)
        {
            if (!GameSession.Instance.SelectHealthyActiveCreature())
            {
                Debug.LogWarning(
                    "Cannot start battle: no healthy creatures!"
                );

                enabled = false;
                return;
            }
        }

        // STEP 1: Spawn the player's active creature.
        // This also loads their saved stats from GameSession.
        playerCreature = spawnManager.SpawnPlayerCreature(
            playerTemplate,
            startingPlayerLevel
        );

        if (playerCreature == null ||
            !playerCreature.IsInitialized)
        {
            Debug.LogError("Could not spawn player creature!");
            enabled = false;
            return;
        }

        if (playerCreature.IsFainted)
        {
            Debug.LogError("Active player creature has fainted!");
            enabled = false;
            return;
        }

        // STEP 2: Generate a random wild creature.
        int minLevel = Mathf.Clamp(
            minimumEncounterLevel,
            1,
            CombatBalance.MaxLevel
        );

        int maxLevel = Mathf.Clamp(
            maximumEncounterLevel,
            minLevel,
            CombatBalance.MaxLevel
        );

        enemyCreature = spawnManager.GenerateRandomEncounter(
            minLevel,
            maxLevel
        );

        if (enemyCreature == null ||
            !enemyCreature.IsInitialized)
        {
            Debug.LogError("Could not spawn enemy creature!");
            enabled = false;
            return;
        }

        // STEP 3: Verify both creatures have moves.
        if (!HasUsableMoves(playerCreature) ||
            !HasUsableMoves(enemyCreature))
        {
            Debug.LogError(
                "One or both creatures have no usable moves!"
            );
            enabled = false;
            return;
        }

        // STEP 4: Display information.
        Debug.Log(
            $"{playerCreature.baseData.speciesName} " +
            $"(Level {playerCreature.currentLevel}) " +
            $"VS Wild {enemyCreature.baseData.speciesName} " +
            $"(Level {enemyCreature.currentLevel})"
        );

        // STEP 5: Start combat.
        StartCoroutine(BattleLoop());
    }


    private bool HasUsableMoves(ActiveCreature creature)
    {
        if (creature.activeMoves == null)
            return false;

        foreach (MoveData move in creature.activeMoves)
        {
            if (move != null)
                return true;
        }

        return false;
    }

    private bool BothCreaturesAlive()
    {
        return !playerCreature.IsFainted && !enemyCreature.IsFainted;
    }



    private IEnumerator BattleLoop()
    {
        escapedBattle = false;

        while (!escapedBattle &&
               enemyCreature != null &&
               !enemyCreature.IsFainted)
        {
            if (playerCreature == null)
                break;

            // Handle any player fainting before this round.
            if (playerCreature.IsFainted)
            {
                yield return HandlePlayerFaint();

                if (playerCreature == null ||
                    playerCreature.IsFainted)
                    break;
            }

            // Determine normal turn order for this round.
            bool playerFirst =
                playerCreature.speed > enemyCreature.speed ||
                (playerCreature.speed == enemyCreature.speed &&
                 Random.value < 0.5f);

            if (playerFirst)
            {
                // PLAYER ACTS FIRST
                yield return PlayerAction();

                if (escapedBattle || enemyCreature.IsFainted)
                    break;

                // Enemy gets its normal action.
                yield return EnemyAction();

                // If the enemy knocks out our creature,
                // switch without granting another enemy action.
                if (playerCreature.IsFainted)
                {
                    yield return HandlePlayerFaint();

                    if (playerCreature.IsFainted)
                        break;
                }
            }
            else
            {
                // ENEMY ACTS FIRST
                yield return EnemyAction();

                if (playerCreature.IsFainted)
                {
                    yield return HandlePlayerFaint();

                    if (playerCreature.IsFainted)
                        break;
                }

                // The player still gets their action after
                // a forced switch.
                yield return PlayerAction();

                if (escapedBattle || enemyCreature.IsFainted)
                    break;
            }
        }

        if (!escapedBattle)
            EndBattle();
    }




    private IEnumerator PlayerAction()
    {
        pendingAction = PlayerActionChoice.None;
        pendingActionIndex = -1;

        currentState = BattleState.PLAYERTURN;

        Debug.Log("Choose an action!");

        // Wait for the player to use one of the UI options.
        yield return new WaitUntil(
            () => pendingAction != PlayerActionChoice.None
        );

        currentState = BattleState.BUSY;

        switch (pendingAction)
        {
            case PlayerActionChoice.Attack:
                {
                    MoveData move =
                        playerCreature.activeMoves[pendingActionIndex];

                    yield return ExecuteMove(
                        playerCreature,
                        enemyCreature,
                        move
                    );

                    break;
                }

            case PlayerActionChoice.Item:
                {
                    GameSession session = GameSession.Instance;

                    int healAmount;

                    if (pendingActionIndex == 0)
                    {
                        session.potionCount--;
                        healAmount = 20;
                    }
                    else
                    {
                        session.superPotionCount--;
                        healAmount = 50;
                    }

                    playerCreature.Heal(healAmount);

                    Debug.Log(
                        $"Used a healing item! " +
                        $"HP: {playerCreature.currentHp}/{playerCreature.maxHP}"
                    );

                    yield return new WaitForSeconds(actionDelay);
                    break;
                }


            case PlayerActionChoice.Switch:
                {
                    yield return SwitchToTeamMember(pendingActionIndex);
                    break;
                }


            case PlayerActionChoice.Run:
                {
                    escapedBattle = true;
                    currentState = BattleState.ESCAPED;

                    Debug.Log("Successfully escaped the battle!");

                    yield return new WaitForSeconds(actionDelay);

                    if (GameSession.Instance != null)
                    {
                        GameSession.Instance.SaveActiveCreature(
                            playerCreature
                        );

                        GameSession.Instance.ReturnToOverworld();
                    }

                    break;
                }
        }
    }


    private IEnumerator EnemyAction()
    {
        currentState = BattleState.ENEMYTURN;

        Debug.Log(
            $"{enemyCreature.baseData.speciesName} is choosing a move..."
        );

        yield return new WaitForSeconds(actionDelay);

        // Basic AI: randomly choose an available move.
        int index = Random.Range(
            0,
            enemyCreature.activeMoves.Count
        );

        MoveData chosenMove = enemyCreature.activeMoves[index];

        yield return ExecuteMove(
            enemyCreature,
            playerCreature,
            chosenMove
        );
    }



    private IEnumerator ExecuteMove(
        ActiveCreature attacker,
        ActiveCreature defender,
        MoveData move)
    {
        currentState = BattleState.BUSY;

        Debug.Log(
            $"{attacker.baseData.speciesName} used {move.moveName}!"
        );

        yield return new WaitForSeconds(0.25f);

        // STEP 1: ACCURACY CHECK
        int accuracyRoll = Random.Range(0, 100);

        if (accuracyRoll >= move.accuracy)
        {
            Debug.Log($"{move.moveName} missed!");

            yield return new WaitForSeconds(actionDelay);
            yield break;
        }

        // STEP 2: DODGE CHECK
        float dodgeChance = CombatBalance.CalculateDodgeChance(
            attacker.speed,
            defender.speed
        );

        if (Random.value < dodgeChance)
        {
            Debug.Log(
                $"<color=cyan>{defender.baseData.speciesName} " +
                $"dodged the attack!</color>"
            );

            yield return new WaitForSeconds(actionDelay);
            yield break;
        }

        // STEP 3: DETERMINE OFFENSIVE STAT
        int offensiveStat;

        if (move.offensiveStat == MoveOffenseStat.Defense)
        {
            offensiveStat = Mathf.RoundToInt(attacker.defense);
        }
        else
        {
            offensiveStat = attacker.attack;
        }

        // STEP 4: CRITICAL HIT CHECK
        bool isCritical = Random.value < criticalHitChance;

        // STEP 5: CALCULATE DAMAGE
        int damage = CombatBalance.CalculateDamage(
            attacker.currentLevel,
            offensiveStat,
            defender.defense,
            move.power,
            isCritical
        );

        if (isCritical)
        {
            Debug.Log("<color=yellow>Critical hit!</color>");
        }

        // STEP 6: APPLY DAMAGE
        defender.TakeDamage(damage);

        yield return new WaitForSeconds(actionDelay);
    }


    // This method can also be called from future UI buttons.

    public void SelectMove(int index)
    {
        if (currentState != BattleState.PLAYERTURN)
            return;

        if (index < 0 ||
            index >= playerCreature.activeMoves.Count ||
            playerCreature.activeMoves[index] == null)
            return;

        pendingActionIndex = index;
        pendingAction = PlayerActionChoice.Attack;

        currentState = BattleState.BUSY;
    }

    public void SelectRun()
    {
        if (currentState != BattleState.PLAYERTURN)
            return;

        pendingAction = PlayerActionChoice.Run;
        currentState = BattleState.BUSY;
    }

    public void SelectItem(int itemIndex)
    {
        if (currentState != BattleState.PLAYERTURN)
            return;

        GameSession session = GameSession.Instance;

        if (session == null)
            return;

        if (playerCreature.IsFainted ||
            playerCreature.currentHp >= playerCreature.maxHP)
            return;

        if (itemIndex == 0 && session.potionCount <= 0)
            return;

        if (itemIndex == 1 && session.superPotionCount <= 0)
            return;

        if (itemIndex < 0 || itemIndex > 1)
            return;

        pendingActionIndex = itemIndex;
        pendingAction = PlayerActionChoice.Item;

        currentState = BattleState.BUSY;
    }


    public void SelectSwitch(int teamIndex)
    {
        bool isForcedSwitch =
            currentState == BattleState.FORCEDSWITCH;

        bool isNormalSwitch =
            currentState == BattleState.PLAYERTURN;

        if (!isForcedSwitch && !isNormalSwitch)
            return;

        if (!CanSwitchTo(teamIndex))
        {
            Debug.LogWarning(
                "Cannot switch to this creature!"
            );
            return;
        }

        if (isForcedSwitch)
        {
            // The fainting coroutine is already waiting for
            // a replacement. Do not queue a normal turn action.
            forcedSwitchIndex = teamIndex;

            currentState = BattleState.BUSY;

            Debug.Log("Forced switch selected.");
            return;
        }

        // Voluntary switching still consumes an action.
        pendingActionIndex = teamIndex;
        pendingAction = PlayerActionChoice.Switch;

        currentState = BattleState.BUSY;
    }



    private void Update()
    {
        if (currentState != BattleState.PLAYERTURN)
            return;

        if (Input.GetKeyDown(KeyCode.Alpha1) ||
            Input.GetKeyDown(KeyCode.Space))
        {
            SelectMove(0);
        }
        else if (Input.GetKeyDown(KeyCode.Alpha2))
        {
            SelectMove(1);
        }
        else if (Input.GetKeyDown(KeyCode.Alpha3))
        {
            SelectMove(2);
        }
        else if (Input.GetKeyDown(KeyCode.Alpha4))
        {
            SelectMove(3);
        }
    }

    private void EndBattle()
    {
        bool playerWon =
            !playerCreature.IsFainted && enemyCreature.IsFainted;

        if (playerWon)
        {
            currentState = BattleState.WON;

            Debug.Log("Player won the battle!");

            int reward = CombatBalance.ExperienceReward(
                enemyCreature.currentLevel
            );

            Debug.Log($"Gained {reward} EXP!");

            playerCreature.GainExperience(reward);
        }
        else
        {
            currentState = BattleState.LOST;

            Debug.Log("Player lost the battle!  All creatures have fainted.");
        }

        // Save updated progress to the persistent team.
        if (GameSession.Instance != null)
        {
            GameSession.Instance.SaveActiveCreature(playerCreature);

            StartCoroutine(ReturnAfterBattle());
        }
    }

    private IEnumerator ReturnAfterBattle()
    {
        yield return new WaitForSecondsRealtime(2f);

        GameSession.Instance.ReturnToOverworld();
    }


    private bool CanSwitchTo(int index)
    {
        GameSession session = GameSession.Instance;

        if (session == null || session.team == null)
            return false;

        if (index < 0 || index >= session.team.Count)
            return false;

        // Cannot switch to the creature already in battle.
        if (index == session.activeCreatureIndex)
            return false;

        CreatureInstanceData creature = session.team[index];

        return creature != null &&
               creature.species != null &&
               creature.species.creaturePrefab != null &&
               creature.currentHP > 0;
    }

    private bool HasAvailableReplacement()
    {
        GameSession session = GameSession.Instance;

        if (session == null)
            return false;

        for (int i = 0; i < session.team.Count; i++)
        {
            if (CanSwitchTo(i))
                return true;
        }

        return false;
    }


    private IEnumerator SwitchToTeamMember(int teamIndex)
    {
        GameSession session = GameSession.Instance;

        if (!CanSwitchTo(teamIndex))
        {
            Debug.LogWarning("Invalid creature switch!");
            yield break;
        }

        ActiveCreature outgoingCreature = playerCreature;
        int previousIndex = session.activeCreatureIndex;

        // Save the outgoing creature, including its HP.
        session.SaveActiveCreature(outgoingCreature);

        // Select the incoming creature.
        session.activeCreatureIndex = teamIndex;

        // Spawn the correct prefab with saved stats.
        ActiveCreature incomingCreature =
            spawnManager.SpawnPlayerCreature(
                playerTemplate,
                startingPlayerLevel
            );

        if (incomingCreature == null ||
            !incomingCreature.IsInitialized ||
            incomingCreature.IsFainted)
        {
            // Restore the previous selection if spawning fails.
            session.activeCreatureIndex = previousIndex;

            if (incomingCreature != null)
                Destroy(incomingCreature.gameObject);

            Debug.LogError("Failed to spawn replacement creature!");
            yield break;
        }

        // Switch the active battle reference.
        playerCreature = incomingCreature;

        // Remove the outgoing physical model.
        if (outgoingCreature != null)
            Destroy(outgoingCreature.gameObject);

        Debug.Log(
            $"Go, {playerCreature.baseData.speciesName}!"
        );

        yield return new WaitForSeconds(actionDelay);
    }


    private IEnumerator HandlePlayerFaint()
    {
        if (playerCreature == null || !playerCreature.IsFainted)
            yield break;

        Debug.Log(
            $"{playerCreature.baseData.speciesName} has fainted!"
        );

        GameSession session = GameSession.Instance;

        // Save the fainted creature's HP as zero.
        if (session != null)
            session.SaveActiveCreature(playerCreature);

        // No available replacements means the battle is lost.
        if (!HasAvailableReplacement())
        {
            Debug.Log("No healthy teammates remain!");
            yield break;
        }

        // Keep requesting a replacement until one successfully spawns.
        while (playerCreature != null && playerCreature.IsFainted)
        {
            forcedSwitchIndex = -1;
            currentState = BattleState.FORCEDSWITCH;

            Debug.Log(
                "Choose a healthy creature to continue the battle!"
            );

            // Pause here until the player selects a replacement.
            yield return new WaitUntil(
                () => forcedSwitchIndex >= 0
            );

            currentState = BattleState.BUSY;

            yield return SwitchToTeamMember(forcedSwitchIndex);

            // If spawning failed, the loop will reopen Team.
        }
    }




}


