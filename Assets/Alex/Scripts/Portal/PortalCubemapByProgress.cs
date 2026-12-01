using UnityEngine;

// Picks which cubemap a portal shows based on how many memories are completed.
// Put on the same object as PortalVisual. PortalVisual itself is not changed.
[DefaultExecutionOrder(10)]
[RequireComponent(typeof(PortalVisual))]
public class PortalCubemapByProgress : MonoBehaviour
{
    [Tooltip("Element 0 = no memories done, 1 = one memory done, and so on. " +
             "If there are fewer cubemaps than stages, the last one is reused.")]
    public Cubemap[] cubemapPerStage;

    [Header("For a portal inside a memory scene")]
    [Tooltip("Tick on the return portal in a memory scene, so it shows the campus as it will look " +
             "AFTER this memory (one stage ahead) while the memory is not yet completed.")]
    public bool showStageAfterThisMemory = false;
    [Tooltip("Id of the memory this portal belongs to (same id used in PortalTrigger).")]
    public string memoryId;

    [Header("Testing")]
    [Tooltip("-1 = use real progress. 0, 1, 2, 3 = force a stage to preview it.")]
    public int debugStage = -1;

    PortalVisual _visual;

    void Start() => Apply();
    void OnEnable() => Apply();

    // Call after progress changes if the portal stays on screen.
    public void Apply()
    {
        if (cubemapPerStage == null || cubemapPerStage.Length == 0) return;
        if (_visual == null) _visual = GetComponent<PortalVisual>();

        int stage = debugStage >= 0 ? debugStage : GameState.MemoriesCompleted;
        if (debugStage < 0 && showStageAfterThisMemory && !GameState.IsCompleted(memoryId))
            stage++;

        stage = Mathf.Clamp(stage, 0, cubemapPerStage.Length - 1);
        var cube = cubemapPerStage[stage];
        if (cube != null) _visual.SetCubemap(cube);
    }

    void OnValidate()
    {
        if (Application.isPlaying) Apply();
    }
}
