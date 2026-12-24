using UnityEngine;

/// <summary>
/// An amount of coins, always even (<see cref="GauntletConfigSO.EvenCoins"/>). In the Inspector an odd number
/// can be typed freely and is rounded up once it is entered: on Enter, or on leaving the field.
/// </summary>
public class EvenCoinsAttribute : PropertyAttribute { }
