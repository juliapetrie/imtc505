using UnityEngine;

/// <summary>
/// Gives a Particle System the same look as the AfterglowSparkle stars (same star texture, additive material,
/// colours, twinkle and slow rise), so it can be used as the campus "sweep" effect.
/// It only styles the particles. CampusProgress controls where the system is, its ring shape and its emission.
///
/// Setup: add an empty GameObject to the campus scene, add this component (a Particle System is added with it),
/// then drag that Particle System into Campus Progress > Sweep Effect.
/// AfterglowSparkle itself is not changed or touched, only its public material and texture helpers are used.
/// </summary>
[RequireComponent(typeof(ParticleSystem))]
public class SweepSparkleLook : MonoBehaviour
{
    [Header("Look (defaults match the afterglow colours)")]
    public Color coreColor = new Color(1f, 0.91f, 0.75f);
    public Color tipColor = new Color(1f, 0.76f, 0.51f);

    [Tooltip("Star size range in metres. The campus is large and seen from far away, so these are bigger than the prop sparkles.")]
    public Vector2 starSize = new Vector2(0.15f, 0.35f);

    [Tooltip("How long each star lasts, in seconds. Longer lifetimes leave a longer glowing trail behind the front.")]
    public Vector2 lifetime = new Vector2(1.4f, 2.9f);

    [Tooltip("How fast the stars drift upward, in metres per second.")]
    public Vector2 riseSpeed = new Vector2(0.15f, 0.4f);

    [Tooltip("Hard cap on live stars. Keeps it cheap on Quest.")]
    [Min(1)] public int maxParticles = 1200;

    [Header("Material")]
    [Tooltip("Optional. Leave empty to generate the same additive star material the afterglow uses. " +
             "Assign the saved Afterglow material asset if the stars turn pink in a headset build (shader stripped).")]
    public Material materialOverride;

    void Awake()
    {
        Apply();
    }

    [ContextMenu("Apply look now")]
    void Apply()
    {
        var system = GetComponent<ParticleSystem>();

        var main = system.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime.x, lifetime.y);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(starSize.x, starSize.y);
        main.startColor = new ParticleSystem.MinMaxGradient(coreColor, tipColor);
        main.maxParticles = maxParticles;

        var emission = system.emission;
        emission.rateOverTime = 0f; // CampusProgress sets the rate while the wave passes

        // Gentle upward drift, like the logo's glints rising as they fade.
        var velocity = system.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = new ParticleSystem.MinMaxCurve(0f, 0f);
        velocity.y = new ParticleSystem.MinMaxCurve(riseSpeed.x, riseSpeed.y);
        velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);

        // Twinkle: fade in and out, swelling as it peaks.
        var color = system.colorOverLifetime;
        color.enabled = true;
        var pulse = new Gradient();
        pulse.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.5f, 0.2f), new GradientAlphaKey(1f, 0.5f),
                    new GradientAlphaKey(0.5f, 0.8f), new GradientAlphaKey(0f, 1f) });
        color.color = pulse;

        var size = system.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f,
            new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.5f, 1f), new Keyframe(1f, 0.55f)));

        var render = GetComponent<ParticleSystemRenderer>();
        render.renderMode = ParticleSystemRenderMode.Billboard;
        render.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        render.receiveShadows = false;
        render.minParticleSize = 0f;

        // The same star texture and additive material the afterglow props use (public helpers on AfterglowSparkle).
        render.sharedMaterial = materialOverride != null
            ? materialOverride
            : AfterglowSparkle.CreateMaterial(AfterglowSparkle.CreateStarTexture());
    }
}
