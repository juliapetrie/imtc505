using UnityEngine;

/// <summary>
/// Makes a Particle System emit from a ring that rolls outward with the campus change wave, for example a bank of
/// soft mist that travels with the sparkles. CampusProgress starts, updates and stops it; list it under
/// Campus Progress > Wave Rings.
///
/// How the particles look (size, lifetime, material, colour over lifetime) comes from the Particle System itself.
/// For fog use a few big, soft, slow puffs (the Campus/Mist Particles material works well). This script only drives
/// the ring: where particles appear, how many, and when.
/// </summary>
[RequireComponent(typeof(ParticleSystem))]
public class WaveRingEmitter : MonoBehaviour
{
    [Header("Ring")]
    [Tooltip("How thick the band is, in metres. Fog banks look best fairly wide.")]
    public float bandWidth = 12f;
    [Tooltip("Particles per second for each metre of ring radius. Big puffs need far fewer than sparkles.")]
    public float ratePerMetre = 0.5f;
    [Tooltip("Never emit more than this many per second. Keeps overdraw down on Quest.")]
    public float maxRate = 60f;
    [Tooltip("Lift the ring this far above the ground (or the start point's height).")]
    public float heightOffset = 0.3f;
    [Tooltip("Shifts this ring in time against the lamps and mist, in seconds. Positive = later, negative = earlier.")]
    public float offsetSeconds = 0f;

    [Header("Ground (optional)")]
    [Tooltip("Layers that count as ground (floor colliders only). When set, each particle is placed on the real ground. " +
             "Leave on Nothing for a flat ring at the start point's height.")]
    public LayerMask groundLayers = 0;
    public float searchUp = 8f;
    public float searchDown = 40f;

    [Header("Tint")]
    [Tooltip("Tint the particles with the new stage's mist colour, so the wave carries the new look with it.")]
    public bool tintWithStageMist = true;
    [Tooltip("The colour property of the material. URP Particles and Campus/Mist Particles use _BaseColor.")]
    public string tintProperty = "_BaseColor";
    [Range(0f, 2f)] public float alphaScale = 1f;

    ParticleSystem _system;
    Vector3 _origin;
    float _speed;
    float _reach;
    float _carry;
    bool _running;

    /// <summary>The time, from the start of the blend, at which this ring has finished.</summary>
    public float EndTime(float speed, float reach) =>
        (reach + bandWidth) / Mathf.Max(speed, 0.01f) + Mathf.Max(0f, offsetSeconds);

    /// <summary>Called by CampusProgress when the wave starts.</summary>
    public void Begin(Vector3 origin, float speed, float reach, Color stageMistColor)
    {
        if (_system == null) _system = GetComponent<ParticleSystem>();

        _origin = origin;
        _speed = speed;
        _reach = reach;
        _carry = 0f;

        transform.SetPositionAndRotation(
            new Vector3(origin.x, origin.y + heightOffset, origin.z), Quaternion.identity);

        gameObject.SetActive(true);
        _system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = _system.main;
        main.loop = true;                                        // otherwise emission stops after its Duration
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate; // a big ring is often partly off-screen

        var shape = _system.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.arc = 360f;
        shape.rotation = new Vector3(-90f, 0f, 0f);              // lay the ring flat
        shape.radius = 0.01f;

        var emission = _system.emission;
        emission.enabled = true;
        emission.rateOverTime = 0f;

        if (tintWithStageMist)
        {
            var render = GetComponent<ParticleSystemRenderer>();
            var material = render != null ? render.material : null; // a copy, so the asset isn't changed
            if (material != null && material.HasProperty(tintProperty))
            {
                Color tint = stageMistColor;
                tint.a = Mathf.Clamp01(tint.a * alphaScale);
                material.SetColor(tintProperty, tint);
            }
        }

        _running = true;
        _system.Play(true);
    }

    /// <summary>Called by CampusProgress every frame while the wave runs.</summary>
    public void Tick(float elapsed)
    {
        if (!_running || _system == null) return;

        float radius = (elapsed - offsetSeconds) * _speed;
        if (radius <= 0f) return; // not started yet (positive offset)
        radius = Mathf.Max(0.01f, radius);

        float rate = Mathf.Min(radius * ratePerMetre, maxRate);
        var emission = _system.emission;

        if (groundLayers.value != 0)
        {
            emission.rateOverTime = 0f;
            EmitOnGround(radius, rate);
        }
        else
        {
            var shape = _system.shape;
            shape.radius = radius;
            shape.radiusThickness = Mathf.Clamp01(bandWidth / radius); // keeps the band about bandWidth metres wide
            emission.rateOverTime = rate;
        }

        if (radius > _reach + bandWidth) End(false);
    }

    /// <summary>Stops new particles. Those already out fade away, unless clear is true.</summary>
    public void End(bool clear)
    {
        if (_system == null || (!_running && !clear)) return;
        _running = false;
        _system.Stop(true, clear
            ? ParticleSystemStopBehavior.StopEmittingAndClear
            : ParticleSystemStopBehavior.StopEmitting);
    }

    void EmitOnGround(float radius, float rate)
    {
        _carry += rate * Time.deltaTime;
        int whole = Mathf.FloorToInt(_carry);
        _carry -= whole;
        int count = Mathf.Min(whole, 100); // a slow frame can't cause a spike of raycasts

        float inner = Mathf.Max(0f, radius - bandWidth);
        var emitParams = new ParticleSystem.EmitParams();

        for (int i = 0; i < count; i++)
        {
            float angle = Random.value * Mathf.PI * 2f;
            float distance = Mathf.Lerp(inner, radius, Random.value);

            Vector3 from = new Vector3(
                _origin.x + Mathf.Cos(angle) * distance,
                _origin.y + searchUp,
                _origin.z + Mathf.Sin(angle) * distance);

            if (!Physics.Raycast(from, Vector3.down, out RaycastHit hit, searchUp + searchDown,
                    groundLayers, QueryTriggerInteraction.Ignore))
                continue; // no ground here (past the edge of the campus)

            emitParams.position = hit.point + Vector3.up * heightOffset;
            _system.Emit(emitParams, 1);
        }
    }
}
