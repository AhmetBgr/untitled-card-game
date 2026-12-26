using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Hides a graphic while the pointer is over this element: the breathing highlight of a reward row
/// (<see cref="BattleRewardsPanel"/>), which calls for the hover and has nothing left to say during it.
///
/// Switches the graphic itself rather than its object, whose active state belongs to the row.
/// </summary>
public class HideOnHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private Graphic target;

    public void OnPointerEnter(PointerEventData eventData) => SetShown(false);

    public void OnPointerExit(PointerEventData eventData) => SetShown(true);

    // A disabled object never receives OnPointerExit.
    private void OnDisable() => SetShown(true);

    private void SetShown(bool shown)
    {
        if (target != null) target.enabled = shown;
    }
}
