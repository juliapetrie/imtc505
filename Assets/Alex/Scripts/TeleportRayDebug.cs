using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// Temporary helper. Put it on the Teleport Interactor (the object with the XR Ray Interactor).
// While you aim, it logs what the ray hits and why it may count as invalid. Delete it when done.
[RequireComponent(typeof(XRRayInteractor))]
public sealed class TeleportRayDebug : MonoBehaviour
{
    XRRayInteractor ray;
    string last;
    float nextLog;

    void Awake() { ray = GetComponent<XRRayInteractor>(); }

    void Update()
    {
        if (Time.unscaledTime < nextLog) return;
        nextLog = Time.unscaledTime + 0.5f;

        string msg;
        if (ray.TryGetCurrentRaycast(out RaycastHit? hit, out _, out _, out _, out _) && hit.HasValue)
        {
            var c = hit.Value.collider;
            bool ok = ray.TryGetHitInfo(out _, out _, out _, out bool valid);
            msg = $"HIT '{c.name}' (layer {LayerMask.LayerToName(c.gameObject.layer)}, path {Path(c.transform)}) " +
                  $"hovered={ray.interactablesHovered.Count} valid={(ok && valid)} " +
                  $"rayLayers={ray.interactionLayers.value}";
            if (ray.interactablesHovered.Count > 0)
                msg += $" interactable='{ray.interactablesHovered[0].transform.name}'";
        }
        else msg = "ray hits NOTHING (no collider in range / raycast mask excludes it)";

        // Is there any ground at all below the hand, and which colliders are around?
        var o = transform.position;
        string ground = Physics.Raycast(o + Vector3.up * 0.5f, Vector3.down, out var g, 100f, ~0, QueryTriggerInteraction.Ignore)
            ? $"ground below hand: '{g.collider.name}' ({Path(g.collider.transform)}) {g.distance:F1}m down, layer {LayerMask.LayerToName(g.collider.gameObject.layer)}"
            : "NO collider below the hand at all";
        msg += $" | hand y={o.y:F2} | raycastMask={ray.raycastMask.value} | {ground} | fwd='{Forward(o)}'";

        if (msg != last) { Debug.Log("[TeleportRayDebug] " + msg, this); last = msg; }
    }

    string Forward(Vector3 o)
    {
        // What does a straight ray along the hand's forward direction hit?
        return Physics.Raycast(o, transform.forward, out var h, 50f, ~0, QueryTriggerInteraction.Ignore)
            ? $"{h.collider.name} {h.distance:F1}m" : "nothing within 50m";
    }

    static string Path(Transform t)
    {
        string p = t.name;
        for (int i = 0; i < 4 && t.parent; i++) { t = t.parent; p = t.name + "/" + p; }
        return p;
    }
}
