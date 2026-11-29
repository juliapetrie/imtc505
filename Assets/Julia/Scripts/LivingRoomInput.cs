using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// One place for the living room's hand input: squeeze strength, finger touch, haptics and the fingertip
/// point that touches things. Reads through the XR Interaction Toolkit so it works on a headset and in the
/// XR Device Simulator alike.
/// </summary>
internal static class LivingRoomInput
{
    private static readonly XRBaseInputInteractor[] interactors = new XRBaseInputInteractor[2];
    private static readonly Transform[] controllers = new Transform[2];
    private static float nextResolve;

    /// <summary>Articulated hands register here so touches happen where the finger is drawn.</summary>
    internal static LivingRoomHands Hands { get; set; }

    internal static Transform Controller(int hand)
    {
        Resolve();
        return controllers[hand];
    }

    internal static bool IsTracked(int hand)
    {
        Transform controller = Controller(hand);
        return controller != null && controller.gameObject.activeInHierarchy;
    }

    /// <summary>The larger of trigger and grip, 0..1.</summary>
    internal static float Squeeze(int hand) => Mathf.Max(Trigger(hand), Grip(hand));

    internal static float Trigger(int hand)
    {
        Resolve();
        var interactor = interactors[hand];
        return interactor != null && interactor.activateInput != null ? interactor.activateInput.ReadValue() : 0f;
    }

    internal static float Grip(int hand)
    {
        Resolve();
        var interactor = interactors[hand];
        return interactor != null && interactor.selectInput != null ? interactor.selectInput.ReadValue() : 0f;
    }

    /// <summary>True while the thumb rests on the face buttons or stick (capacitive touch).</summary>
    internal static bool ThumbResting(int hand) =>
        Touched(hand, "thumbstickTouched") || Touched(hand, "primaryTouched") || Touched(hand, "secondaryTouched");

    /// <summary>True while the index finger rests on the trigger (capacitive touch).</summary>
    internal static bool IndexResting(int hand) => Touched(hand, "triggerTouched") || Trigger(hand) > 0.05f;

    internal static void Haptic(int hand, float amplitude, float duration)
    {
        Resolve();
        if (hand >= 0 && hand < 2 && interactors[hand] != null)
            interactors[hand].SendHapticImpulse(amplitude, duration);
    }

    /// <summary>The point that presses buttons: the drawn index fingertip when available.</summary>
    internal static Vector3 Fingertip(int hand)
    {
        if (Hands != null && Hands.TryGetIndexTip(hand, out Vector3 tip))
            return tip;
        Transform controller = Controller(hand);
        if (controller == null)
            return Vector3.zero;
        var poke = controller.GetComponentInChildren<XRPokeInteractor>(true);
        Transform attach = poke != null ? poke.attachTransform != null ? poke.attachTransform : poke.transform : null;
        return attach != null ? attach.position : controller.position + controller.forward * 0.09f;
    }

    /// <summary>The centre of the palm, used for grabbing handles.</summary>
    internal static Vector3 Palm(int hand)
    {
        if (Hands != null && Hands.TryGetPalm(hand, out Vector3 palm))
            return palm;
        Transform controller = Controller(hand);
        return controller != null ? controller.position : Vector3.zero;
    }

    /// <summary>
    /// The controller's pointing ray (the same one the toolkit's far ray uses). The tracked grip pose is
    /// tilted up along the handle, so pointing with it aims too high.
    /// </summary>
    internal static Ray AimRay(int hand)
    {
        Resolve();
        if (interactors[hand] is NearFarInteractor nearFar && nearFar.farInteractionCaster != null)
        {
            Transform cast = nearFar.farInteractionCaster.effectiveCastOrigin;
            if (cast != null)
                return new Ray(cast.position, cast.forward);
        }
        Transform controller = Controller(hand);
        if (controller == null)
            return new Ray(Vector3.zero, Vector3.forward);
        // Fallback: tip the grip direction down to roughly where a pointing hand aims.
        return new Ray(controller.position, controller.rotation * Quaternion.Euler(35f, 0f, 0f) * Vector3.forward);
    }

    /// <summary>The thumbstick, -1..1 on each axis.</summary>
    internal static Vector2 Stick(int hand)
    {
        var device = Device(hand);
        if (device != null)
        {
            foreach (string name in new[] { "thumbstick", "primary2DAxis", "joystick" })
            {
                if (device.TryGetChildControl<Vector2Control>(name) is { } stick)
                    return stick.ReadValue();
            }
        }
        // Fallback: the XR device layer, in case the controller is not visible to the Input System.
        var xr = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(hand == 0
            ? UnityEngine.XR.XRNode.LeftHand : UnityEngine.XR.XRNode.RightHand);
        return xr.isValid && xr.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out Vector2 axis)
            ? axis : Vector2.zero;
    }

    /// <summary>True on the frame a controller button (e.g. "secondaryButton" = Y/B) goes down.</summary>
    internal static bool PressedThisFrame(int hand, string control) =>
        Device(hand)?.TryGetChildControl<ButtonControl>(control) is { } button && button.wasPressedThisFrame;

    private static UnityEngine.InputSystem.XR.XRController Device(int hand) =>
        hand == 0 ? UnityEngine.InputSystem.XR.XRController.leftHand : UnityEngine.InputSystem.XR.XRController.rightHand;

    private static bool Touched(int hand, string control)
    {
        var device = hand == 0 ? UnityEngine.InputSystem.XR.XRController.leftHand
            : UnityEngine.InputSystem.XR.XRController.rightHand;
        return device != null && device.TryGetChildControl<ButtonControl>(control) is { } button && button.isPressed;
    }

    private static bool warned;

    private static void Resolve()
    {
        if (interactors[0] != null && interactors[1] != null)
            return;
        // Look again at most twice a second while a hand is missing (e.g. before the rig spawns).
        float now = Time.unscaledTime;
        // The window also resets if play mode restarted the clock.
        if (now < nextResolve && nextResolve - now <= 0.5f)
            return;
        nextResolve = now + 0.5f;

        Camera camera = Camera.main;
        var origin = camera != null ? camera.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>() : null;
        if (origin == null)
            return;
        var avatar = origin.GetComponentInParent<HandshakePlayerAvatar>();
        foreach (var interactor in origin.GetComponentsInChildren<XRBaseInputInteractor>(true))
        {
            int hand = interactor.handedness == InteractorHandedness.Left ? 0
                : interactor.handedness == InteractorHandedness.Right ? 1 : -1;
            if (hand < 0)
                continue;
            // Prefer the near-far interactor: it carries the controller's grip and trigger readers.
            if (interactors[hand] == null || interactor is NearFarInteractor)
                interactors[hand] = interactor;
        }
        for (int hand = 0; hand < 2; hand++)
        {
            Transform fromAvatar = avatar != null ? hand == 0 ? avatar.LeftController : avatar.RightController : null;
            controllers[hand] = fromAvatar != null ? fromAvatar
                : interactors[hand] != null ? interactors[hand].transform.parent : null;
        }
        if ((interactors[0] == null || interactors[1] == null) && !warned)
        {
            warned = true;
            Debug.LogWarning("Living room input: could not find both hand interactors on the XR Origin.");
        }
    }
}
