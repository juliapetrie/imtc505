using System;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Sequential NPC quest manager. Press F to simulate a finished handshake.
public class NPCManager : MonoBehaviour
{
    [Header("Assign in Inspector")]
    public Transform player;
    [SerializeField] private Transform handshakePoint;
    public List<NPCController> npcs = new List<NPCController>();
    [Tooltip("Reveal NPCs in list order. Earlier NPCs keep roaming.")]
    [SerializeField] private CampusProgress campusProgress;
    [Header("Final memory return")]
    [SerializeField] private NPCController finalNpcPrefab;
    [SerializeField] private Julia.Scripts.VRHandshake finalCharacter;
    [SerializeField, Min(1)] private int requiredGlowingObjects = 2;
    private readonly HashSet<AfterglowSparkle> touchedProps = new();
    private NPCController finalNpc;
    private float nextSpawnAttempt;
    public bool enableKeyboardTest = true;

    public NPCController CurrentTarget { get; private set; }
    public int CompletedCount { get; private set; }

    // Teammate may also subscribe here instead of subscribing to each NPC.
    public event Action<NPCController> OnInteractionReady;
    public event Action<NPCController> OnTargetChanged;
    public event Action OnAllCompleted;

    private int nextIndex;

    private void Start()
    {
        if (player == null)
        {
            Debug.LogError("NPCManager: assign the Player_Test transform in the Inspector.", this);
            enabled = false;
            return;
        }

        foreach (NPCController npc in npcs)
        {
            if (npc == null) continue;
            npc.Configure(player, false);
            npc.AttachCharacter(handshakePoint, () =>
            {
                if (CurrentTarget == npc) CompleteCurrentInteraction();
            });
            npc.OnInteractionReady += HandleNPCReady;
        }
        if (campusProgress)
        {
            campusProgress.OnStageRevealed += ShowCampusStage;
            AfterglowSparkle.ObjectTouched += CountFinalTouch;
            ShowCampusStage(campusProgress.RevealedStage);
        }
        else ActivateNextTarget();
    }

    private void ShowCampusStage(int stage)
    {
        CurrentTarget = null;
        for (int i = 0; i < npcs.Count; i++)
        {
            var npc = npcs[i];
            if (!npc) continue;
            bool visible = i <= stage;
            bool isTarget = i == stage && !npc.IsCompleted;
            if (visible) npc.gameObject.SetActive(true);
            if (npc.IsCurrentTarget != isTarget) npc.SetCurrentTarget(isTarget);
            if (isTarget) CurrentTarget = npc;
            if (!visible) npc.gameObject.SetActive(false);
        }
        if (finalNpc && !finalNpc.IsCompleted && stage == GameState.TotalMemories)
            CurrentTarget = finalNpc;
        OnTargetChanged?.Invoke(CurrentTarget);
        if (stage >= npcs.Count && !finalNpcPrefab) OnAllCompleted?.Invoke();
    }

    private void OnDestroy()
    {
        AfterglowSparkle.ObjectTouched -= CountFinalTouch;
        if (campusProgress) campusProgress.OnStageRevealed -= ShowCampusStage;
        foreach (NPCController npc in npcs)
            if (npc != null) npc.OnInteractionReady -= HandleNPCReady;
    }

    private bool OnFinalReturn => campusProgress && finalNpcPrefab && finalCharacter &&
        GameState.MemoriesCompleted == GameState.TotalMemories && !GameState.FinalHandshakeCompleted;

    private void CountFinalTouch(AfterglowSparkle prop)
    {
        if (OnFinalReturn && !finalNpc && prop.gameObject.scene == gameObject.scene &&
            prop.GetComponentInParent<AfterglowSparkleGroup>())
            touchedProps.Add(prop);
    }

    private void TryRevealFinalNpc()
    {
        if (finalNpc || touchedProps.Count < requiredGlowingObjects || !OnFinalReturn ||
            campusProgress.RevealedStage != GameState.TotalMemories || Time.time < nextSpawnAttempt) return;
        nextSpawnAttempt = Time.time + 1f;
        if (!NPCController.TryFindFinalSpawn(player, finalNpcPrefab, out Vector3 point)) return;
        finalNpc = Instantiate(finalNpcPrefab, point, Quaternion.identity, transform);
        finalNpc.name = "NPC_04";
        finalNpc.Configure(player, true);
        finalNpc.PrepareFinalEncounter(finalCharacter, handshakePoint, () => CompleteCurrentInteraction());
        CurrentTarget = finalNpc;
        OnTargetChanged?.Invoke(finalNpc);
    }

    private void Update()
    {
        TryRevealFinalNpc();
        if (!enableKeyboardTest || (finalNpc && CurrentTarget == finalNpc)) return;
        bool pressedF = false;
#if ENABLE_INPUT_SYSTEM
        pressedF = Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        pressedF = Input.GetKeyDown(KeyCode.F);
#endif
        if (pressedF && !CompleteCurrentInteraction())
            Debug.Log("Not ready: approach the current NPC until it stops before pressing F.");
    }

    private void HandleNPCReady(NPCController npc)
    {
        if (npc == CurrentTarget) OnInteractionReady?.Invoke(npc);
    }

    private void ActivateNextTarget()
    {
        while (nextIndex < npcs.Count && npcs[nextIndex] == null) nextIndex++;
        if (nextIndex >= npcs.Count)
        {
            CurrentTarget = null;
            Debug.Log("All NPC interactions completed.");
            OnAllCompleted?.Invoke();
            return;
        }

        CurrentTarget = npcs[nextIndex];
        nextIndex++;
        CurrentTarget.SetCurrentTarget(true);
        OnTargetChanged?.Invoke(CurrentTarget);
        Debug.Log($"Current target: {CurrentTarget.name}", this);
    }

    // Future handshake component calls this public method on success.
    public bool CompleteCurrentInteraction()
    {
        if (CurrentTarget == null || !CurrentTarget.CompleteInteraction()) return false;
        CompletedCount++;
        if (finalNpc && CurrentTarget == finalNpc)
        {
            GameState.FinalHandshakeCompleted = true;
            CurrentTarget = null;
            OnTargetChanged?.Invoke(null);
            OnAllCompleted?.Invoke();
        }
        else if (campusProgress) ShowCampusStage(campusProgress.RevealedStage);
        else ActivateNextTarget();
        return true;
    }
}
