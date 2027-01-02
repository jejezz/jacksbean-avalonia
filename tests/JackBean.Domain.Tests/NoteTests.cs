using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using JackBean.Domain.Notes;

namespace JackBean.Domain.Tests;

public sealed class NoteTests
{
    private static readonly DateTimeOffset T = new(2026, 10, 4, 12, 0, 0, TimeSpan.Zero);

    /// <summary>폰 앱의 코드가 만든 결과(`tool/notes/gen_vectors.dart`)와 글자 하나까지 같다.</summary>
    [Fact]
    public void MatchesThePhoneApp()
    {
        var root = JsonNode.Parse(File.ReadAllText(Vectors()))!;
        var fallback = DateTimeOffset.Parse((string)root["fallbackTime"]!);
        var now = DateTimeOffset.Parse((string)root["now"]!);
        var cases = root["cases"]!.AsArray();
        Assert.True(cases.Count >= 20);
        foreach (var c in cases)
        {
            var name = (string)c!["name"]!;
            var n = Note.Parse((string)c["raw"]!, "fallback", fallback);
            void Same(string key, string? actual) => Assert.True((string?)c[key] == actual, $"{name} / {key}\n폰: {c[key]}\n여기: {actual}");
            Same("id", n.Id);
            Same("body", n.Body);
            Same("title", n.Title);
            Same("excerpt", n.Excerpt());
            Same("excerpt10", n.Excerpt(10));
            Same("cover", n.CoverAsset);
            Same("serialized", n.Serialize());
            Same("copy", n.ConflictCopy("copy", "PC 2026-12-31", now).Serialize());
            Assert.Equal((bool)c["conflict"]!, n.IsConflictCopy);
        }
    }

    [Fact]
    public void TrashBookmarkAndAlarmRoundTripAndCanBeCleared()
    {
        var n = new Note { Id = "a", Created = T, Updated = T, Body = "x", Bookmarked = true, DeletedAt = T.AddDays(1), RemindAt = T.AddHours(2) };
        var back = Note.Parse(n.Serialize(), "x", default);
        Assert.Equal((true, true, T.AddDays(1), T.AddHours(2)), (back.IsTrashed, back.Bookmarked, back.DeletedAt, back.RemindAt));
        var cleared = (back with { DeletedAt = null, RemindAt = null, Bookmarked = false }).Serialize();
        Assert.DoesNotContain("deleted:", cleared);
        Assert.DoesNotContain("remind:", cleared);
        Assert.DoesNotContain("bookmarked:", cleared);
    }

    [Fact]
    public void EmptyFrontmatterDoesNotThrow() => Assert.Equal("글", Note.Parse("---\n---\n글", "f", T).Body);

    [Fact]
    public void SearchIgnoresCaseAndBlankQueryMatchesEverything()
    {
        var n = new Note { Id = "a", Created = T, Updated = T, Body = "Hello World 한글" };
        Assert.True(n.Matches(" world ") && n.Matches("한글") && n.Matches("  "));
        Assert.False(n.Matches("nope"));
    }

    private static string Vectors([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "..", "vectors", "notes.json");
}
