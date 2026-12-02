using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

// Runs after HandshakePlayerAvatar configures the rig's default line visibility.
[DefaultExecutionOrder(110)]
public sealed class VRRayPointers : MonoBehaviour
{
    [SerializeField] private Color pointerColor = new Color(1f, 0.73f, 0.18f);
    [Tooltip("Optional. Enables ray painting when this campus reaches its final stage.")]
    [SerializeField] private CampusProgress campus;
    private NearFarInteractor[] pointers;
    private AfterglowSparkle[] lastPainted;
    private bool started;
    private bool menuOpen;
    private LayerMask[] normalMasks;
    private HandshakePlayerAvatar avatar;

    private void Awake()
    {
        pointers = GetComponentsInChildren<NearFarInteractor>(true);
        lastPainted = new AfterglowSparkle[pointers.Length];
        normalMasks = new LayerMask[pointers.Length];
        avatar = GetComponentInChildren<HandshakePlayerAvatar>(true);
        if (!enabled) SetPointers(false);
    }

    private void Start()
    {
        started = true;
        SetPointers(true);
    }

    private void OnEnable()
    {
        if (started) SetPointers(true);
    }

    private void OnDisable()
    {
        if (pointers != null) SetPointers(false);
    }

    public void SetMenuOpen(bool open, int menuLayer)
    {
        if (menuOpen == open) return;
        menuOpen = open;
        for (int i = 0; i < pointers.Length; i++)
        {
            if (pointers[i].farInteractionCaster is not CurveInteractionCaster caster) continue;
            if (open) normalMasks[i] = caster.raycastMask;
            caster.raycastMask = open ? (LayerMask)(1 << menuLayer) : normalMasks[i];
        }
        enabled = open;
    }

    private void SetPointers(bool show)
    {
        var gold = new Gradient();
        gold.SetKeys(new[] { new GradientColorKey(pointerColor, 0f), new GradientColorKey(pointerColor, 1f) },
            new[] { new GradientAlphaKey(0.6f, 0f), new GradientAlphaKey(1f, 1f) });
        for (int i = 0; i < pointers.Length; i++)
        {
            var pointer = pointers[i];
            lastPainted[i] = null;
            if (!pointer) continue;
            if (show)
            {
                pointer.gameObject.SetActive(true);
                pointer.enabled = true;
                if (pointer.farInteractionCaster is Behaviour caster) caster.enabled = true;
                if (pointer.farInteractionCaster is InteractionCasterBase handCaster)
                {
                    handCaster.enableStabilization = false;
                    if (avatar && pointer.handedness != InteractorHandedness.None)
                    {
                        var origin = avatar.MenuRayOrigin(pointer.handedness == InteractorHandedness.Left ? 0 : 1);
                        if (origin) handCaster.castOrigin = origin;
                    }
                }
            }
            pointer.enableFarCasting = show;
            pointer.enableUIInteraction = show;
            foreach (var visual in pointer.GetComponentsInChildren<CurveVisualController>(true))
            {
                if (show)
                {
                    visual.gameObject.SetActive(true);
                    // Draw from the same hand transform that the UI raycast reads.
                    visual.overrideLineOrigin = false;
                    visual.lineOriginTransform = null;
                    visual.lineDynamicsMode = LineDynamicsMode.Traditional;
                    visual.curveStartOffset = 0f;
                    visual.restingVisualLineLength = 1.5f;
                    foreach (var state in new[] { visual.noValidHitProperties, visual.hoverHitProperties,
                        visual.selectHitProperties, visual.uiHitProperties, visual.uiPressHitProperties })
                    {
                        state.adjustGradient = true;
                        state.gradient = gold;
                    }
                }
                visual.enabled = show;
                if (visual.lineRenderer)
                {
                    visual.lineRenderer.forceRenderingOff = !show;
                    if (show) visual.lineRenderer.colorGradient = gold;
                }
            }
        }
    }

    private void LateUpdate()
    {
        if (menuOpen || !campus || campus.RevealedStage != GameState.TotalMemories) return;
        for (int i = 0; i < pointers.Length; i++)
        {
            var pointer = pointers[i];
            AfterglowSparkle prop = null;
            if (pointer.isActiveAndEnabled && pointer.uiPressInput.ReadIsPerformed() &&
                pointer.TryGetCurveEndPoint(out _) == EndPointType.ValidCastHit &&
                pointer.interactablesHovered.Count > 0)
                prop = pointer.interactablesHovered[0].transform.GetComponentInParent<AfterglowSparkle>();
            if (prop && prop != lastPainted[i] && prop.GetComponentInParent<AfterglowSparkleGroup>())
                prop.PaintWithRay();
            lastPainted[i] = prop;
        }
    }
}
