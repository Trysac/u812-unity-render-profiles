#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Trysac.UnityRenderProfiles
{
    /// <summary>SHA-256 helpers and the canonical byte form of a C2 values list.</summary>
    public static class Checksum
    {
        private static readonly UTF8Encoding Utf8 = new(false);

        /// <summary>Hashes bytes with SHA-256.</summary>
        /// <param name="data">The bytes.</param>
        /// <returns>The lower-case hexadecimal digest.</returns>
        public static string Sha256Hex(byte[] data)
        {
#if NET5_0_OR_GREATER
            var hash = SHA256.HashData(data);
#else
            byte[] hash;
            using (var sha = SHA256.Create())
            {
                hash = sha.ComputeHash(data);
            }
#endif
            var sb = new StringBuilder(hash.Length * 2);
            foreach (var b in hash)
            {
                sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        /// <summary>Hashes the UTF-8 bytes of a text with SHA-256.</summary>
        /// <param name="text">The text.</param>
        /// <returns>The lower-case hexadecimal digest.</returns>
        public static string Sha256Hex(string text)
        {
            return Sha256Hex(Utf8.GetBytes(text));
        }

        /// <summary>
        /// Writes the canonical form: values sorted by name (ordinal), compact JSON without spaces, entry keys in the order
        /// name then value, non-ASCII characters unescaped, numbers in invariant culture.
        /// </summary>
        /// <param name="values">The values.</param>
        /// <returns>The canonical JSON text.</returns>
        public static string CanonicalValues(IEnumerable<ProfileValue> values)
        {
            var sb = new StringBuilder("[");
            var first = true;
            foreach (var value in Sort(values))
            {
                if (!first)
                {
                    sb.Append(',');
                }
                first = false;
                sb.Append(value.EntryJson());
            }
            return sb.Append(']').ToString();
        }

        /// <summary>Computes values_sha256: the SHA-256 of the UTF-8 canonical form.</summary>
        /// <param name="values">The values.</param>
        /// <returns>The lower-case hexadecimal digest.</returns>
        public static string ValuesSha256(IEnumerable<ProfileValue> values)
        {
            return Sha256Hex(CanonicalValues(values));
        }

        internal static List<ProfileValue> Sort(IEnumerable<ProfileValue> values)
        {
            var sorted = values.ToList();
            sorted.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            for (var i = 1; i < sorted.Count; i++)
            {
                if (string.Equals(sorted[i].Name, sorted[i - 1].Name, StringComparison.Ordinal))
                {
                    throw new RenderProfileException("duplicate-value", "Value '" + sorted[i].Name + "' appears twice.");
                }
            }
            return sorted;
        }
    }

    /// <summary>Contract C2 active-render-profile.v1 record.</summary>
    public sealed class C2Record
    {
        /// <summary>Maximum number of values in a record.</summary>
        public const int MaxValues = 1000;

        private static readonly Regex Sha = new(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        private static readonly Regex Stamp = new(
            @"\A[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]+)?(Z|[+-][0-9]{2}:[0-9]{2})\z",
            RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(1));

        /// <summary>Creates and validates a record; values_sha256 is computed.</summary>
        /// <param name="name">Profile name.</param>
        /// <param name="engine">"unity" or "unreal".</param>
        /// <param name="platform">Platform name.</param>
        /// <param name="values">Measured values.</param>
        /// <param name="appliedAt">RFC 3339 date-time.</param>
        /// <param name="source">Where the record comes from.</param>
        public C2Record(string name, string engine, string platform, IEnumerable<ProfileValue> values, string appliedAt, string source)
        {
            Require(name, "name");
            Require(platform, "platform");
            Require(source, "source");
            if (engine != "unity" && engine != "unreal")
            {
                throw new RenderProfileException("invalid-record", "engine must be unity or unreal.");
            }
            if (!Stamp.IsMatch(appliedAt ?? string.Empty)
                || !DateTimeOffset.TryParse(appliedAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                throw new RenderProfileException("invalid-record", "applied_at must be an RFC 3339 date-time.");
            }
            var sorted = Checksum.Sort(values);
            if (sorted.Count > MaxValues)
            {
                throw new RenderProfileException("invalid-record", "A record holds too many values.");
            }
            Name = name;
            Engine = engine;
            Platform = platform;
            Values = sorted;
            AppliedAt = appliedAt!;
            Source = source;
            ValuesSha256 = Checksum.ValuesSha256(sorted);
        }

        /// <summary>Gets the required keys in output order.</summary>
        public static IReadOnlyList<string> RequiredKeys { get; } = new[] { "name", "engine", "platform", "values", "values_sha256", "applied_at", "source" };

        /// <summary>Gets the profile name.</summary>
        public string Name { get; }

        /// <summary>Gets the engine.</summary>
        public string Engine { get; }

        /// <summary>Gets the platform.</summary>
        public string Platform { get; }

        /// <summary>Gets the values sorted by name.</summary>
        public IReadOnlyList<ProfileValue> Values { get; }

        /// <summary>Gets the SHA-256 of the canonical values form.</summary>
        public string ValuesSha256 { get; }

        /// <summary>Gets the date-time text.</summary>
        public string AppliedAt { get; }

        /// <summary>Gets the source.</summary>
        public string Source { get; }

        /// <summary>Parses and validates a record (exact key set, types, checksum).</summary>
        /// <param name="text">The JSON text.</param>
        /// <returns>The record.</returns>
        /// <exception cref="RenderProfileException">Code "invalid-record" or "checksum-mismatch".</exception>
        public static C2Record Parse(string text)
        {
            if (Json.Parse(text) is not Dictionary<string, object?> root)
            {
                throw Invalid("A C2 record must be a JSON object.");
            }
            if (root.Count != RequiredKeys.Count)
            {
                throw Invalid("A C2 record must hold exactly its seven keys.");
            }
            foreach (var key in RequiredKeys)
            {
                if (!root.ContainsKey(key))
                {
                    throw Invalid("Missing key: " + key);
                }
            }
            if (root["values"] is not List<object?> list)
            {
                throw Invalid("values must be an array.");
            }
            var values = new List<ProfileValue>();
            foreach (var item in list)
            {
                if (item is not Dictionary<string, object?> entry
                    || entry.Count != 2
                    || !entry.TryGetValue("name", out var entryName)
                    || entryName is not string valueName
                    || !entry.TryGetValue("value", out var entryValue))
                {
                    throw Invalid("Each value needs exactly a name and a value.");
                }
                values.Add(ProfileValue.FromJson(valueName, entryValue));
            }
            var sha = Text(root, "values_sha256");
            if (!Sha.IsMatch(sha))
            {
                throw Invalid("values_sha256 must be 64 lower-case hex digits.");
            }
            var record = new C2Record(Text(root, "name"), Text(root, "engine"), Text(root, "platform"), values, Text(root, "applied_at"), Text(root, "source"));
            if (!string.Equals(record.ValuesSha256, sha, StringComparison.Ordinal))
            {
                throw new RenderProfileException("checksum-mismatch", "values_sha256 does not match the values.");
            }
            return record;
        }

        /// <summary>Finds a value by name.</summary>
        /// <param name="name">The value name.</param>
        /// <returns>The value, or null when it was not measured.</returns>
        public ProfileValue? Find(string name)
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

        /// <summary>Writes the compact JSON form in schema key order.</summary>
        /// <returns>The JSON text.</returns>
        public string ToJson()
        {
            return "{\"name\":" + Json.Quote(Name)
                + ",\"engine\":" + Json.Quote(Engine)
                + ",\"platform\":" + Json.Quote(Platform)
                + ",\"values\":" + Checksum.CanonicalValues(Values)
                + ",\"values_sha256\":" + Json.Quote(ValuesSha256)
                + ",\"applied_at\":" + Json.Quote(AppliedAt)
                + ",\"source\":" + Json.Quote(Source) + "}";
        }

        private static string Text(Dictionary<string, object?> root, string key)
        {
            return root[key] as string ?? throw Invalid(key + " must be a string.");
        }

        private static void Require(string? text, string field)
        {
            if (string.IsNullOrEmpty(text) || text!.Length > 200)
            {
                throw Invalid(field + " must have 1 to 200 characters.");
            }
        }

        private static RenderProfileException Invalid(string message)
        {
            return new RenderProfileException("invalid-record", message);
        }
    }
}
