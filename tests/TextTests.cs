using Xunit;

namespace Trysac.UnityRenderProfiles.Tests;

/// <summary>Tests of the JSON reader and writer.</summary>
public sealed class JsonTests
{
    [Fact]
    public void ParsesNestedValues()
    {
        var root = Assert.IsType<Dictionary<string, object?>>(Json.Parse("{\"a\":[1,true,null,\"x\\u00e9\\n\"],\"b\":{\"c\":-1.5e1}}"));
        var list = Assert.IsType<List<object?>>(root["a"]);
        Assert.Equal(1.0, (double)list[0]!);
        Assert.Equal(true, list[1]);
        Assert.Null(list[2]);
        Assert.Equal("x\u00e9\n", list[3]);
        var inner = Assert.IsType<Dictionary<string, object?>>(root["b"]);
        Assert.Equal(-15.0, (double)inner["c"]!);
    }

    [Fact]
    public void ParsesEmptyContainersAndEscapes()
    {
        Assert.Empty(Assert.IsType<List<object?>>(Json.Parse(" [ ] ")));
        Assert.Empty(Assert.IsType<Dictionary<string, object?>>(Json.Parse("{}")));
        Assert.Equal("\"\\/\b\f\r\t", Json.Parse("\"\\\"\\\\\\/\\b\\f\\r\\t\""));
        Assert.False((bool)Json.Parse("false")!);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[1,")]
    [InlineData("[1,]")]
    [InlineData("{\"a\" 1}")]
    [InlineData("{1:2}")]
    [InlineData("\"abc")]
    [InlineData("\"\\q\"")]
    [InlineData("\"\\u12\"")]
    [InlineData("\"\\")]
    [InlineData("01")]
    [InlineData("1.")]
    [InlineData("-")]
    [InlineData("1e999")]
    [InlineData("nul")]
    [InlineData("tru")]
    [InlineData("[1 2]")]
    [InlineData("{\"a\":1 \"b\":2}")]
    [InlineData("1 2")]
    [InlineData("\"a\tb\"")]
    public void RejectsInvalidJson(string text)
    {
        var error = Assert.Throws<RenderProfileException>(() => Json.Parse(text));
        Assert.Equal("invalid-json", error.Code);
    }

    [Fact]
    public void EnforcesLimits()
    {
        var deep = new string('[', 40) + new string(']', 40);
        Assert.Equal("too-deep", Assert.Throws<RenderProfileException>(() => Json.Parse(deep)).Code);
        Assert.Equal("duplicate-key", Assert.Throws<RenderProfileException>(() => Json.Parse("{\"a\":1,\"a\":2}")).Code);
        var huge = new string(' ', Json.MaxTextLength + 1);
        Assert.Equal("too-large", Assert.Throws<RenderProfileException>(() => Json.Parse(huge)).Code);
        Assert.Throws<ArgumentNullException>(() => Json.Parse(null!));
    }

    [Fact]
    public void ErrorMessagesAreShort()
    {
        var error = new RenderProfileException("x", new string('a', 500));
        Assert.Equal(200, error.Message.Length);
        Assert.Equal("error", new RenderProfileException().Code);
        Assert.Equal("error", new RenderProfileException("m").Code);
        var inner = new InvalidOperationException("cause");
        Assert.Same(inner, new RenderProfileException("m", inner).InnerException);
    }

    [Fact]
    public void QuoteKeepsNonAsciiAndEscapesControls()
    {
        Assert.Equal("\"a\\\"b\\\\c\\n\\r\\t\\b\\f\\u0001\u00e9\"", Json.Quote("a\"b\\c\n\r\t\b\f\u0001\u00e9"));
    }

    [Fact]
    public void FormatsNumbersInInvariantCulture()
    {
        Assert.Equal("150", Json.FormatNumber(150.0));
        Assert.Equal("1.5", Json.FormatNumber(1.5));
        Assert.Equal("0", Json.FormatNumber(-0.0));
        Assert.Equal("0.1", Json.FormatNumber(0.1));
        Assert.Equal("1E+20", Json.FormatNumber(1e20));
    }
}
