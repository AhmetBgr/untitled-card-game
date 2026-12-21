using DG.Tweening;
using TMPro;
using UnityEngine;

/// <summary>
/// The run's banked coins (<see cref="GauntletRun.Coins"/>), shown only on the end-of-match panel: it hangs
/// under the tab bar, so it is up on every tab and drops in with the bar. The match HUD carries no coin
/// counter. What a battle pays is paid out on the rewards panel once it is won. Hidden outside a Forged in
/// Battle run.
/// </summary>
public class CoinCounterView : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI text;
    [SerializeField] private string format = "{0}";

    [Tooltip("What is hidden outside a run. Defaults to this object's children, so this component keeps " +
             "listening while hidden.")]
    [SerializeField] private GameObject root;

    [SerializeField] private float punchScale = 0.2f;
    [SerializeField] private float punchDuration = 0.25f;

    private int _shown = -1;

    private void OnEnable()
    {
        GauntletRun.CoinsChanged += OnCoinsChanged;
        Show(GauntletRun.Coins, punch: false);
    }

    private void OnDisable() => GauntletRun.CoinsChanged -= OnCoinsChanged;

    private void OnCoinsChanged(int coins) => Show(coins, punch: true);

    private void Show(int coins, bool punch)
    {
        bool inRun = GauntletRun.IsActive;
        if (root != null && root != gameObject) root.SetActive(inRun);
        else
            foreach (Transform child in transform) child.gameObject.SetActive(inRun);

        if (text == null) return;
        text.text = string.Format(format, coins);

        if (punch && _shown >= 0 && coins != _shown && Application.isPlaying)
        {
            text.transform.DOKill(complete: true);
            text.transform.DOPunchScale(Vector3.one * punchScale, punchDuration, 6, 0.6f);
        }
        _shown = coins;
    }

    private void OnDestroy()
    {
        if (text != null) text.transform.DOKill();
    }
}
