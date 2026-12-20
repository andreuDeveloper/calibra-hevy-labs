using Calibra.Core.Tags;

namespace Calibra.Core.Tests;

public class TagParserTests
{
    [Theory]
    [InlineData("#matrix", "matrix")]
    [InlineData("Heavy today #Matrix-Versa ok", "matrix-versa")]
    [InlineData("#hammer-select-ventana", "hammer-select-ventana")]
    [InlineData("#Máquina", "maquina")]
    public void Parses_single_tag(string note, string expected)
    {
        Assert.Equal([expected], TagParser.Parse(note));
    }

    [Fact]
    public void Parses_several_tags_in_order_without_duplicates()
    {
        var tags = TagParser.Parse(["#pr #matrix", "#matrix #dropset"]);
        Assert.Equal(["pr", "matrix", "dropset"], tags);
    }

    [Theory]
    [InlineData("email me at a#b")]
    [InlineData("## heading")]
    [InlineData("no tags here")]
    [InlineData("")]
    public void Ignores_non_tags(string note)
    {
        Assert.Empty(TagParser.Parse(note));
    }

    [Fact]
    public void Trailing_hyphen_is_not_part_of_tag()
    {
        Assert.Equal(["matrix"], TagParser.Parse("#matrix- heavy"));
    }

    [Theory]
    [InlineData("Hammer Strength", "Select", "hammer-strength-select")]
    [InlineData("Matrix", null, "matrix")]
    [InlineData("  Life Fitness ", "Insignia", "life-fitness-insignia")]
    public void Suggests_tags(string brand, string? model, string expected)
    {
        Assert.Equal(expected, TagParser.Suggest(brand, model));
    }

    [Fact]
    public void Finds_close_typos()
    {
        Assert.Equal("matrix", TagParser.ClosestMatch("matrx", ["matrix", "hammer"]));
        Assert.Null(TagParser.ClosestMatch("technogym", ["matrix", "hammer"]));
    }
}

public class NoteTagEditorTests
{
    private static readonly IReadOnlySet<string> Known = new HashSet<string> { "matrix", "hammer", "mtx" };

    [Fact]
    public void Adds_note_when_there_are_none()
    {
        var r = NoteTagEditor.Apply([], "matrix", Known);
        Assert.True(r.Changed);
        Assert.Equal(["#matrix"], r.Notes);
    }

    [Fact]
    public void Appends_to_last_note_keeping_text()
    {
        var r = NoteTagEditor.Apply(["Elbows tucked", "Felt good"], "matrix", Known);
        Assert.Equal(["Elbows tucked", "Felt good #matrix"], r.Notes);
    }

    [Fact]
    public void Is_idempotent()
    {
        var r = NoteTagEditor.Apply(["Felt good #matrix"], "matrix", Known);
        Assert.False(r.Changed);
        Assert.Equal(["Felt good #matrix"], r.Notes);
    }

    [Fact]
    public void Replaces_only_the_calibra_tag()
    {
        var r = NoteTagEditor.Apply(["#pr on #hammer today"], "matrix", Known);
        Assert.Equal(["#pr on #matrix today"], r.Notes);
    }

    [Fact]
    public void Removes_other_calibra_tags_when_target_already_present()
    {
        var r = NoteTagEditor.Apply(["#hammer", "ok #matrix"], "matrix", Known);
        Assert.Equal(["ok #matrix"], r.Notes);
    }

    [Fact]
    public void Null_tag_removes_calibra_tags_and_keeps_others()
    {
        var r = NoteTagEditor.Apply(["Rope #matrix #pr"], null, Known);
        Assert.Equal(["Rope #pr"], r.Notes);
    }

    [Fact]
    public void Does_not_touch_longer_tags_with_same_prefix()
    {
        var r = NoteTagEditor.Apply(["#matrix-versa"], "hammer", new HashSet<string> { "matrix", "hammer" });
        Assert.Equal(["#matrix-versa #hammer"], r.Notes);
    }
}
