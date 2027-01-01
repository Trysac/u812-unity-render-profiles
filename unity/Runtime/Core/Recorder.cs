#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Trysac.UnityRenderProfiles
{
    /// <summary>The live render state read from the running engine.</summary>
    public sealed class RenderSnapshot
    {
        /// <summary>Creates a snapshot.</summary>
        /// <param name="qualityLevel">Name of the active quality level.</param>
        /// <param name="platform">Platform name.</param>
        /// <param name="values">Live values named "quality.x" and "urp.x".</param>
        public RenderSnapshot(string qualityLevel, string platform, IEnumerable<ProfileValue> values)
        {
            QualityLevel = qualityLevel;
            Platform = platform;
            Values = values.ToList();
        }

        /// <summary>Gets the active quality level name.</summary>
        public string QualityLevel { get; }

        /// <summary>Gets the platform.</summary>
        public string Platform { get; }

        /// <summary>Gets the live values.</summary>
        public IReadOnlyList<ProfileValue> Values { get; }

        internal ProfileValue? Find(string name)
        {
            foreach (var value in Values)
            {
                if (string.Equals(UrpFields.Canonical(value.Name), UrpFields.Canonical(name), StringComparison.Ordinal))
                {
                    return value;
                }
            }
            return null;
        }
    }

    /// <summary>Source of the live render state; the Unity side implements it over QualitySettings and the active URP asset.</summary>
    public interface IRenderStateSource
    {
        /// <summary>Reads the live state.</summary>
        /// <returns>The snapshot, or null when nothing could be measured.</returns>
        RenderSnapshot? Read();
    }

    /// <summary>Writes the C2 record and one log line from the live state, at start and after every change.</summary>
    public sealed class RuntimeRecorder
    {
        private readonly ProfileSet _profiles;
        private readonly IRenderStateSource _source;
        private readonly Func<DateTimeOffset> _clock;
        private readonly string _root;
        private readonly Action<string> _log;

        /// <summary>Creates a recorder.</summary>
        /// <param name="profiles">The known profiles.</param>
        /// <param name="source">The live state source.</param>
        /// <param name="clock">The clock.</param>
        /// <param name="persistentDataPath">Directory that receives RenderProfiles/active_profile.json.</param>
        /// <param name="log">Receives one line per record.</param>
        public RuntimeRecorder(ProfileSet profiles, IRenderStateSource source, Func<DateTimeOffset> clock, string persistentDataPath, Action<string> log)
        {
            _profiles = profiles;
            _source = source;
            _clock = clock;
            _root = persistentDataPath;
            _log = log;
        }

        /// <summary>Reads the live state again, writes a new C2 record and one log line.</summary>
        /// <returns>The record.</returns>
        /// <exception cref="RenderProfileException">Code "not-measured" when the source gives nothing.</exception>
        public C2Record Record()
        {
            var snapshot = _source.Read() ?? throw new RenderProfileException("not-measured", "The render state could not be read.");
            var name = Match(snapshot);
            var stamp = _clock().UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
            var record = new C2Record(name, "unity", snapshot.Platform, snapshot.Values, stamp, "unity-runtime");
            var directory = Path.Combine(_root, "RenderProfiles");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "active_profile.json"), record.ToJson(), new UTF8Encoding(false));
            _log("render-profile name=" + name
                + " quality_level=" + snapshot.QualityLevel
                + " hdr=" + Show(snapshot, "urp.hdr")
                + " shadows=" + ((snapshot.Find("urp.m_MainLightShadowsSupported") ?? snapshot.Find("quality.shadows"))?.Display() ?? "null")
                + " post_processing=" + Show(snapshot, "urp.post_processing"));
            return record;
        }

        private static string Show(RenderSnapshot snapshot, string name)
        {
            return snapshot.Find(name)?.Display() ?? "null";
        }

        /// <summary>Gets the profile values of the active quality level that the source cannot read, so those profiles can never match.</summary>
        /// <param name="snapshot">The live state.</param>
        /// <returns>The value names, sorted.</returns>
        public IReadOnlyList<string> Unmeasured(RenderSnapshot snapshot)
        {
            return Candidates(snapshot)
                .SelectMany(profile => profile.Values.Values)
                .Select(value => value.Name)
                .Where(name => snapshot.Find(name) is null)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToList();
        }

        private static bool Same(ProfileValue expected, ProfileValue? live)
        {
            return live != null && (expected.Equals(live) || (AsNumber(expected) is double a && AsNumber(live) is double b && a.Equals(b)));
        }

        /// <summary>A Unity asset stores a flag as 0 or 1, so a profile may write either form.</summary>
        private static double? AsNumber(ProfileValue value)
        {
            return value.Value switch
            {
                double number => number,
                bool flag => flag ? 1 : 0,
                _ => null,
            };
        }

        private IEnumerable<Profile> Candidates(RenderSnapshot snapshot)
        {
            return _profiles.Profiles.Where(profile => string.Equals(profile.QualityLevel, snapshot.QualityLevel, StringComparison.Ordinal));
        }

        /// <summary>The profile with most values wins; between equals, the most derived one, then the name.</summary>
        private string Match(RenderSnapshot snapshot)
        {
            return Candidates(snapshot)
                .Where(profile => profile.Values.Values.All(expected => Same(expected, snapshot.Find(expected.Name))))
                .OrderByDescending(profile => profile.Values.Count)
                .ThenByDescending(Depth)
                .ThenBy(profile => profile.Name, StringComparer.Ordinal)
                .Select(profile => profile.Name)
                .FirstOrDefault() ?? "unmatched";
        }

        private int Depth(Profile profile)
        {
            var depth = 0;
            for (var parent = profile.Parent; parent != null; parent = _profiles.Get(parent).Parent)
            {
                depth++;
            }
            return depth;
        }
    }
}
