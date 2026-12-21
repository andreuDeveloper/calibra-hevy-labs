using Calibra.Core.Tags;

namespace Calibra.Core.Tests;

public class TagParserTests
{
    [Theory]
    [InlineData("#brand:matrix", "matrix")]
    [InlineData("Heavy today #Brand:Matrix-Versa ok", "matrix-versa")]
    [InlineData("#brand:hammer-select-ventana", "hammer-select-ventana")]
    [InlineData("#brand:Máquina", "maquina")]
    public void Parses_single_tag(string note, string expected)
    {
        Assert.Equal([expected], TagParser.Parse(note));
    }

    [Fact]
    public void Parses_several_tags_in_order_without_duplicates()
    {
        var tags = TagParser.Parse(["#brand:hammer #brand:matrix", "#brand:matrix ok"]);
        Assert.Equal(["hammer", "matrix"], tags);
    }

    [Theory]
    [InlineData("#matrix")]
    [InlineData("#pr #dropset")]
    [InlineData("email me at a#brand:b")]
    [InlineData("#brand: matrix")]
    [InlineData("## heading")]
    [InlineData("no tags here")]
    [InlineData("")]
    public void Ignores_anything_that_is_not_a_brand_tag(string note)
    {
        Assert.Empty(TagParser.Parse(note));
    }

    [Fact]
    public void Trailing_hyphen_is_not_part_of_tag()
    {
        Assert.Equal(["matrix"], TagParser.Parse("#brand:matrix- heavy"));
    }

    [Theory]
    [InlineData("VivaGym", "vivagym")]
    [InlineData("#brand:Matrix Versa", "matrix-versa")]
    [InlineData("#matrix", "matrix")]
    public void Normalizes_typed_values(string raw, string expected)
    {
        Assert.Equal(expected, TagParser.Normalize(raw));
    }

    [Fact]
    public void Formats_with_prefix()
    {
        Assert.Equal("#brand:matrix", TagParser.Format("matrix"));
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
        Assert.Equal(["#brand:matrix"], r.Notes);
    }

    [Fact]
    public void Appends_to_last_note_keeping_text()
    {
        var r = NoteTagEditor.Apply(["Elbows tucked", "Felt good"], "matrix", Known);
        Assert.Equal(["Elbows tucked", "Felt good #brand:matrix"], r.Notes);
    }

    [Fact]
    public void Is_idempotent()
    {
        var r = NoteTagEditor.Apply(["Felt good #brand:matrix"], "matrix", Known);
        Assert.False(r.Changed);
        Assert.Equal(["Felt good #brand:matrix"], r.Notes);
    }

    [Fact]
    public void Replaces_only_the_calibra_tag()
    {
        var r = NoteTagEditor.Apply(["#pr on #brand:hammer today"], "matrix", Known);
        Assert.Equal(["#pr on #brand:matrix today"], r.Notes);
    }

    [Fact]
    public void Leaves_plain_hashtags_alone_even_if_they_match_a_machine()
    {
        var r = NoteTagEditor.Apply(["#matrix felt heavy"], "matrix", Known);
        Assert.Equal(["#matrix felt heavy #brand:matrix"], r.Notes);
    }

    [Fact]
    public void Removes_other_calibra_tags_when_target_already_present()
    {
        var r = NoteTagEditor.Apply(["#brand:hammer", "ok #brand:matrix"], "matrix", Known);
        Assert.Equal(["ok #brand:matrix"], r.Notes);
    }

    [Fact]
    public void Null_tag_removes_calibra_tags_and_keeps_others()
    {
        var r = NoteTagEditor.Apply(["Rope #brand:matrix #pr"], null, Known);
        Assert.Equal(["Rope #pr"], r.Notes);
    }

    [Fact]
    public void Does_not_touch_longer_tags_with_same_prefix()
    {
        var r = NoteTagEditor.Apply(["#brand:matrix-versa"], "hammer", new HashSet<string> { "matrix", "hammer" });
        Assert.Equal(["#brand:matrix-versa #brand:hammer"], r.Notes);
    }
}
