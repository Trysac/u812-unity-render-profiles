using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace Trysac.UnityRenderProfiles.Tests;

/// <summary>Tests of the canonical hash and the C2 record.</summary>
public sealed class C2Tests
{
    private static readonly string[] Unused = Array.Empty<string>();

    private static List<ProfileValue> Sample()
    {
        return new List<ProfileValue>
        {
            new("\u00e9", 1.5),
            new("b", true),
            new("a", "x\""),
        };
    }

    private static string ValidJson()
    {
        return new C2Record("high", "unity", "StandaloneLinux64", Sample(), "2025-01-01T00:00:00Z", "runtime").ToJson();
    }

    private static string SchemaPath([CallerFilePath] string here = "")
    {
        return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "docs", "c2-active-render-profile.v1.schema.json"));
    }

    [Fact]
    public void HashesMatchPublishedVectors()
    {
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", Checksum.Sha256Hex("abc"));
        Assert.Equal("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", Checksum.Sha256Hex(Array.Empty<byte>()));
    }

    [Fact]
    public void CanonicalFormIsFixedAndSortedOrdinalWithNonAscii()
    {
        var expected = "[{\"name\":\"a\",\"value\":\"x\\\"\"},{\"name\":\"b\",\"value\":true},{\"name\":\"\u00e9\",\"value\":1.5}]";
        Assert.Equal(expected, Checksum.CanonicalValues(Sample()));
        var oracle = Convert.ToHexString(SHA256.HashData(new UTF8Encoding(false).GetBytes(expected))).ToLowerInvariant();
        Assert.Equal(oracle, Checksum.ValuesSha256(Sample()));
    }

    [Fact]
    public void DuplicateValueNamesAreRejected()
    {
        var values = new List<ProfileValue> { new("a", 1.0), new("a", 2.0) };
        Assert.Equal("duplicate-value", Assert.Throws<RenderProfileException>(() => Checksum.CanonicalValues(values)).Code);
    }

    [Fact]
    public void ValueValidation()
    {
        Assert.Equal("invalid-value", Assert.Throws<RenderProfileException>(() => new ProfileValue("", 1.0)).Code);
        Assert.Equal("invalid-value", Assert.Throws<RenderProfileException>(() => new ProfileValue("a", double.NaN)).Code);
        Assert.Equal("invalid-value", Assert.Throws<RenderProfileException>(() => new ProfileValue("a", new object())).Code);
        Assert.Equal("invalid-value", Assert.Throws<RenderProfileException>(() => ProfileValue.FromJson("a", null)).Code);
        Assert.Equal(ValueKind.Number, new ProfileValue("a", 3).Kind);
        Assert.Equal(ValueKind.Number, new ProfileValue("a", 3L).Kind);
        Assert.True(new ProfileValue("a", 3).Equals((object)new ProfileValue("a", 3.0)));
        Assert.Equal(new ProfileValue("a", 3).GetHashCode(), new ProfileValue("a", 3.0).GetHashCode());
        Assert.False(new ProfileValue("a", 3).Equals(new ProfileValue("a", "3")));
        Assert.Equal("false", new ProfileValue("a", false).Display());
    }

    [Fact]
    public void RecordRoundTrips()
    {
        var record = C2Record.Parse(ValidJson());
        Assert.Equal("high", record.Name);
        Assert.Equal("unity", record.Engine);
        Assert.Equal("StandaloneLinux64", record.Platform);
        Assert.Equal(3, record.Values.Count);
        Assert.Equal("runtime", record.Source);
        Assert.Equal("2025-01-01T00:00:00Z", record.AppliedAt);
        Assert.Equal(Checksum.ValuesSha256(Sample()), record.ValuesSha256);
        Assert.Equal(ValidJson(), record.ToJson());
        Assert.Null(record.Find("missing"));
        Assert.NotNull(record.Find("b"));
    }

    [Fact]
    public void RecordKeysMatchTheSchemaFile()
    {
        var schema = Assert.IsType<Dictionary<string, object?>>(Json.Parse(File.ReadAllText(SchemaPath())));
        var required = Assert.IsType<List<object?>>(schema["required"]).Select(x => (string)x!).ToList();
        Assert.Equal(C2Record.RequiredKeys.OrderBy(x => x, StringComparer.Ordinal), required.OrderBy(x => x, StringComparer.Ordinal));
        Assert.Equal(false, schema["additionalProperties"]);
    }

    [Theory]
    [InlineData("\"unity\"", "\"godot\"", "invalid-record")]
    [InlineData("2025-01-01T00:00:00Z", "yesterday", "invalid-record")]
    [InlineData("\"source\":\"runtime\"", "\"source\":\"runtime\",\"extra\":1", "invalid-record")]
    [InlineData("\"source\":\"runtime\"", "\"src\":\"runtime\"", "invalid-record")]
    [InlineData("\"values\":[", "\"values\":{\"x\":1},\"old\":[", "invalid-record")]
    [InlineData("{\"name\":\"b\",\"value\":true}", "{\"name\":\"b\",\"value\":true,\"x\":1}", "invalid-record")]
    [InlineData("{\"name\":\"b\",\"value\":true}", "{\"name\":\"b\",\"value\":null}", "invalid-value")]
    public void RejectsInvalidRecords(string from, string to, string code)
    {
        var text = ValidJson().Replace(from, to);
        Assert.NotEqual(ValidJson(), text);
        Assert.Equal(code, Assert.Throws<RenderProfileException>(() => C2Record.Parse(text)).Code);
    }

    [Fact]
    public void RejectsWrongChecksumAndShapes()
    {
        var good = C2Record.Parse(ValidJson()).ValuesSha256;
        Assert.Equal("checksum-mismatch", Assert.Throws<RenderProfileException>(() => C2Record.Parse(ValidJson().Replace(good, new string('0', 64)))).Code);
        Assert.Equal("invalid-record", Assert.Throws<RenderProfileException>(() => C2Record.Parse(ValidJson().Replace(good, "ABC"))).Code);
        Assert.Equal("invalid-record", Assert.Throws<RenderProfileException>(() => C2Record.Parse("[]")).Code);
        Assert.Equal("invalid-record", Assert.Throws<RenderProfileException>(() => C2Record.Parse("{}")).Code);
        Assert.Equal("invalid-record", Assert.Throws<RenderProfileException>(() => C2Record.Parse(ValidJson().Replace("\"name\":\"high\"", "\"name\":7"))).Code);
        Assert.Equal("invalid-record", Assert.Throws<RenderProfileException>(() => new C2Record("", "unity", "p", Unused.Select(x => new ProfileValue(x, 1.0)), "2025-01-01T00:00:00Z", "s")).Code);
    }
}
