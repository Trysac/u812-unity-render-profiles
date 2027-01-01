using System.Globalization;
using Xunit;

namespace Trysac.UnityRenderProfiles.Tests;

/// <summary>Tests named after acceptance criteria: "profile-inheritance", "diff high low", "apply --apply", "options-menu-reread", "dotnet test".</summary>
public sealed class AcceptanceNamesTests
{
    [Fact]
    public void ProfileInheritanceChildOverridesParent()
    {
        var set = ProfileSet.FromTexts(new[] { TestData.BaseProfile, TestData.HighProfile });
        Assert.Equal("150", set.Get("high").Values["quality.shadowDistance"].Display());
        Assert.Equal("20", set.Get("base").Values["quality.shadowDistance"].Display());
    }

    [Fact]
    public void DiffHighLowListsOldAndNew()
    {
        using var dir = TempDir.CreateProject();
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var code = Cli.Run(new[] { "diff", "high", "low", "--profiles", dir.Profiles }, output, error);
        Assert.Equal(0, code);
        Assert.Contains("old=150 new=20", output.ToString());
    }

    [Fact]
    public void ApplyDashApplyWritesFiles()
    {
        using var dir = TempDir.CreateProject();
        var before = dir.Sha("ProjectSettings/QualitySettings.asset");
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var code = Cli.Run(new[] { "apply", "high", "--profiles", dir.Profiles, "--root", dir.Root, "--apply" }, output, error);
        Assert.Equal(0, code);
        Assert.Contains("sha256=" + before, output.ToString());
        Assert.NotEqual(before, dir.Sha("ProjectSettings/QualitySettings.asset"));
    }

    [Fact]
    public void OptionsMenuRereadWritesNewRecord()
    {
        using var dir = TempDir.CreateProject();
        var set = ProfileSet.Load(dir.Profiles);
        var now = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var source = new Source { Current = new RenderSnapshot("Low", "p", set.Get("low").Values.Values) };
        var log = new List<string>();
        var recorder = new RuntimeRecorder(set, source, () => now, dir.Root, log.Add);
        recorder.Record();
        source.Current = new RenderSnapshot("High", "p", set.Get("high").Values.Values);
        Assert.Equal("high", recorder.Record().Name);
        Assert.Equal(2, log.Count);
    }

    [Fact]
    public void DotnetTestRunsCoreWithoutUnity()
    {
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", Checksum.Sha256Hex("abc"));
    }

    private sealed class Source : IRenderStateSource
    {
        public RenderSnapshot? Current { get; set; }

        public RenderSnapshot? Read()
        {
            return Current;
        }
    }
}
