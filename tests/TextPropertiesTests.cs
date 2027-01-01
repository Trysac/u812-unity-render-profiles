using System.Globalization;
using Xunit;

namespace Trysac.UnityRenderProfiles.Tests;

/// <summary>Seeded randomized check that revert restores every asset byte-for-byte.</summary>
public sealed class RevertPropertyTests
{
    [Fact]
    public void RevertRestoresSha256ForRandomProfilesAndAssets()
    {
        var random = new Random(812);
        for (var round = 0; round < 40; round++)
        {
            var ending = random.Next(2) == 0 ? "\n" : "\r\n";
            var quality = "QualitySettings:\n  m_QualitySettings:\n  - serializedVersion: 5\n    name: High\n    shadows: "
                + random.Next(0, 3).ToString(CultureInfo.InvariantCulture)
                + "\n    shadowDistance: " + random.Next(0, 500).ToString(CultureInfo.InvariantCulture)
                + "\n  m_Other: 1\n";
            var urp = "MonoBehaviour:\n  m_SupportsHDR: " + random.Next(0, 2).ToString(CultureInfo.InvariantCulture)
                + "\n  m_RenderScale: " + random.Next(1, 3).ToString(CultureInfo.InvariantCulture) + "\n";
            using var dir = new TempDir();
            dir.Write("ProjectSettings/QualitySettings.asset", quality.Replace("\n", ending));
            dir.Write("Assets/u.asset", urp.Replace("\n", ending));
            var profile = "{\"name\":\"p\",\"qualityLevel\":\"High\",\"urpAsset\":\"Assets/u.asset\",\"quality\":{\"shadows\":"
                + random.Next(0, 3).ToString(CultureInfo.InvariantCulture)
                + ",\"shadowDistance\":" + random.Next(0, 500).ToString(CultureInfo.InvariantCulture)
                + "},\"urp\":{\"hdr\":" + (random.Next(2) == 0 ? "true" : "false")
                + ",\"render_scale\":" + random.Next(1, 3).ToString(CultureInfo.InvariantCulture) + "}}";
            var set = ProfileSet.FromTexts(new[] { profile });
            var qualityBefore = dir.Sha("ProjectSettings/QualitySettings.asset");
            var urpBefore = dir.Sha("Assets/u.asset");
            ProfileApplier.Apply(dir.Root, set.Get("p"));
            ProfileApplier.Revert(dir.Root);
            Assert.Equal(qualityBefore, dir.Sha("ProjectSettings/QualitySettings.asset"));
            Assert.Equal(urpBefore, dir.Sha("Assets/u.asset"));
        }
    }
}
