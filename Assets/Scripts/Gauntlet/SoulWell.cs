using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The look of the soul well in the rewards panel, the face of the <see cref="LootTombButton"/>: souls drift
/// up out of its mouth, swaying wider as they rise, and fade away. The souls live under <see cref="soulsRoot"/>, which sits between the
/// well's back layer (the mouth) and its front layer (the wall), so they come out from behind the wall.
/// </summary>
public class SoulWell : MonoBehaviour
{
    [Tooltip("Between the well's two layers. Its middle is where souls start: inside the well, behind the wall.")]
    [SerializeField] private RectTransform soulsRoot;
    [Tooltip("The light in the mouth; pulses. Optional.")]
    [SerializeField] private Graphic glow;

    [Tooltip("The looping frames of each kind of soul.")]
    [SerializeField] private SoulLook[] looks;
    [SerializeField] private float framesPerSecond = 8f;
    [Tooltip("Canvas units per sprite pixel: the well's own, so the pixels match.")]
    [SerializeField] private float unitsPerPixel = 3.5f;

    [Header("Rise")]
    [Tooltip("How many souls are out at a time, spread evenly over the rise.")]
    [SerializeField] private int soulCount = 4;
    [Tooltip("Seconds from the well to gone. The same for every soul, which keeps them evenly spaced.")]
    [SerializeField] private float riseDuration = 5f;
    [SerializeField] private Vector2 riseHeight = new Vector2(190f, 260f);
    [Tooltip("How far from the middle of the mouth a soul may start.")]
    [SerializeField] private float startSpread = 28f;
    [Tooltip("How far to the side a soul sways at the top of its rise.")]
    [SerializeField] private float sway = 14f;
    [Tooltip("How far to its own side a soul drifts by the top of its rise. Souls take turns going left and right.")]
    [SerializeField] private float drift = 55f;
    [Range(0f, 1f)] [SerializeField] private float alpha = 0.85f;

    [System.Serializable]
    private struct SoulLook
    {
        public Sprite[] frames;
    }

    private class Soul
    {
        public Image image;
        public Sprite[] frames;
        public float age, height, startX, side, swayPhase;
    }

    /// <summary>Souls keep coming. Turned off, those out finish their rise and the light dies down.</summary>
    public bool Flowing { get; set; } = true;

    /// <summary>The souls out are faded away, while something else is going on in the well.</summary>
    public bool Hushed { get; set; }

    /// <summary>Between the well's two layers, inside it.</summary>
    public RectTransform SoulsRoot => soulsRoot;

    /// <summary>The middle of the well's mouth, in the world.</summary>
    public Vector3 Mouth => glow != null ? glow.transform.position : soulsRoot.position;

    private const float SpentGlow = 0.25f;
    private const float HushDuration = 0.3f;

    private Soul[] _souls;
    private float _light = 1f;
    private float _soulAlpha = 1f;
    private float _glowAlpha;

    private void Awake()
    {
        if (glow != null) _glowAlpha = glow.color.a;

        _souls = new Soul[looks.Length > 0 ? soulCount : 0];
        for (int i = 0; i < _souls.Length; i++)
        {
            var go = new GameObject("Soul", typeof(RectTransform), typeof(CanvasRenderer));
            go.layer = gameObject.layer;
            go.transform.SetParent(soulsRoot, false);

            var soul = _souls[i] = new Soul { image = go.AddComponent<Image>(), side = i % 2 == 0 ? 1f : -1f };
            soul.image.raycastTarget = false;
            Launch(soul);
            // Already under way when the well first shows, one after another.
            soul.age = riseDuration * i / _souls.Length;
        }
    }

    private void Launch(Soul soul)
    {
        soul.frames = looks[Random.Range(0, looks.Length)].frames;
        soul.image.enabled = Flowing;
        soul.height = Random.Range(riseHeight.x, riseHeight.y);
        soul.startX = soul.side * Random.Range(0.2f, 1f) * startSpread;
        soul.swayPhase = Random.Range(0f, 1f);
        soul.image.rectTransform.sizeDelta = soul.frames[0].rect.size * unitsPerPixel;
    }

    private void Update()
    {
        _soulAlpha = Mathf.MoveTowards(_soulAlpha, Hushed ? 0f : 1f, Time.deltaTime / HushDuration);
        foreach (var soul in _souls)
        {
            soul.age += Time.deltaTime;
            if (soul.age >= riseDuration)
            {
                soul.age %= riseDuration;
                Launch(soul);
            }
            Pose(soul);
        }

        if (glow != null)
        {
            _light = Mathf.MoveTowards(_light, Flowing ? 1f : SpentGlow, Time.deltaTime);
            var tint = glow.color;
            tint.a = _glowAlpha * _light * (0.75f + 0.25f * Mathf.Sin(Time.time * 1.8f));
            glow.color = tint;
        }
    }

    private void Pose(Soul soul)
    {
        float t = soul.age / riseDuration;
        // Slow out of the mouth, then away.
        float rise = Mathf.Lerp(t, t * t, 0.4f);
        float swing = (soul.swayPhase + t * 1.5f) * Mathf.PI * 2f;

        var rect = soul.image.rectTransform;
        rect.anchoredPosition = new Vector2(
            soul.startX + (soul.side * drift + Mathf.Sin(swing) * sway) * rise,
            soul.height * rise);
        // Leans into the sway, the tail trailing behind.
        rect.localRotation = Quaternion.Euler(0f, 0f, -(soul.side * 8f + Mathf.Cos(swing) * 8f) * rise);

        int frame = (int)(soul.age * framesPerSecond + soul.swayPhase * soul.frames.Length);
        soul.image.sprite = soul.frames[frame % soul.frames.Length];

        float fade = Mathf.InverseLerp(0f, 0.12f, t) * (1f - Mathf.InverseLerp(0.6f, 1f, t));
        soul.image.color = new Color(1f, 1f, 1f, alpha * fade * _soulAlpha);
    }
}
