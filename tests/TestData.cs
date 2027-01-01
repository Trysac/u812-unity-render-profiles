namespace Trysac.UnityRenderProfiles.Tests;

internal static class TestData
{
    public const string BaseProfile = "{\"name\":\"base\",\"qualityLevel\":\"Low\",\"urpAsset\":\"Assets/Settings/URP.asset\",\"quality\":{\"shadows\":0,\"shadowDistance\":20},\"urp\":{\"hdr\":false,\"render_scale\":1,\"post_processing\":false}}";
    public const string HighProfile = "{\"name\":\"high\",\"parent\":\"base\",\"qualityLevel\":\"High\",\"quality\":{\"shadows\":2,\"shadowDistance\":150},\"urp\":{\"hdr\":true,\"post_processing\":true}}";
    public const string LowProfile = "{\"name\":\"low\",\"parent\":\"base\"}";

    // Synthetic Unity-like YAML, generated for these tests.
    public const string Quality = "%YAML 1.1\n--- !u!47 &1\nQualitySettings:\n  m_ObjectHideFlags: 0\n  m_QualitySettings:\n  - serializedVersion: 5\n    name: Low\n    shadows: 0\n    shadowDistance: 20\n  - serializedVersion: 5\n    name: High\n    shadows: 1\n    shadowDistance: 100\n  m_PerPlatformDefaultQuality:\n    Standalone: 1\n";
    public const string Urp = "%YAML 1.1\n--- !u!114 &11400000\nMonoBehaviour:\n  m_Name: URP\n  m_SupportsHDR: 0\n  m_RenderScale: 1\n  post_processing: 0\n";
}

internal sealed class TempDir : IDisposable
{
    public TempDir()
    {
        Root = Path.Combine(Path.GetTempPath(), "urp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    public string Profiles => Path.Combine(Root, "profiles");

    public static TempDir CreateProject()
    {
        var dir = new TempDir();
        dir.Write("profiles/base.json", TestData.BaseProfile);
        dir.Write("profiles/high.json", TestData.HighProfile);
        dir.Write("profiles/low.json", TestData.LowProfile);
        dir.Write("ProjectSettings/QualitySettings.asset", TestData.Quality);
        dir.Write("Assets/Settings/URP.asset", TestData.Urp);
        return dir;
    }

    public string Write(string relative, string content)
    {
        var full = Path.Combine(Root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        return full;
    }

    public string Sha(string relative)
    {
        return Checksum.Sha256Hex(File.ReadAllBytes(Path.Combine(Root, relative)));
    }

    public void Dispose()
    {
        Directory.Delete(Root, true);
    }
}
