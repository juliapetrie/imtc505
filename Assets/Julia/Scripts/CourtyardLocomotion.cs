using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

// Left-stick movement stays with the rig's continuous move provider.
[DefaultExecutionOrder(120)]
public sealed class CourtyardLocomotion : MonoBehaviour
{
    [SerializeField] private XROrigin origin;
    [SerializeField] private XRRayInteractor teleportRay;
    [SerializeField] private TeleportationProvider teleportProvider;
    [SerializeField] private CampusHelpMenu help;
    [SerializeField] private float snapAngle = 90f;
    [SerializeField, Min(0f)] private float aimHoldSeconds = 0.2f;

    private float pressedAt = -1f;
    private bool waitForNeutral;
    private bool aiming;

    private void Start()
    {
        // The avatar hides the rig's lines at startup. This arc is visible only during teleport aim.
        var visual = teleportRay.GetComponent<XRInteractorLineVisual>();
        visual.enabled = true;
        visual.GetComponent<LineRenderer>().forceRenderingOff = false;
        teleportRay.gameObject.SetActive(false);
    }

    private void Update()
    {
        UpdateRightHand(LivingRoomInput.Stick(1), LivingRoomInput.Trigger(1), LivingRoomInput.IsTracked(1), Time.unscaledTime);
    }

    private void UpdateRightHand(Vector2 stick, float trigger, bool tracked, float now)
    {
        bool neutral = stick.sqrMagnitude < 0.3f * 0.3f && trigger < 0.3f;
        if (help.IsOpen || !tracked)
        {
            EndAim();
            waitForNeutral = true;
            return;
        }
        if (waitForNeutral)
        {
            waitForNeutral = !neutral;
            return;
        }

        float threshold = pressedAt >= 0f ? 0.3f : 0.65f;
        bool hold = trigger >= threshold || (stick.y >= threshold && stick.y > Mathf.Abs(stick.x));
        if (hold)
        {
            if (pressedAt < 0f) pressedAt = now;
            if (!aiming && now - pressedAt >= aimHoldSeconds)
            {
                aiming = true;
                teleportRay.gameObject.SetActive(true);
            }
            return;
        }
        if (pressedAt >= 0f)
        {
            // A stick can pass through a diagonal dead zone on its way back to centre.
            if (!neutral && stick.sqrMagnitude < 0.65f * 0.65f) return;
            if (aiming && neutral && teleportRay.TryGetHitInfo(out var point, out _, out _, out bool valid) && valid)
                teleportProvider.QueueTeleportRequest(new TeleportRequest
                {
                    destinationPosition = point,
                    matchOrientation = MatchOrientation.None,
                    requestTime = Time.time,
                });
            EndAim();
            waitForNeutral = !neutral;
            return;
        }

        if (Mathf.Abs(stick.x) >= 0.65f && Mathf.Abs(stick.x) > Mathf.Abs(stick.y))
        {
            origin.RotateAroundCameraUsingOriginUp(Mathf.Sign(stick.x) * snapAngle);
            waitForNeutral = true;
        }
    }

    private void EndAim()
    {
        if (aiming && teleportRay) teleportRay.gameObject.SetActive(false);
        aiming = false;
        pressedAt = -1f;
    }

    private void OnDisable()
    {
        EndAim();
        waitForNeutral = true;
    }
}
