using System.Globalization;
using Xunit;

namespace Trysac.UnityRenderProfiles.Tests;

/// <summary>Tests of the command line front end (calls Cli.Run; no separate process is launched, see docs).</summary>
public sealed class CliTests
{
    private static readonly DateTimeOffset Now = new(2025, 3, 4, 5, 6, 7, TimeSpan.Zero);

    private static (int Code, string Out, string Err) Run(params string[] args)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var code = Cli.Run(args, output, error);
        return (code, output.ToString(), error.ToString());
    }

    private static string WriteRecord(TempDir dir, string profile, string level, string? skip)
    {
        var set = ProfileSet.Load(dir.Profiles);
        var values = set.Get(profile).Values.Values.Where(v => v.Name != skip).ToList();
        var source = new FixedSource(new RenderSnapshot(level, "StandaloneLinux64", values));
        new RuntimeRecorder(set, source, () => Now, dir.Root, _ => { }).Record();
        return Path.Combine(dir.Root, "RenderProfiles", "active_profile.json");
    }

    [Fact]
    public void ListShowsProfilesAndQualityLevel()
    {
        using var dir = TempDir.CreateProject();
        var result = Run("list", "--profiles", dir.Profiles);
        Assert.Equal(0, result.Code);
        Assert.Contains("high qualityLevel=High parent=base", result.Out);
        Assert.Contains("base qualityLevel=Low parent=(none)", result.Out);
        Assert.Contains("3 profile(s)", result.Out);
        Assert.DoesNotContain(dir.Root, result.Out);
    }

    [Fact]
    public void DiffShowsOldAndNew()
    {
        using var dir = TempDir.CreateProject();
        var result = Run("diff", "high", "low", "--profiles", dir.Profiles);
        Assert.Equal(0, result.Code);
        Assert.Contains("quality.shadowDistance: old=150 new=20", result.Out);
        Assert.Contains("urp.hdr: old=true new=false", result.Out);
        Assert.Contains("no differences", Run("diff", "low", "base", "--profiles", dir.Profiles).Out);
    }

    [Fact]
    public void ApplyWithoutFlagOnlyPrintsThenApplyAndRevert()
    {
        using var dir = TempDir.CreateProject();
        var qualityBefore = dir.Sha("ProjectSettings/QualitySettings.asset");
        var urpBefore = dir.Sha("Assets/Settings/URP.asset");
        var dry = Run("apply", "high", "--profiles", dir.Profiles, "--root", dir.Root);
        Assert.Equal(0, dry.Code);
        Assert.Contains("dry run", dry.Out);
        Assert.Contains("quality.shadows: old=1 new=2", dry.Out);
        Assert.Equal(qualityBefore, dir.Sha("ProjectSettings/QualitySettings.asset"));
        var real = Run("apply", "high", "--profiles", dir.Profiles, "--root", dir.Root, "--apply");
        Assert.Equal(0, real.Code);
        Assert.Contains("sha256=" + qualityBefore, real.Out);
        Assert.NotEqual(qualityBefore, dir.Sha("ProjectSettings/QualitySettings.asset"));
        var revert = Run("revert", "--root", dir.Root);
        Assert.Equal(0, revert.Code);
        Assert.Equal(qualityBefore, dir.Sha("ProjectSettings/QualitySettings.asset"));
        Assert.Equal(urpBefore, dir.Sha("Assets/Settings/URP.asset"));
        Assert.Equal(2, Run("revert", "--root", dir.Root).Code);
    }

    [Fact]
    public void ApplyWithNothingToChange()
    {
        using var dir = TempDir.CreateProject();
        var dry = Run("apply", "low", "--profiles", dir.Profiles, "--root", dir.Root);
        Assert.Contains("no changes", dry.Out);
        var real = Run("apply", "low", "--profiles", dir.Profiles, "--root", dir.Root, "--apply");
        Assert.Equal(0, real.Code);
        Assert.Contains("no changes needed", real.Out);
    }

    [Fact]
    public void CheckPassesWhenRecordAgrees()
    {
        using var dir = TempDir.CreateProject();
        var record = WriteRecord(dir, "high", "High", null);
        var result = Run("check", "--profiles", dir.Profiles, "--expected", "high", "--record", record);
        Assert.Equal(0, result.Code);
        Assert.Contains("verdict: pass", result.Out);
    }

    [Fact]
    public void CheckReportsProfileMismatch()
    {
        using var dir = TempDir.CreateProject();
        var record = WriteRecord(dir, "low", "Low", null);
        var result = Run("check", "--profiles", dir.Profiles, "--expected", "high", "--record", record);
        Assert.Equal(1, result.Code);
        Assert.Contains("profile-mismatch", result.Out);
        Assert.Contains("quality.shadowDistance: expected=150 actual=20", result.Out);
    }

    [Fact]
    public void CheckWithoutRecordIsNotMeasured()
    {
        using var dir = TempDir.CreateProject();
        var result = Run("check", "--profiles", dir.Profiles, "--expected", "high", "--record", Path.Combine(dir.Root, "none.json"));
        Assert.Equal(3, result.Code);
        Assert.Contains("not_measured", result.Out);
        Assert.DoesNotContain(dir.Root, result.Out);
    }

    [Fact]
    public void CheckWithMissingValueIsNotMeasuredAndEmptyRecordToo()
    {
        using var dir = TempDir.CreateProject();
        var record = WriteRecord(dir, "high", "High", "urp.hdr");
        var result = Run("check", "--profiles", dir.Profiles, "--expected", "high", "--record", record);
        Assert.Equal(3, result.Code);
        Assert.Contains("missing: urp.hdr", result.Out);
        var empty = dir.Write("empty.json", new C2Record("high", "unity", "p", Array.Empty<ProfileValue>(), "2025-01-01T00:00:00Z", "s").ToJson());
        Assert.Equal(3, Run("check", "--profiles", dir.Profiles, "--expected", "high", "--record", empty).Code);
    }

    [Fact]
    public void CheckWithInvalidRecordIsConfigurationError()
    {
        using var dir = TempDir.CreateProject();
        var bad = dir.Write("bad.json", "{}");
        var result = Run("check", "--profiles", dir.Profiles, "--expected", "high", "--record", bad);
        Assert.Equal(2, result.Code);
        Assert.Contains("invalid-record", result.Err);
        Assert.Equal(2, Run("check", "--profiles", dir.Profiles, "--expected", "nope", "--record", bad).Code);
    }

    [Fact]
    public void InheritanceCycleExitsWithTwo()
    {
        using var dir = new TempDir();
        dir.Write("p/a.json", "{\"name\":\"A\",\"parent\":\"B\"}");
        dir.Write("p/b.json", "{\"name\":\"B\",\"parent\":\"A\"}");
        var result = Run("list", "--profiles", Path.Combine(dir.Root, "p"));
        Assert.Equal(2, result.Code);
        Assert.Contains("inheritance-cycle", result.Err);
    }

    [Fact]
    public void UsageErrorsExitWithTwo()
    {
        Assert.Equal(2, Run().Code);
        Assert.Equal(2, Run("bogus").Code);
        Assert.Equal(2, Run("list").Code);
        Assert.Equal(2, Run("list", "--profiles", "--root", "x").Code);
        Assert.Equal(2, Run("list", "--profiles").Code);
        Assert.Equal(2, Run("list", "--bogus", "x").Code);
        Assert.Equal(2, Run("list", "--profiles", "a", "--profiles", "b").Code);
        Assert.Equal(2, Run("list", "--profiles", "a", "--apply").Code);
        Assert.Equal(2, Run("list", "extra", "--profiles", "a").Code);
        Assert.Equal(2, Run("list", "--profiles", "a", "--root", "b").Code);
        var missing = Run("list", "--profiles", Path.Combine(Path.GetTempPath(), "urp-does-not-exist"));
        Assert.Equal(2, missing.Code);
        Assert.Contains("profiles-missing", missing.Err);
        Assert.Contains("usage:", Run("bogus").Err);
    }

    [Fact]
    public void IoFailuresExitWithTwoWithoutStackTrace()
    {
        using var dir = TempDir.CreateProject();
        var locked = Path.Combine(dir.Root, "profiles", "dirnamed.json");
        Directory.CreateDirectory(locked);
        var result = Run("list", "--profiles", dir.Profiles);
        Assert.Equal(2, result.Code);
        Assert.DoesNotContain("   at ", result.Err);
    }

    private sealed class FixedSource : IRenderStateSource
    {
        private readonly RenderSnapshot _snapshot;

        public FixedSource(RenderSnapshot snapshot)
        {
            _snapshot = snapshot;
        }

        public RenderSnapshot? Read()
        {
            return _snapshot;
        }
    }
}
