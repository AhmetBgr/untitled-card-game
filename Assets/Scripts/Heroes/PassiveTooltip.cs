using UnityEngine;

/// <summary>
/// The hover text of a hero passive: its name in colour, then its description highlighted like card text.
/// The board's indicator and the UI's chip both use it, so the two read the same.
/// </summary>
public static class PassiveTooltip
{
    /// <summary>Same gold as the weather tooltip's name.</summary>
    private static readonly Color TitleColor = new Color(1f, 0.83f, 0.42f, 1f);

    public static string Format(string title, string description, CardTextHighlightConfig highlight)
    {
        string body = CardTextFormatter.Format(description, highlight);
        if (string.IsNullOrEmpty(title)) return body;

        string heading = $"<b><color=#{ColorUtility.ToHtmlStringRGB(TitleColor)}>{title}</color></b>";
        return string.IsNullOrEmpty(body) ? heading : $"{heading}\n{body}";
    }
}
