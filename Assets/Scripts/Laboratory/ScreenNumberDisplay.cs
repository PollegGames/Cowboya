using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Signed counter (-999 to 999) drawn with the Resources/Menu/Screen/ScreenNumber{Digit}BlackOutline sprites,
/// one child SpriteRenderer per digit, plus a minus sign for negative values. The number is centered on
/// this transform.
/// </summary>
[DisallowMultipleComponent]
public sealed class ScreenNumberDisplay : MonoBehaviour {
    public const int MaxValue = 999;
    public const int MinValue = -999;

    private static readonly string[] DigitNames = {
        "Zero", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine"
    };
    private const string ResourcePathFormat = "Menu/Screen/ScreenNumber{0}BlackOutline";
    private const string DigitPrefix = "Digit";
    private const string SignName = "Minus";

    private static Sprite[] cachedDigits;
    private static Sprite cachedMinus;

    [Tooltip("Distance between the centers of two digits, in local units.")]
    [SerializeField, Min(0f)] private float digitSpacing = 0.22f;
    [SerializeField] private int sortingOrder = 5;

    private readonly List<SpriteRenderer> digitRenderers = new List<SpriteRenderer>();
    private SpriteRenderer signRenderer;
    private int shownValue;
    private bool hasValue;

    /// <summary>Value currently displayed (0 before the first SetValue).</summary>
    public int Value => shownValue;

    /// <summary>Number of digit renderers currently visible.</summary>
    public int VisibleDigitCount {
        get {
            int count = 0;
            foreach (SpriteRenderer renderer in digitRenderers) {
                if (renderer != null && renderer.enabled) {
                    count++;
                }
            }
            return count;
        }
    }

    /// <summary>Whether the minus sign is shown.</summary>
    public bool IsNegativeShown => signRenderer != null && signRenderer.enabled;

    private void Awake() {
        if (!hasValue) {
            SetValue(0);
        }
    }

    /// <summary>Displays the value, clamped to -999..999.</summary>
    public void SetValue(int value) {
        value = Mathf.Clamp(value, MinValue, MaxValue);
        if (hasValue && value == shownValue) {
            return;
        }

        hasValue = true;
        shownValue = value;

        string digits = Mathf.Abs(value).ToString();
        bool negative = value < 0;
        int slots = digits.Length + (negative ? 1 : 0);
        float firstCenter = -(slots - 1) * digitSpacing * 0.5f;
        int slot = 0;

        SpriteRenderer sign = GetSignRenderer();
        sign.enabled = negative;
        if (negative) {
            Place(sign, GetMinusSprite(), firstCenter);
            slot++;
        }

        for (int i = 0; i < digits.Length; i++, slot++) {
            SpriteRenderer renderer = GetDigitRenderer(i);
            renderer.enabled = true;
            Place(renderer, GetDigitSprite(digits[i] - '0'), firstCenter + slot * digitSpacing);
        }

        for (int i = digits.Length; i < digitRenderers.Count; i++) {
            if (digitRenderers[i] != null) {
                digitRenderers[i].enabled = false;
            }
        }
    }

    /// <summary>Gets the BlackOutline sprite of one digit, or null when it is missing.</summary>
    public static Sprite GetDigitSprite(int digit) {
        if (digit < 0 || digit > 9) {
            return null;
        }

        if (cachedDigits == null) {
            cachedDigits = new Sprite[10];
        }

        if (cachedDigits[digit] == null) {
            Sprite[] loaded = Resources.LoadAll<Sprite>(string.Format(ResourcePathFormat, DigitNames[digit]));
            if (loaded != null && loaded.Length > 0) {
                cachedDigits[digit] = loaded[0];
            }
            else {
                Debug.LogWarning($"[{nameof(ScreenNumberDisplay)}] Missing sprite for digit {digit}.");
            }
        }

        return cachedDigits[digit];
    }

    /// <summary>
    /// Minus sign in the same style as the digits (light bar, dark outline), sized after the "0" sprite.
    /// Built once at runtime since there is no minus sprite in the screen set.
    /// </summary>
    private static Sprite GetMinusSprite() {
        if (cachedMinus != null) {
            return cachedMinus;
        }

        Sprite zero = GetDigitSprite(0);
        float pixelsPerUnit = zero != null ? zero.pixelsPerUnit : 100f;
        int width = zero != null ? Mathf.Max(6, Mathf.RoundToInt(zero.rect.width * 0.7f)) : 12;
        int height = zero != null ? Mathf.Max(4, Mathf.RoundToInt(zero.rect.height * 0.2f)) : 5;

        Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false) {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            name = "ScreenNumberMinusBlackOutline"
        };
        Color outline = new Color(0.08f, 0.08f, 0.08f, 1f);
        Color fill = new Color(0.86f, 0.86f, 0.86f, 1f);
        for (int y = 0; y < height; y++) {
            for (int x = 0; x < width; x++) {
                bool edge = x == 0 || y == 0 || x == width - 1 || y == height - 1;
                texture.SetPixel(x, y, edge ? outline : fill);
            }
        }
        texture.Apply();

        cachedMinus = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), pixelsPerUnit);
        cachedMinus.name = texture.name;
        return cachedMinus;
    }

    private SpriteRenderer GetDigitRenderer(int index) {
        while (digitRenderers.Count <= index) {
            digitRenderers.Add(null);
        }

        if (digitRenderers[index] == null) {
            digitRenderers[index] = EnsureRenderer(DigitPrefix + index);
        }

        return digitRenderers[index];
    }

    private SpriteRenderer GetSignRenderer() {
        if (signRenderer == null) {
            signRenderer = EnsureRenderer(SignName);
        }

        return signRenderer;
    }

    private SpriteRenderer EnsureRenderer(string childName) {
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

    private static void Place(SpriteRenderer renderer, Sprite sprite, float centerX) {
        renderer.sprite = sprite;
        Vector3 spriteCenter = sprite != null ? sprite.bounds.center : Vector3.zero;
        renderer.transform.localPosition = new Vector3(centerX - spriteCenter.x, -spriteCenter.y, 0f);
    }
}
