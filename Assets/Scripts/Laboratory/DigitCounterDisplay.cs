using UnityEngine;

/// <summary>
/// Two-digit counter (0 to 99) drawn with one sprite per digit. Without assigned sprites it loads
/// Resources/Menu/Screen/ScreenNumber{Digit}BlackOutline. Each digit sprite is centered on its slot,
/// whatever pivot the sprite has.
/// </summary>
[DisallowMultipleComponent]
public sealed class DigitCounterDisplay : MonoBehaviour {
    public const int MaxValue = 99;

    private static readonly string[] DigitNames = {
        "Zero", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine"
    };
    private const string ResourcePathFormat = "Menu/Screen/ScreenNumber{0}BlackOutline";

    [Tooltip("Sprites 0 to 9. Empty entries are loaded from Resources/Menu/Screen.")]
    [SerializeField] private Sprite[] digitSprites = new Sprite[10];
    [SerializeField] private SpriteRenderer tensRenderer;
    [SerializeField] private SpriteRenderer unitsRenderer;
    [Tooltip("Distance between the centers of the two digits, in local units.")]
    [SerializeField, Min(0f)] private float digitSpacing = 0.24f;
    [Tooltip("Show 07 instead of 7.")]
    [SerializeField] private bool showLeadingZero;
    [SerializeField] private int sortingOrder = 5;

    private int shownValue = -1;

    /// <summary>Value currently displayed, or -1 before the first SetValue.</summary>
    public int Value => shownValue;
    public SpriteRenderer TensRenderer => tensRenderer;
    public SpriteRenderer UnitsRenderer => unitsRenderer;

    private void Awake() {
        EnsureRenderers();
        if (shownValue < 0) {
            SetValue(0);
        }
    }

    /// <summary>Displays the value, clamped to 0..99.</summary>
    public void SetValue(int value) {
        value = Mathf.Clamp(value, 0, MaxValue);
        if (value == shownValue) {
            return;
        }

        shownValue = value;
        EnsureRenderers();

        int tens = value / 10;
        int units = value % 10;
        bool showTens = tens > 0 || showLeadingZero;

        tensRenderer.enabled = showTens;
        if (showTens) {
            PlaceDigit(tensRenderer, GetDigitSprite(tens), -digitSpacing * 0.5f);
        }

        PlaceDigit(unitsRenderer, GetDigitSprite(units), showTens ? digitSpacing * 0.5f : 0f);
    }

    /// <summary>Gets the sprite of one digit, loading it from Resources when not assigned.</summary>
    public Sprite GetDigitSprite(int digit) {
        if (digit < 0 || digit > 9) {
            return null;
        }

        if (digitSprites == null || digitSprites.Length != 10) {
            System.Array.Resize(ref digitSprites, 10);
        }

        if (digitSprites[digit] == null) {
            Sprite[] loaded = Resources.LoadAll<Sprite>(string.Format(ResourcePathFormat, DigitNames[digit]));
            if (loaded != null && loaded.Length > 0) {
                digitSprites[digit] = loaded[0];
            }
            else {
                Debug.LogWarning($"[{nameof(DigitCounterDisplay)}] Missing sprite for digit {digit}.", this);
            }
        }

        return digitSprites[digit];
    }

    private void EnsureRenderers() {
        tensRenderer = EnsureRenderer(tensRenderer, "Tens");
        unitsRenderer = EnsureRenderer(unitsRenderer, "Units");
    }

    private SpriteRenderer EnsureRenderer(SpriteRenderer existing, string childName) {
        if (existing != null) {
            return existing;
        }

        Transform child = transform.Find(childName);
        if (child == null) {
            child = new GameObject(childName).transform;
            child.SetParent(transform, false);
        }

        SpriteRenderer renderer = child.GetComponent<SpriteRenderer>();
        if (renderer == null) {
            renderer = child.gameObject.AddComponent<SpriteRenderer>();
        }

        renderer.sortingOrder = sortingOrder;
        return renderer;
    }

    private static void PlaceDigit(SpriteRenderer renderer, Sprite sprite, float centerX) {
        renderer.sprite = sprite;
        Vector3 spriteCenter = sprite != null ? sprite.bounds.center : Vector3.zero;
        renderer.transform.localPosition = new Vector3(centerX - spriteCenter.x, -spriteCenter.y, 0f);
    }
}
