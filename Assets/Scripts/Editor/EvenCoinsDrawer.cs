using UnityEditor;
using UnityEngine;

/// <summary>
/// Draws an <see cref="EvenCoinsAttribute"/> amount as a delayed field: the asset gets the number only when it is
/// entered. Rounded on every keystroke instead, the 3 of 32 would turn into a 4 before the 2 could be typed.
/// </summary>
[CustomPropertyDrawer(typeof(EvenCoinsAttribute))]
public class EvenCoinsDrawer : PropertyDrawer
{
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        label = EditorGUI.BeginProperty(position, label, property);
        EditorGUI.BeginChangeCheck();
        int entered = EditorGUI.DelayedIntField(position, label, property.intValue);
        if (EditorGUI.EndChangeCheck()) property.intValue = GauntletConfigSO.EvenCoins(entered);
        EditorGUI.EndProperty();
    }
}
