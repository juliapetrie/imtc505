using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Desktop stand-in for VR interaction in the sparkle test scene: lights each target in turn,
/// and clicking an object with the mouse ignites it (as pointing at it in VR would).
/// </summary>
public sealed class AfterglowSparkleDemo : MonoBehaviour
{
    [SerializeField] private AfterglowSparkle[] targets;
    [SerializeField, Min(0.1f)] private float interval = 2.2f;
    [SerializeField] private bool autoCycle = true;

    private float next;
    private int index;

    private void Start()
    {
        // Open with every object touched once, staggered, so the lingering glow is visible right away.
        for (int i = 0; i < targets.Length; i++)
            Invoke(nameof(IgniteNext), 0.15f + i * 0.35f);
        next = Time.time + 0.15f + targets.Length * 0.35f + interval;
    }

    private void IgniteNext()
    {
        if (targets.Length == 0) return;
        targets[index++ % targets.Length].Ignite();
    }

    private void Update()
    {
        if (autoCycle && Time.time >= next)
        {
            next = Time.time + interval;
            IgniteNext();
        }

        var mouse = Mouse.current;
        var camera = Camera.main;
        if (mouse == null || camera == null || !mouse.leftButton.wasPressedThisFrame) return;
        if (Physics.Raycast(camera.ScreenPointToRay(mouse.position.ReadValue()), out var hit, 100f))
        {
            var sparkle = hit.collider.GetComponentInParent<AfterglowSparkle>();
            if (sparkle != null) sparkle.Ignite();
        }
    }
}
