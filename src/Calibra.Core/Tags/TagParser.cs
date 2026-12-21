using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Calibra.Core.Tags;

/// <summary>
/// Reads Calibra machine tags, <c>#brand:{name}</c>, from exercise notes. The <c>brand:</c> prefix keeps them apart
/// from any other hashtag a lifter already writes (<c>#pr</c>, <c>#dropset</c>…), which are ignored.
/// Values are stored without the prefix: <c>#brand:Matrix-Versa</c> → <c>matrix-versa</c>.
/// </summary>
public static partial class TagParser
{
    public const string Prefix = "brand:";

    // '#brand:' not preceded by a letter/digit (so "abc#brand:x" is not a tag), then words joined by single hyphens.
    [GeneratedRegex(@"(?<![\p{L}\p{N}_#])#brand:([\p{L}\p{N}]+(?:-[\p{L}\p{N}]+)*)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex TagRegex();

    /// <summary>How a tag value is written in a note: "matrix" → "#brand:matrix".</summary>
    public static string Format(string tag) => "#" + Prefix + tag;

    /// <summary>All tags in the given notes, normalised, in order of appearance, without duplicates.</summary>
    public static IReadOnlyList<string> Parse(IEnumerable<string?> notes)
    {
        var result = new List<string>();
        foreach (var note in notes)
        {
            if (string.IsNullOrEmpty(note)) continue;
            foreach (Match m in TagRegex().Matches(note))
            {
                var tag = Normalize(m.Groups[1].Value);
                if (tag.Length > 0 && !result.Contains(tag)) result.Add(tag);
            }
        }
        return result;
    }

    public static IReadOnlyList<string> Parse(string? note) => Parse([note]);

    /// <summary>
    /// Lower-case, accents removed, only letters/digits/hyphens. "Mátrix Versa" → "matrix-versa".
    /// A leading "#" or "#brand:" is dropped, so typing the full tag also works.
    /// </summary>
    public static string Normalize(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var trimmed = raw.Trim().TrimStart('#');
        if (trimmed.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) trimmed = trimmed[Prefix.Length..];
        var decomposed = trimmed.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        var lastWasHyphen = false;
        foreach (var c in decomposed)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(c);
            if (cat == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c))
            {
                sb.Append(char.ToLowerInvariant(c));
                lastWasHyphen = false;
            }
            else if ((c == '-' || char.IsWhiteSpace(c) || c == '_' || c == '.') && sb.Length > 0 && !lastWasHyphen)
            {
                sb.Append('-');
                lastWasHyphen = true;
            }
        }
        return sb.ToString().TrimEnd('-');
    }

    /// <summary>Suggests a tag from brand and model names: ("Hammer Strength", "Select") → "hammer-strength-select".</summary>
    public static string Suggest(string? brand, string? model)
    {
        var parts = new[] { brand, model }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => Normalize(p!));
        return string.Join('-', parts.Where(p => p.Length > 0));
    }

    /// <summary>Levenshtein distance, used to suggest "Is #matrx Matrix?".</summary>
    public static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) d[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
        for (var j = 1; j <= b.Length; j++)
        {
            var cost = a[i - 1] == b[j - 1] ? 0 : 1;
            d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
        }
        return d[a.Length, b.Length];
    }

    /// <summary>The closest known tag within a small edit distance, or null.</summary>
    public static string? ClosestMatch(string tag, IEnumerable<string> known)
    {
        string? best = null;
        var bestDistance = int.MaxValue;
        foreach (var k in known)
        {
            var dist = Distance(tag, k);
            if (dist < bestDistance)
            {
                bestDistance = dist;
                best = k;
            }
        }
        var allowed = tag.Length <= 4 ? 1 : 2;
        return bestDistance <= allowed ? best : null;
    }
}
