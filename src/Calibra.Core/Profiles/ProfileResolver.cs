using Calibra.Core.Model;
using Calibra.Core.Tags;

namespace Calibra.Core.Profiles;

/// <summary>A machine profile of one exercise, e.g. "Triceps Pushdown + Matrix Versa".</summary>
public sealed record ProfileInfo(Guid Id, string TemplateId, string Tag, string Name);

public sealed record Resolution(Guid? ProfileId, AssignmentSource Source, IReadOnlyList<string> UnknownTags);

/// <summary>A stored assignment. <see cref="OverridesTag"/> is set when the user reassigned a session whose note has a tag.</summary>
public readonly record struct StoredAssignment(Guid? ProfileId, AssignmentSource Source, bool OverridesTag = false);

/// <summary>
/// Decides which profile an exercise occurrence belongs to, in order of priority:
/// 1. a tag in the exercise note, 2. a manual (or confirmed detected) assignment, 3. the base profile.
/// Exception: a manual reassignment of a tagged session wins until the new tag is written to Hevy.
/// </summary>
public sealed class ProfileResolver
{
    private readonly Dictionary<string, List<ProfileInfo>> _byTemplate;
    private readonly IReadOnlyDictionary<string, string> _aliases;
    private readonly IReadOnlyDictionary<OccurrenceKey, StoredAssignment> _assignments;

    public ProfileResolver(
        IEnumerable<ProfileInfo> profiles,
        IReadOnlyDictionary<string, string> aliases,
        IReadOnlyDictionary<OccurrenceKey, StoredAssignment> assignments)
    {
        _byTemplate = profiles.GroupBy(p => p.TemplateId).ToDictionary(g => g.Key, g => g.ToList());
        _aliases = aliases;
        _assignments = assignments;
    }

    /// <summary>Every tag that belongs to Calibra for this user (profile tags and aliases).</summary>
    public IReadOnlySet<string> KnownTags =>
        _byTemplate.Values.SelectMany(l => l).Select(p => p.Tag).Concat(_aliases.Keys).ToHashSet();

    public IReadOnlyList<ProfileInfo> ProfilesOf(string templateId) =>
        _byTemplate.TryGetValue(templateId, out var l) ? l : [];

    public Resolution Resolve(OccurrenceKey key, string templateId, IReadOnlyList<string> notes)
    {
        var tags = TagParser.Parse(notes);
        var profiles = ProfilesOf(templateId);
        var hasStored = _assignments.TryGetValue(key, out var stored);

        var unknown = new List<string>();
        ProfileInfo? tagged = null;
        foreach (var raw in tags)
        {
            var match = profiles.FirstOrDefault(p => p.Tag == Canonical(raw));
            if (match is null) unknown.Add(raw);
            else tagged ??= match;
        }

        if (hasStored && stored.OverridesTag)
            return new Resolution(stored.ProfileId, stored.Source, unknown);
        if (tagged is not null)
            return new Resolution(tagged.Id, AssignmentSource.Tag, unknown);
        if (hasStored)
            return new Resolution(stored.ProfileId, stored.Source, unknown);
        return new Resolution(null, AssignmentSource.Base, unknown);
    }

    /// <summary>The profile tag this occurrence's note currently carries (resolved through aliases), if any.</summary>
    public string? NoteTag(string templateId, IReadOnlyList<string> notes)
    {
        var profiles = ProfilesOf(templateId);
        return TagParser.Parse(notes).Select(Canonical).FirstOrDefault(t => profiles.Any(p => p.Tag == t));
    }

    private string Canonical(string raw) => _aliases.TryGetValue(raw, out var target) ? target : raw;
}
