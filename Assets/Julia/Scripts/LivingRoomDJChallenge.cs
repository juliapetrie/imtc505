using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

internal sealed class LivingRoomDJChallenge
{
    private enum Step { PickSongs, Fader, Scratch, Crossfade, Hype, Complete }

    private const int Fader = 0, StartPad = 1, Record = 2;

    private static readonly Color Ready = LivingRoomBillboard.Accent;
    private static readonly Color Idle = new Color(0.17f, 0.21f, 0.35f);
    private const float FaderGoal = 0.80f;
    // Enough back-and-forth to get a feel for scratching before the next step.
    private const float ScratchGoalDegrees = 300f;
    // How far (in metres) a fingertip may be from a control and still grab it.
    private const float Reach = 0.16f;
    // Distance from the deck's front edge to where the player should stand.
    private const float StandDistance = 0.32f;
    private const float BoothFrontEdge = 2.63f;
    private const float MenuActivationRadius = 0.65f;
    private readonly GameObject rig;
    private readonly Transform deck;
    private readonly float unit;
    private readonly float front;
    private readonly Camera camera;
    private readonly AudioSource music;
    private readonly AudioSource secondTrack;
    private readonly AudioSource house;
    private readonly float houseLevel;
    private const float HandoffSeconds = 0.5f;
    private float deckFade;
    private readonly float originalVolume;
    private readonly float originalSecondVolume;
    private readonly float originalPitch;
    private readonly float originalSecondPitch;
    private readonly AudioClip[] songs;
    private readonly AudioClip originalClip;
    private readonly AudioClip originalSecondClip;
    private readonly bool originalLoop;
    private readonly bool originalSecondLoop;
    private readonly int[] songSelection = { -1, -1 };
    private int nextDeck;
    // Crowd hype (0..1): earned by mixing, scratching and FX, drains slowly during free play.
    private float hype;
    // Which FX pads were hit during step 4 (bit 1 = AIR HORN, bit 2 = BASS DROP).
    private int fxPadsHit;
    // Seconds left on the "reach out and touch it" hint, and each hand's trigger state for it.
    private float reachHint;
    private float reachHintBlocked;
    private readonly bool[] triggerPressed = new bool[2];
    private bool wentWild;
    private readonly AudioSource fxAudio;
    private readonly AudioSource hornVoice;
    private readonly AudioSource dropVoice;
    private readonly AudioClip airHorn;
    private readonly AudioClip generatedHorn;
    private readonly AudioClip customDrop;
    private readonly Dictionary<AudioClip, AudioClip> drops = new();
    private readonly List<(BoxCollider hit, MeshRenderer cap)> songPads = new();
    private readonly MaterialPropertyBlock songFace = new();
    private static readonly int SongDeck = Shader.PropertyToID("_Deck");
    private static readonly int SongHover = Shader.PropertyToID("_Hover");
    private readonly int[] touchedSong = { -1, -1 };
    private readonly int[] aimedSong = { -1, -1 };
    private const float IdleMenuRayLength = 3.2f;
    private bool ChoosingSongs => step == Step.PickSongs && songs.Length >= 2 && !Expects(StartPad);
    private readonly bool[] gripPressed = new bool[2];
    private readonly LineRenderer[] pointers = new LineRenderer[2];
    private bool atTable;
    private const int AirHornPad = 3, BassDropPad = 4;
    // The crossfader: its own cap sliding side to side between Deck A (left) and Deck B (right).
    private const int Crossfader = 5;
    // Deck B's turntable (Record is Deck A's).
    private const int RecordB = 6;
    private const int ControlCount = 7;
    // Half the crossfader's travel, in deck units.
    private const float CrossHalfTravel = 1.0f;

    /// <summary>How excited the crowd is, 0..1, for the guests' dancing.</summary>
    internal float CrowdHype { get; private set; }

    private readonly TextMeshProUGUI prompt;
    private readonly TextMeshProUGUI instructionTitle;
    private readonly TextMeshProUGUI instructionAction;
    private readonly TextMeshProUGUI meterLabel;
    private readonly TextMeshProUGUI navigationHint;
    private readonly RectTransform djPopup;
    private Material ghostMaterial;
    private GameObject guideHand;
    private Transform guideTip;
    private Quaternion guidePalmLocal;
    private float guideAlpha;
    private float idleTime;
    private float guideClock;
    private readonly Transform[] cursors = new Transform[2];
    private bool nearBoothNow;
    private readonly RectTransform progressFill;

    private readonly Transform fader;
    private readonly Transform faderGuide;
    private readonly Transform faderTrack;
    private readonly Transform scratchCue;
    private readonly Vector3 scratchCueRest;
    private readonly Transform standMarker;
    private readonly Material activeMaterial;
    private readonly Material idleMaterial;
    private readonly Material padMaterial = Resources.Load<Material>("DJ Control Pad");
    private static readonly int PadIndex = Shader.PropertyToID("_PadIndex");
    private static readonly int PadColor = Shader.PropertyToID("_PadColor");
    private static readonly int FaceDirection = Shader.PropertyToID("_FaceDirection");
    private readonly Material guideMaterial;
    private readonly BoxCollider[] targets = new BoxCollider[ControlCount];
    private readonly Renderer[] controlRenderers = new Renderer[ControlCount];
    private readonly Vector3[] controlRest = new Vector3[ControlCount];
    private readonly float[] flash = new float[ControlCount];
    private Transform crossfader;
    private Vector3 crossStart;
    // 0 = all Deck A, 1 = all Deck B.
    private float crossBlend;
    private float originalSpatial = 1f;
    private float originalSecondSpatial = 1f;
    private readonly MaterialPropertyBlock controlGlow = new();
    private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

    private readonly bool[] controlTrigger = new bool[2];
    private readonly bool[] controlGrip = new bool[2];
    private readonly int[] touchedPad = { -1, -1 };
    private readonly int[] handNear = { -1, -1 };
    // Pointing: a control the hand's laser is on, how far away, and whether the held control was grabbed
    // by pointing (it then follows a point on the laser instead of the fingertip).
    private readonly int[] pointedControl = { -1, -1 };
    private readonly float[] pointedDistance = new float[2];
    private readonly bool[] rayGrab = new bool[2];
    private readonly float[] padReadyAt = new float[ControlCount];
    private int nearControl = -1;
    private readonly int[] heldControl = { -1, -1 };
    private readonly Vector3[] lastPoint = new Vector3[2];
    private readonly int[] lastTick = new int[2];
    private readonly float[] scratchByHand = new float[2];
    private bool AnyHeld => heldControl[0] >= 0 || heldControl[1] >= 0;
    private bool IsHeld(int index) => heldControl[0] == index || heldControl[1] == index;

    private readonly Vector3 faderStart;
    private readonly Vector3 platterCenter;
    private Step step;
    private float faderTravel;
    private float scratchTravel;
    private float platterOffset;
    private float platterOffsetB;
    private Vector3 platterCenterB;
    private Transform scratchCueB;
    // Per deck (0 = A, 1 = B): how fast the hand is moving the record this frame, in degrees a second
    // (signed), and whether a hand is on it.
    private readonly float[] deckSpin = new float[2];

    // --- The table's own buttons -----------------------------------------------------------------------
    // The model's 7 blue pads beside each turntable put an effect on that deck; its 7 grey mixer buttons
    // play musical stabs. Positions come from the DJGear mesh (deck units). Usable once the music starts.
    private static readonly float[] BluePadZ = { 3.83f, 4.43f, 5.02f, 5.62f, 6.21f, 6.81f, 7.40f };
    private static readonly string[] BluePadNames =
        { "LOW CUT", "HIGH CUT", "ECHO", "REVERB", "CHORUS", "CRUNCH", "STUTTER" };
    private static readonly float[] MixerButtonZ = { -1.2f, -0.8f, -0.4f, 0f, 0.4f, 0.8f, 1.2f };
    private sealed class DeckButton
    {
        public Vector3 center;    // deck-local, top face
        public Vector3 size;      // deck-local
        public int deck;          // 0 = A, 1 = B, -1 = mixer
        public int effect;        // index into BluePadNames, or the stab's note for mixer buttons
        public bool on;
        public float flash;
        public Renderer glow;
    }
    private readonly List<DeckButton> deckButtons = new();
    private readonly int[] buttonInside = { -1, -1 };
    private readonly int[] pointedButton = { -1, -1 };
    private readonly AudioClip[] stabs = new AudioClip[7];
    private readonly List<Behaviour> deckFilters = new();
    private readonly bool[] deckTouched = new bool[2];
    private readonly float[] scratchLevel = new float[2];
    private string actionHint;

    /// <summary>Where the player should stand at the decks (floor point), once the booth is built.</summary>
    internal static Vector3? StandSpot { get; private set; }

    public float PlatterOffset => platterOffset;
    public float PlatterOffsetB => platterOffsetB;
    public AudioSource FirstTrack => house.isPlaying && house.volume > music.volume ? house : music;
    public AudioSource SecondTrack => secondTrack;

    public LivingRoomDJChallenge(Transform deck, float unit, float front, Vector3 platterCenter,
        AudioSource music, AudioSource secondTrack, AudioClip baseTrack, float houseMusicVolume, AudioClip[] songChoices, BoxCollider[] songButtons,
        LivingRoomMenus.DJPanel panel, AudioClip hornClip, AudioClip dropClip, AudioClip crowdChatter, float crowdChatterVolume)
    {
        this.deck = deck;
        this.unit = unit;
        this.front = front;
        camera = Camera.main;
        rig = new GameObject("DJ Booth Challenge");
        rig.transform.SetParent(deck, false);
        this.music = music != null ? music : CreateDeckAudio("Track A");
        this.secondTrack = secondTrack != null && secondTrack != music ? secondTrack : CreateDeckAudio("Track B");
        originalVolume = this.music.volume;
        originalSpatial = this.music.spatialBlend;
        originalPitch = this.music.pitch;
        originalSecondPitch = this.secondTrack.pitch;
        originalSecondVolume = this.secondTrack.volume;
        originalSecondSpatial = this.secondTrack.spatialBlend;
        originalClip = this.music.clip;
        originalSecondClip = this.secondTrack.clip;
        originalLoop = this.music.loop;
        originalSecondLoop = this.secondTrack.loop;
        songs = songChoices;
        houseLevel = originalVolume * Mathf.Clamp01(houseMusicVolume);
        house = CreateDeckAudio("House music");
        house.clip = baseTrack != null ? baseTrack : originalClip != null ? originalClip : songs.Length > 0 ? songs[0] : null;
        house.outputAudioMixerGroup = this.music.outputAudioMixerGroup;
        house.spatialBlend = originalSpatial;
        house.loop = true;
        house.volume = houseLevel;
        this.music.Stop();
        this.secondTrack.Stop();
        this.music.volume = this.secondTrack.volume = 0f;
        if (house.clip != null)
            house.Play();

        if (crowdChatter != null)
        {
            var crowd = CreateDeckAudio("Party crowd chatter");
            crowd.clip = crowdChatter;
            crowd.loop = true;
            crowd.volume = originalVolume * Mathf.Clamp01(crowdChatterVolume);
            crowd.outputAudioMixerGroup = house.outputAudioMixerGroup;
            crowd.Play();
        }

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        activeMaterial = new Material(shader) { color = Ready };
        activeMaterial.EnableKeyword("_EMISSION");
        activeMaterial.SetColor(EmissionColor, Ready * 0.38f);
        idleMaterial = new Material(shader) { color = Idle };
        guideMaterial = new Material(shader) { color = Color.Lerp(Idle, Ready, 0.35f) };
        guideMaterial.EnableKeyword("_EMISSION");
        guideMaterial.SetColor(EmissionColor, Ready * 0.12f);

        // Volume / crossfader: a cap that slides away from the player along a lit track to a pink finish line.
        faderStart = new Vector3(0.95f * front, 1.62f, -2.40f) * unit;
        fader = CreatePart("Fader Cap", faderStart, new Vector3(0.36f, 0.20f, 0.38f) * unit);
        AddControl(Fader, fader, new Vector3(0.70f, 0.50f, 0.70f) * unit);
        Vector3 faderEnd = faderStart - Vector3.right * (front * FaderGoal * unit);
        faderTrack = CreatePart("Fader Track", (faderStart + faderEnd) * 0.5f - Vector3.up * (0.10f * unit),
            new Vector3(FaderGoal + 0.30f, 0.02f, 0.12f) * unit);
        faderTrack.GetComponent<Renderer>().sharedMaterial = guideMaterial;
        faderGuide = CreatePart("Fader Finish Line", faderEnd - Vector3.up * (0.09f * unit),
            new Vector3(0.06f, 0.03f, 0.52f) * unit);
        faderGuide.GetComponent<Renderer>().sharedMaterial = activeMaterial;

        // Crossfader: a wide cap sliding side to side across the front of the mixer, Deck A on the left of
        // its travel and Deck B on the right, on a lit track with an A and a B end stop.
        const float crossRow = 1.30f;
        crossStart = new Vector3(crossRow * front, 1.80f, -CrossHalfTravel) * unit;
        crossfader = CreatePart("Crossfader Cap", crossStart, new Vector3(0.40f, 0.20f, 0.30f) * unit);
        AddControl(Crossfader, crossfader, new Vector3(0.75f, 0.50f, 0.70f) * unit);
        var crossTrack = CreatePart("Crossfader Track", new Vector3(crossRow * front, 1.70f, 0f) * unit,
            new Vector3(0.12f, 0.02f, CrossHalfTravel * 2f + 0.30f) * unit);
        crossTrack.GetComponent<Renderer>().sharedMaterial = guideMaterial;
        for (int end = -1; end <= 1; end += 2)
        {
            var stop = CreatePart(end < 0 ? "Crossfader A Stop" : "Crossfader B Stop",
                new Vector3(crossRow * front, 1.71f, end * (CrossHalfTravel + 0.12f)) * unit,
                new Vector3(0.46f, 0.03f, 0.05f) * unit);
            stop.GetComponent<Renderer>().sharedMaterial = activeMaterial;
        }

        BuildDeckButtons();

        // Start / new mix pad and the two FX pads along the front edge.
        Vector3 pad = new Vector3(2.75f * front, 1.83f, 0f) * unit;
        AddControl(StartPad, CreatePart("Start Pad", pad + Vector3.up * (0.06f * unit),
            new Vector3(0.86f, 0.30f, 0.90f) * unit), new Vector3(1.0f, 0.55f, 1.05f) * unit);
        for (int i = 0; i < 2; i++)
        {
            Vector3 position = new Vector3(2.75f * front, 1.83f, i == 0 ? -2.45f : 2.45f) * unit;
            AddControl(3 + i, CreatePart(i == 0 ? "Air Horn Pad" : "Bass Drop Pad", position + Vector3.up * (0.06f * unit),
                new Vector3(0.86f, 0.30f, 1.0f) * unit), new Vector3(1.0f, 0.55f, 1.15f) * unit);
        }

        // Record: the whole platter is grabbable; the pink marker rides the edge so the turn is visible.
        this.platterCenter = new Vector3(platterCenter.x, 1.88f * unit, -platterCenter.z);
        scratchCueRest = new Vector3(0f, 0f, -1.78f * unit);
        scratchCue = CreatePart("Record Marker", this.platterCenter + scratchCueRest,
            new Vector3(0.34f, 0.11f, 0.22f) * unit);
        controlRenderers[Record] = scratchCue.GetComponent<Renderer>();
        controlRest[Record] = scratchCue.localPosition;
        targets[Record] = AddTarget("Record Grab Area", this.platterCenter, new Vector3(3.70f, 0.40f, 3.70f) * unit);
        platterCenterB = new Vector3(this.platterCenter.x, this.platterCenter.y, -this.platterCenter.z);
        scratchCueB = CreatePart("Record B Marker", platterCenterB + scratchCueRest, new Vector3(0.34f, 0.11f, 0.22f) * unit);
        controlRenderers[RecordB] = scratchCueB.GetComponent<Renderer>();
        controlRest[RecordB] = scratchCueB.localPosition;
        targets[RecordB] = AddTarget("Record B Grab Area", platterCenterB, new Vector3(3.70f, 0.40f, 3.70f) * unit);

        standMarker = CreateStandMarker();

        djPopup = panel.root;
        instructionTitle = panel.title;
        prompt = panel.goal;
        meterLabel = panel.meter;
        progressFill = panel.fill;
        instructionAction = panel.action;
        navigationHint = panel.navigation;
        foreach (BoxCollider hit in songButtons)
        {
            var cap = hit.GetComponentInChildren<MeshRenderer>();
            songPads.Add((hit, cap));
        }
        for (int hand = 0; hand < 2; hand++)
        {
            var line = new GameObject(hand == 0 ? "Left Deck Pointer" : "Right Deck Pointer").AddComponent<LineRenderer>();
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.startWidth = 0.004f;
            line.endWidth = 0.0015f;
            line.sharedMaterial = activeMaterial;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.enabled = false;
            pointers[hand] = line;
        }
        fxAudio = rig.AddComponent<AudioSource>();
        fxAudio.playOnAwake = false;
        fxAudio.spatialBlend = 0.5f;
        hornVoice = CreateDeckAudio("Horn");
        dropVoice = CreateDeckAudio("Drop");
        generatedHorn = hornClip == null ? MakeAirHorn() : null;
        airHorn = hornClip != null ? hornClip : generatedHorn;
        customDrop = dropClip;
        foreach (AudioClip song in songs)
        {
            if (customDrop != null || song == null || drops.ContainsKey(song))
                continue;
            // Tonics of the three authored 120 BPM loops, in the bass register.
            float root = song.name switch { "Neon Steps" => 98.00f, "Porch Lights" => 87.31f, _ => 65.41f };
            drops.Add(song, MakeBassDrop(root));
        }
        for (int hand = 0; hand < 2; hand++)
        {
            GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dot.name = hand == 0 ? "Left Fingertip Cursor" : "Right Fingertip Cursor";
            UnityEngine.Object.Destroy(dot.GetComponent<Collider>());
            dot.GetComponent<Renderer>().sharedMaterial = activeMaterial;
            dot.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            dot.SetActive(false);
            cursors[hand] = dot.transform;
        }
        ShowStep();
    }

    private void AddControl(int index, Transform part, Vector3 grabSize)
    {
        controlRenderers[index] = part.GetComponent<Renderer>();
        controlRest[index] = part.localPosition;
        var target = AddTarget(part.name + " Grab Area", part.localPosition, grabSize);
        target.transform.SetParent(part, true);
        targets[index] = target;
        if (IsPad(index))
            controlRenderers[index].sharedMaterial = padMaterial;
    }

    private void SetPadFace(int index, Color color)
    {
        controlGlow.Clear();
        controlGlow.SetFloat(PadIndex, index == StartPad ? (step == Step.Complete ? 3f : 0f) : index == AirHornPad ? 1f : 2f);
        controlGlow.SetFloat(FaceDirection, -front);
        controlGlow.SetColor(PadColor, color);
        controlRenderers[index].SetPropertyBlock(controlGlow);
    }

    private Transform CreateStandMarker()
    {
        // Find the floor in front of the decks so the player knows where everything is in reach.
        float scale = Mathf.Max(deck.lossyScale.x, 1e-4f);
        float frontEdge = BoothFrontEdge * unit + StandDistance / scale;
        Vector3 above = deck.TransformPoint(new Vector3(frontEdge * front, 1.9f * unit, 0f));
        if (!Physics.Raycast(above, Vector3.down, out RaycastHit floor, 4f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore))
            return null;

        StandSpot = floor.point;
        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ring.name = "DJ Stand Here";
        UnityEngine.Object.Destroy(ring.GetComponent<Collider>());
        ring.GetComponent<Renderer>().sharedMaterial = activeMaterial;
        ring.transform.SetParent(rig.transform, false);
        ring.transform.position = floor.point + Vector3.up * 0.006f;
        ring.transform.localScale = new Vector3(0.42f, 0.004f, 0.42f) / scale;
        return ring.transform;
    }

    private AudioSource CreateDeckAudio(string name)
    {
        var channel = new GameObject(name);
        channel.transform.SetParent(rig.transform, false);
        var source = channel.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 2.5f;
        source.maxDistance = 15f;
        return source;
    }

    private void BuildDeckButtons()
    {
        for (int side = 0; side < 2; side++)
        {
            float sign = side == 0 ? -1f : 1f;
            for (int i = 0; i < BluePadZ.Length; i++)
                AddDeckButton(new Vector3(1.95f, 1.56f, sign * BluePadZ[i]) * unit, new Vector3(0.32f, 0.10f, 0.32f) * unit,
                    side, i);
        }
        for (int i = 0; i < MixerButtonZ.Length; i++)
        {
            AddDeckButton(new Vector3(0.23f, 1.63f, MixerButtonZ[i]) * unit, new Vector3(0.24f, 0.10f, 0.20f) * unit, -1, i);
            stabs[i] = MakeStab(i);
        }
    }

    private void AddDeckButton(Vector3 top, Vector3 size, int deck, int effect)
    {
        // A thin glowing cap on the model's button shows when it is on (or was just pressed).
        Transform cap = CreatePart((deck < 0 ? "Mixer Button " : deck == 0 ? "Deck A Pad " : "Deck B Pad ") + (effect + 1),
            top + Vector3.up * (0.012f * unit), new Vector3(size.x * 0.92f, 0.025f * unit, size.z * 0.92f));
        var glow = cap.GetComponent<Renderer>();
        glow.sharedMaterial = activeMaterial;
        glow.enabled = false;
        glow.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        deckButtons.Add(new DeckButton { center = top, size = size, deck = deck, effect = effect, glow = glow });
    }

    private void UpdateDeckButtons(float dt)
    {
        bool live = step != Step.PickSongs && music != null && music.isPlaying;
        for (int hand = 0; hand < 2; hand++)
        {
            pointedButton[hand] = -1;
            bool tracked = LivingRoomInput.IsTracked(hand);
            if (!live || !tracked || heldControl[hand] >= 0 || touchedPad[hand] >= 0)
            {
                buttonInside[hand] = -1;
                continue;
            }

            // Touch: a fingertip pressing into a button taps it once.
            Vector3 tip = deck.InverseTransformPoint(LivingRoomInput.Fingertip(hand));
            int touched = -1;
            for (int b = 0; b < deckButtons.Count; b++)
            {
                DeckButton button = deckButtons[b];
                Vector3 offset = tip - button.center;
                Vector3 half = button.size * 0.5f + Vector3.one * (0.10f * unit);
                if (Mathf.Abs(offset.x) <= half.x && Mathf.Abs(offset.z) <= half.z && offset.y <= 0.35f * unit
                    && offset.y >= -0.25f * unit)
                {
                    touched = b;
                    break;
                }
            }
            if (touched >= 0 && touched != buttonInside[hand])
                Press(touched, hand);
            buttonInside[hand] = touched;
            if (touched >= 0 || pointedControl[hand] >= 0)
                continue;

            // Point: the laser on a button plus a trigger pull presses it from further away.
            Ray aim = LivingRoomInput.AimRay(hand);
            var local = new Ray(deck.InverseTransformPoint(aim.origin), deck.InverseTransformDirection(aim.direction));
            float best = float.MaxValue;
            for (int b = 0; b < deckButtons.Count; b++)
            {
                DeckButton button = deckButtons[b];
                var bounds = new Bounds(button.center, button.size + Vector3.one * (0.06f * unit));
                if (bounds.IntersectRay(local, out float distance) && distance < best)
                {
                    best = distance;
                    pointedButton[hand] = b;
                }
            }
            if (pointedButton[hand] < 0)
                continue;
            Vector3 hit = deck.TransformPoint(local.GetPoint(best));
            pointedDistance[hand] = Vector3.Distance(aim.origin, hit);
            if (pointedDistance[hand] > PointReach)
            {
                pointedButton[hand] = -1;
                continue;
            }
            if (triggerPressed[hand])
                Press(pointedButton[hand], hand);
        }

        foreach (DeckButton button in deckButtons)
        {
            button.flash = Mathf.MoveTowards(button.flash, 0f, dt * 4f);
            // No signs or idle glow: these are for playing around and discovering. A button only lights
            // for a moment when pressed, and stays lit while its effect is on.
            bool lit = live && (button.on || button.flash > 0.05f);
            if (button.glow.enabled != lit)
                button.glow.enabled = lit;
        }
    }

    private void Press(int index, int hand)
    {
        DeckButton button = deckButtons[index];
        button.flash = 1f;
        Pulse(hand, 0.3f, 0.04f);
        AddHype(0.02f);
        if (button.deck < 0)
        {
            fxAudio.PlayOneShot(stabs[button.effect], 0.55f);
            return;
        }
        AudioSource source = button.deck == 0 ? music : secondTrack;
        if (source == null)
            return;
        if (button.effect == 6)
        {
            // Stutter: jump back a quarter second, like a loop roll.
            if (source.clip != null)
                source.time = Mathf.Repeat(source.time - 0.25f, Mathf.Max(source.clip.length - 0.05f, 0.05f));
            return;
        }
        button.on = !button.on;
        Behaviour filter = button.effect switch
        {
            0 => Filter<AudioHighPassFilter>(source, f => f.cutoffFrequency = 700f),
            1 => Filter<AudioLowPassFilter>(source, f => f.cutoffFrequency = 900f),
            2 => Filter<AudioEchoFilter>(source, f => { f.delay = 320f; f.decayRatio = 0.4f; f.wetMix = 0.45f; }),
            3 => Filter<AudioReverbFilter>(source, f => f.reverbPreset = AudioReverbPreset.Hallway),
            4 => Filter<AudioChorusFilter>(source, f => { f.dryMix = 0.6f; f.wetMix1 = 0.4f; f.wetMix2 = 0.4f; }),
            _ => Filter<AudioDistortionFilter>(source, f => f.distortionLevel = 0.45f),
        };
        filter.enabled = button.on;
    }

    private T Filter<T>(AudioSource source, System.Action<T> setup) where T : Behaviour
    {
        if (!source.TryGetComponent(out T filter))
        {
            filter = source.gameObject.AddComponent<T>();
            setup(filter);
            deckFilters.Add(filter);
        }
        return filter;
    }

    private static AudioClip MakeStab(int note)
    {
        // A short plucked synth stab; the seven buttons climb a pentatonic scale.
        int[] semitones = { 0, 3, 5, 7, 10, 12, 15 };
        float frequency = 220f * Mathf.Pow(2f, semitones[note] / 12f);
        const int rate = 24000;
        var samples = new float[rate * 2 / 5];
        for (int i = 0; i < samples.Length; i++)
        {
            float t = (float)i / rate;
            float envelope = Mathf.Exp(-t * 9f) * Mathf.Clamp01(t * 400f);
            float wave = Mathf.Sin(2f * Mathf.PI * frequency * t) * 0.6f
                + Mathf.Sin(2f * Mathf.PI * frequency * 2.01f * t) * 0.25f
                + Mathf.Sin(2f * Mathf.PI * frequency * 0.5f * t) * 0.3f;
            samples[i] = wave * envelope * 0.5f;
        }
        AudioClip clip = AudioClip.Create("Stab " + (note + 1), samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private Transform CreatePart(string name, Vector3 center, Vector3 scale)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        Collider collider = part.GetComponent<Collider>();
        collider.enabled = false;
        UnityEngine.Object.Destroy(collider);
        part.transform.SetParent(rig.transform, false);
        part.transform.localPosition = center;
        part.transform.localScale = scale;
        return part.transform;
    }

    private BoxCollider AddTarget(string name, Vector3 position, Vector3 size)
    {
        // Trigger volumes only: they mark reach zones without pushing hands or blocking the teleport ray.
        var target = new GameObject(name);
        target.transform.SetParent(rig.transform, false);
        target.transform.localPosition = position;
        var collider = target.AddComponent<BoxCollider>();
        collider.isTrigger = true;
        collider.size = size + Vector3.one * (0.32f * unit);
        return collider;
    }

    private bool Expects(int index)
    {
        if (songs.Length < 2)
            return false;

        return step switch
        {
            Step.PickSongs => index == StartPad && songSelection[0] >= 0 && songSelection[1] >= 0,
            Step.Fader => index == Fader,
            Step.Crossfade => index == Crossfader,
            Step.Scratch => index == Record || index == RecordB,
            Step.Hype => (index == AirHornPad && (fxPadsHit & 1) == 0) || (index == BassDropPad && (fxPadsHit & 2) == 0),
            _ => true
        };
    }

    private static bool IsPad(int index) => index == StartPad || index == AirHornPad || index == BassDropPad;

    private void Begin(int index, Vector3 point, int hand)
    {
        flash[index] = 1f;
        Pulse(hand, 0.38f, 0.06f);
        if (index == AirHornPad || index == BassDropPad)
        {
            TriggerFx(index, hand);
            return;
        }
        if (index == StartPad)
        {
            if (step == Step.Complete)
            {
                songSelection[0] = songSelection[1] = -1;
                nextDeck = 0;
                foreach (DeckButton button in deckButtons)
                    button.on = false;
                foreach (Behaviour filter in deckFilters)
                {
                    if (filter != null)
                        filter.enabled = false;
                }
                if (house.clip != null && !house.isPlaying)
                {
                    house.volume = 0f;
                    house.Play();
                }
                Advance(Step.PickSongs, hand);
                return;
            }
            faderTravel = 0f;
            music.Stop();
            secondTrack.Stop();
            music.clip = songs[songSelection[0]];
            secondTrack.clip = songs[songSelection[1]];
            music.loop = secondTrack.loop = true;
            music.volume = secondTrack.volume = 0f;
            music.pitch = originalPitch;
            secondTrack.pitch = originalSecondPitch;
            music.Play();
            scratchTravel = 0f;
            platterOffset = platterOffsetB = 0f;
            fader.localPosition = faderStart;
            crossBlend = 0f;
            crossfader.localPosition = crossStart;
            ApplyMix();
            Advance(Step.Fader, hand);
            return;
        }

        heldControl[hand] = index;
        if (index == Record || index == RecordB)
        {
            AudioSource track = index == Record ? music : secondTrack;
            if (!track.isPlaying)
                track.Play();
            ApplyMix();
        }
        lastPoint[hand] = point;
        lastTick[hand] = 0;
        scratchByHand[hand] = 0f;
    }

    public void Update(float platterRpm)
    {
        float dt = Time.deltaTime;
        UpdateBooth();
        ReadButtons();
        UpdateHands();
        float targetFade = step == Step.PickSongs ? 0f : 1f;
        if (deckFade != targetFade)
        {
            deckFade = Mathf.MoveTowards(deckFade, targetFade, dt / HandoffSeconds);
            house.volume = houseLevel * Mathf.Cos(deckFade * Mathf.PI * 0.5f);
            ApplyMix();
            if (deckFade == 1f)
                house.Stop();
            else if (deckFade == 0f)
            {
                music.Stop();
                secondTrack.Stop();
            }
        }
        UpdateDeckButtons(dt);
        float degreesPerSecond = platterRpm * 6f;
        DriveDeck(0, music, dt, degreesPerSecond);
        DriveDeck(1, secondTrack, dt, degreesPerSecond);
        ApplyMix();
        if (step == Step.Complete)
            hype = Mathf.Max(0f, hype - dt * 0.035f);
        CrowdHype = Mathf.Lerp(CrowdHype, hype, 1f - Mathf.Exp(-dt * 3f));
        UpdateFeedback(dt);
    }

    private void ReadButtons()
    {
        for (int hand = 0; hand < 2; hand++)
        {
            bool tracked = LivingRoomInput.IsTracked(hand);
            // Either the index trigger or the grip grabs: people reach for whichever feels natural. Each is
            // read on its own, so a trigger pull still counts while the grip is already being squeezed (which
            // is how most people hold a Quest controller).
            float triggerValue = tracked ? LivingRoomInput.Trigger(hand) : 0f;
            float gripValue = tracked ? LivingRoomInput.Grip(hand) : 0f;
            bool triggerDown = triggerValue >= (controlTrigger[hand] ? 0.30f : 0.55f);
            bool gripDown = gripValue >= (controlGrip[hand] ? 0.30f : 0.55f);
            gripPressed[hand] = gripDown && !controlGrip[hand];
            triggerPressed[hand] = triggerDown && !controlTrigger[hand];
            controlTrigger[hand] = triggerDown;
            controlGrip[hand] = gripDown;
        }
    }

    private void UpdateHands()
    {
        nearControl = -1;
        float best = float.MaxValue;
        for (int hand = 0; hand < 2; hand++)
        {
            bool tracked = LivingRoomInput.IsTracked(hand);
            bool started = triggerPressed[hand] || gripPressed[hand];
            pointedControl[hand] = -1;
            if (atTable && ChoosingSongs && tracked && heldControl[hand] < 0)
            {
                UpdateSongInput(hand, started);
                handNear[hand] = touchedPad[hand] = -1;
                continue;
            }
            touchedSong[hand] = aimedSong[hand] = -1;
            if (heldControl[hand] >= 0)
            {
                if (controlTrigger[hand] || controlGrip[hand])
                {
                    Ray grabRay = LivingRoomInput.AimRay(hand);
                    Vector3 grabPoint = rayGrab[hand]
                        ? grabRay.origin + grabRay.direction * pointedDistance[hand]
                        : LivingRoomInput.Fingertip(hand);
                    if (rayGrab[hand])
                        pointedControl[hand] = heldControl[hand];
                    Drag(hand, deck.InverseTransformPoint(grabPoint));
                }
                else
                    Release(hand);
                continue;
            }
            if (!tracked || !nearBoothNow)
            {
                handNear[hand] = -1;
                touchedPad[hand] = -1;
                continue;
            }

            Vector3 tip = LivingRoomInput.Fingertip(hand);
            int target = ClosestControl(tip, out float distance);
            if (target != handNear[hand])
            {
                handNear[hand] = target;
                if (target >= 0)
                    Pulse(hand, 0.12f, 0.025f);
            }
            if (target >= 0 && distance < best)
            {
                best = distance;
                nearControl = target;
            }

            // Pads also press by simply tapping them with a fingertip.
            bool inside = target >= 0 && IsPad(target) && distance <= 0f;
            bool tapped = inside && touchedPad[hand] != target && Time.time >= padReadyAt[target];
            touchedPad[hand] = inside ? target : -1;

            if (target >= 0 && (started || tapped) && (!IsPad(target) || Time.time >= padReadyAt[target]))
            {
                if (IsPad(target))
                    padReadyAt[target] = Time.time + 0.45f;
                rayGrab[hand] = false;
                Begin(target, deck.InverseTransformPoint(tip), hand);
                continue;
            }

            if (target >= 0 || !nearBoothNow)
                continue;
            Ray aim = LivingRoomInput.AimRay(hand);
            float nearest = PointReach;
            for (int i = 0; i < targets.Length; i++)
            {
                if (!targets[i].enabled || IsHeld(i))
                    continue;
                if (targets[i].Raycast(aim, out RaycastHit hit, nearest))
                {
                    nearest = hit.distance;
                    pointedControl[hand] = i;
                    pointedDistance[hand] = hit.distance;
                }
            }
            int pointed = pointedControl[hand];
            if (pointed < 0)
                continue;
            if (nearControl < 0)
                nearControl = pointed;
            if (triggerPressed[hand] && !(IsPad(pointed) && Time.time < padReadyAt[pointed]))
            {
                if (IsPad(pointed))
                    padReadyAt[pointed] = Time.time + 0.45f;
                rayGrab[hand] = true;
                Begin(pointed, deck.InverseTransformPoint(aim.origin + aim.direction * pointedDistance[hand]), hand);
            }
        }
    }

    /// <summary>How far the laser reaches when pointing at a deck control.</summary>
    private const float PointReach = 2.5f;

    private int ClosestControl(Vector3 point, out float distance)
    {
        distance = Reach;
        int nearest = -1;
        for (int i = 0; i < targets.Length; i++)
        {
            if (!targets[i].enabled || IsHeld(i))
                continue;
            float gap = Vector3.Distance(targets[i].ClosestPoint(point), point);
            if (gap > distance)
                continue;
            distance = gap;
            nearest = i;
        }
        return nearest;
    }

    private void UpdateBooth()
    {
        bool nearBooth = false;
        bool onSpot = standMarker == null;
        if (camera != null)
        {
            Vector3 offset = camera.transform.position - deck.position;
            offset.y = 0f;
            nearBooth = offset.sqrMagnitude < 2.6f * 2.6f;
            if (standMarker != null)
            {
                Vector3 spot = camera.transform.position - standMarker.position;
                spot.y = 0f;
                onSpot = spot.sqrMagnitude < 0.30f * 0.30f;
                standMarker.gameObject.SetActive(nearBooth && !onSpot);
            }
            var walking = LivingRoomLocomotion.Active;
            if (walking != null)
            {
                // Hold still while working a control, and slow down near the decks for fine positioning.
                walking.Frozen = AnyHeld;
                walking.Speed = offset.sqrMagnitude < 1.5f * 1.5f
                    ? LivingRoomLocomotion.BoothSpeed : LivingRoomLocomotion.WalkSpeed;
            }
        }
        navigationHint.text = ChoosingSongs
            ? "Choose two tracks, then follow the glowing hand at the table."
            : AnyHeld ? "Let go to move again"
            : !onSpot ? "Left stick: walk onto the pink circle"
            : "Everything is in reach from here";
        nearBoothNow = nearBooth;
        atTable = false;
        if (camera != null)
        {
            float scale = Mathf.Max(deck.lossyScale.x, 1e-4f);
            Vector3 stand = StandSpot ?? deck.TransformPoint(
                Vector3.right * (front * (BoothFrontEdge * unit + StandDistance / scale)));
            Vector3 player = camera.transform.position;
            Vector3 toStand = Vector3.ProjectOnPlane(stand - player, Vector3.up);
            Vector3 localPlayer = deck.InverseTransformPoint(new Vector3(player.x, deck.position.y, player.z));
            bool behindTable = localPlayer.x * front >= BoothFrontEdge * unit;
            atTable = behindTable && toStand.sqrMagnitude <= MenuActivationRadius * MenuActivationRadius;
            if (!atTable && ChoosingSongs && songPads.Count > 0)
            {
                Vector3 toPads = Vector3.ProjectOnPlane(player - songPads[songPads.Count / 2].hit.transform.position, Vector3.up);
                atTable = toPads.sqrMagnitude <= MenuActivationRadius * MenuActivationRadius;
            }
        }

    }

    private void UpdateFeedback(float dt)
    {
        float progress = step switch
        {
            Step.Fader => Mathf.Clamp01(faderTravel / (unit * FaderGoal)),
            Step.Crossfade or Step.Complete => crossBlend,
            Step.Scratch => Mathf.Clamp01(scratchTravel / ScratchGoalDegrees),
            Step.PickSongs => (songSelection[0] >= 0 ? 0.5f : 0f) + (songSelection[1] >= 0 ? 0.5f : 0f),
            _ => 0f
        };
        bool pickingRecords = step == Step.PickSongs && (songSelection[0] < 0 || songSelection[1] < 0);
        reachHint = Mathf.Max(0f, reachHint - dt);
        reachHintBlocked = Mathf.Max(0f, reachHintBlocked - dt);
        for (int hand = 0; hand < 2; hand++)
        {
            if (triggerPressed[hand] && atTable && heldControl[hand] < 0 && handNear[hand] < 0 && pointedControl[hand] < 0 && !pickingRecords
                && reachHintBlocked <= 0f)
                reachHint = 3f;
        }

        bool showingHype = step is Step.Hype or Step.Complete;
        progressFill.anchorMax = new Vector2(showingHype ? hype : progress, 1f);
        // Name the bar so the crowd hype meter is not mistaken for unfinished progress.
        meterLabel.text = showingHype ? $"CROWD HYPE  {Mathf.RoundToInt(hype * 100f)}%"
            : step == Step.PickSongs ? "TRACKS LOADED" : "STEP PROGRESS";

        scratchCue.localPosition = platterCenter + Quaternion.AngleAxis(platterOffset, Vector3.up) * scratchCueRest;
        scratchCue.localRotation = Quaternion.AngleAxis(platterOffset, Vector3.up);
        controlRest[Record] = scratchCue.localPosition;
        scratchCueB.localPosition = platterCenterB + Quaternion.AngleAxis(platterOffsetB, Vector3.up) * scratchCueRest;
        scratchCueB.localRotation = Quaternion.AngleAxis(platterOffsetB, Vector3.up);
        controlRest[RecordB] = scratchCueB.localPosition;

        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 4.2f);
        for (int i = 0; i < controlRenderers.Length; i++)
        {
            flash[i] = Mathf.MoveTowards(flash[i], 0f, dt * 5f);
            if (!targets[i].enabled)
                continue;
            float glow = IsHeld(i) ? 1.4f : i == nearControl ? 1.0f : 0.22f + 0.32f * pulse;
            float intensity = Mathf.Max(glow, flash[i] * 1.8f);
            if (IsPad(i))
                SetPadFace(i, Ready * (0.65f + 0.35f * intensity));
            else
            {
                controlGlow.Clear();
                controlGlow.SetColor(EmissionColor, Ready * intensity);
                controlRenderers[i].SetPropertyBlock(controlGlow);
            }
            if (IsPad(i))
            {
                // Pads dip when pressed so taps feel physical.
                controlRenderers[i].transform.localPosition = controlRest[i] - Vector3.up * (flash[i] * 0.10f * unit);
            }
        }

        UpdateCursors();
        UpdateGuide(dt);

        string heldActions = null;
        for (int hand = 0; hand < heldControl.Length; hand++)
        {
            int held = heldControl[hand];
            string action;
            if (held == Fader)
            {
                int percent = Mathf.RoundToInt(Mathf.Clamp01(faderTravel / (unit * FaderGoal)) * 100f);
                action = $"VOLUME {percent}%";
                Tick(hand, Mathf.FloorToInt(percent / 10f), 0.16f);
            }
            else if (held == Crossfader)
            {
                int percent = Mathf.RoundToInt(crossBlend * 100f);
                action = $"A {100 - percent}%   ·   B {percent}%";
                Tick(hand, Mathf.FloorToInt(crossBlend * 10f), 0.16f);
            }
            else if (held == Record || held == RecordB)
            {
                action = step == Step.Complete ? "SCRATCHING"
                    : $"SCRATCH {Mathf.Min(100, Mathf.RoundToInt(progress * 100f))}%";
                Tick(hand, Mathf.FloorToInt(scratchByHand[hand] / 15f), 0.12f);
            }
            else
                continue;
            heldActions = heldActions == null ? action : $"{heldActions}  /  {action}";
        }
        if (heldActions != null)
            SetActionText(heldActions);
        else
        {
            SetActionText(nearControl == Fader ? "IN REACH · TRIGGER OR GRIP TO GRAB"
                : nearControl == Record || nearControl == RecordB ? "IN REACH · HOLD TRIGGER OR GRIP AND RUB"
                : nearControl >= 0 ? "IN REACH · TAP OR PRESS TRIGGER"
                : reachHint > 0f ? "TOUCH THE GLOWING CONTROL OR POINT AND TRIGGER"
                : step == Step.Complete ? $"CROWD HYPE {Mathf.RoundToInt(hype * 100f)}%"
                : step == Step.Hype && fxPadsHit == 1 ? "NICE! NOW TAP BASS DROP"
                : step == Step.Hype && fxPadsHit == 2 ? "NICE! NOW TAP AIR HORN"
                : actionHint);
        }
    }

    private void UpdateCursors()
    {
        // Mark the ray hit on a menu, or the fingertip when reaching for a physical control.
        for (int hand = 0; hand < 2; hand++)
        {
            bool show = nearBoothNow && LivingRoomInput.IsTracked(hand);
            if (cursors[hand].gameObject.activeSelf != show)
                cursors[hand].gameObject.SetActive(show);
            if (!show)
                continue;
            bool inReach = handNear[hand] >= 0 || heldControl[hand] >= 0;
            cursors[hand].position = LivingRoomInput.Fingertip(hand);
            cursors[hand].localScale = Vector3.one * (inReach ? 0.018f : 0.010f);
        }
    }

    private void UpdateGuide(float dt)
    {
        // The pink guide hand shows what to do next whenever the player is not already doing it.
        bool busy = AnyHeld;
        idleTime = busy ? 0f : idleTime + dt;
        int control = step switch
        {
            Step.PickSongs => Expects(StartPad) ? StartPad : -1,
            Step.Fader => Fader,
            Step.Crossfade => Crossfader,
            Step.Scratch => Record,
            Step.Hype => (fxPadsHit & 1) == 0 ? AirHornPad : BassDropPad,
            _ => -1
        };
        bool showSongs = ChoosingSongs && songPads.Count > 0;
        bool want = atTable && (showSongs || control >= 0) && songs.Length >= 2 && !busy && idleTime > 0.8f;
        if (want && guideHand == null)
            CreateGuideHand();
        guideAlpha = Mathf.MoveTowards(guideAlpha, want ? 0.7f : 0f, dt * 2.5f);
        if (guideHand == null)
            return;
        bool visible = guideAlpha > 0.01f;
        if (guideHand.activeSelf != visible)
            guideHand.SetActive(visible);
        if (!visible)
        {
            guideClock = 0f;
            return;
        }
        guideClock += dt;
        // Fading out after the step moved on: nothing left to demonstrate (no control or vinyl to point at).
        if (control < 0 && !showSongs)
        {
            guideAlpha = 0f;
            guideHand.SetActive(false);
            return;
        }
        Color tint = Ready;
        tint.a = guideAlpha;
        ghostMaterial.SetColor("_BaseColor", tint);

        // Demonstrate the move: tap the pad, push the slider away, or rub the record.
        float scale = Mathf.Max(deck.lossyScale.x, 1e-4f);
        Vector3 local;
        if (showSongs)
        {
            const float tapDuration = 1.4f;
            int loaded = songSelection[0];
            int available = songPads.Count - (loaded >= 0 ? 1 : 0);
            int index = Mathf.FloorToInt(guideClock / tapDuration) % available;
            if (loaded >= 0 && index >= loaded)
                index++;
            var hit = songPads[index].hit;
            Vector3 top = hit.transform.TransformPoint(hit.center + Vector3.up * (hit.size.y * 0.5f));
            float lift = 0.025f * (1f + Mathf.Cos(guideClock * 2f * Mathf.PI / tapDuration));
            local = deck.InverseTransformPoint(top + hit.transform.up * lift);
        }
        else if (control == Crossfader)
        {
            // Slide the cap from the A end across to the B end.
            float t = Mathf.Repeat(guideClock / 2.2f, 1f);
            float slide = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.7f));
            local = crossStart + Vector3.up * (0.14f * unit) + Vector3.forward * (2f * CrossHalfTravel * unit * slide);
        }
        else if (control == Fader)
        {
            float t = Mathf.Repeat(guideClock / 2.2f, 1f);
            float slide = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.7f));
            local = faderStart + Vector3.up * (0.14f * unit) - Vector3.right * (front * FaderGoal * unit * slide);
        }
        else if (control == Record)
        {
            float swing = Mathf.Sin(guideClock * Mathf.PI * 2f / 1.3f) * 28f;
            local = platterCenter + Quaternion.AngleAxis(swing, Vector3.up) * scratchCueRest + Vector3.up * (0.10f * unit);
        }
        else
        {
            float press = 0.5f + 0.5f * Mathf.Cos(guideClock * Mathf.PI * 2f / 1.3f);
            local = controlRest[control] + Vector3.up * (0.20f * unit + press * 0.05f / scale);
        }
        Vector3 target = deck.TransformPoint(local);
        // Pose the hand relative to the viewer: reaching in from the side and tilted so its back faces
        // the camera, which reads clearly as a hand instead of a foreshortened blob.
        Vector3 eye = camera != null ? camera.transform.position : target - deck.TransformDirection(Vector3.right * -front);
        Vector3 view = target - eye;
        view.y = 0f;
        view = view.sqrMagnitude > 1e-4f ? view.normalized : Vector3.forward;
        Vector3 side = Vector3.Cross(Vector3.up, view).normalized;
        // Shown in profile across the player's view, pointing down at the control with the back of the
        // hand turned toward the player's eyes, so the whole hand is visible from where they stand.
        Vector3 fingers = (-side * 0.8f + Vector3.down * 0.6f).normalized;
        Vector3 back = Vector3.ProjectOnPlane(eye - target, fingers).normalized;
        guideHand.transform.rotation = Quaternion.LookRotation(fingers, back) * Quaternion.Inverse(guidePalmLocal);
        guideHand.transform.position += target - guideTip.position;
    }

    private void CreateGuideHand()
    {
        LivingRoomHands hands = LivingRoomInput.Hands;
        if (hands == null || !hands.Ready)
            return;
        if (ghostMaterial == null)
        {
            ghostMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Guide Hand Ghost" };
            ghostMaterial.SetFloat("_Surface", 1f);
            ghostMaterial.SetFloat("_Blend", 0f);
            ghostMaterial.SetFloat("_ZWrite", 0f);
            ghostMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            ghostMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            ghostMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            ghostMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        guideHand = hands.CreatePointingGuide(1, ghostMaterial, out guideTip, out Transform palm);
        if (guideHand == null)
            return;
        if (guideTip == null || palm == null)
        {
            UnityEngine.Object.Destroy(guideHand);
            guideHand = null;
            return;
        }
        guidePalmLocal = Quaternion.Inverse(guideHand.transform.rotation) * palm.rotation;
        guideHand.SetActive(false);
    }

    private void Tick(int hand, int bucket, float strength)
    {
        if (bucket == lastTick[hand])
            return;
        lastTick[hand] = bucket;
        Pulse(hand, strength, 0.02f);
        if (step >= Step.Crossfade)
            AddHype(heldControl[hand] == Fader ? 0.03f : 0.02f);
    }

    private static void Pulse(int hand, float amplitude, float duration)
    {
        if (hand < 0)
            return;
        LivingRoomInput.Haptic(hand, amplitude, duration);
    }

    private void SetActionText(string value)
    {
        instructionAction.text = value;
    }

    private void Drag(int hand, Vector3 point)
    {
        int held = heldControl[hand];
        if (held == Fader)
        {
            // Any push away from the player moves the cap; sideways wobble is ignored.
            faderTravel = Mathf.Clamp(faderTravel - (point.x - lastPoint[hand].x) * front * 1.35f, 0f, unit);
            fader.localPosition = faderStart - Vector3.right * (faderTravel * front);
            float blend = Mathf.Clamp01(faderTravel / (unit * FaderGoal));
            // The volume fader is always the master level; the crossfader decides how much of each deck.
            ApplyMix();
            if (blend >= 1f && step == Step.Fader)
                Advance(Step.Scratch, hand);
        }
        else if (held == Crossfader)
        {
            // Slide side to side (across the deck); any push toward or away from the player is ignored.
            float along = Mathf.Clamp(crossfader.localPosition.z + (point.z - lastPoint[hand].z) * 1.25f,
                -CrossHalfTravel * unit, CrossHalfTravel * unit);
            crossfader.localPosition = new Vector3(crossStart.x, crossStart.y, along);
            crossBlend = Mathf.InverseLerp(-CrossHalfTravel * unit, CrossHalfTravel * unit, along);
            ApplyMix();
            if (crossBlend >= 0.98f && step == Step.Crossfade)
                Advance(Step.Hype, hand);
        }
        else if (held == Record || held == RecordB)
        {
            int side = held == Record ? 0 : 1;
            Vector3 center = side == 0 ? platterCenter : platterCenterB;
            // Hand travel around the platter turns it; a minimum lever arm keeps rubs near the label working.
            Vector3 from = Vector3.ProjectOnPlane(lastPoint[hand] - center, Vector3.up);
            Vector3 to = Vector3.ProjectOnPlane(point - center, Vector3.up);
            float radius = Mathf.Max(from.magnitude, 1.2f * unit);
            Vector3 tangent = Vector3.Cross(Vector3.up, from.sqrMagnitude > 1e-6f ? from.normalized : Vector3.forward);
            float delta = Mathf.Clamp(Vector3.Dot(to - from, tangent) / radius * Mathf.Rad2Deg, -25f, 25f);
            if (side == 0)
                platterOffset = Mathf.Repeat(platterOffset + delta, 360f);
            else
                platterOffsetB = Mathf.Repeat(platterOffsetB + delta, 360f);
            scratchTravel += Mathf.Abs(delta);
            scratchByHand[hand] += Mathf.Abs(delta);
            float rate = delta / Mathf.Max(Time.deltaTime, 0.005f);
            deckSpin[side] = Mathf.Abs(rate) > Mathf.Abs(deckSpin[side]) ? rate : deckSpin[side];
            if (scratchTravel >= ScratchGoalDegrees && step == Step.Scratch)
                FinishScratch(hand);
        }
        lastPoint[hand] = point;
    }

    // A record turns about 200 degrees a second at 33 rpm: that speed plays the track normally.
    private const float RecordDegreesPerSecond = 200f;

    /// <summary>
    /// Like real vinyl: a hand resting on the record stops its track, pushing it forward plays at the hand's
    /// speed, and pulling it back rewinds. Letting go spins it back up to normal speed.
    /// </summary>
    private void DriveDeck(int side, AudioSource source, float dt, float degreesPerSecond)
    {
        bool touched = IsHeld(side == 0 ? Record : RecordB);
        float spin = deckSpin[side];
        deckSpin[side] = 0f;
        if (source.clip == null)
            return;

        float normal = side == 0 ? originalPitch : originalSecondPitch;
        if (touched)
        {
            // The imported tracks are decompressed PCM. Signed pitch moves the same
            // playback head backwards or forwards, including across the loop boundary.
            float speed = spin / (degreesPerSecond > 0f ? degreesPerSecond : RecordDegreesPerSecond);
            float target = Mathf.Abs(speed) < 0.035f ? 0f : Mathf.Clamp(speed, -3f, 3f);
            // Respond immediately to a stop or reversal and smooth tracking noise during a stroke.
            if (target == 0f || !deckTouched[side] || target * source.pitch <= 0f)
                source.pitch = target;
            else
                source.pitch = Mathf.Lerp(source.pitch, target, 1f - Mathf.Exp(-dt * 35f));
        }
        else if (deckTouched[side] || !Mathf.Approximately(source.pitch, normal))
            source.pitch = Mathf.MoveTowards(source.pitch, normal, dt * 12f);
        if (!touched && source.isPlaying)
        {
            float travel = source.pitch * degreesPerSecond * dt;
            if (side == 0) platterOffset = Mathf.Repeat(platterOffset + travel, 360f);
            else platterOffsetB = Mathf.Repeat(platterOffsetB + travel, 360f);
        }
        float emphasis = touched ? Mathf.InverseLerp(0.04f, 0.85f, Mathf.Abs(source.pitch)) : 0f;
        scratchLevel[side] = Mathf.MoveTowards(scratchLevel[side], emphasis,
            dt * (emphasis > scratchLevel[side] ? 10f : 5f));
        deckTouched[side] = touched;
    }

    private void FinishScratch(int hand)
    {
        // Set the next fader task up while the current scratch stays under the player's hand.
        crossBlend = 0f;
        crossfader.localPosition = crossStart;
        if (!secondTrack.isPlaying)
            secondTrack.Play();
        Advance(Step.Crossfade, hand, keepGrab: true);
        ApplyMix();
    }

    private void Advance(Step next, int hand, bool keepGrab = false)
    {
        bool completed = next != Step.PickSongs && next > step;
        step = next;
        if (next == Step.Hype)
            fxPadsHit = 0;
        if (next == Step.PickSongs)
        {
            Release(0);
            Release(1);
        }
        else if (!keepGrab)
            Release(hand);
        if (completed)
        {
            // A strong double buzz on both hands marks a finished step.
            Pulse(0, 0.55f, 0.12f);
            Pulse(1, 0.55f, 0.12f);
        }
        else
        {
            Pulse(hand, 0.3f, 0.05f);
        }
        ShowStep();
    }

    private void Release(int hand)
    {
        bool scratching = heldControl[hand] == Record || heldControl[hand] == RecordB;
        heldControl[hand] = -1;
        if (scratching)
            ApplyMix();
    }

    private void ShowStep()
    {
        for (int i = 0; i < targets.Length; i++)
        {
            bool enabled = Expects(i);
            targets[i].enabled = enabled || (step >= Step.Scratch && (i == Record || i == RecordB));
            if (IsPad(i))
            {
                SetPadFace(i, enabled ? Ready : Idle);
                continue;
            }
            controlRenderers[i].sharedMaterial = enabled ? activeMaterial : idleMaterial;
            if (!enabled)
                controlRenderers[i].SetPropertyBlock(null);
        }
        bool faderStep = step == Step.Fader;
        faderGuide.gameObject.SetActive(faderStep);
        faderTrack.gameObject.SetActive(faderStep || step == Step.Complete);
        (string heading, string goal, string action) = songs.Length < 2
            ? ("DJ BOOTH", "Two tracks are needed to start a mix.", "TRACKS UNAVAILABLE")
            : step switch
        {
            Step.PickSongs when !Expects(StartPad) => (nextDeck == 0 ? "LOAD DECK A" : "LOAD DECK B",
                "Choose a song on the side of the DJ table.", "TAP A SONG BUTTON OR POINT AND TRIGGER"),
            Step.PickSongs => ("READY TO MIX",
                $"A: {TrackLabel(0)}   B: {TrackLabel(1)}", "TAP MIX TO START"),
            Step.Fader => ("STEP 1 OF 4  ·  VOLUME",
                "Grab the glowing slider with trigger or grip.\nPush it away from you to the pink line.", "GRAB + PUSH AWAY"),
            Step.Scratch => ("STEP 2 OF 4  ·  SCRATCH",
                "Grab the record by the pink marker.\nRub it back and forth.", "GRAB + RUB BACK AND FORTH"),
            Step.Crossfade => ("STEP 3 OF 4  ·  MIX IN B",
                "Grab the CROSSFADER at the front of the mixer.\nSlide it from A across to B.", "GRAB + SLIDE TO B"),
            Step.Hype => ("STEP 4 OF 4  ·  HYPE THE CROWD",
                "Tap AIR HORN and BASS DROP\non the front edge of the deck.", "TAP THE FX PADS"),
            _ => ("YOU'RE THE DJ!",
                "Mix, scratch and hit the FX pads to keep\nthe crowd hyped. Tap REMIX for a new mix.", "KEEP THE HYPE UP")
        };
        bool choosing = ChoosingSongs;
        for (int i = 0; i < songPads.Count; i++)
        {
            var pad = songPads[i];
            bool loaded = i == songSelection[0] || i == songSelection[1];
            pad.hit.enabled = choosing && !loaded;
            SetSongFace(i, false);
        }
        instructionTitle.text = heading;
        prompt.text = goal;
        actionHint = action;
        SetActionText(action);
    }


    private void SetSongFace(int index, bool hovered)
    {
        int deck = index == songSelection[0] ? 1 : index == songSelection[1] ? 2 : 0;
        songFace.SetFloat(SongDeck, deck);
        songFace.SetFloat(SongHover, hovered ? 1f : 0f);
        songPads[index].cap.SetPropertyBlock(songFace);
    }

    private void UpdateSongInput(int hand, bool pressed)
    {
        Ray ray = LivingRoomInput.AimRay(hand);
        Vector3 tip = LivingRoomInput.Fingertip(hand);
        int touched = -1;
        aimedSong[hand] = -1;
        pointedDistance[hand] = IdleMenuRayLength;
        for (int i = 0; i < songPads.Count; i++)
        {
            var hit = songPads[i].hit;
            if (!hit.enabled)
                continue;
            if (hit.Raycast(ray, out var contact, pointedDistance[hand]))
            {
                pointedDistance[hand] = contact.distance;
                aimedSong[hand] = i;
            }
            if ((hit.ClosestPoint(tip) - tip).sqrMagnitude <= 0.008f * 0.008f)
                touched = i;
        }
        int target = touched >= 0 ? touched : aimedSong[hand];
        bool tapped = touched >= 0 && touched != touchedSong[hand];
        touchedSong[hand] = touched;
        if (target >= 0 && (pressed || tapped))
        {
            LoadTrack(target);
            Pulse(hand, 0.4f, 0.06f);
        }
    }

    internal int TestSelection(int deck) => songSelection[deck];
    internal string TestStep => step.ToString();
    internal bool TestAtTable => atTable;

    internal void UpdatePointers()
    {
        bool choosing = atTable && ChoosingSongs;
        if (ChoosingSongs)
        {
            for (int i = 0; i < songPads.Count; i++)
            {
                var pad = songPads[i];
                bool hovered = choosing && (aimedSong[0] == i || aimedSong[1] == i || touchedSong[0] == i || touchedSong[1] == i);
                if (pad.hit.enabled)
                    SetSongFace(i, hovered);
            }
        }
        for (int hand = 0; hand < 2; hand++)
        {
            var line = pointers[hand];
            bool onDeck = pointedControl[hand] >= 0 || pointedButton[hand] >= 0;
            line.enabled = LivingRoomInput.IsTracked(hand) && (choosing || onDeck);
            if (line.enabled)
            {
                Ray aim = LivingRoomInput.AimRay(hand);
                line.SetPosition(0, aim.origin);
                line.SetPosition(1, aim.GetPoint(pointedDistance[hand]));
            }
        }
    }

    internal void LoadTrack(int song)
    {
        if (!atTable || !ChoosingSongs || song < 0 || song >= songs.Length || song == songSelection[0])
            return;
        // The trigger pull that loaded this track must not also count as a missed reach.
        reachHintBlocked = 0.5f;
        Debug.Log($"[DJ UI] frame={Time.frameCount} Loading {songs[song].name} onto Deck {(nextDeck == 0 ? "A" : "B")}", djPopup);
        songSelection[nextDeck] = song;
        nextDeck = 1 - nextDeck;
        ShowStep();
    }

    private void TriggerFx(int index, int hand)
    {
        AudioSource lead = secondTrack.isPlaying && (!music.isPlaying || secondTrack.volume > music.volume)
            ? secondTrack : music;
        bool horn = index == AirHornPad;
        AudioClip padClip = horn ? airHorn : customDrop;
        if (!horn && padClip == null && lead.clip != null)
            drops.TryGetValue(lead.clip, out padClip);
        if (lead.clip != null && padClip != null)
        {
            AudioSource voice = horn ? hornVoice : dropVoice;
            voice.Stop();
            voice.clip = padClip;
            voice.volume = Mathf.Clamp01(Mathf.Sqrt(music.volume * music.volume + secondTrack.volume * secondTrack.volume)
                * (horn ? 0.64f : 0.78f));
            voice.spatialBlend = lead.spatialBlend;
            voice.panStereo = lead.panStereo;
            voice.outputAudioMixerGroup = lead.outputAudioMixerGroup;
            // Snap early taps to the next sixteenth only when it is within 55 ms.
            // Later taps sound immediately. Use the audible deck's own playback clock.
            float delay = 0f;
            if (lead.isPlaying && lead.pitch > 0.05f)
            {
                float position = (float)lead.timeSamples / lead.clip.frequency;
                delay = Mathf.Repeat(-position, 0.125f) / lead.pitch;
            }
            if (delay > 0.008f && delay <= 0.055f)
                voice.PlayScheduled(AudioSettings.dspTime + delay);
            else
                voice.Play();
        }
        Pulse(hand, index == AirHornPad ? 0.5f : 0.8f, index == AirHornPad ? 0.15f : 0.35f);
        AddHype(index == AirHornPad ? 0.15f : 0.25f);
        // Step 4 asks for both pads, so it finishes only once AIR HORN and BASS DROP have each been hit.
        if (step != Step.Hype)
            return;
        fxPadsHit |= index == AirHornPad ? 1 : 2;
        if (fxPadsHit == 3)
            Advance(Step.Complete, hand);
        else
            ShowStep();
    }

    private void AddHype(float amount)
    {
        hype = Mathf.Clamp01(hype + amount);
        if (hype >= 0.95f && !wentWild)
        {
            wentWild = true;
            Pulse(0, 0.6f, 0.2f);
            Pulse(1, 0.6f, 0.2f);
        }
        else if (hype < 0.6f)
        {
            wentWild = false;
        }
    }

    private static AudioClip MakeAirHorn()
    {
        const int rate = 22050;
        float[] starts = { 0f, 0.22f, 0.44f };
        float[] lengths = { 0.16f, 0.16f, 0.55f };
        float[] pitches = { 466f, 587f, 698f, 470f };
        var samples = new float[(int)(rate * 1.05f)];
        for (int i = 0; i < samples.Length; i++)
        {
            float t = (float)i / rate, value = 0f;
            for (int b = 0; b < starts.Length; b++)
            {
                float local = t - starts[b];
                if (local < 0f || local > lengths[b])
                    continue;
                float envelope = Mathf.Min(local * 60f, 1f) * Mathf.Min((lengths[b] - local) * 30f, 1f);
                float droop = 1f - Mathf.Max(0f, local - lengths[b] + 0.1f) * 0.6f;
                foreach (float f in pitches)
                    value += (Mathf.Repeat(t * f * droop, 1f) * 2f - 1f) * 0.22f * envelope;
            }
            samples[i] = (float)System.Math.Tanh(value * 1.6f) * 0.8f;
        }
        AudioClip clip = AudioClip.Create("Air horn", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private static AudioClip MakeBassDrop(float root)
    {
        const int rate = 22050;
        var samples = new float[rate];
        float phase = 0f;
        for (int i = 0; i < samples.Length; i++)
        {
            float t = (float)i / rate;
            float frequency = root * (0.5f + 1.5f * Mathf.Exp(-8f * t));
            phase += 2f * Mathf.PI * frequency / rate;
            float envelope = Mathf.Clamp01(t / 0.008f) * Mathf.Exp(-3.5f * t) * Mathf.Clamp01((1f - t) / 0.08f);
            samples[i] = envelope * (0.54f * Mathf.Sin(phase) + 0.18f * Mathf.Sin(2f * phase));
        }
        AudioClip clip = AudioClip.Create("Bass drop", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private string TrackLabel(int slot)
    {
        int song = songSelection[slot];
        string title = song >= 0 && song < songs.Length ? songs[song].name : "-";
        return title.Length > 18 ? title.Substring(0, 17) + "..." : title;
    }


    private void ApplyMix()
    {
        if (music == null)
            return;
        float master = Mathf.Lerp(0.25f, 1f, Mathf.Clamp01(faderTravel / (unit * FaderGoal)));
        master *= Mathf.Sin(deckFade * Mathf.PI * 0.5f);
        bool mixing = step >= Step.Crossfade || IsHeld(RecordB) || scratchLevel[1] > 0f || (step == Step.PickSongs && secondTrack.isPlaying);
        float blend = mixing ? crossBlend : 0f;
        // A moving record can be heard over the other deck; a resting hand leaves the fader alone.
        blend += Mathf.Max(0f, 0.62f - blend) * scratchLevel[1]
            - Mathf.Max(0f, blend - 0.38f) * scratchLevel[0];
        // Equal-power curve: the middle of the crossfader is as loud as either end.
        music.volume = originalVolume * master * Mathf.Cos(blend * Mathf.PI * 0.5f);
        if (secondTrack != null)
            secondTrack.volume = mixing ? originalSecondVolume * master * Mathf.Sin(blend * Mathf.PI * 0.5f) : 0f;
        // While both decks are playing, Deck A comes from the left and Deck B from the right, so the blend
        // is easy to hear; they settle back to the room's speakers as one deck takes over.
        float spread = mixing ? 1f - Mathf.Abs(blend * 2f - 1f) : 0f;
        music.spatialBlend = Mathf.Lerp(originalSpatial, 0.25f, spread);
        music.panStereo = -0.75f * spread;
        if (secondTrack != null)
        {
            secondTrack.spatialBlend = Mathf.Lerp(originalSecondSpatial, 0.25f, spread);
            secondTrack.panStereo = 0.75f * spread;
        }
    }

    public void Dispose()
    {
        if (LivingRoomLocomotion.Active != null)
            LivingRoomLocomotion.Active.Frozen = false;
        StandSpot = null;
        foreach (LineRenderer line in pointers)
        {
            if (line != null)
                UnityEngine.Object.Destroy(line.gameObject);
        }
        house.Stop();
        hornVoice.Stop();
        dropVoice.Stop();
        if (generatedHorn != null) UnityEngine.Object.Destroy(generatedHorn);
        foreach (AudioClip drop in drops.Values)
            UnityEngine.Object.Destroy(drop);
        foreach (AudioClip stab in stabs)
            UnityEngine.Object.Destroy(stab);
        foreach (Behaviour filter in deckFilters)
        {
            if (filter != null)
                UnityEngine.Object.Destroy(filter);
        }
        if (music != null)
        {
            music.Stop();
            music.clip = originalClip;
            music.loop = originalLoop;
            music.volume = originalVolume;
            music.pitch = originalPitch;
            music.spatialBlend = originalSpatial;
            music.panStereo = 0f;
        }
        if (secondTrack != null)
        {
            secondTrack.Stop();
            secondTrack.clip = originalSecondClip;
            secondTrack.loop = originalSecondLoop;
            secondTrack.spatialBlend = originalSecondSpatial;
            secondTrack.panStereo = 0f;
            secondTrack.volume = originalSecondVolume;
            secondTrack.pitch = originalSecondPitch;
        }
        UnityEngine.Object.Destroy(rig);
        UnityEngine.Object.Destroy(activeMaterial);
        UnityEngine.Object.Destroy(idleMaterial);
        UnityEngine.Object.Destroy(guideMaterial);
        if (ghostMaterial != null)
            UnityEngine.Object.Destroy(ghostMaterial);
        if (guideHand != null)
            UnityEngine.Object.Destroy(guideHand);
        foreach (Transform dot in cursors)
        {
            if (dot != null)
                UnityEngine.Object.Destroy(dot.gameObject);
        }
    }
}
