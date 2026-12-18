using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace BeatLocator.WebUtils;

/// <summary>
/// Map tags do not describe every chart in a spread. Prefer chart labels;
/// otherwise inherit a map tag only on the highest gameplay difficulty in
/// the same characteristic. This is metadata evidence, not pattern analysis.
/// </summary>
internal static class BeatSaverDifficultyStyle
{
    private static readonly Regex StyleWords = new Regex(
        @"\b(tech(?:nical)?|acc(?:uracy|saber)?|balanced?|speed|dance(?:[- ]style)?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex NegatedStyleWords = new Regex(
        @"\b(?:no|not|non|anti)[ -]+(?:tech(?:nical)?|acc(?:uracy|saber)?|balanced?|speed|dance(?:[- ]style)?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static string? Match(JObject difficulty, IReadOnlyList<JObject> versionDifficulties,
        string requestedStyle)
    {
        var label = (string?)difficulty["label"] ?? string.Empty;
        var ownStyles = ReadStyles(label);
        if (ownStyles.Count > 0)
            return ownStyles.Contains(requestedStyle) ? "difficulty-label:" + label : null;
        // A negative label is not evidence for inheriting the positive map tag.
        if (NegatedStyleWords.IsMatch(label)) return null;

        var characteristic = (string?)difficulty["characteristic"];
        var siblings = versionDifficulties
            .Where(diff => (string?)diff["characteristic"] == characteristic &&
                           DifficultyOrder((string?)diff["difficulty"]) >= 0 &&
                           (float?)diff["nps"] > 0f)
            .ToList();
        // Resolve the style before NPS/NJS filtering: an out-of-range tech
        // chart must not cause its accuracy siblings to become tech instead.
        if (siblings.Any(diff => ReadStyles((string?)diff["label"] ?? string.Empty)
                .Contains(requestedStyle))) return null;

        var rank = DifficultyOrder((string?)difficulty["difficulty"]);
        if (rank < 0 || siblings.Any(diff => DifficultyOrder((string?)diff["difficulty"]) > rank))
            return null;
        return "map-tag:highest-difficulty";
    }

    private static HashSet<string> ReadStyles(string label)
    {
        var styles = new HashSet<string>(StringComparer.Ordinal);
        var positiveLabel = NegatedStyleWords.Replace(label, string.Empty);
        foreach (System.Text.RegularExpressions.Match word in StyleWords.Matches(positiveLabel))
        {
            var value = word.Value.ToLowerInvariant();
            styles.Add(value.StartsWith("tech", StringComparison.Ordinal) ? "tech" :
                value.StartsWith("acc", StringComparison.Ordinal) ? "accuracy" :
                value.StartsWith("balance", StringComparison.Ordinal) ? "balanced" :
                value.StartsWith("dance", StringComparison.Ordinal) ? "dance-style" : "speed");
        }
        return styles;
    }

    private static int DifficultyOrder(string? value) => value switch
    {
        "Easy" => 0, "Normal" => 1, "Hard" => 2, "Expert" => 3, "ExpertPlus" => 4, _ => -1
    };
}
