using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

/// <summary>
/// An image broken into triangular shards of its own art. Laid over the image it stands in for
/// (<see cref="Over"/>), it looks the same until <see cref="Crack"/> opens seams between the shards;
/// <see cref="Burst"/> then throws them, and it destroys itself once they are gone.
///
/// Drawn as UI geometry rather than particles, so it sits in the canvas like any other graphic.
/// </summary>
public class GemShatter : MaskableGraphic
{
    private struct Shard
    {
        public Vector2 a, b, c, centre;
        public Vector2 uvA, uvB, uvC;
        public Vector2 velocity;
        public float spin;
    }

    private const float Life = 0.8f;
    private const float Gravity = 700f;

    /// <summary>How far each shard shrinks from its neighbours at a full crack, in canvas units.</summary>
    private const float SeamWidth = 3f;

    private readonly List<Shard> _shards = new List<Shard>();
    private Texture _texture;
    private float _crack;
    private float _time = -1f;

    public override Texture mainTexture => _texture != null ? _texture : s_WhiteTexture;

    /// <summary>Stands in for <paramref name="image"/>, which is switched off. <paramref name="cells"/> per side: more is finer.</summary>
    public static GemShatter Over(Image image, int cells)
    {
        if (image == null || !image.enabled || image.sprite == null) return null;

        var go = new GameObject(image.name + " Shards", typeof(RectTransform), typeof(CanvasRenderer));
        go.layer = image.gameObject.layer;
        var rect = (RectTransform)go.transform;
        var source = image.rectTransform;
        rect.SetParent(source.parent, false);
        rect.SetSiblingIndex(source.GetSiblingIndex() + 1);
        rect.anchorMin = source.anchorMin;
        rect.anchorMax = source.anchorMax;
        rect.pivot = source.pivot;
        rect.sizeDelta = source.sizeDelta;
        rect.anchoredPosition = source.anchoredPosition;
        rect.localRotation = source.localRotation;
        rect.localScale = source.localScale;

        var shatter = go.AddComponent<GemShatter>();
        shatter.raycastTarget = false;
        shatter.color = image.color;
        shatter.Cut(image, Mathf.Max(1, cells));
        image.enabled = false;
        return shatter;
    }

    /// <summary>Opens the seams: 0 whole, 1 fully cracked.</summary>
    public void Crack(float amount)
    {
        _crack = Mathf.Clamp01(amount);
        SetVerticesDirty();
    }

    public void Burst()
    {
        _crack = 1f;
        _time = 0f;
        SetVerticesDirty();
    }

    private void Update()
    {
        if (_time < 0f) return;

        _time += Time.deltaTime;
        if (_time >= Life) Destroy(gameObject);
        else SetVerticesDirty();
    }

    /// <summary>A jittered grid over the drawn sprite, each cell split in two.</summary>
    private void Cut(Image image, int cells)
    {
        var sprite = image.sprite;
        _texture = sprite.texture;

        // Where Image puts the art: the sprite fitted into the rect, less the padding trimmed off it.
        Rect area = image.rectTransform.rect;
        Vector2 size = sprite.rect.size;
        if (image.preserveAspect && size.x > 0f && size.y > 0f)
        {
            Vector2 fitted = size * Mathf.Min(area.width / size.x, area.height / size.y);
            area = new Rect(area.position + Vector2.Scale(area.size - fitted, image.rectTransform.pivot), fitted);
        }
        Vector4 pad = DataUtility.GetPadding(sprite);
        Vector2 min = area.min + new Vector2(pad.x / size.x * area.width, pad.y / size.y * area.height);
        Vector2 max = area.max - new Vector2(pad.z / size.x * area.width, pad.w / size.y * area.height);
        Vector4 uv = DataUtility.GetOuterUV(sprite);

        var points = new Vector2[cells + 1, cells + 1];
        for (int x = 0; x <= cells; x++)
            for (int y = 0; y <= cells; y++)
            {
                // The rim stays put, so the shards cover the whole of the art.
                float jx = x > 0 && x < cells ? Random.Range(-0.35f, 0.35f) : 0f;
                float jy = y > 0 && y < cells ? Random.Range(-0.35f, 0.35f) : 0f;
                points[x, y] = new Vector2((x + jx) / cells, (y + jy) / cells);
            }

        Vector2 middle = (min + max) * 0.5f;
        void Add(Vector2 p, Vector2 q, Vector2 r)
        {
            Vector2 At(Vector2 n) => new Vector2(Mathf.Lerp(min.x, max.x, n.x), Mathf.Lerp(min.y, max.y, n.y));
            Vector2 Uv(Vector2 n) => new Vector2(Mathf.Lerp(uv.x, uv.z, n.x), Mathf.Lerp(uv.y, uv.w, n.y));

            var shard = new Shard { a = At(p), b = At(q), c = At(r), uvA = Uv(p), uvB = Uv(q), uvC = Uv(r) };
            shard.centre = (shard.a + shard.b + shard.c) / 3f;
            Vector2 away = (shard.centre - middle).normalized + Random.insideUnitCircle * 0.5f;
            shard.velocity = away * Random.Range(30f, 110f) + Vector2.up * Random.Range(10f, 70f);
            shard.spin = Random.Range(-200f, 200f);
            _shards.Add(shard);
        }

        for (int x = 0; x < cells; x++)
            for (int y = 0; y < cells; y++)
            {
                Vector2 bl = points[x, y], br = points[x + 1, y], tl = points[x, y + 1], tr = points[x + 1, y + 1];
                if (Random.value < 0.5f) { Add(bl, tl, tr); Add(bl, tr, br); }
                else { Add(bl, tl, br); Add(tl, tr, br); }
            }
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();

        float t = Mathf.Max(0f, _time);
        Color tint = color;
        tint.a *= 1f - Mathf.InverseLerp(Life * 0.55f, Life, t);
        float shrink = Mathf.Lerp(1f, 0.6f, t / Life);

        foreach (var shard in _shards)
        {
            Vector2 centre = shard.centre + shard.velocity * t + Vector2.down * (0.5f * Gravity * t * t);
            var turn = Quaternion.Euler(0f, 0f, shard.spin * t);

            Vector2 Place(Vector2 corner)
            {
                Vector2 arm = corner - shard.centre;
                float length = arm.magnitude;
                if (length > 0f) arm *= Mathf.Max(0f, length - SeamWidth * _crack) / length;
                return centre + (Vector2)(turn * (arm * shrink));
            }

            int first = vh.currentVertCount;
            vh.AddVert(Place(shard.a), tint, shard.uvA);
            vh.AddVert(Place(shard.b), tint, shard.uvB);
            vh.AddVert(Place(shard.c), tint, shard.uvC);
            vh.AddTriangle(first, first + 1, first + 2);
        }
    }
}
