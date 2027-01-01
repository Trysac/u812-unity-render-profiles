using Xunit;

namespace Trysac.UnityRenderProfiles.Tests;

/// <summary>Tests of plan, apply and revert on synthetic Unity YAML assets.</summary>
public sealed class ApplierTests
{
    private const string QualityPath = "ProjectSettings/QualitySettings.asset";
    private const string UrpPath = "Assets/Settings/URP.asset";

    private static readonly byte[] BadBytes = { 0xFF, 0xFE };

    private static Profile High(TempDir dir)
    {
        return ProfileSet.Load(dir.Profiles).Get("high");
    }

    [Fact]
    public void PlanModifiesNothing()
    {
        using var dir = TempDir.CreateProject();
        var before = dir.Sha(QualityPath);
        var plan = ProfileApplier.Plan(dir.Root, High(dir));
        Assert.Equal(4, plan.Count);
        Assert.Equal(before, dir.Sha(QualityPath));
        Assert.False(Directory.Exists(Path.Combine(dir.Root, ".render-profiles")));
        var shadows = plan.Single(c => c.Field == "quality.shadows");
        Assert.Equal("1", shadows.Old);
        Assert.Equal("2", shadows.New);
        Assert.Equal(QualityPath, shadows.Path);
    }

    [Fact]
    public void ApplySavesBackupWithShaThenWritesIntoExistingLevel()
    {
        using var dir = TempDir.CreateProject();
        var qualityBefore = dir.Sha(QualityPath);
        var urpBefore = dir.Sha(UrpPath);
        var result = ProfileApplier.Apply(dir.Root, High(dir));
        Assert.Equal("0001", result.BackupId);
        Assert.Contains(result.Files, f => f.Path == QualityPath && f.Sha256 == qualityBefore);
        Assert.Contains(result.Files, f => f.Path == UrpPath && f.Sha256 == urpBefore);
        Assert.True(File.Exists(Path.Combine(dir.Root, ".render-profiles", "backups", "0001", "manifest.json")));
        var quality = File.ReadAllText(Path.Combine(dir.Root, QualityPath));
        Assert.Contains("    shadows: 2\n    shadowDistance: 150\n", quality);
        Assert.Contains("    shadows: 0\n    shadowDistance: 20\n", quality);
        Assert.Equal(TestData.Quality.Split("name:").Length, quality.Split("name:").Length);
        var urp = File.ReadAllText(Path.Combine(dir.Root, UrpPath));
        Assert.Contains("  m_SupportsHDR: 1\n", urp);
        Assert.Contains("  post_processing: 1\n", urp);
        Assert.Contains("  m_RenderScale: 1\n", urp);
        Assert.Empty(ProfileApplier.Plan(dir.Root, High(dir)));
    }

    [Fact]
    public void RevertRestoresTheSameSha256()
    {
        using var dir = TempDir.CreateProject();
        var qualityBefore = dir.Sha(QualityPath);
        var urpBefore = dir.Sha(UrpPath);
        ProfileApplier.Apply(dir.Root, High(dir));
        Assert.NotEqual(qualityBefore, dir.Sha(QualityPath));
        var result = ProfileApplier.Revert(dir.Root);
        Assert.Equal("0001", result.BackupId);
        Assert.Equal(qualityBefore, dir.Sha(QualityPath));
        Assert.Equal(urpBefore, dir.Sha(UrpPath));
        Assert.Contains(result.Files, f => f.Sha256 == qualityBefore);
        Assert.Equal("no-backup", Assert.Throws<RenderProfileException>(() => ProfileApplier.Revert(dir.Root)).Code);
    }

    [Fact]
    public void SecondApplyUsesNextBackupAndRevertsLatestFirst()
    {
        using var dir = TempDir.CreateProject();
        var set = ProfileSet.Load(dir.Profiles);
        var original = dir.Sha(UrpPath);
        ProfileApplier.Apply(dir.Root, set.Get("high"));
        var afterHigh = dir.Sha(UrpPath);
        var second = ProfileApplier.Apply(dir.Root, set.Get("base"));
        Assert.Equal("0002", second.BackupId);
        ProfileApplier.Revert(dir.Root);
        Assert.Equal(afterHigh, dir.Sha(UrpPath));
        ProfileApplier.Revert(dir.Root);
        Assert.Equal(original, dir.Sha(UrpPath));
    }

    [Fact]
    public void NoChangesMeansNoBackup()
    {
        using var dir = TempDir.CreateProject();
        var result = ProfileApplier.Apply(dir.Root, ProfileSet.Load(dir.Profiles).Get("low"));
        Assert.Null(result.BackupId);
        Assert.Empty(result.Files);
        Assert.False(Directory.Exists(Path.Combine(dir.Root, ".render-profiles")));
    }

    [Fact]
    public void PreservesWindowsLineEndings()
    {
        using var dir = TempDir.CreateProject();
        dir.Write(QualityPath, TestData.Quality.Replace("\n", "\r\n"));
        ProfileApplier.Apply(dir.Root, High(dir));
        var text = File.ReadAllText(Path.Combine(dir.Root, QualityPath));
        Assert.Contains("    shadows: 2\r\n", text);
        Assert.Equal(TestData.Quality.Length + TestData.Quality.Split('\n').Length - 1, text.Length);
    }

    [Fact]
    public void MissingLevelFieldAndAssetsAreErrors()
    {
        using var dir = TempDir.CreateProject();
        var texts = new[]
        {
            "{\"name\":\"nolevel\",\"qualityLevel\":\"Ultra\"}",
            "{\"name\":\"nofield\",\"qualityLevel\":\"High\",\"quality\":{\"unknownField\":1}}",
            "{\"name\":\"noasset\",\"urp\":{\"hdr\":true}}",
            "{\"name\":\"nolvl\",\"quality\":{\"shadows\":1}}",
            "{\"name\":\"missingurp\",\"urpAsset\":\"Assets/none.asset\",\"urp\":{\"hdr\":true}}",
            "{\"name\":\"escape\",\"urpAsset\":\"../outside.asset\",\"urp\":{\"hdr\":true}}",
            "{\"name\":\"absolute\",\"urpAsset\":\"/etc/x.asset\",\"urp\":{\"hdr\":true}}",
            "{\"name\":\"newline\",\"qualityLevel\":\"High\",\"quality\":{\"shadows\":\"a\\nb\"}}",
            "{\"name\":\"urpfield\",\"urpAsset\":\"Assets/Settings/URP.asset\",\"urp\":{\"nothere\":1}}",
        };
        var set = ProfileSet.FromTexts(texts);
        Assert.Equal("quality-level-missing", Assert.Throws<RenderProfileException>(() => ProfileApplier.Plan(dir.Root, set.Get("nolevel"))).Code);
        Assert.Equal("field-missing", Assert.Throws<RenderProfileException>(() => ProfileApplier.Plan(dir.Root, set.Get("nofield"))).Code);
        Assert.Equal("no-urp-asset", Assert.Throws<RenderProfileException>(() => ProfileApplier.Plan(dir.Root, set.Get("noasset"))).Code);
        Assert.Equal("no-quality-level", Assert.Throws<RenderProfileException>(() => ProfileApplier.Plan(dir.Root, set.Get("nolvl"))).Code);
        Assert.Equal("asset-missing", Assert.Throws<RenderProfileException>(() => ProfileApplier.Plan(dir.Root, set.Get("missingurp"))).Code);
        Assert.Equal("path-escape", Assert.Throws<RenderProfileException>(() => ProfileApplier.Plan(dir.Root, set.Get("escape"))).Code);
        Assert.Equal("path-escape", Assert.Throws<RenderProfileException>(() => ProfileApplier.Plan(dir.Root, set.Get("absolute"))).Code);
        Assert.Equal("invalid-value", Assert.Throws<RenderProfileException>(() => ProfileApplier.Plan(dir.Root, set.Get("newline"))).Code);
        Assert.Equal("field-missing", Assert.Throws<RenderProfileException>(() => ProfileApplier.Plan(dir.Root, set.Get("urpfield"))).Code);
        Assert.Equal("root-missing", Assert.Throws<RenderProfileException>(() => ProfileApplier.Plan(Path.Combine(dir.Root, "nope"), set.Get("nolevel"))).Code);
        dir.Write(QualityPath, "QualitySettings:\n  m_QualitySettings:\n");
        Assert.Equal("quality-level-missing", Assert.Throws<RenderProfileException>(() => ProfileApplier.Plan(dir.Root, set.Get("nolevel"))).Code);
        File.Delete(Path.Combine(dir.Root, QualityPath));
        Assert.Equal("asset-missing", Assert.Throws<RenderProfileException>(() => ProfileApplier.Plan(dir.Root, set.Get("nolevel"))).Code);
        File.WriteAllBytes(Path.Combine(dir.Root, QualityPath), BadBytes);
        Assert.Equal("asset-unreadable", Assert.Throws<RenderProfileException>(() => ProfileApplier.Plan(dir.Root, set.Get("nolevel"))).Code);
    }

    [Fact]
    public void LastLevelInFileIsFound()
    {
        using var dir = TempDir.CreateProject();
        dir.Write(QualityPath, "QualitySettings:\n  m_QualitySettings:\n  - serializedVersion: 5\n    name: High\n    shadows: 1\n    shadowDistance: 100\n");
        var plan = ProfileApplier.Plan(dir.Root, High(dir));
        Assert.Equal(4, plan.Count);
    }

    [Fact]
    public void RevertDetectsCorruptBackups()
    {
        using var dir = TempDir.CreateProject();
        ProfileApplier.Apply(dir.Root, High(dir));
        var backup = Path.Combine(dir.Root, ".render-profiles", "backups", "0001");
        File.WriteAllText(Path.Combine(backup, "0.bak"), "tampered");
        Assert.Equal("backup-corrupt", Assert.Throws<RenderProfileException>(() => ProfileApplier.Revert(dir.Root)).Code);
        File.Delete(Path.Combine(backup, "0.bak"));
        Assert.Equal("backup-corrupt", Assert.Throws<RenderProfileException>(() => ProfileApplier.Revert(dir.Root)).Code);
        File.WriteAllText(Path.Combine(backup, "manifest.json"), "{\"files\":[{\"path\":\"../x\",\"sha256\":\"bad\",\"backup\":\"0.bak\"}]}");
        Assert.Equal("backup-corrupt", Assert.Throws<RenderProfileException>(() => ProfileApplier.Revert(dir.Root)).Code);
        File.WriteAllText(Path.Combine(backup, "manifest.json"), "[]");
        Assert.Equal("backup-corrupt", Assert.Throws<RenderProfileException>(() => ProfileApplier.Revert(dir.Root)).Code);
        File.Delete(Path.Combine(backup, "manifest.json"));
        Assert.Equal("backup-corrupt", Assert.Throws<RenderProfileException>(() => ProfileApplier.Revert(dir.Root)).Code);
    }
}
