using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Robot modification machine (user's drawing MachineModification.png, room canvas). A cartridge brought to the
/// slot in the middle is plugged in (drawn behind MachineModificationOverlay); the left door becomes available
/// (green light). The player standing at the left door: its panels open and the machine pulls the player in,
/// limp (orange light); inside, the cartridge modification applies, then the right door throws the player out
/// (red light), who gets up once the door shuts. See <see cref="ModificationMachineCycle"/> for the timing.
/// Layout (panels, slot, lights, doors) is baked by ModificationMachinePrefabBaker.
/// </summary>
public sealed class ModificationMachine : MonoBehaviour {
    [Header("Panels (pivots on their outer edge, scaled on X to open)")]
    [SerializeField] private Transform entryLeftPanel;
    [SerializeField] private Transform entryRightPanel;
    [SerializeField] private Transform exitLeftPanel;
    [SerializeField] private Transform exitRightPanel;
    [SerializeField, Range(0.01f, 1f), Tooltip("X scale of an open panel: it folds against the door frame.")]
    private float openPanelScale = 0.06f;
    [SerializeField, Min(0.01f), Tooltip("Seconds for a panel to open or close fully.")]
    private float panelSeconds = 1.6f;

    [Header("Slot")]
    [SerializeField, Tooltip("Where a plugged cartridge sits, as drawn (between the machine and its overlay).")]
    private Transform slotPoint;
    [SerializeField, Tooltip("Middle of the catch zone: on the slot opening (overlay arrow), a bit below the plugged cartridge. Empty: the slot point.")]
    private Transform catchPoint;
    [SerializeField, Tooltip("Size of the zone around the catch point where the middle of a cartridge is caught (machine at scale 1).")]
    private Vector2 slotCatchSize = new Vector2(1.6f, 1.6f);
    [SerializeField, Min(0f), Tooltip("Seconds for a caught cartridge to slide into the slot.")]
    private float plugSlideSeconds = 0.25f;

    [Header("Doors")]
    [SerializeField, Tooltip("Middle of the left door opening (entry).")]
    private Transform entryPoint;
    [SerializeField, Tooltip("Middle of the right door opening (exit).")]
    private Transform exitPoint;
    [SerializeField, Tooltip("World size of a door opening.")]
    private Vector2 doorSize = new Vector2(2.4f, 2.4f);

    [Header("Lights (green, orange, red, as drawn from top to bottom)")]
    [SerializeField] private Transform[] lightPoints = new Transform[3];
    [SerializeField, Min(0.001f)] private float lightRadius = 0.1f;
    [SerializeField, Tooltip("Transparent unlit material, tinted per light.")]
    private Material lightMaterial;
    [SerializeField] private Color greenOn = new Color(0.35f, 1f, 0.35f, 1f);
    [SerializeField] private Color orangeOn = new Color(1f, 0.62f, 0.1f, 1f);
    [SerializeField] private Color redOn = new Color(1f, 0.15f, 0.1f, 1f);
    [SerializeField] private Color lightOff = new Color(0.08f, 0.08f, 0.08f, 0.75f);

    [Header("Cycle")]
    [SerializeField, Min(0f)] private float presenceSeconds = 1.2f;
    [SerializeField, Min(0f)] private float aspirateMaxSeconds = 3.5f;
    [SerializeField, Min(0f)] private float processSeconds = 5f;
    [SerializeField, Min(0f)] private float ejectSeconds = 2.8f;
    [SerializeField, Min(0f)] private float cooldownSeconds = 3f;

    [Header("Player")]
    [SerializeField, Min(0f), Tooltip("Acceleration pulling the limp player into the left door.")]
    private float pullAcceleration = 60f;
    [SerializeField, Min(0f), Tooltip("Distance from the left door middle at which the player is swallowed.")]
    private float swallowRadius = 0.5f;
    [SerializeField, Tooltip("Velocity given to the player thrown out of the right door.")]
    private Vector2 ejectVelocity = new Vector2(7f, 3f);
    [SerializeField, Min(0f), Tooltip("Gap kept between the ground and the lowest part of the player thrown out (feet or wheels).")]
    private float ejectGroundClearance = 0.05f;

    private const float GroundSearchDistance = 10f;

    private const string ColorProperty = "_BaseColor";
    private const string LegacyColorProperty = "_Color";

    private ModificationMachineCycle cycle;
    private ModificationCartridge plugged;
    private readonly HashSet<ModificationCartridge> refusedUntilOut = new HashSet<ModificationCartridge>();
    private readonly List<Renderer> hiddenRenderers = new List<Renderer>();
    private readonly List<Rigidbody2D> frozenBodies = new List<Rigidbody2D>();
    private MeshRenderer[] lightRenderers;
    private MaterialPropertyBlock lightBlock;
    private PlayerMovementController player;
    private PlayerMovementController heldPlayer;
    private float nextPlayerSearch;

    public ModificationMachinePhase Phase => cycle != null ? cycle.Phase : ModificationMachinePhase.Empty;
    public ModificationCartridge PluggedCartridge => plugged;

    /// <summary>
    /// Scale of the machine on its drawing plane (local X = width, local Z = height): the room instance is scaled
    /// so its doors match the room doors. The baked sizes are for scale 1.
    /// </summary>
    private Vector2 PlaneScale {
        get {
            Vector3 lossy = transform.lossyScale;
            return new Vector2(Mathf.Abs(lossy.x), Mathf.Abs(lossy.z));
        }
    }

    private Vector2 ScaledDoorSize => Vector2.Scale(doorSize, PlaneScale);

    /// <summary>The plugged cartridge can be pulled out (machine waiting for the player).</summary>
    public bool CanReleaseCartridge => cycle != null && cycle.CanRemoveCartridge;

    /// <summary>Sets every baked reference. Used by the prefab baker.</summary>
    public void Configure(
        Transform entryLeft, Transform entryRight, Transform exitLeft, Transform exitRight,
        Transform slot, Vector2 catchSize, Transform entry, Transform exit, Vector2 door,
        Transform[] lights, float radius, Material material, Transform catchCenter = null) {
        catchPoint = catchCenter;
        entryLeftPanel = entryLeft;
        entryRightPanel = entryRight;
        exitLeftPanel = exitLeft;
        exitRightPanel = exitRight;
        slotPoint = slot;
        slotCatchSize = catchSize;
        entryPoint = entry;
        exitPoint = exit;
        doorSize = door;
        lightPoints = lights;
        lightRadius = radius;
        lightMaterial = material;
    }

    private void Awake() {
        cycle = new ModificationMachineCycle(presenceSeconds, panelSeconds, aspirateMaxSeconds, processSeconds,
            ejectSeconds, cooldownSeconds);
        cycle.PhaseChanged += HandlePhaseChanged;
        lightBlock = new MaterialPropertyBlock();
        BuildLights();
        SnapPanels();
    }

    private void Start() {
        // A cartridge placed in the slot in the editor starts plugged in.
        ModificationCartridge preset = GetComponentInChildren<ModificationCartridge>();
        if (preset != null) {
            Plug(preset);
        }

        UpdateLights();
    }

    private void OnDisable() {
        ReleasePlayer();
    }

    private void Update() {
        FindPlayer();
        if (cycle.Phase == ModificationMachinePhase.Empty) {
            CatchCartridge();
        }

        Vector2 hips = PlayerHips(out bool hasPlayer);
        bool atEntry = hasPlayer && heldPlayer == null && IsInDoor(hips, entryPoint);
        bool swallowed = heldPlayer != null && entryPoint != null
            && Vector2.Distance(hips, entryPoint.position) <= swallowRadius * PlaneScale.y;
        cycle.Tick(Time.deltaTime, atEntry, swallowed);

        AnimatePanels();
        UpdateLights();
    }

    private void FixedUpdate() {
        if (cycle == null || cycle.Phase != ModificationMachinePhase.Aspirating || heldPlayer == null || entryPoint == null) {
            return;
        }

        Vector2 target = entryPoint.position;
        foreach (Rigidbody2D body in heldPlayer.GetComponentsInChildren<Rigidbody2D>()) {
            if (body == null || !body.simulated || body.bodyType != RigidbodyType2D.Dynamic) {
                continue;
            }

            Vector2 toTarget = target - body.position;
            // Cancels gravity and damps the swing, so the body flies straight into the door.
            body.AddForce(-Physics2D.gravity * body.gravityScale * body.mass, ForceMode2D.Force);
            body.AddForce(toTarget.normalized * pullAcceleration * body.mass, ForceMode2D.Force);
            body.linearVelocity *= 0.92f;
        }
    }

    /// <summary>Called by the cartridge when a hand pulls it out of the slot.</summary>
    public void NotifyCartridgePulledOut(ModificationCartridge cartridge) {
        if (cartridge == null || cartridge != plugged) {
            return;
        }

        plugged = null;
        refusedUntilOut.Add(cartridge);
        cycle.RemoveCartridge();
        Debug.Log($"[ModificationMachine] Cartridge '{cartridge.Modification}' pulled out.", this);
    }

    private void CatchCartridge() {
        if (slotPoint == null) {
            return;
        }

        // By the cartridge's middle, not by physics: a held cartridge is kinematic in the hand and its colliders
        // do not always register, which made the catch feel random.
        Vector2 catchSize = Vector2.Scale(slotCatchSize, PlaneScale);
        Vector2 catchCenter = (catchPoint != null ? catchPoint : slotPoint).position;
        var inside = new HashSet<ModificationCartridge>();
        foreach (ModificationCartridge cartridge in ModificationCartridge.Active) {
            if (cartridge != null && !cartridge.IsPlugged
                && IsInsideRect(cartridge.transform.position, catchCenter, catchSize)) {
                inside.Add(cartridge);
            }
        }

        // A cartridge just pulled out is plugged again only once it has left the slot zone.
        refusedUntilOut.RemoveWhere(c => c == null || !inside.Contains(c));
        foreach (ModificationCartridge cartridge in inside) {
            if (!refusedUntilOut.Contains(cartridge)) {
                Plug(cartridge);
                return;
            }
        }
    }

    private void Plug(ModificationCartridge cartridge) {
        if (cartridge == null || slotPoint == null || !cycle.InsertCartridge()) {
            return;
        }

        plugged = cartridge;
        cartridge.PlugInto(this, slotPoint.position, plugSlideSeconds);
        Debug.Log($"[ModificationMachine] Cartridge '{cartridge.Modification}' plugged in: left door available.", this);
    }

    private void HandlePhaseChanged(ModificationMachinePhase previous, ModificationMachinePhase next) {
        switch (next) {
            case ModificationMachinePhase.Aspirating:
                TakePlayer();
                break;
            case ModificationMachinePhase.Processing:
                HidePlayerInside();
                break;
            case ModificationMachinePhase.Ejecting:
                RobotModifications.Apply(plugged != null ? plugged.Modification : ModificationId.Normal, heldPlayer);
                ThrowPlayerOut();
                break;
            case ModificationMachinePhase.Cooldown:
                ReleasePlayer();
                break;
        }
    }

    private void TakePlayer() {
        if (player == null || !player.BeginMachineHold(this)) {
            return;
        }

        heldPlayer = player;
    }

    /// <summary>Inside the machine the player is not drawn and not simulated.</summary>
    private void HidePlayerInside() {
        if (heldPlayer == null) {
            return;
        }

        foreach (Renderer renderer in heldPlayer.GetComponentsInChildren<Renderer>()) {
            if (renderer != null && renderer.enabled) {
                renderer.enabled = false;
                hiddenRenderers.Add(renderer);
            }
        }

        foreach (Rigidbody2D body in heldPlayer.GetComponentsInChildren<Rigidbody2D>()) {
            if (body != null && body.simulated) {
                body.linearVelocity = Vector2.zero;
                body.angularVelocity = 0f;
                body.simulated = false;
                frozenBodies.Add(body);
            }
        }
    }

    /// <summary>Moves the whole player (master and puppet) to the right door and throws it out.</summary>
    private void ThrowPlayerOut() {
        if (heldPlayer == null) {
            return;
        }

        if (exitPoint != null) {
            Vector2 hips = PlayerHips(out _);
            Vector2 delta = (Vector2)exitPoint.position - hips;
            heldPlayer.transform.position += new Vector3(delta.x, delta.y, 0f);
            Physics2D.SyncTransforms();
            LiftPlayerAboveGround();
        }

        ShowPlayer();
        foreach (Rigidbody2D body in heldPlayer.GetComponentsInChildren<Rigidbody2D>()) {
            if (body != null && body.simulated && body.bodyType == RigidbodyType2D.Dynamic) {
                body.position = body.transform.position;
                body.linearVelocity = ejectVelocity;
                body.angularVelocity = 0f;
            }
        }
    }

    /// <summary>
    /// The exit point places the body, not the feet: a limp player can come out with its feet in the floor slab.
    /// Feet push themselves back up, but a wheel (smaller, at the tip of the foot) sitting below the middle of the
    /// slab is pushed out through its bottom. So the whole player is raised until its lowest solid part is just
    /// above the ground under the exit door.
    /// </summary>
    private void LiftPlayerAboveGround() {
        if (!TryGetLowestSolidPoint(heldPlayer.transform, out float lowest)
            || !TryGetGroundTopBelow(exitPoint.position, heldPlayer.transform, out float groundTop)) {
            return;
        }

        float lift = LiftAboveGround(lowest, groundTop, ejectGroundClearance);
        if (lift <= 0f) {
            return;
        }

        heldPlayer.transform.position += new Vector3(0f, lift, 0f);
        Physics2D.SyncTransforms();
    }

    /// <summary>Upward shift that puts <paramref name="lowestPoint"/> <paramref name="clearance"/> above <paramref name="groundTop"/> (0 when already above).</summary>
    public static float LiftAboveGround(float lowestPoint, float groundTop, float clearance) {
        return Mathf.Max(0f, groundTop + clearance - lowestPoint);
    }

    private static bool TryGetLowestSolidPoint(Transform root, out float lowest) {
        lowest = float.PositiveInfinity;
        foreach (Collider2D collider in root.GetComponentsInChildren<Collider2D>()) {
            if (collider != null && collider.enabled && !collider.isTrigger) {
                lowest = Mathf.Min(lowest, collider.bounds.min.y);
            }
        }

        return !float.IsPositiveInfinity(lowest);
    }

    /// <summary>Top of the first solid collider below <paramref name="from"/> that is not part of <paramref name="ignored"/>.</summary>
    private static bool TryGetGroundTopBelow(Vector2 from, Transform ignored, out float groundTop) {
        groundTop = 0f;
        RaycastHit2D[] hits = Physics2D.RaycastAll(from, Vector2.down, GroundSearchDistance);
        foreach (RaycastHit2D hit in hits) {
            if (hit.collider == null || hit.collider.isTrigger || hit.collider.transform.IsChildOf(ignored)) {
                continue;
            }

            groundTop = hit.point.y;
            return true;
        }

        return false;
    }

    private void ShowPlayer() {
        foreach (Rigidbody2D body in frozenBodies) {
            if (body != null) {
                body.simulated = true;
            }
        }

        frozenBodies.Clear();
        foreach (Renderer renderer in hiddenRenderers) {
            if (renderer != null) {
                renderer.enabled = true;
            }
        }

        hiddenRenderers.Clear();
    }

    private void ReleasePlayer() {
        ShowPlayer();
        if (heldPlayer != null) {
            heldPlayer.EndMachineHold(this);
            heldPlayer = null;
        }
    }

    private void FindPlayer() {
        if (player != null || Time.time < nextPlayerSearch) {
            return;
        }

        nextPlayerSearch = Time.time + 1f;
        player = FindAnyObjectByType<PlayerMovementController>();
    }

    private Vector2 PlayerHips(out bool found) {
        PlayerMovementController target = heldPlayer != null ? heldPlayer : player;
        found = target != null;
        if (!found) {
            return Vector2.zero;
        }

        return target.BodyReference != null ? target.BodyReference.position : (Vector2)target.transform.position;
    }

    private bool IsInDoor(Vector2 point, Transform door) {
        if (door == null) {
            return false;
        }

        return IsInsideRect(point, door.position, ScaledDoorSize);
    }

    /// <summary>True when <paramref name="point"/> is inside the rectangle of <paramref name="size"/> centered on <paramref name="center"/>.</summary>
    public static bool IsInsideRect(Vector2 point, Vector2 center, Vector2 size) {
        Vector2 offset = point - center;
        return Mathf.Abs(offset.x) <= size.x * 0.5f && Mathf.Abs(offset.y) <= size.y * 0.5f;
    }

    private void SnapPanels() {
        SetPanelScale(entryLeftPanel, 1f);
        SetPanelScale(entryRightPanel, 1f);
        SetPanelScale(exitLeftPanel, 1f);
        SetPanelScale(exitRightPanel, 1f);
    }

    private void AnimatePanels() {
        float step = (1f - openPanelScale) * Time.deltaTime / panelSeconds;
        float entryTarget = cycle.EntryOpen ? openPanelScale : 1f;
        float exitTarget = cycle.ExitOpen ? openPanelScale : 1f;
        MovePanel(entryLeftPanel, entryTarget, step);
        MovePanel(entryRightPanel, entryTarget, step);
        MovePanel(exitLeftPanel, exitTarget, step);
        MovePanel(exitRightPanel, exitTarget, step);
    }

    private static void MovePanel(Transform panel, float target, float step) {
        if (panel == null) {
            return;
        }

        SetPanelScale(panel, Mathf.MoveTowards(panel.localScale.x, target, step));
    }

    private static void SetPanelScale(Transform panel, float scaleX) {
        if (panel == null) {
            return;
        }

        Vector3 scale = panel.localScale;
        scale.x = scaleX;
        panel.localScale = scale;
    }

    /// <summary>One flat disc per drawn light (placeholder mesh), lit or dimmed over the drawing.</summary>
    private void BuildLights() {
        lightRenderers = new MeshRenderer[lightPoints != null ? lightPoints.Length : 0];
        if (lightMaterial == null) {
            return;
        }

        Mesh disc = BuildDiscMesh(lightRadius, 20);
        for (int i = 0; i < lightRenderers.Length; i++) {
            if (lightPoints[i] == null) {
                continue;
            }

            var light = new GameObject("LightDisc");
            light.transform.SetParent(lightPoints[i], false);
            light.AddComponent<MeshFilter>().sharedMesh = disc;
            MeshRenderer renderer = light.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = lightMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            lightRenderers[i] = renderer;
        }
    }

    private void UpdateLights() {
        if (lightRenderers == null || cycle == null) {
            return;
        }

        int lit = LitIndex(cycle.Light);
        float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 8f);
        for (int i = 0; i < lightRenderers.Length; i++) {
            MeshRenderer renderer = lightRenderers[i];
            if (renderer == null) {
                continue;
            }

            Color color = i == lit ? OnColor(i) * new Color(pulse, pulse, pulse, 1f) : lightOff;
            renderer.GetPropertyBlock(lightBlock);
            lightBlock.SetColor(ColorProperty, color);
            lightBlock.SetColor(LegacyColorProperty, color);
            renderer.SetPropertyBlock(lightBlock);
        }
    }

    /// <summary>Index of the lit light in the drawing order (green 0, orange 1, red 2), or -1.</summary>
    public static int LitIndex(ModificationMachineLight light) {
        switch (light) {
            case ModificationMachineLight.Green:
                return 0;
            case ModificationMachineLight.Orange:
                return 1;
            case ModificationMachineLight.Red:
                return 2;
            default:
                return -1;
        }
    }

    private Color OnColor(int index) {
        return index == 0 ? greenOn : index == 1 ? orangeOn : redOn;
    }

    /// <summary>Disc in the local XZ plane (the machine canvas plane), seen from both sides.</summary>
    private static Mesh BuildDiscMesh(float radius, int segments) {
        var vertices = new Vector3[segments + 1];
        var triangles = new int[segments * 6];
        vertices[0] = Vector3.zero;
        for (int i = 0; i < segments; i++) {
            float angle = i * Mathf.PI * 2f / segments;
            vertices[i + 1] = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            int next = (i + 1) % segments + 1;
            int t = i * 6;
            triangles[t] = 0;
            triangles[t + 1] = i + 1;
            triangles[t + 2] = next;
            triangles[t + 3] = 0;
            triangles[t + 4] = next;
            triangles[t + 5] = i + 1;
        }

        var mesh = new Mesh { name = "ModificationMachineLightDisc", vertices = vertices, triangles = triangles };
        mesh.RecalculateBounds();
        return mesh;
    }
}
