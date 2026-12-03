using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// Temporary helper. Put it on any object in the scene. Once a second it logs how long the avatar's
// right arm is versus how far the right hand is from the shoulder. Delete it when done.
public sealed class ArmReachDebug : MonoBehaviour
{
    HandshakePlayerAvatar avatar;
    XROrigin origin;
    NearFarInteractor hand;
    float next;

    void Update()
    {
        if (Time.unscaledTime < next) return;
        next = Time.unscaledTime + 1f;

        if (!avatar) avatar = FindFirstObjectByType<HandshakePlayerAvatar>(FindObjectsInactive.Include);
        if (!origin) origin = FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
        if (!hand)
            foreach (var n in FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (n.handedness == InteractorHandedness.Right) { hand = n; break; }
        if (!avatar || !origin || !hand) { Debug.Log("[ArmReach] waiting for avatar / origin / right hand"); return; }

        if (!avatar.TryGetArm(1, out var shoulder, out float upper, out float lower))
        { Debug.Log("[ArmReach] avatar has no right arm"); return; }

        float full = upper + lower;
        float dist = Vector3.Distance(shoulder.position, hand.transform.position);
        Debug.Log($"[ArmReach] originScale={origin.transform.lossyScale.x:F2} armFullReach={full:F2} " +
                  $"shoulderToHand={dist:F2} ratio={dist / full:F2} headY={origin.Camera.transform.position.y:F2} " +
                  $"shoulderY={shoulder.position.y:F2} (ratio well under 0.5 = arm is squished)");
    }
}
