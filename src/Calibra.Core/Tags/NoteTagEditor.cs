using System.Text.RegularExpressions;

namespace Calibra.Core.Tags;

/// <summary>
/// Changes the machine tag (#brand:{name}) inside an exercise's notes while leaving the rest of the text untouched.
/// Hevy stores an exercise's notes as a list ("pinned_notes"); this works on the list of note contents.
/// </summary>
public static class NoteTagEditor
{
    public sealed record Result(IReadOnlyList<string> Notes, bool Changed);

    /// <summary>
    /// Ensures <paramref name="tag"/> is the machine tag on the exercise.
    /// If a note already has the tag, nothing changes. If a note has another Calibra tag
    /// (one of <paramref name="calibraTags"/>), only that tag is replaced. Otherwise the tag is
    /// appended to the last note, or added as a new note when there are none.
    /// A null or empty <paramref name="tag"/> removes Calibra tags (used for "back to base").
    /// </summary>
    public static Result Apply(IReadOnlyList<string> notes, string? tag, IReadOnlySet<string> calibraTags)
    {
        var normalizedTag = string.IsNullOrWhiteSpace(tag) ? "" : TagParser.Normalize(tag);
        var current = notes.ToList();

        if (normalizedTag.Length > 0 && current.Any(n => TagParser.Parse(n).Contains(normalizedTag)))
        {
            // Already tagged with this machine. Remove any other Calibra tags so there is one answer.
            var cleaned = current.Select(n => RemoveTags(n, calibraTags.Where(t => t != normalizedTag))).ToList();
            return Finish(notes, cleaned);
        }

        var replaced = false;
        var updated = new List<string>(current.Count);
        foreach (var note in current)
        {
            var noteTags = TagParser.Parse(note).Where(calibraTags.Contains).ToList();
            if (noteTags.Count == 0)
            {
                updated.Add(note);
                continue;
            }

            var text = note;
            foreach (var old in noteTags)
            {
                if (!replaced && normalizedTag.Length > 0)
                {
                    text = ReplaceTag(text, old, normalizedTag);
                    replaced = true;
                }
                else
                {
                    text = RemoveTag(text, old);
                }
            }
            updated.Add(text);
        }

        if (!replaced && normalizedTag.Length > 0)
        {
            if (updated.Count == 0)
            {
                updated.Add(TagParser.Format(normalizedTag));
            }
            else
            {
                var last = updated[^1];
                updated[^1] = last.Length == 0 ? TagParser.Format(normalizedTag) : last.TrimEnd() + " " + TagParser.Format(normalizedTag);
            }
        }

        return Finish(notes, updated);
    }

    private static Result Finish(IReadOnlyList<string> original, List<string> updated)
    {
        // Hevy rejects empty notes (minLength 1), so drop notes that became empty.
        var final = updated.Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
        var changed = final.Count != original.Count || final.Where((n, i) => n != original[i]).Any();
        return new Result(final, changed);
    }

    private static string RemoveTags(string note, IEnumerable<string> tags)
    {
        foreach (var t in tags) note = RemoveTag(note, t);
        return note;
    }

    private static Regex TagPattern(string tag) =>
        new($@"(?<![\p{{L}}\p{{N}}_#])#{Regex.Escape(TagParser.Prefix + tag)}(?![\p{{L}}\p{{N}}-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static string ReplaceTag(string note, string oldTag, string newTag) =>
        TagPattern(oldTag).Replace(note, TagParser.Format(newTag), 1);

    private static string RemoveTag(string note, string tag)
    {
        var result = TagPattern(tag).Replace(note, "");
        return Regex.Replace(result, @"[ \t]{2,}", " ").Trim();
    }
}
