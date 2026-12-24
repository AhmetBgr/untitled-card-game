using UnityEngine;
using System.Collections.Generic;
using DG.Tweening;

public class CardHandLayout : MonoBehaviour
{
    public List<Transform> cards = new List<Transform>();

    public float radius = 5f;
    public float maxAngle = 30f;
    public float animationSpeed = 10f;
    public float minAngleStep = 200f;

    public Transform deckPosition;
    public Transform cardmovePosition;
    public Transform cardplaceholder;
    public RectTransform peekPosition;

    public float cardinitialScale;

    [Tooltip("Scale a card shrinks to as it flies onto the deck pile.")]
    public float cardDeckScale = 0.58f;

    [Header("Card created in the hand")]
    [Tooltip("How long a card made straight in the hand takes to grow out of its slot.")]
    [SerializeField] private float createDuration = 0.45f;

    // Cards still growing in: their scale belongs to that tween, not to the fan's easing.
    private readonly HashSet<Transform> _creating = new HashSet<Transform>();

    private Transform _peekCard;
    private int _peekIndex = -1;

    // The hand slot the currently-peeking card came from, so a cancelled drag can
    // restore it to its original position.
    public int PeekIndex => _peekIndex;

    void Update()
    {
        UpdateCardPositions();
    }

    // Adds a freshly-drawn card with the flip animation. Inserted into the visual list only
    // after the flip completes (player cards) or immediately (opponent cards).
    public void AddCard(Transform card, Transform startPos = null)
    {
        card.SetParent(transform);
        card.localScale = Vector3.one * cardinitialScale;

        CardController cardCont = card.GetComponent<CardController>();
        cardCont.handLayout = this;
        bool isPlayerCard = cardCont.modal.isPlayerMinion;

        card.position = startPos == null ? deckPosition.position : startPos.position;

        if (isPlayerCard)
        {
            cardCont.canPeek = false;
            card.DOMove(cardmovePosition.position, 0.25f);
            card.DOScale(1.5f, 0.25f);

            cardCont.modal.isPlayerMinion = false;
            card.rotation = Quaternion.Euler(0f, 180f, 0f);
            card.DORotate(Vector3.up * 90, 0.15f).OnComplete(() =>
            {
                cardCont.modal.isPlayerMinion = isPlayerCard;
                cardCont.view.UpdateView(cardCont.modal);
                card.DORotate(Vector3.up * 0, 0.15f).OnComplete(() =>
                {
                    DOVirtual.DelayedCall(0.5f, () =>
                    {
                        cardCont.canPeek = true;
                        cards.Insert(0, card);
                    });
                });
            });
        }
        else
        {
            cards.Insert(0, card);
        }
    }

    // Adds a card made in the hand itself: it takes its slot at once, face up for the player, and grows
    // there while the others make room. Nothing comes from the deck.
    public void CreateCard(Transform card)
    {
        CardController cardCont = card.GetComponent<CardController>();
        cardCont.handLayout = this;
        cardCont.view.UpdateView(cardCont.modal);

        card.SetParent(transform);
        cards.Insert(0, card);

        GetSlot(0, cards.Count, out Vector3 slotPos, out Quaternion slotRot);
        card.localPosition = slotPos;
        card.localRotation = slotRot;
        card.localScale = Vector3.zero;

        // Not peekable until it is there; a peek would take it out of the fan mid-growth.
        bool canPeek = cardCont.canPeek;
        cardCont.canPeek = false;
        _creating.Add(card);

        card.DOScale(Vector3.one, createDuration).SetEase(Ease.OutBack).SetLink(card.gameObject)
            .OnKill(() =>
            {
                _creating.Remove(card);
                if (cardCont != null) cardCont.canPeek = canPeek;
            });
    }

    // Inserts a card (or the placeholder) at a specific index without animation.
    public void InsertCardAt(Transform card, int index)
    {
        card.SetParent(transform);
        card.SetSiblingIndex(Mathf.Clamp(transform.childCount - index - 1, 0, transform.childCount - 1));
        cards.Insert(index < 0 ? 0 : index, card);

        CardController cardCont = card.GetComponent<CardController>();
        if (cardCont != null) cardCont.handLayout = this;
    }

    public int RemoveCard(Transform card)
    {
        int index = cards.IndexOf(card);
        cards.Remove(card);
        return index;
    }

    public bool BeginPeek(CardController card)
    {
        if (_peekCard != null) return false;

        int index = RemoveCard(card.transform);
        if (index < 0) return false;

        InsertCardAt(cardplaceholder, index);
        _peekCard = card.transform;
        _peekIndex = index;
        return true;
    }

    public void EndPeek()
    {
        if (_peekCard == null) return;

        // Reinsert where the placeholder actually sits now, not at the slot captured when the
        // peek began — cards added/removed while peeking shift the placeholder, so the stored
        // _peekIndex can be stale and would drop the card a slot off from its original spot.
        int index = cards.IndexOf(cardplaceholder);
        if (index < 0) index = _peekIndex;

        RemoveCard(cardplaceholder);
        cardplaceholder.SetParent(transform.parent);
        InsertCardAt(_peekCard, index);

        _peekCard = null;
        _peekIndex = -1;
    }

    // Removes the placeholder without re-inserting the peeking card — used when the
    // card is being taken over by another system (drag, card play) and should stay
    // out of the layout's `cards` list.
    public void CancelPeek()
    {
        if (_peekCard == null) return;

        RemoveCard(cardplaceholder);
        cardplaceholder.SetParent(transform.parent);

        _peekCard = null;
        _peekIndex = -1;
    }

    public bool IsPeeking(CardController card)
    {
        return _peekCard == card.transform;
    }

    void UpdateCardPositions()
    {
        for (int i = cards.Count - 1; i >= 0; i--)
        {
            if (cards[i] == null) cards.RemoveAt(i);
        }

        int count = cards.Count;
        if (count == 0) return;

        // Render/overlap order must follow the fan order: cards[0] draws on top, each
        // following card tucks underneath. Deriving the sibling order from the list every
        // frame keeps layering correct through transient states — e.g. a card added mid-flip
        // (a child before it enters `cards`) or a card added while another is being peeked —
        // instead of relying on SetParent/insert ordering coincidences that those states break.
        // Any child not yet in `cards` (a card still playing its draw-flip) is left above the
        // fan, matching the previous top-most behaviour during the flip.
        for (int i = 0; i < count; i++)
        {
            cards[i].SetAsFirstSibling();
        }

        for (int i = 0; i < count; i++)
        {
            GetSlot(i, count, out Vector3 targetPos, out Quaternion targetRot);

            Transform card = cards[i];
            card.localPosition = Vector3.Lerp(card.localPosition, targetPos, Time.deltaTime * animationSpeed);
            card.localRotation = Quaternion.Lerp(card.localRotation, targetRot, Time.deltaTime * animationSpeed);
            if (!_creating.Contains(card))
                card.localScale = Vector3.Lerp(card.localScale, Vector3.one, Time.deltaTime * animationSpeed);
        }
    }

    // Where the fan puts card `index` of `count`, in this transform's space.
    private void GetSlot(int index, int count, out Vector3 position, out Quaternion rotation)
    {
        float angleStep = count > 1 ? Mathf.Min(maxAngle / (count - 1), minAngleStep) : 0f;
        float angleDeg = angleStep * index - angleStep * (count - 1) / 2f;
        float angleRad = angleDeg * Mathf.Deg2Rad;

        position = new Vector3(Mathf.Sin(angleRad) * radius, -Mathf.Cos(angleRad) * radius + radius, 0f);
        rotation = Quaternion.Euler(0f, 0f, angleDeg);
    }
}
