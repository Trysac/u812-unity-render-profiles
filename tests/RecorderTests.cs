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
        Assert.Equal("low", recorder.Record().Name);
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
    public void AssetSpellingAndFlagFormDoNotChangeTheMatch()
    {
        using var dir = TempDir.CreateProject();
        var set = ProfileSet.FromTexts(["""{"name":"p","qualityLevel":"High","urpAsset":"Assets/A.asset","urp":{"m_SupportsHDR":1,"m_Unknown":2}}""", """{"name":"q","qualityLevel":"High","urpAsset":"Assets/A.asset","urp":{"m_SupportsHDR":1}}"""]);
        var live = new RenderSnapshot("High", "WindowsPlayer", [new ProfileValue("urp.hdr", true), new ProfileValue("quality.shadows", 2), new ProfileValue("urp.m_MainLightShadowsSupported", false)]);
        var log = new List<string>();
        var recorder = new RuntimeRecorder(set, new FakeSource { Current = live }, () => Now, dir.Root, log.Add);
        Assert.Equal("q", recorder.Record().Name);
        Assert.Contains(" shadows=false ", log[0]);
        Assert.Equal("urp.m_Unknown", Assert.Single(recorder.Unmeasured(live)));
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
