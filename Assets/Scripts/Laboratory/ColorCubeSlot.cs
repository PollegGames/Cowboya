using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One color slot of the colored-cube machine. A cube of the matching color that enters the
/// trigger, carried, dropped or thrown, is stored in the run state and absorbed (fade out).
/// A cube of another color is ignored and stays where it is.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public sealed class ColorCubeSlot : MonoBehaviour {
    [SerializeField] private LaboratoryCubeType acceptedType = LaboratoryCubeType.MaxEnergy;
    [SerializeField] private DigitCounterDisplay counter;

    [Header("Absorb")]
    [SerializeField, Min(0f)] private float absorbSeconds = 0.35f;
    [Tooltip("Scale of the cube at the end of the absorb, relative to its start scale.")]
    [SerializeField, Range(0f, 1f)] private float absorbEndScale = 0.5f;
    [Tooltip("Collect smoke drawn in front of the absorbed cube: fades in, then out. "
        + "Empty: Resources/Menu/Screen/CollectColorCube.")]
    [SerializeField] private Sprite smokeSprite;
    [SerializeField, Min(0f)] private float smokeSeconds = 0.7f;
    [SerializeField, Min(0f)] private float smokeScale = 1f;
    [Tooltip("Above the cube sprites (idle 0, held 20).")]
    [SerializeField] private int smokeSortingOrder = 30;
    [Tooltip("How far in front of the cube (toward the camera) the smoke is drawn.")]
    [SerializeField, Min(0f)] private float smokeInFrontOfCube = 0.05f;

    private const string SmokeResourcePath = "Menu/Screen/CollectColorCube";

    private readonly HashSet<int> acceptedCubeIds = new HashSet<int>();
    private readonly HashSet<int> reportedRefusalIds = new HashSet<int>();
    private readonly List<GameObject> absorbing = new List<GameObject>();
    private ColorCubeMachine machine;
    private bool hasSmokePlacement;
    private Vector2 smokeOffset;
    private Vector2 smokeWorldSize;

    public LaboratoryCubeType AcceptedType => acceptedType;

    /// <summary>
    /// Places the smoke where it is painted on the machine art: its center relative to this slot and its
    /// world size. Without it, the smoke follows the absorbed cube at its sprite size. Set by the machine.
    /// </summary>
    public void ConfigureSmokePlacement(Vector2 offsetFromSlot, Vector2 worldSize) {
        smokeOffset = offsetFromSlot;
        smokeWorldSize = worldSize;
        hasSmokePlacement = worldSize.x > 0f && worldSize.y > 0f;
    }

    /// <summary>Smoke sprite (the inspector one, else Resources/Menu/Screen/CollectColorCube).</summary>
    public Sprite SmokeSprite => ResolveSmokeSprite();
    public DigitCounterDisplay Counter => counter;

    /// <summary>Sets the slot color and its counter. Used by the layout builder and tests.</summary>
    public void Configure(LaboratoryCubeType type, DigitCounterDisplay display) {
        acceptedType = type;
        counter = display;
    }

    /// <summary>Called by the owning machine.</summary>
    public void Bind(ColorCubeMachine owner) {
        machine = owner;
    }

    private void Awake() {
        GetComponent<Collider2D>().isTrigger = true;
    }

    private void OnDisable() {
        // A cube mid-absorb is already stored: never leave it behind half faded.
        foreach (GameObject cubeObject in absorbing) {
            if (cubeObject != null) {
                Destroy(cubeObject);
            }
        }

        absorbing.Clear();
    }

    private void OnTriggerEnter2D(Collider2D other) {
        TryAcceptFromCollider(other);
    }

    private void OnTriggerStay2D(Collider2D other) {
        TryAcceptFromCollider(other);
    }

    private void TryAcceptFromCollider(Collider2D other) {
        if (other == null) {
            return;
        }

        CubePickup cube = other.GetComponentInParent<CubePickup>();
        if (cube == null) {
            return;
        }

        LaboratoryProgress progress = machine != null ? machine.Progress : LaboratoryCubeMachine.ResolveProgress();
        TryAccept(cube, progress);
    }

    /// <summary>
    /// Stores the cube when it has the slot color and the run state allows it.
    /// Returns true when the cube was taken.
    /// </summary>
    public bool TryAccept(CubePickup cube, LaboratoryProgress progress) {
        if (cube == null || progress == null) {
            return false;
        }

        int cubeId = cube.GetInstanceID();
        if (acceptedCubeIds.Contains(cubeId)) {
            return false;
        }

        if (LaboratoryCubeMachine.ResolveCubeType(cube) != acceptedType) {
            return false; // Wrong color: ignored on purpose, no feedback.
        }

        if (!progress.TryStoreColorMachineCube(acceptedType)) {
            if (reportedRefusalIds.Add(cubeId)) {
                Debug.Log($"[Laboratory] {acceptedType} slot refused the cube: {DescribeRefusal(progress)}", this);
            }
            return false;
        }

        acceptedCubeIds.Add(cubeId);
        if (counter != null) {
            counter.SetValue(progress.GetColorMachineCount(acceptedType));
        }

        Debug.Log($"[Laboratory] {acceptedType} cube stored ({progress.GetColorMachineCount(acceptedType)}).", this);
        Absorb(cube);
        return true;
    }

    private string DescribeRefusal(LaboratoryProgress progress) {
        if (!progress.CanDepositColorCube) {
            return "the colored-cube room is not unlocked or no visit is active.";
        }

        if (progress.GetColorMachineCount(acceptedType) >= LaboratoryProgress.ColorMachineSlotCapacity) {
            return "the slot is full.";
        }

        return "this cube is not one of the laboratory's free cubes.";
    }

    private void Absorb(CubePickup cube) {
        CowboyGrabController holder = cube.transform.parent != null
            ? cube.transform.parent.GetComponentInParent<CowboyGrabController>()
            : null;
        holder?.TryDetachHeldObject(cube);

        foreach (Collider2D cubeCollider in cube.GetComponentsInChildren<Collider2D>(true)) {
            cubeCollider.enabled = false;
        }

        Rigidbody2D body = cube.GetComponent<Rigidbody2D>();
        if (body != null) {
            body.simulated = false;
        }

#if UNITY_EDITOR
        if (!Application.isPlaying) {
            DestroyImmediate(cube.gameObject);
            return;
        }
#endif
        Sprite smoke = ResolveSmokeSprite();
        if (smoke != null) {
            StartCoroutine(PlaySmoke(cube.transform, smoke));
        }

        absorbing.Add(cube.gameObject);
        StartCoroutine(FadeOut(cube.gameObject));
    }

    private IEnumerator FadeOut(GameObject cubeObject) {
        yield return AbsorbCube(cubeObject, transform.position, absorbSeconds, absorbEndScale);
        absorbing.Remove(cubeObject);
        if (cubeObject != null) {
            Destroy(cubeObject);
        }
    }

    /// <summary>
    /// Moves the cube to the target (XY only), shrinks it to endScale and fades its sprites out over the
    /// given time. Does not destroy it. Shared with the white-cube machine.
    /// </summary>
    public static IEnumerator AbsorbCube(GameObject cubeObject, Vector3 target, float seconds, float endScale) {
        if (cubeObject == null) {
            yield break;
        }

        SpriteRenderer[] renderers = cubeObject.GetComponentsInChildren<SpriteRenderer>(true);
        float[] startAlpha = new float[renderers.Length];
        for (int i = 0; i < renderers.Length; i++) {
            startAlpha[i] = renderers[i].color.a;
        }

        Transform cubeTransform = cubeObject.transform;
        Vector3 startPosition = cubeTransform.position;
        Vector3 targetPosition = new Vector3(target.x, target.y, startPosition.z);
        Vector3 startScale = cubeTransform.localScale;

        for (float t = 0f; t < seconds && cubeObject != null; t += Time.deltaTime) {
            float k = seconds > 0f ? t / seconds : 1f;
            float eased = k * k * (3f - 2f * k);
            cubeTransform.position = Vector3.Lerp(startPosition, targetPosition, eased);
            cubeTransform.localScale = startScale * Mathf.Lerp(1f, endScale, eased);
            for (int i = 0; i < renderers.Length; i++) {
                if (renderers[i] != null) {
                    Color color = renderers[i].color;
                    color.a = startAlpha[i] * (1f - eased);
                    renderers[i].color = color;
                }
            }

            yield return null;
        }
    }

    private Sprite ResolveSmokeSprite() {
        if (smokeSprite == null) {
            Sprite[] loaded = Resources.LoadAll<Sprite>(SmokeResourcePath);
            smokeSprite = loaded != null && loaded.Length > 0 ? loaded[0] : null;
        }

        return smokeSprite;
    }

    /// <summary>
    /// Smoke on the slot while the cube is absorbed: opacity 0 -> 1 -> 0, peak when the cube is gone.
    /// Placed and sized as painted on the machine art when the machine configured it, else on the cube.
    /// </summary>
    private IEnumerator PlaySmoke(Transform cube, Sprite sprite) {
        Vector3 lastCubePosition = cube.position;
        var smoke = new GameObject("CollectSmoke");
        smoke.transform.SetParent(transform, true);
        smoke.transform.rotation = Quaternion.identity;
        smoke.transform.localScale = Vector3.one;
        Vector3 lossy = smoke.transform.lossyScale;
        Vector2 spriteSize = sprite.bounds.size;
        Vector2 worldScale = hasSmokePlacement && spriteSize.x > 0f && spriteSize.y > 0f
            ? new Vector2(smokeWorldSize.x / spriteSize.x, smokeWorldSize.y / spriteSize.y) * smokeScale
            : Vector2.one * smokeScale;
        smoke.transform.localScale = new Vector3(
            worldScale.x / Mathf.Max(0.0001f, Mathf.Abs(lossy.x)),
            worldScale.y / Mathf.Max(0.0001f, Mathf.Abs(lossy.y)),
            1f);
        SpriteRenderer renderer = CreateCenteredSprite(smoke.transform, sprite, smokeSortingOrder);

        for (float t = 0f; t < smokeSeconds && smoke != null; t += Time.deltaTime) {
            if (hasSmokePlacement) {
                // In front of the slot opening (follows the slot, which follows the room warp).
                Vector3 slot = transform.position;
                float z = cube != null ? Mathf.Min(slot.z, cube.position.z) : slot.z;
                smoke.transform.position = new Vector3(slot.x + smokeOffset.x, slot.y + smokeOffset.y, z - smokeInFrontOfCube);
            }
            else {
                if (cube != null) {
                    lastCubePosition = cube.position;
                }

                smoke.transform.position = new Vector3(lastCubePosition.x, lastCubePosition.y, lastCubePosition.z - smokeInFrontOfCube);
            }

            float k = smokeSeconds > 0f ? t / smokeSeconds : 1f;
            Color color = renderer.color;
            color.a = Mathf.Sin(k * Mathf.PI); // 0 -> 1 -> 0
            renderer.color = color;
            yield return null;
        }

        if (smoke != null) {
            Destroy(smoke);
        }
    }

    /// <summary>
    /// Creates a child sprite centered on its parent, whatever the sprite pivot (the images are sliced out of
    /// full-room canvases, so their pivot is usually a corner). Starts fully transparent.
    /// </summary>
    public static SpriteRenderer CreateCenteredSprite(Transform parent, Sprite sprite, int sortingOrder) {
        var art = new GameObject("Art");
        art.transform.SetParent(parent, false);
        art.transform.localPosition = sprite != null ? -sprite.bounds.center : Vector3.zero;
        SpriteRenderer renderer = art.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = sortingOrder;
        Color color = renderer.color;
        color.a = 0f;
        renderer.color = color;
        return renderer;
    }
}
