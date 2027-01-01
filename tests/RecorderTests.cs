using Xunit;

namespace Trysac.UnityRenderProfiles.Tests;

/// <summary>Tests of the runtime recorder.</summary>
public sealed class RecorderTests
{
    private static readonly DateTimeOffset Now = new(2025, 3, 4, 5, 6, 7, TimeSpan.Zero);

    private static RenderSnapshot Live(ProfileSet set, string name, string level)
    {
        return new RenderSnapshot(level, "StandaloneLinux64", set.Get(name).Values.Values);
    }

    [Fact]
    public void WritesRecordAndOneLogLineAtStart()
    {
        using var dir = TempDir.CreateProject();
        var set = ProfileSet.Load(dir.Profiles);
        var source = new FakeSource { Current = Live(set, "high", "High") };
        var log = new List<string>();
        var recorder = new RuntimeRecorder(set, source, () => Now, dir.Root, log.Add);
        var record = recorder.Record();
        Assert.Equal("high", record.Name);
        var line = Assert.Single(log);
        Assert.Contains("name=high", line);
        Assert.Contains("hdr=true", line);
        Assert.Contains("shadows=2", line);
        Assert.Contains("post_processing=true", line);
        var written = File.ReadAllText(Path.Combine(dir.Root, "RenderProfiles", "active_profile.json"));
        var parsed = C2Record.Parse(written);
        Assert.Equal("2025-03-04T05:06:07Z", parsed.AppliedAt);
        Assert.Equal("unity", parsed.Engine);
    }

    [Fact]
    public void OptionsMenuReread()
    {
        using var dir = TempDir.CreateProject();
        var set = ProfileSet.Load(dir.Profiles);
        var source = new FakeSource { Current = Live(set, "low", "Low") };
        var log = new List<string>();
        var recorder = new RuntimeRecorder(set, source, () => Now, dir.Root, log.Add);
        Assert.Equal("base", recorder.Record().Name);
        source.Current = Live(set, "high", "High");
        Assert.Equal("high", recorder.Record().Name);
        Assert.Equal(2, log.Count);
        Assert.Contains("name=high", log[1]);
        var written = C2Record.Parse(File.ReadAllText(Path.Combine(dir.Root, "RenderProfiles", "active_profile.json")));
        Assert.Equal("high", written.Name);
    }

    [Fact]
    public void ForcedLevelWithOtherValuesIsUnmatchedAndMissingMeasuresAreNull()
    {
        using var dir = TempDir.CreateProject();
        var set = ProfileSet.Load(dir.Profiles);
        var values = set.Get("high").Values.Values.Where(v => v.Name != "urp.hdr").ToList();
        var source = new FakeSource { Current = new RenderSnapshot("High", "StandaloneLinux64", values) };
        var log = new List<string>();
        var record = new RuntimeRecorder(set, source, () => Now, dir.Root, log.Add).Record();
        Assert.Equal("unmatched", record.Name);
        Assert.Contains("hdr=null", log[0]);
        source.Current = new RenderSnapshot("Other", "p", values);
        Assert.Equal("unmatched", new RuntimeRecorder(set, source, () => Now, dir.Root, log.Add).Record().Name);
    }

    [Fact]
    public void NothingMeasuredIsAnError()
    {
        using var dir = TempDir.CreateProject();
        var set = ProfileSet.Load(dir.Profiles);
        var recorder = new RuntimeRecorder(set, new FakeSource(), () => Now, dir.Root, _ => { });
        Assert.Equal("not-measured", Assert.Throws<RenderProfileException>(() => recorder.Record()).Code);
        Assert.False(File.Exists(Path.Combine(dir.Root, "RenderProfiles", "active_profile.json")));
    }

    private sealed class FakeSource : IRenderStateSource
    {
        public RenderSnapshot? Current { get; set; }

        public RenderSnapshot? Read()
        {
            return Current;
        }
    }
}
