using UnityEngine;

/// <summary>
/// The buy button every shop item shares (Assets/Prefabs/UI/ShopBuyButton): the coin and the price, or,
/// once the item is sold, only the sold label. How each looks is authored on the prefab;
/// <see cref="ShopItemView"/> fills in the price and says which of the two shows.
/// </summary>
public class ShopBuyButton : MonoBehaviour
{
    [Tooltip("Shown while the item is for sale: the coin and the price.")]
    [SerializeField] private GameObject[] forSale;
    [Tooltip("Shown in their place once it is sold.")]
    [SerializeField] private GameObject soldLabel;

    public void SetSold(bool sold)
    {
        foreach (var go in forSale)
            if (go != null) go.SetActive(!sold);
        if (soldLabel != null) soldLabel.SetActive(sold);
    }
}
