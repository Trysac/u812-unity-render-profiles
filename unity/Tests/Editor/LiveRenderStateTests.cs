#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Trysac.UnityRenderProfiles
{
    public sealed class LiveRenderStateTests
    {
        private int _level;
        private string _folder = string.Empty;

        [SetUp]
        public void SetUp()
        {
            _level = QualitySettings.GetQualityLevel();
            _folder = Path.Combine(Path.GetTempPath(), "render-profiles-" + Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            QualitySettings.SetQualityLevel(_level, false);
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }

        [Test]
        public void TheSnapshotNamesTheActiveQualityLevel()
        {
            for (var level = 0; level < QualitySettings.names.Length; level++)
            {
                QualitySettings.SetQualityLevel(level, false);
                Assert.That(new LiveRenderState().Read().QualityLevel, Is.EqualTo(QualitySettings.names[level]));
            }
        }

        [Test]
        public void TheSnapshotFollowsAChangeInTheLiveUrpAsset()
        {
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Assert.That(urp, Is.Not.Null, "The project must use URP.");
            var before = urp!.supportsHDR;
            try
            {
                urp.supportsHDR = !before;
                Assert.That(Value("urp.hdr"), Is.EqualTo(!before));
            }
            finally
            {
                urp.supportsHDR = before;
            }
        }

        [Test]
        public void AProfileWithTheLiveValuesIsTheActiveOne()
        {
            var level = QualitySettings.names[_level];
            var bias = QualitySettings.lodBias.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            var right = "{\"name\":\"right\",\"qualityLevel\":\"" + level + "\",\"quality\":{\"lodBias\":" + bias + "}}";
            var wrong = "{\"name\":\"wrong\",\"qualityLevel\":\"" + level + "\",\"quality\":{\"lodBias\":123.5}}";
            var lines = new List<string>();

            var record = new RuntimeRecorder(ProfileSet.FromTexts(new[] { wrong, right }), new LiveRenderState(), () => DateTimeOffset.UtcNow, _folder, lines.Add).Record();

            Assert.That(record.ToJson(), Does.Contain("\"right\""));
            Assert.That(lines.Single(), Does.Contain("name=right").And.Contain("hdr=").And.Contain("shadows=").And.Contain("post_processing="));
        }

        [Test]
        public void TheMenuExplainsAProfileThatCannotBeApplied()
        {
            var profile = ProfileSet.FromTexts(new[] { "{\"name\":\"lost\",\"qualityLevel\":\"No Such Level\",\"quality\":{\"lodBias\":1}}" }).Get("lost");
            var root = Path.GetDirectoryName(Application.dataPath)!;

            Assert.That(RenderProfilesMenu.Describe(root, profile), Does.Contain("cannot be applied"));
        }

        private static object? Value(string name)
        {
            return new LiveRenderState().Read().Values.Single(value => value.Name == name).Value;
        }
    }
}
