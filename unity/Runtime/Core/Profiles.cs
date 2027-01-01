#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Trysac.UnityRenderProfiles
{
    /// <summary>The kind of a profile value.</summary>
    public enum ValueKind
    {
        /// <summary>A string.</summary>
        Text,

        /// <summary>A number.</summary>
        Number,

        /// <summary>A boolean.</summary>
        Flag,
    }

    /// <summary>A named scalar value (string, number or boolean).</summary>
    public sealed class ProfileValue : IEquatable<ProfileValue>
    {
        private const int MaxNameLength = 200;
        private const int MaxTextLength = 1000;

        /// <summary>Creates a value.</summary>
        /// <param name="name">Name, 1 to 200 characters.</param>
        /// <param name="value">A string, a finite number (double, int, long) or a bool.</param>
        /// <exception cref="RenderProfileException">The name or value is not acceptable.</exception>
        public ProfileValue(string name, object value)
        {
            if (string.IsNullOrEmpty(name) || name.Length > MaxNameLength)
            {
                throw new RenderProfileException("invalid-value", "A value name must have 1 to 200 characters.");
            }
            Name = name;
            object normalized = value;
            switch (value)
            {
                case string s when s.Length <= MaxTextLength:
                    Kind = ValueKind.Text;
                    break;
                case double d when !double.IsNaN(d) && !double.IsInfinity(d):
                    Kind = ValueKind.Number;
                    break;
                case int i:
                    Kind = ValueKind.Number;
                    normalized = (double)i;
                    break;
                case long l:
                    Kind = ValueKind.Number;
                    normalized = (double)l;
                    break;
                case bool:
                    Kind = ValueKind.Flag;
                    break;
                default:
                    throw new RenderProfileException("invalid-value", "Value '" + name + "' must be a string, a finite number or a boolean.");
            }
            Value = normalized;
        }

        /// <summary>Gets the name.</summary>
        public string Name { get; }

        /// <summary>Gets the boxed value (string, double or bool).</summary>
        public object Value { get; }

        /// <summary>Gets the kind.</summary>
        public ValueKind Kind { get; }

        /// <summary>Converts a parsed JSON value into a <see cref="ProfileValue"/>.</summary>
        /// <param name="name">The value name.</param>
        /// <param name="raw">The parsed JSON value.</param>
        /// <returns>The value.</returns>
        public static ProfileValue FromJson(string name, object? raw)
        {
            return new ProfileValue(name, raw ?? throw new RenderProfileException("invalid-value", "Value '" + name + "' must not be null."));
        }

        /// <summary>Gets the human-readable form of the value.</summary>
        /// <returns>The text.</returns>
        public string Display()
        {
            return Kind switch
            {
                ValueKind.Text => (string)Value,
                ValueKind.Number => Json.FormatNumber((double)Value),
                _ => (bool)Value ? "true" : "false",
            };
        }

        /// <summary>Gets the JSON form of the value alone.</summary>
        /// <returns>The JSON.</returns>
        public string ValueJson()
        {
            return Kind == ValueKind.Text ? Json.Quote((string)Value) : Display();
        }

        /// <summary>Gets the compact entry {"name":...,"value":...} used by the C2 contract.</summary>
        /// <returns>The JSON.</returns>
        public string EntryJson()
        {
            return "{\"name\":" + Json.Quote(Name) + ",\"value\":" + ValueJson() + "}";
        }

        /// <inheritdoc/>
        public bool Equals(ProfileValue? other)
        {
            return other is not null
                && Kind == other.Kind
                && string.Equals(Name, other.Name, StringComparison.Ordinal)
                && Value.Equals(other.Value);
        }

        /// <inheritdoc/>
        public override bool Equals(object? obj)
        {
            return Equals(obj as ProfileValue);
        }

        /// <inheritdoc/>
        public override int GetHashCode()
        {
            return Name.GetHashCode(StringComparison.Ordinal) ^ Value.GetHashCode();
        }
    }

    /// <summary>A resolved profile (inheritance applied).</summary>
    public sealed class Profile
    {
        internal Profile(string name, string? parent, string? qualityLevel, string? urpAsset, IReadOnlyDictionary<string, ProfileValue> values)
        {
            Name = name;
            Parent = parent;
            QualityLevel = qualityLevel;
            UrpAsset = urpAsset;
            Values = values;
        }

        /// <summary>Gets the profile name.</summary>
        public string Name { get; }

        /// <summary>Gets the direct parent name, if any.</summary>
        public string? Parent { get; }

        /// <summary>Gets the Unity quality level name this profile maps onto, inherited if not set.</summary>
        public string? QualityLevel { get; }

        /// <summary>Gets the relative path of the URP asset, inherited if not set.</summary>
        public string? UrpAsset { get; }

        /// <summary>Gets the values by flat name ("quality.x" or "urp.x"), ordered by name (ordinal).</summary>
        public IReadOnlyDictionary<string, ProfileValue> Values { get; }
    }

    /// <summary>One changed field between two profiles.</summary>
    public sealed class FieldChange
    {
        internal FieldChange(string field, ProfileValue? oldValue, ProfileValue? newValue)
        {
            Field = field;
            Old = oldValue;
            New = newValue;
        }

        /// <summary>Gets the flat field name.</summary>
        public string Field { get; }

        /// <summary>Gets the old value, null when unset.</summary>
        public ProfileValue? Old { get; }

        /// <summary>Gets the new value, null when unset.</summary>
        public ProfileValue? New { get; }
    }

    /// <summary>A loaded set of profiles with inheritance resolved and validated.</summary>
    public sealed class ProfileSet
    {
        /// <summary>Maximum number of profiles in a set.</summary>
        public const int MaxProfiles = 1000;

        private const int MaxChain = 64;

        private static readonly Regex NamePattern = new(@"\A[A-Za-z0-9][A-Za-z0-9_.-]{0,63}\z", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        private static readonly Regex KeyPattern = new(@"\A[A-Za-z][A-Za-z0-9_]{0,63}\z", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        private static readonly Regex LevelPattern = new(@"\A[A-Za-z0-9][A-Za-z0-9 _.()+-]{0,99}\z", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        private static readonly HashSet<string> AllowedKeys = new(StringComparer.Ordinal) { "name", "parent", "qualityLevel", "urpAsset", "quality", "urp" };

        private readonly SortedDictionary<string, Raw> _raw = new(StringComparer.Ordinal);
        private readonly SortedDictionary<string, Profile> _resolved = new(StringComparer.Ordinal);

        private ProfileSet(IEnumerable<Raw> raws)
        {
            foreach (var raw in raws)
            {
                if (!_raw.TryAdd(raw.Name, raw))
                {
                    throw new RenderProfileException("duplicate-profile", "Profile '" + raw.Name + "' is defined twice.");
                }
            }
            if (_raw.Count == 0)
            {
                throw new RenderProfileException("no-profiles", "No profile was found.");
            }
            foreach (var name in _raw.Keys)
            {
                _resolved[name] = Resolve(name);
            }
        }

        /// <summary>Gets all profiles ordered by name.</summary>
        public IReadOnlyList<Profile> Profiles => _resolved.Values.ToList();

        /// <summary>Loads every *.json file of a directory.</summary>
        /// <param name="directory">The profiles directory.</param>
        /// <returns>The profile set.</returns>
        /// <exception cref="RenderProfileException">Files are missing, invalid, duplicated or inherit in a cycle.</exception>
        public static ProfileSet Load(string directory)
        {
            if (!Directory.Exists(directory))
            {
                throw new RenderProfileException("profiles-missing", "The profiles directory was not found.");
            }
            var files = Directory.GetFiles(directory, "*.json");
            Array.Sort(files, StringComparer.Ordinal);
            if (files.Length > MaxProfiles)
            {
                throw new RenderProfileException("too-many-profiles", "Too many profile files.");
            }
            var texts = new List<string>();
            foreach (var file in files)
            {
                texts.Add(Files.ReadText(file, Json.MaxTextLength));
            }
            return FromTexts(texts);
        }

        /// <summary>Builds a set from profile JSON texts.</summary>
        /// <param name="texts">One JSON document per profile.</param>
        /// <returns>The profile set.</returns>
        public static ProfileSet FromTexts(IEnumerable<string> texts)
        {
            var raws = new List<Raw>();
            foreach (var text in texts)
            {
                if (raws.Count >= MaxProfiles)
                {
                    throw new RenderProfileException("too-many-profiles", "Too many profiles.");
                }
                raws.Add(ParseRaw(text));
            }
            return new ProfileSet(raws);
        }

        /// <summary>Lists the changed fields from one profile to another.</summary>
        /// <param name="from">The old profile.</param>
        /// <param name="to">The new profile.</param>
        /// <returns>The changes ordered by field name.</returns>
        public static IReadOnlyList<FieldChange> Diff(Profile from, Profile to)
        {
            var names = new SortedSet<string>(from.Values.Keys, StringComparer.Ordinal);
            names.UnionWith(to.Values.Keys);
            var changes = new List<FieldChange>();
            foreach (var name in names)
            {
                from.Values.TryGetValue(name, out var oldValue);
                to.Values.TryGetValue(name, out var newValue);
                if (!Equals(oldValue, newValue))
                {
                    changes.Add(new FieldChange(name, oldValue, newValue));
                }
            }
            return changes;
        }

        /// <summary>Tells whether a profile exists.</summary>
        /// <param name="name">The profile name.</param>
        /// <returns>True when it exists.</returns>
        public bool Contains(string name)
        {
            return _resolved.ContainsKey(name);
        }

        /// <summary>Returns a resolved profile.</summary>
        /// <param name="name">The profile name.</param>
        /// <returns>The profile.</returns>
        /// <exception cref="RenderProfileException">Code "unknown-profile" when it does not exist.</exception>
        public Profile Get(string name)
        {
            if (!_resolved.TryGetValue(name, out var profile))
            {
                throw new RenderProfileException("unknown-profile", "Unknown profile: " + name);
            }
            return profile;
        }

        private static Raw ParseRaw(string text)
        {
            if (Json.Parse(text) is not Dictionary<string, object?> root)
            {
                throw new RenderProfileException("invalid-profile", "A profile must be a JSON object.");
            }
            foreach (var key in root.Keys)
            {
                if (!AllowedKeys.Contains(key))
                {
                    throw new RenderProfileException("invalid-profile", "Unknown profile key: " + key);
                }
            }
            var name = ReadString(root, "name", NamePattern)
                ?? throw new RenderProfileException("invalid-profile", "A profile needs a name.");
            var parent = ReadString(root, "parent", NamePattern);
            var level = ReadString(root, "qualityLevel", LevelPattern);
            var urpAsset = ReadString(root, "urpAsset", null);
            var values = new Dictionary<string, ProfileValue>(StringComparer.Ordinal);
            foreach (var section in new[] { "quality", "urp" })
            {
                if (!root.TryGetValue(section, out var rawSection))
                {
                    continue;
                }
                if (rawSection is not Dictionary<string, object?> map)
                {
                    throw new RenderProfileException("invalid-profile", "Section '" + section + "' must be an object.");
                }
                foreach (var pair in map)
                {
                    if (!KeyPattern.IsMatch(pair.Key))
                    {
                        throw new RenderProfileException("invalid-profile", "Invalid field name in '" + section + "'.");
                    }
                    var flat = section + "." + pair.Key;
                    values[flat] = ProfileValue.FromJson(flat, pair.Value);
                }
            }
            return new Raw(name, parent, level, urpAsset, values);
        }

        private static string? ReadString(Dictionary<string, object?> root, string key, Regex? pattern)
        {
            if (!root.TryGetValue(key, out var raw))
            {
                return null;
            }
            if (raw is not string text || text.Length == 0 || text.Length > 260 || (pattern is not null && !pattern.IsMatch(text)))
            {
                throw new RenderProfileException("invalid-profile", "Invalid value for '" + key + "'.");
            }
            return text;
        }

        private Profile Resolve(string name)
        {
            var chain = new List<Raw>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            string? current = name;
            while (current is not null)
            {
                if (!_raw.TryGetValue(current, out var raw))
                {
                    throw new RenderProfileException("unknown-parent", "Profile '" + name + "' inherits from unknown profile '" + current + "'.");
                }
                if (!seen.Add(current))
                {
                    throw new RenderProfileException("inheritance-cycle", "Profile '" + name + "' is part of an inheritance cycle.");
                }
                if (chain.Count >= MaxChain)
                {
                    throw new RenderProfileException("inheritance-too-deep", "Profile '" + name + "' has too many ancestors.");
                }
                chain.Add(raw);
                current = raw.Parent;
            }
            string? level = null;
            string? urp = null;
            var values = new SortedDictionary<string, ProfileValue>(StringComparer.Ordinal);
            for (var i = chain.Count - 1; i >= 0; i--)
            {
                level = chain[i].QualityLevel ?? level;
                urp = chain[i].UrpAsset ?? urp;
                foreach (var pair in chain[i].Values)
                {
                    values[pair.Key] = pair.Value;
                }
            }
            return new Profile(name, chain[0].Parent, level, urp, values);
        }

        private sealed class Raw
        {
            public Raw(string name, string? parent, string? qualityLevel, string? urpAsset, Dictionary<string, ProfileValue> values)
            {
                Name = name;
                Parent = parent;
                QualityLevel = qualityLevel;
                UrpAsset = urpAsset;
                Values = values;
            }

            public string Name { get; }

            public string? Parent { get; }

            public string? QualityLevel { get; }

            public string? UrpAsset { get; }

            public Dictionary<string, ProfileValue> Values { get; }
        }
    }

    internal static class Files
    {
        private static readonly UTF8Encoding Strict = new(false, true);

        public static string ReadText(string path, long maxBytes)
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                throw new RenderProfileException("file-missing", "File not found: " + info.Name);
            }
            if (info.Length > maxBytes)
            {
                throw new RenderProfileException("too-large", "File is too large: " + info.Name);
            }
            try
            {
                return Strict.GetString(File.ReadAllBytes(path));
            }
            catch (DecoderFallbackException)
            {
                throw new RenderProfileException("invalid-encoding", "File is not valid UTF-8: " + info.Name);
            }
        }

        public static string Invariant(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }
    }
}
