#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Trysac.UnityRenderProfiles
{
    /// <summary>Minimal JSON reader and writer with size and depth limits.</summary>
    public static class Json
    {
        /// <summary>Default maximum nesting depth.</summary>
        public const int DefaultMaxDepth = 32;

        /// <summary>Maximum accepted JSON text length in characters.</summary>
        public const int MaxTextLength = 1_048_576;

        private static readonly Regex NumberPattern = new(
            @"\A-?(0|[1-9][0-9]*)(\.[0-9]+)?([eE][+-]?[0-9]+)?\z",
            RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(1));

        /// <summary>Parses JSON into null, bool, double, string, List of object or Dictionary of string to object.</summary>
        /// <param name="text">The JSON text.</param>
        /// <param name="maxDepth">Maximum nesting depth.</param>
        /// <returns>The parsed value.</returns>
        /// <exception cref="RenderProfileException">The text is too large, too deep or not valid JSON.</exception>
        public static object? Parse(string text, int maxDepth = DefaultMaxDepth)
        {
#if NET6_0_OR_GREATER
            ArgumentNullException.ThrowIfNull(text);
#else
            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }
#endif
            if (text.Length > MaxTextLength)
            {
                throw new RenderProfileException("too-large", "JSON text exceeds the size limit.");
            }
            var reader = new Reader(text, maxDepth);
            var value = reader.ReadValue(0);
            reader.SkipWhitespace();
            if (!reader.AtEnd)
            {
                throw reader.Fail("trailing content");
            }
            return value;
        }

        /// <summary>Writes a JSON string literal; non-ASCII characters are written as they are.</summary>
        /// <param name="value">The text.</param>
        /// <returns>The quoted literal.</returns>
        public static string Quote(string value)
        {
            var sb = new StringBuilder(value.Length + 2);
            sb.Append('"');
            foreach (var c in value)
            {
                switch (c)
                {
                    case '"':
                        sb.Append("\\\"");
                        break;
                    case '\\':
                        sb.Append("\\\\");
                        break;
                    case '\n':
                        sb.Append("\\n");
                        break;
                    case '\r':
                        sb.Append("\\r");
                        break;
                    case '\t':
                        sb.Append("\\t");
                        break;
                    case '\b':
                        sb.Append("\\b");
                        break;
                    case '\f':
                        sb.Append("\\f");
                        break;
                    default:
                        if (c < ' ')
                        {
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        /// <summary>Formats a number in invariant culture (whole numbers without a fraction).</summary>
        /// <param name="value">A finite number.</param>
        /// <returns>The text form.</returns>
        public static string FormatNumber(double value)
        {
            if (value == Math.Floor(value) && Math.Abs(value) < 1e15)
            {
                return ((long)value).ToString(CultureInfo.InvariantCulture);
            }
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        private sealed class Reader
        {
            private readonly string _text;
            private readonly int _maxDepth;
            private int _pos;

            public Reader(string text, int maxDepth)
            {
                _text = text;
                _maxDepth = maxDepth;
            }

            public bool AtEnd => _pos >= _text.Length;

            public RenderProfileException Fail(string reason)
            {
                return new RenderProfileException("invalid-json", "invalid JSON at offset " + _pos.ToString(CultureInfo.InvariantCulture) + ": " + reason);
            }

            public void SkipWhitespace()
            {
                while (_pos < _text.Length && (_text[_pos] == ' ' || _text[_pos] == '\t' || _text[_pos] == '\n' || _text[_pos] == '\r'))
                {
                    _pos++;
                }
            }

            public object? ReadValue(int depth)
            {
                if (depth > _maxDepth)
                {
                    throw new RenderProfileException("too-deep", "JSON nesting exceeds the depth limit.");
                }
                SkipWhitespace();
                if (AtEnd)
                {
                    throw Fail("unexpected end");
                }
                switch (_text[_pos])
                {
                    case '{':
                        return ReadObject(depth);
                    case '[':
                        return ReadArray(depth);
                    case '"':
                        return ReadString();
                    case 't':
                        ExpectLiteral("true");
                        return true;
                    case 'f':
                        ExpectLiteral("false");
                        return false;
                    case 'n':
                        ExpectLiteral("null");
                        return null;
                    default:
                        return ReadNumber();
                }
            }

            private bool Peek(char c)
            {
                return _pos < _text.Length && _text[_pos] == c;
            }

            private void ExpectLiteral(string literal)
            {
                if (string.CompareOrdinal(_text, _pos, literal, 0, literal.Length) != 0)
                {
                    throw Fail("bad literal");
                }
                _pos += literal.Length;
            }

            private Dictionary<string, object?> ReadObject(int depth)
            {
                _pos++;
                var result = new Dictionary<string, object?>(StringComparer.Ordinal);
                SkipWhitespace();
                if (Peek('}'))
                {
                    _pos++;
                    return result;
                }
                while (true)
                {
                    SkipWhitespace();
                    if (!Peek('"'))
                    {
                        throw Fail("expected a key");
                    }
                    var key = ReadString();
                    SkipWhitespace();
                    if (!Peek(':'))
                    {
                        throw Fail("expected ':'");
                    }
                    _pos++;
                    var value = ReadValue(depth + 1);
                    if (!result.TryAdd(key, value))
                    {
                        throw new RenderProfileException("duplicate-key", "A JSON object repeats a key.");
                    }
                    SkipWhitespace();
                    if (Peek(','))
                    {
                        _pos++;
                        continue;
                    }
                    if (Peek('}'))
                    {
                        _pos++;
                        return result;
                    }
                    throw Fail("expected ',' or '}'");
                }
            }

            private List<object?> ReadArray(int depth)
            {
                _pos++;
                var result = new List<object?>();
                SkipWhitespace();
                if (Peek(']'))
                {
                    _pos++;
                    return result;
                }
                while (true)
                {
                    result.Add(ReadValue(depth + 1));
                    SkipWhitespace();
                    if (Peek(','))
                    {
                        _pos++;
                        continue;
                    }
                    if (Peek(']'))
                    {
                        _pos++;
                        return result;
                    }
                    throw Fail("expected ',' or ']'");
                }
            }

            private string ReadString()
            {
                _pos++;
                var sb = new StringBuilder();
                while (true)
                {
                    if (AtEnd)
                    {
                        throw Fail("unterminated string");
                    }
                    var c = _text[_pos++];
                    if (c == '"')
                    {
                        return sb.ToString();
                    }
                    if (c < ' ')
                    {
                        throw Fail("control character in string");
                    }
                    if (c != '\\')
                    {
                        sb.Append(c);
                        continue;
                    }
                    if (AtEnd)
                    {
                        throw Fail("unterminated escape");
                    }
                    var e = _text[_pos++];
                    switch (e)
                    {
                        case '"':
                            sb.Append('"');
                            break;
                        case '\\':
                            sb.Append('\\');
                            break;
                        case '/':
                            sb.Append('/');
                            break;
                        case 'b':
                            sb.Append('\b');
                            break;
                        case 'f':
                            sb.Append('\f');
                            break;
                        case 'n':
                            sb.Append('\n');
                            break;
                        case 'r':
                            sb.Append('\r');
                            break;
                        case 't':
                            sb.Append('\t');
                            break;
                        case 'u':
                            sb.Append(ReadHex4());
                            break;
                        default:
                            throw Fail("bad escape");
                    }
                }
            }

            private char ReadHex4()
            {
                if (_pos + 4 > _text.Length
                    || !int.TryParse(_text.AsSpan(_pos, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code))
                {
                    throw Fail("bad unicode escape");
                }
                _pos += 4;
                return (char)code;
            }

            private double ReadNumber()
            {
                var start = _pos;
                while (_pos < _text.Length && "+-.eE0123456789".Contains(_text[_pos]))
                {
                    _pos++;
                }
                var token = _text.Substring(start, _pos - start);
                if (!NumberPattern.IsMatch(token)
                    || !double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                    || double.IsInfinity(number))
                {
                    _pos = start;
                    throw Fail("bad value");
                }
                return number;
            }
        }
    }
}
