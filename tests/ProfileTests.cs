using Xunit;

namespace Trysac.UnityRenderProfiles.Tests;

/// <summary>Tests of profile loading, inheritance and diff.</summary>
public sealed class ProfileTests
{
    private static readonly string[] UnknownParent = { "{\"name\":\"x\",\"parent\":\"y\"}" };
    private static readonly string[] Duplicates = { TestData.BaseProfile, TestData.BaseProfile };
    private static readonly string[] OnlyNewTexts = { "{\"name\":\"p\"}", "{\"name\":\"q\",\"urp\":{\"x\":\"s\"}}" };

    private static ProfileSet Set()
    {
        return ProfileSet.FromTexts(new[] { TestData.BaseProfile, TestData.HighProfile, TestData.LowProfile });
    }

    [Fact]
    public void ProfileInheritance()
    {
        var set = Set();
        var high = set.Get("high");
        Assert.Equal("base", high.Parent);
        Assert.Equal("High", high.QualityLevel);
        Assert.Equal("Assets/Settings/URP.asset", high.UrpAsset);
        Assert.Equal("150", high.Values["quality.shadowDistance"].Display());
        Assert.Equal("true", high.Values["urp.hdr"].Display());
        Assert.Equal("1", high.Values["urp.render_scale"].Display());
        var low = set.Get("low");
        Assert.Equal("Low", low.QualityLevel);
        Assert.Equal("20", low.Values["quality.shadowDistance"].Display());
        Assert.Equal(3, set.Profiles.Count);
        Assert.True(set.Contains("base"));
        Assert.False(set.Contains("nope"));
        Assert.Equal("unknown-profile", Assert.Throws<RenderProfileException>(() => set.Get("nope")).Code);
    }

    [Fact]
    public void ValuesAreOrderedByName()
    {
        var names = Set().Get("high").Values.Keys.ToList();
        var sorted = names.OrderBy(x => x, StringComparer.Ordinal).ToList();
        Assert.Equal(sorted, names);
    }

    [Fact]
    public void InheritanceCycleIsRefused()
    {
        var a = "{\"name\":\"A\",\"parent\":\"B\"}";
        var b = "{\"name\":\"B\",\"parent\":\"A\"}";
        Assert.Equal("inheritance-cycle", Assert.Throws<RenderProfileException>(() => ProfileSet.FromTexts(new[] { a, b })).Code);
        var self = "{\"name\":\"S\",\"parent\":\"S\"}";
        Assert.Equal("inheritance-cycle", Assert.Throws<RenderProfileException>(() => ProfileSet.FromTexts(new[] { self })).Code);
    }

    [Fact]
    public void RejectsBadSets()
    {
        Assert.Equal("unknown-parent", Assert.Throws<RenderProfileException>(() => ProfileSet.FromTexts(UnknownParent)).Code);
        Assert.Equal("duplicate-profile", Assert.Throws<RenderProfileException>(() => ProfileSet.FromTexts(Duplicates)).Code);
        Assert.Equal("no-profiles", Assert.Throws<RenderProfileException>(() => ProfileSet.FromTexts(Array.Empty<string>())).Code);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"name\":\"a\\n\"}")]
    [InlineData("{\"name\":\"a\",\"extra\":1}")]
    [InlineData("{\"name\":\"a\",\"quality\":[]}")]
    [InlineData("{\"name\":\"a\",\"quality\":{\"bad key\":1}}")]
    [InlineData("{\"name\":\"a\",\"quality\":{\"k\":null}}")]
    [InlineData("{\"name\":\"a\",\"quality\":{\"k\":[1]}}")]
    [InlineData("{\"name\":\"a\",\"qualityLevel\":\"\"}")]
    [InlineData("{\"name\":\"a\",\"qualityLevel\":5}")]
    [InlineData("{\"name\":\"a\",\"parent\":\"x\\ny\"}")]
    public void RejectsInvalidProfiles(string text)
    {
        var error = Assert.Throws<RenderProfileException>(() => ProfileSet.FromTexts(new[] { text }));
        Assert.StartsWith("invalid-", error.Code, StringComparison.Ordinal);
    }

    [Fact]
    public void DiffListsOldAndNewValues()
    {
        var set = Set();
        var changes = ProfileSet.Diff(set.Get("high"), set.Get("low"));
        Assert.Equal(4, changes.Count);
        var distance = changes.Single(c => c.Field == "quality.shadowDistance");
        Assert.Equal("150", distance.Old!.Display());
        Assert.Equal("20", distance.New!.Display());
        Assert.Empty(ProfileSet.Diff(set.Get("low"), set.Get("base")));
        var onlyNew = ProfileSet.FromTexts(OnlyNewTexts);
        var change = Assert.Single(ProfileSet.Diff(onlyNew.Get("p"), onlyNew.Get("q")));
        Assert.Null(change.Old);
        Assert.Equal("s", change.New!.Display());
    }

    [Fact]
    public void LoadsFromDirectoryAndReportsErrors()
    {
        using var dir = TempDir.CreateProject();
        Assert.Equal(3, ProfileSet.Load(dir.Profiles).Profiles.Count);
        Assert.Equal("profiles-missing", Assert.Throws<RenderProfileException>(() => ProfileSet.Load(Path.Combine(dir.Root, "none"))).Code);
        Directory.CreateDirectory(Path.Combine(dir.Root, "empty"));
        Assert.Equal("no-profiles", Assert.Throws<RenderProfileException>(() => ProfileSet.Load(Path.Combine(dir.Root, "empty"))).Code);
        File.WriteAllBytes(Path.Combine(dir.Root, "empty", "bad.json"), new byte[] { 0xFF, 0xFE, 0xFD });
        Assert.Equal("invalid-encoding", Assert.Throws<RenderProfileException>(() => ProfileSet.Load(Path.Combine(dir.Root, "empty"))).Code);
    }
}
