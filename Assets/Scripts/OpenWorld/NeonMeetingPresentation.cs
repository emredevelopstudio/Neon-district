using System;
using System.Text.RegularExpressions;
using UnityEngine;

internal static class NeonMeetingPresentation
{
    internal const string Name = "Midnight Yard";
    private static readonly Regex OldName = new(@"\b(?:(?<prep>am|ans|an das|zum|vom) Gleis(?: +7)?|Gleis[ -]+7)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static string TitleFor(NeonDestinations.Site site) =>
        site.Id == NeonDestinations.Meeting.Id ? Name : site.Name;

    // Existing saves can contain the original dialogue text in their inbox.
    internal static string DisplayText(string text)
    {
        if (text == null || text.IndexOf("Gleis", StringComparison.OrdinalIgnoreCase) < 0) return text;
        return OldName.Replace(text, match =>
        {
            string prefix = match.Groups["prep"].Value.ToLowerInvariant() switch
            {
                "am" => "am ",
                "vom" => "vom ",
                "ans" or "an das" or "zum" => "zum ",
                _ => ""
            };
            string label = prefix + Name;
            if (match.Value == match.Value.ToUpperInvariant()) return label.ToUpperInvariant();
            if (char.IsUpper(match.Value[0])) return char.ToUpperInvariant(label[0]) + label.Substring(1);
            return label;
        });
    }

    internal static void UpdateFixedSign(TextMesh sign)
    {
        string label = DisplayText(sign.text);
        if (label == sign.text) return;
        var renderer = sign.GetComponent<MeshRenderer>();
        float originalWidth = renderer.localBounds.size.x;
        sign.text = label;
        float width = renderer.localBounds.size.x;
        if (originalWidth > .01f && width > originalWidth)
            sign.characterSize *= originalWidth / width;
    }
}
