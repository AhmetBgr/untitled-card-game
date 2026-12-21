using UnityEngine;

/// <summary>
/// Lays its active children out radially inside the ellipse that fills its own rect: one alone sits in
/// the middle; a few stand evenly round a ring; more fill a middle one and rings around it. Each is then
/// nudged by a small random offset and turn, so the set reads as symmetric but hand-placed. The same seed
/// lays the same set out the same way, so a list refilled with the same items doesn't jump about.
///
/// Items never overlap: an item counts as a circle as wide as the longer side of its own rect (scaled by
/// <see cref="itemScale"/>; size the item's root to what is visibly drawn), and neighbours are kept that
/// far apart plus <see cref="spacing"/>, with room for the random offsets on top. The rings are as tight
/// as that allows, centred in the area; a set too big for the area runs past its edge rather than piling up.
///
/// The area is this RectTransform: size and place it in the editor (the rect and its ellipse are outlined
/// in the Scene view while selected), and use "Arrange Now" from the component's menu to preview a layout
/// with whatever children it has. Nothing else may lay the children out: no layout group on this object.
/// </summary>
[RequireComponent(typeof(RectTransform))]
[DisallowMultipleComponent]
public class ScatterArea : MonoBehaviour
{
    [Tooltip("Free space between neighbouring items, in canvas units.")]
    [Min(0f)] [SerializeField] private float spacing = 4f;

    [Tooltip("Up to this many items stand on one ring with the middle left empty; more put one in the middle and ring the rest around it.")]
    [Range(2, 12)] [SerializeField] private int singleRingMax = 8;

    [Tooltip("Where on a ring the first item stands, in degrees: 90 = top, 0 = right.")]
    [SerializeField] private float startAngle = 90f;

    [Tooltip("Each item is moved off its tidy spot by a random amount up to this, either way, per axis. " +
             "The rings widen by as much, so the nudges never make items touch.")]
    [SerializeField] private Vector2 jitter = new Vector2(4f, 4f);

    [Tooltip("Each item is turned by a random angle up to this many degrees either way. 0 = upright.")]
    [Range(0f, 45f)] [SerializeField] private float maxRotation = 6f;

    [Tooltip("Scale set on each item. 1 = the item's own size (as in the shop).")]
    [SerializeField] private float itemScale = 1f;

    private RectTransform Rect => (RectTransform)transform;

    /// <summary>Lays the active children out, the same way for the same <paramref name="seed"/>.</summary>
    public void Arrange(int seed)
    {
        var area = Rect.rect;
        var random = new System.Random(seed);

        int count = 0;
        Vector2 cell = Vector2.zero;
        foreach (Transform child in transform)
        {
            if (!child.gameObject.activeSelf || !(child is RectTransform item)) continue;
            count++;
            cell = Vector2.Max(cell, item.rect.size * itemScale);
        }
        if (count == 0) return;

        // Centre to centre: an item's width as a circle, the gap, and room for both neighbours' nudges.
        Vector2 nudge = Vector2.Max(jitter, Vector2.zero);
        float step = Mathf.Max(cell.x, cell.y) + Mathf.Max(0f, spacing) + 2f * nudge.magnitude;
        var spots = Spots(count, step, startAngle * Mathf.Deg2Rad);

        int index = 0;
        foreach (Transform child in transform)
        {
            if (!child.gameObject.activeSelf || !(child is RectTransform item)) continue;

            Vector2 spot = spots[index++] + area.center;
            spot += new Vector2(Lerp(random, -nudge.x, nudge.x), Lerp(random, -nudge.y, nudge.y));

            float angle = maxRotation > 0f ? Lerp(random, -maxRotation, maxRotation) : 0f;
            item.localScale = Vector3.one * itemScale;
            item.localRotation = Quaternion.Euler(0f, 0f, angle);

            // Placed by its middle, whatever its pivot, measured from the area's own centre.
            Vector2 pivotToMiddle = (Vector2)(item.localRotation * (Vector3)item.rect.center) * itemScale;
            item.anchorMin = item.anchorMax = new Vector2(0.5f, 0.5f);
            item.anchoredPosition = spot - pivotToMiddle - area.center;
        }
    }

    /// <summary>
    /// <paramref name="count"/> spots round the origin, <paramref name="step"/> apart at least: a lone one
    /// in the middle; up to <see cref="singleRingMax"/> evenly round one ring (two side by side); more put
    /// one in the middle and share the rest out over as few rings as hold them, each ring's share in
    /// proportion to its size, so no ring is left with a straggler or two.
    /// </summary>
    private Vector2[] Spots(int count, float step, float start)
    {
        var spots = new Vector2[count];
        if (count == 1) return spots;

        if (count <= singleRingMax)
        {
            // Two stand side by side rather than one over the other.
            Ring(spots, 0, count, 0f, step, count == 2 ? start + Mathf.PI * 0.5f : start);
            return spots;
        }

        // How many rings round the middle, ring k holding up to 6k.
        int rest = count - 1, rings = 0;
        for (int held = 0; held < rest; ) held += 6 * ++rings;

        int placed = 1, weightLeft = rings * (rings + 1) / 2;
        float radius = 0f;
        for (int ring = 1; ring <= rings; ring++)
        {
            int left = count - placed;
            int here = ring == rings ? left : Mathf.Clamp(Mathf.RoundToInt(left * ring / (float)weightLeft), 1, Mathf.Min(6 * ring, left));
            weightLeft -= ring;
            // Every other ring turned half a gap, so the rings interleave rather than line up in spokes.
            radius = Ring(spots, placed, here, radius + step, step, start + (ring % 2 == 0 ? Mathf.PI / here : 0f));
            placed += here;
        }
        return spots;
    }

    /// <summary>
    /// Stands <paramref name="here"/> spots evenly round a ring from <paramref name="from"/> on: at least
    /// <paramref name="minRadius"/> out, and wide enough that neighbours are a full
    /// <paramref name="step"/> apart in a straight line. Returns the radius used.
    /// </summary>
    private static float Ring(Vector2[] spots, int from, int here, float minRadius, float step, float start)
    {
        float radius = here > 1 ? Mathf.Max(minRadius, step * 0.5f / Mathf.Sin(Mathf.PI / here)) : minRadius;
        for (int i = 0; i < here; i++)
            spots[from + i] = Polar(radius, start + i * 2f * Mathf.PI / here);
        return radius;
    }

    private static Vector2 Polar(float radius, float angle) => new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;

    private static float Lerp(System.Random random, float a, float b) => a + (float)random.NextDouble() * (b - a);

#if UNITY_EDITOR
    [ContextMenu("Arrange Now")]
    private void ArrangeNow()
    {
        foreach (Transform child in transform) UnityEditor.Undo.RecordObject(child, "Arrange Scatter Area");
        Arrange(Random.Range(int.MinValue, int.MaxValue));
    }

    // Re-lays the preview children while the numbers are tuned in the Inspector.
    private void OnValidate()
    {
        if (Application.isPlaying) return;
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this != null && !UnityEditor.PrefabUtility.IsPartOfPrefabAsset(this)) Arrange(12345);
        };
    }

    private void OnDrawGizmosSelected()
    {
        var corners = new Vector3[4];
        Rect.GetWorldCorners(corners);
        Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.5f);
        for (int i = 0; i < 4; i++) Gizmos.DrawLine(corners[i], corners[(i + 1) % 4]);

        // The ellipse the items are kept in.
        var rect = Rect.rect;
        Gizmos.color = new Color(1f, 0.8f, 0.2f, 1f);
        const int segments = 48;
        Vector3 Point(int i)
        {
            float a = i * 2f * Mathf.PI / segments;
            return transform.TransformPoint(rect.center + new Vector2(Mathf.Cos(a) * rect.width, Mathf.Sin(a) * rect.height) * 0.5f);
        }
        for (int i = 0; i < segments; i++) Gizmos.DrawLine(Point(i), Point(i + 1));
    }
#endif
}
