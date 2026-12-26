using System;
using System.Collections;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// What a click on the soul well (<see cref="LootTombButton"/>) plays: the coins fly from the counter into the
/// well, the rest of the panel fades away, the well goes to its place on the pick screen, and what it held rises out of it into
/// its place on the pick screen (<see cref="BattleRewardsPanel.OpenTombFind"/>) as that fades in. The well stays
/// under it until it is taken, then goes back to its place (<see cref="Follow"/>). An empty well
/// says so and goes straight back.
///
/// Holds no rules: the find is decided, paid and saved before this starts, so leaving in the middle loses
/// nothing. It covers the screen while it plays, so nothing under it can be clicked. Authored disabled, last on
/// the end-of-match panel, with a CanvasGroup that ignores the panel's: the panel fades by its own group.
/// </summary>
public class SoulWellStage : MonoBehaviour
{
    [SerializeField] private SoulWell well;
    [Tooltip("The end-of-match panel's own group: everything but the well fades with it.")]
    [SerializeField] private CanvasGroup panel;
    [Tooltip("The panel's dimming image, and a stand-in behind everything that keeps the board as dim while the panel is faded.")]
    [SerializeField] private Image panelDim;
    [SerializeField] private Image dimStandIn;
    [Tooltip("Where the coins come from.")]
    [SerializeField] private RectTransform coinSource;
    [SerializeField] private Sprite coinSprite;
    [Tooltip("Under the well once it turns out empty.")]
    [SerializeField] private TextMeshProUGUI emptyMessage;

    [Header("Coins")]
    [SerializeField] private int coinCount = 8;
    [SerializeField] private float coinSize = 84f;
    [SerializeField] private float coinFlight = 0.6f;
    [SerializeField] private float coinStagger = 0.06f;
    [Tooltip("How high over the mouth a coin comes in, to drop into it from above.")]
    [SerializeField] private float coinArc = 170f;
    [Tooltip("A coin popping out of the counter, before it takes off: how long, and how far out.")]
    [SerializeField] private float coinPop = 0.2f;
    [SerializeField] private float coinScatter = 60f;
    [Tooltip("Whole turns a coin flips on its way.")]
    [SerializeField] private int coinTurns = 2;
    [Tooltip("The flecks a coin throws up as it drops in.")]
    [SerializeField] private int splashCount = 4;
    [SerializeField] private Color splashColor = new Color(1f, 0.83f, 0.24f, 1f);

    [Header("The well")]
    [Tooltip("Where the well goes, and stays while the find is up: on the pick tab, behind everything on it.")]
    [SerializeField] private RectTransform pickSpot;
    [Tooltip("How big it is there, against its size in the rewards panel.")]
    [SerializeField] private float wellScale = 2f;
    [SerializeField] private float moveDuration = 0.55f;
    [SerializeField] private float fadeDuration = 0.35f;
    [Tooltip("A beat with the well in place before anything comes out.")]
    [SerializeField] private float suspense = 0.45f;

    [Header("The find")]
    [Tooltip("How long the find takes from the well to its place, and how far into that the pick screen starts to fade in.")]
    [SerializeField] private float riseDuration = 1.1f;
    [SerializeField] private float pickFadeDelay = 0.6f;
    [Tooltip("The find's size as it comes out, against its size on the pick screen.")]
    [SerializeField] private float startScale = 0.3f;
    [SerializeField] private float emptyHold = 1.2f;

    public bool Playing { get; private set; }

    private float _dim;

    /// <summary>The well is out of the rewards panel; the rest is its place there.</summary>
    private bool _out;
    private Transform _home;
    private int _homeIndex;
    private Vector3 _homePosition;

    /// <param name="onDone">The pick is up, or the empty well is back in its place.</param>
    public void Play(bool empty, Action onDone)
    {
        gameObject.SetActive(true);
        Playing = true;
        StartCoroutine(Run(empty, onDone));
    }

    private IEnumerator Run(bool empty, Action onDone)
    {
        emptyMessage.alpha = 0f;
        well.Hushed = true;
        yield return FlyCoins();

        // The well steps out of its panel; its caption stays and fades with the rest.
        var wellRect = StepOut(transform);
        _dim = panelDim.color.a;
        dimStandIn.gameObject.SetActive(true);
        FadePanel(0f, fadeDuration);
        wellRect.DOScale(wellScale, moveDuration).SetEase(Ease.InOutQuad);
        yield return wellRect.DOMove(pickSpot.position, moveDuration).SetEase(Ease.InOutQuad).WaitForCompletion();

        if (empty)
        {
            yield return wellRect.DOShakeAnchorPos(suspense, new Vector2(8f, 0f), 18, 0f).WaitForCompletion();
            emptyMessage.DOFade(1f, 0.25f);
            yield return new WaitForSeconds(emptyHold);

            emptyMessage.DOFade(0f, 0.2f);
            FadePanel(1f, moveDuration);
            yield return FlyHome(wellRect);
        }
        else
        {
            // The souls come back, and bring it up with them.
            well.Hushed = false;
            yield return wellRect.DOShakeAnchorPos(suspense, new Vector2(5f, 2f), 22, 0f, false, false).WaitForCompletion();
            yield return RaiseFind();
            StandAtPick();
        }

        dimStandIn.gameObject.SetActive(false);
        well.Hushed = false;
        Finish(onDone);
    }

    private void Finish(Action onDone)
    {
        Playing = false;
        gameObject.SetActive(false);
        onDone?.Invoke();
    }

    // ---------------------------------------------------------------- Where the well stands

    /// <summary>
    /// Keeps the well under the find for as long as the pick is the screen being looked at, and in the rewards
    /// panel otherwise: a pick reopened from another tab or a save has it too. It flies home when that panel is
    /// what comes up, and is simply back there behind any other tab.
    /// </summary>
    public void Follow(bool pickShowing)
    {
        if (Playing || pickShowing == _out) return;

        if (pickShowing)
        {
            StepOut(transform).localScale = Vector3.one * wellScale;
            StandAtPick();
            return;
        }

        var tabs = GameOverTabs.Resolve();
        if (tabs == null || tabs.Current != GameOverTabs.TabKind.Result)
        {
            StepHome();
            return;
        }

        gameObject.SetActive(true);
        Playing = true;
        StartCoroutine(Return());
    }

    private IEnumerator Return()
    {
        emptyMessage.alpha = 0f;
        yield return FlyHome(StepOut(transform));
        Finish(null);
    }

    private IEnumerator FlyHome(RectTransform wellRect)
    {
        wellRect.DOScale(1f, moveDuration).SetEase(Ease.InOutQuad);
        yield return wellRect.DOMove(_home.TransformPoint(_homePosition), moveDuration).SetEase(Ease.InOutQuad).WaitForCompletion();
        StepHome();
    }

    /// <summary>Moves the well under <paramref name="parent"/> where it stands, remembering its place in the panel.</summary>
    private RectTransform StepOut(Transform parent)
    {
        var wellRect = (RectTransform)well.transform;
        if (!_out)
        {
            _home = wellRect.parent;
            _homeIndex = wellRect.GetSiblingIndex();
            _homePosition = wellRect.localPosition;
            _out = true;
        }
        wellRect.SetParent(parent, true);
        wellRect.SetAsFirstSibling();
        return wellRect;
    }

    /// <summary>On the pick tab, behind the find: it comes and goes with the tab.</summary>
    private void StandAtPick() => StepOut(pickSpot).localPosition = Vector3.zero;

    private void StepHome()
    {
        var wellRect = (RectTransform)well.transform;
        wellRect.SetParent(_home, false);
        wellRect.SetSiblingIndex(_homeIndex);
        wellRect.localPosition = _homePosition;
        wellRect.localScale = Vector3.one;
        _out = false;
    }

    // ---------------------------------------------------------------- Coins

    /// <summary>
    /// The coins pop out of the counter, swing over the well and drop in from above. For the drop a coin moves in between
    /// the well's two layers, so it goes in behind the wall instead of vanishing in front of it.
    /// </summary>
    private IEnumerator FlyCoins()
    {
        // On the stage's own plane: the counter sits at another depth.
        Vector2 from = transform.InverseTransformPoint(coinSource.position);
        Vector2 inside = transform.InverseTransformPoint(well.SoulsRoot.position);
        Vector2 mouth = transform.InverseTransformPoint(well.Mouth);

        Tween last = null;
        for (int i = 0; i < coinCount; i++)
            last = FlyCoin(from, inside, mouth, i * coinStagger, i == coinCount - 1);
        yield return last.WaitForCompletion();
        yield return new WaitForSeconds(0.25f);
        well.transform.DOKill(complete: true);
    }

    private Tween FlyCoin(Vector2 from, Vector2 inside, Vector2 mouth, float delay, bool isLast)
    {
        var image = Speck("Coin", transform, coinSize);
        image.sprite = coinSprite;
        image.enabled = false;
        var coin = image.rectTransform;

        // Out to any side but up, off the screen's top edge.
        float angle = UnityEngine.Random.Range(-160f, -20f) * Mathf.Deg2Rad;
        Vector2 popped = from + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (coinScatter * UnityEngine.Random.Range(0.6f, 1.2f));
        Vector2 to = inside + Vector2.right * UnityEngine.Random.Range(-22f, 22f);
        Vector2 lead = popped + (popped - from) * 2f;
        Vector2 above = new Vector2(to.x, mouth.y + coinArc * UnityEngine.Random.Range(0.9f, 1.3f));

        var flight = DOTween.Sequence().SetDelay(delay).SetLink(image.gameObject);
        flight.AppendCallback(() =>
        {
            image.enabled = true;
            coinSource.DOKill(complete: true);
            coinSource.DOPunchScale(coinSource.localScale * 0.15f, 0.12f, 4, 0.5f);
        });
        flight.Append(DOVirtual.Float(0f, 1f, coinPop, t =>
        {
            coin.position = transform.TransformPoint(Vector2.LerpUnclamped(from, popped, t));
            coin.localScale = Vector3.one * Mathf.LerpUnclamped(0.4f, 1f, t);
        }).SetEase(Ease.OutBack));
        flight.Append(DOVirtual.Float(0f, 1f, coinFlight, t =>
        {
            if (t >= DropStart && coin.parent != well.SoulsRoot) coin.SetParent(well.SoulsRoot, true);

            float u = 1f - t;
            Vector2 at = u * u * u * popped + 3f * u * u * t * lead + 3f * u * t * t * above + t * t * t * to;
            coin.position = transform.TransformPoint(at);
            float size = Mathf.Lerp(1f, 0.6f, Mathf.InverseLerp(0.5f, 1f, t));
            coin.localScale = new Vector3(size * Mathf.Cos(t * coinTurns * 2f * Mathf.PI), size, 1f);
        }).SetEase(Ease.InSine));
        flight.OnComplete(() =>
        {
            Destroy(image.gameObject);
            Splash(new Vector2(to.x, mouth.y));
            well.transform.DOKill(complete: true);
            // The last one settles it.
            well.transform.DOPunchScale(new Vector3(0.03f, -0.05f, 0f) * (isLast ? 1.8f : 1f), isLast ? 0.25f : 0.12f, 6, 0.5f);
        });
        return flight;
    }

    /// <summary>How far along a coin goes in between the well's layers: over the mouth, still clear of the wall.</summary>
    private const float DropStart = 0.85f;

    /// <summary>Flecks thrown up out of the mouth, falling back in behind the wall.</summary>
    private void Splash(Vector2 at)
    {
        for (int i = 0; i < splashCount; i++)
        {
            var image = Speck("Fleck", well.SoulsRoot, UnityEngine.Random.Range(5f, 9f));
            image.color = splashColor;
            var fleck = image.rectTransform;
            float side = UnityEngine.Random.Range(-45f, 45f);
            float height = UnityEngine.Random.Range(35f, 80f);

            void Pose(float t)
            {
                fleck.position = transform.TransformPoint(at + new Vector2(side * t, height * 4f * t * (1f - t)));
                var tint = splashColor;
                tint.a *= 1f - Mathf.InverseLerp(0.6f, 1f, t);
                image.color = tint;
            }

            Pose(0f);
            DOVirtual.Float(0f, 1f, UnityEngine.Random.Range(0.3f, 0.45f), Pose).SetEase(Ease.Linear)
                .SetLink(image.gameObject).OnComplete(() => Destroy(image.gameObject));
        }
    }

    private Image Speck(string speckName, Transform parent, float size)
    {
        var go = new GameObject(speckName, typeof(RectTransform), typeof(CanvasRenderer));
        go.layer = gameObject.layer;
        go.transform.SetParent(parent, false);
        var image = go.AddComponent<Image>();
        image.raycastTarget = false;
        image.rectTransform.sizeDelta = Vector2.one * size;
        return image;
    }

    // ---------------------------------------------------------------- The find

    private IEnumerator RaiseFind()
    {
        var rewards = BattleRewardsPanel.Resolve();
        rewards.OpenTombFind();
        // Options cleared off the row are only gone, and out of its layout, by the next frame. The panel is
        // faded out, so nothing shows meanwhile.
        yield return null;
        var find = rewards.TombFindOption;
        if (find == null)
        {
            yield return FadePanel(1f, fadeDuration).WaitForCompletion();
            yield break;
        }

        // The option itself comes up, not a copy: taken out of its row, between the well's two layers, and
        // put back in it on arrival. Its own pop-in is finished first, which leaves it at its full size.
        var row = (RectTransform)find.parent;
        LayoutRebuilder.ForceRebuildLayoutImmediate(row);
        find.DOKill(complete: true);
        Vector3 size = find.localScale;
        var place = HoldPlace((RectTransform)find, row);

        if (!find.TryGetComponent(out CanvasGroup group)) group = find.gameObject.AddComponent<CanvasGroup>();
        group.ignoreParentGroups = true;
        find.SetParent(well.SoulsRoot, true);
        find.SetAsLastSibling();
        Vector3 full = find.localScale;

        find.localScale = full * startScale;
        find.position = well.SoulsRoot.position;

        FadePanel(1f, riseDuration - pickFadeDelay).SetDelay(pickFadeDelay);
        find.DOScale(full, riseDuration).SetEase(Ease.InOutSine);
        // Followed rather than measured once, so it lands exactly where the row then lays it out.
        Vector3 from = find.position;
        yield return DOVirtual.Float(0f, 1f, riseDuration, t => find.position = Vector3.Lerp(from, place.position, t))
            .SetEase(Ease.InOutSine).SetTarget(find).WaitForCompletion();
        // The fade ends in this same frame, on either side of this line.
        panel.DOKill(complete: true);

        place.SetParent(null, false);
        Destroy(place.gameObject);
        find.SetParent(row, false);
        find.SetAsFirstSibling();
        find.localScale = size;
        group.ignoreParentGroups = false;
        LayoutRebuilder.ForceRebuildLayoutImmediate(row);
    }

    /// <summary>An empty stand-in for <paramref name="find"/> in its row, laid out just as it is.</summary>
    private static RectTransform HoldPlace(RectTransform find, RectTransform row)
    {
        var go = new GameObject("FindPlace", typeof(RectTransform), typeof(LayoutElement));
        var place = (RectTransform)go.transform;
        place.SetParent(row, false);
        place.SetSiblingIndex(find.GetSiblingIndex());
        place.anchorMin = find.anchorMin;
        place.anchorMax = find.anchorMax;
        place.pivot = find.pivot;
        place.sizeDelta = find.sizeDelta;
        place.anchoredPosition = find.anchoredPosition;
        place.localScale = find.localScale;

        var element = go.GetComponent<LayoutElement>();
        element.minWidth = LayoutUtility.GetMinWidth(find);
        element.minHeight = LayoutUtility.GetMinHeight(find);
        element.preferredWidth = LayoutUtility.GetPreferredWidth(find);
        element.preferredHeight = LayoutUtility.GetPreferredHeight(find);
        element.flexibleWidth = LayoutUtility.GetFlexibleWidth(find);
        element.flexibleHeight = LayoutUtility.GetFlexibleHeight(find);
        return place;
    }

    // ---------------------------------------------------------------- Fading the rest

    private Tween FadePanel(float alpha, float duration)
    {
        panel.DOKill();
        MatchDim();
        return panel.DOFade(alpha, duration).SetEase(Ease.Linear).OnUpdate(MatchDim).OnComplete(MatchDim);
    }

    /// <summary>What the panel's own dimming loses as it fades, the stand-in makes up for: the board never lights up.</summary>
    private void MatchDim()
    {
        float left = _dim * panel.alpha;
        var tint = panelDim.color;
        tint.a = left >= 1f ? 0f : (_dim - left) / (1f - left);
        dimStandIn.color = tint;
    }
}
