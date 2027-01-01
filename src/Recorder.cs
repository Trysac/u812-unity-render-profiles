using System.Globalization;
using System.Text;

namespace Trysac.UnityRenderProfiles;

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
            if (string.Equals(value.Name, name, StringComparison.Ordinal))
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
            + " shadows=" + Show(snapshot, "quality.shadows")
            + " post_processing=" + Show(snapshot, "urp.post_processing"));
        return record;
    }

    private static string Show(RenderSnapshot snapshot, string name)
    {
        return snapshot.Find(name)?.Display() ?? "null";
    }

    private string Match(RenderSnapshot snapshot)
    {
        foreach (var profile in _profiles.Profiles)
        {
            if (!string.Equals(profile.QualityLevel, snapshot.QualityLevel, StringComparison.Ordinal))
            {
                continue;
            }
            var all = true;
            foreach (var expected in profile.Values.Values)
            {
                if (!expected.Equals(snapshot.Find(expected.Name)))
                {
                    all = false;
                    break;
                }
            }
            if (all)
            {
                return profile.Name;
            }
        }
        return "unmatched";
    }
}
