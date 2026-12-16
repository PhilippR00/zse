using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ZSE.Core.Simulation
{
    /// <summary>
    /// Minimal RFC 8259 JSON parser and deterministic writer for zero-dependency Core.Simulation serialization.
    /// </summary>
    internal static class SimpleJsonCodec
    {
        private const int MaxNestingDepth = 64;

        public static bool TryParseObject(string json, out Dictionary<string, object> result, out string error)
        {
            result = null;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(json))
            {
                error = "Input is empty.";
                return false;
            }

            var parser = new Parser(json);
            if (!parser.TryParseRoot(out object root, out error))
            {
                return false;
            }

            if (!(root is Dictionary<string, object> obj))
            {
                error = "Expected JSON object at root.";
                return false;
            }

            result = obj;
            return true;
        }

        public static bool TryGetString(Dictionary<string, object> obj, string key, out string value)
        {
            value = string.Empty;
            if (obj != null && obj.TryGetValue(key, out object raw) && raw is string s)
            {
                value = s;
                return true;
            }

            return false;
        }

        public static bool TryGetBool(Dictionary<string, object> obj, string key, out bool value)
        {
            value = false;
            if (obj != null && obj.TryGetValue(key, out object raw) && raw is bool b)
            {
                value = b;
                return true;
            }

            return false;
        }

        public static bool TryGetInt(Dictionary<string, object> obj, string key, out int value)
        {
            value = 0;
            if (obj == null || !obj.TryGetValue(key, out object raw) || raw == null)
            {
                return false;
            }

            if (raw is long l)
            {
                if (l < int.MinValue || l > int.MaxValue)
                {
                    return false;
                }

                value = (int)l;
                return true;
            }

            if (raw is double d && !double.IsNaN(d) && !double.IsInfinity(d) && d >= int.MinValue && d <= int.MaxValue)
            {
                value = (int)Math.Round(d, MidpointRounding.AwayFromZero);
                return true;
            }

            return false;
        }

        public static bool TryGetFloat(Dictionary<string, object> obj, string key, out float value)
        {
            value = 0f;
            if (obj == null || !obj.TryGetValue(key, out object raw) || raw == null)
            {
                return false;
            }

            if (raw is double d && !double.IsNaN(d) && !double.IsInfinity(d))
            {
                value = (float)d;
                return true;
            }

            if (raw is long l)
            {
                value = l;
                return true;
            }

            return false;
        }

        public static bool TryGetObject(Dictionary<string, object> obj, string key, out Dictionary<string, object> value)
        {
            value = null;
            if (obj != null && obj.TryGetValue(key, out object raw) && raw is Dictionary<string, object> nested)
            {
                value = nested;
                return true;
            }

            return false;
        }

        public static bool TryGetArray(Dictionary<string, object> obj, string key, out List<object> value)
        {
            value = null;
            if (obj != null && obj.TryGetValue(key, out object raw) && raw is List<object> arr)
            {
                value = arr;
                return true;
            }

            return false;
        }

        public static void WriteIndent(StringBuilder sb, int indentLevel)
        {
            for (int i = 0; i < indentLevel; i++)
            {
                sb.Append("  ");
            }
        }

        public static void WriteStringProperty(StringBuilder sb, string key, string value, int indentLevel, bool trailingComma)
        {
            WriteIndent(sb, indentLevel);
            sb.Append('"');
            AppendEscaped(sb, key);
            sb.Append("\": \"");
            AppendEscaped(sb, value ?? string.Empty);
            sb.Append('"');
            if (trailingComma)
            {
                sb.Append(',');
            }

            sb.Append('\n');
        }

        public static void WriteIntProperty(StringBuilder sb, string key, int value, int indentLevel, bool trailingComma)
        {
            WriteIndent(sb, indentLevel);
            sb.Append('"');
            AppendEscaped(sb, key);
            sb.Append("\": ");
            sb.Append(value.ToString(CultureInfo.InvariantCulture));
            if (trailingComma)
            {
                sb.Append(',');
            }

            sb.Append('\n');
        }

        public static void WriteBoolProperty(StringBuilder sb, string key, bool value, int indentLevel, bool trailingComma)
        {
            WriteIndent(sb, indentLevel);
            sb.Append('"');
            AppendEscaped(sb, key);
            sb.Append("\": ");
            sb.Append(value ? "true" : "false");
            if (trailingComma)
            {
                sb.Append(',');
            }

            sb.Append('\n');
        }

        public static void AppendEscaped(StringBuilder sb, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return;
            }

            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '"':
                        sb.Append("\\\"");
                        break;
                    case '\\':
                        sb.Append("\\\\");
                        break;
                    case '\b':
                        sb.Append("\\b");
                        break;
                    case '\f':
                        sb.Append("\\f");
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
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u");
                            sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }

                        break;
                }
            }
        }

        private sealed class Parser
        {
            private readonly string _text;
            private int _pos;

            public Parser(string text)
            {
                _text = text;
                _pos = 0;
            }

            public bool TryParseRoot(out object value, out string error)
            {
                value = null;
                error = string.Empty;

                // Strip UTF-8 BOM if present
                if (_text.Length > 0 && _text[0] == '\uFEFF')
                {
                    _pos = 1;
                }

                SkipWhitespace();
                if (!TryParseValue(0, out value, out error))
                {
                    return false;
                }

                SkipWhitespace();
                if (_pos < _text.Length)
                {
                    error = string.Format(CultureInfo.InvariantCulture, "Unexpected trailing character '{0}' at position {1}.", _text[_pos], _pos);
                    return false;
                }

                return true;
            }

            private bool TryParseValue(int depth, out object value, out string error)
            {
                value = null;
                error = string.Empty;

                if (depth > MaxNestingDepth)
                {
                    error = "JSON nesting depth exceeded.";
                    return false;
                }

                SkipWhitespace();
                if (_pos >= _text.Length)
                {
                    error = "Unexpected end of JSON input.";
                    return false;
                }

                char c = _text[_pos];
                switch (c)
                {
                    case '{':
                        return TryParseObject(depth + 1, out value, out error);
                    case '[':
                        return TryParseArray(depth + 1, out value, out error);
                    case '"':
                        if (TryParseString(out string str, out error))
                        {
                            value = str;
                            return true;
                        }

                        return false;
                    case 't':
                        return TryParseLiteral("true", true, out value, out error);
                    case 'f':
                        return TryParseLiteral("false", false, out value, out error);
                    case 'n':
                        return TryParseLiteral("null", null, out value, out error);
                    default:
                        if (c == '-' || (c >= '0' && c <= '9'))
                        {
                            return TryParseNumber(out value, out error);
                        }

                        error = string.Format(CultureInfo.InvariantCulture, "Unexpected character '{0}' at position {1}.", c, _pos);
                        return false;
                }
            }

            private bool TryParseObject(int depth, out object value, out string error)
            {
                value = null;
                error = string.Empty;

                _pos++; // '{'
                SkipWhitespace();

                var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                if (_pos < _text.Length && _text[_pos] == '}')
                {
                    _pos++;
                    value = dict;
                    return true;
                }

                while (true)
                {
                    SkipWhitespace();
                    if (_pos >= _text.Length || _text[_pos] != '"')
                    {
                        error = string.Format(CultureInfo.InvariantCulture, "Expected object property key at position {0}.", _pos);
                        return false;
                    }

                    if (!TryParseString(out string key, out error))
                    {
                        return false;
                    }

                    SkipWhitespace();
                    if (_pos >= _text.Length || _text[_pos] != ':')
                    {
                        error = string.Format(CultureInfo.InvariantCulture, "Expected ':' after property key '{0}' at position {1}.", key, _pos);
                        return false;
                    }

                    _pos++; // ':'
                    if (!TryParseValue(depth, out object propValue, out error))
                    {
                        return false;
                    }

                    dict[key] = propValue;

                    SkipWhitespace();
                    if (_pos >= _text.Length)
                    {
                        error = "Unterminated JSON object.";
                        return false;
                    }

                    if (_text[_pos] == '}')
                    {
                        _pos++;
                        value = dict;
                        return true;
                    }

                    if (_text[_pos] != ',')
                    {
                        error = string.Format(CultureInfo.InvariantCulture, "Expected ',' or '}}' at position {0}.", _pos);
                        return false;
                    }

                    _pos++; // ','
                }
            }

            private bool TryParseArray(int depth, out object value, out string error)
            {
                value = null;
                error = string.Empty;

                _pos++; // '['
                SkipWhitespace();

                var list = new List<object>();
                if (_pos < _text.Length && _text[_pos] == ']')
                {
                    _pos++;
                    value = list;
                    return true;
                }

                while (true)
                {
                    if (!TryParseValue(depth, out object elem, out error))
                    {
                        return false;
                    }

                    list.Add(elem);

                    SkipWhitespace();
                    if (_pos >= _text.Length)
                    {
                        error = "Unterminated JSON array.";
                        return false;
                    }

                    if (_text[_pos] == ']')
                    {
                        _pos++;
                        value = list;
                        return true;
                    }

                    if (_text[_pos] != ',')
                    {
                        error = string.Format(CultureInfo.InvariantCulture, "Expected ',' or ']' at position {0}.", _pos);
                        return false;
                    }

                    _pos++; // ','
                }
            }

            private bool TryParseString(out string value, out string error)
            {
                value = string.Empty;
                error = string.Empty;

                _pos++; // opening '"'
                var sb = new StringBuilder();

                while (_pos < _text.Length)
                {
                    char c = _text[_pos++];
                    if (c == '"')
                    {
                        value = sb.ToString();
                        return true;
                    }

                    if (c < 0x20)
                    {
                        error = string.Format(CultureInfo.InvariantCulture, "Unescaped control character in string at position {0}.", _pos - 1);
                        return false;
                    }

                    if (c == '\\')
                    {
                        if (_pos >= _text.Length)
                        {
                            error = "Unterminated escape sequence in string.";
                            return false;
                        }

                        char esc = _text[_pos++];
                        switch (esc)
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
                                if (_pos + 4 > _text.Length)
                                {
                                    error = "Incomplete unicode escape sequence in string.";
                                    return false;
                                }

                                string hex = _text.Substring(_pos, 4);
                                if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int codeUnit))
                                {
                                    error = string.Format(CultureInfo.InvariantCulture, "Invalid unicode escape '\\u{0}'.", hex);
                                    return false;
                                }

                                sb.Append((char)codeUnit);
                                _pos += 4;
                                break;
                            default:
                                error = string.Format(CultureInfo.InvariantCulture, "Invalid escape character '\\{0}' at position {1}.", esc, _pos - 1);
                                return false;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }

                error = "Unterminated JSON string.";
                return false;
            }

            private bool TryParseLiteral(string literal, object literalValue, out object value, out string error)
            {
                value = null;
                error = string.Empty;

                if (_pos + literal.Length > _text.Length ||
                    string.Compare(_text, _pos, literal, 0, literal.Length, StringComparison.Ordinal) != 0)
                {
                    error = string.Format(CultureInfo.InvariantCulture, "Invalid token at position {0}.", _pos);
                    return false;
                }

                _pos += literal.Length;
                value = literalValue;
                return true;
            }

            private bool TryParseNumber(out object value, out string error)
            {
                value = null;
                error = string.Empty;

                int start = _pos;
                bool isFloat = false;

                if (_text[_pos] == '-')
                {
                    _pos++;
                }

                if (_pos >= _text.Length || _text[_pos] < '0' || _text[_pos] > '9')
                {
                    error = string.Format(CultureInfo.InvariantCulture, "Invalid number at position {0}.", start);
                    return false;
                }

                if (_text[_pos] == '0')
                {
                    _pos++;
                }
                else
                {
                    while (_pos < _text.Length && _text[_pos] >= '0' && _text[_pos] <= '9')
                    {
                        _pos++;
                    }
                }

                if (_pos < _text.Length && _text[_pos] == '.')
                {
                    isFloat = true;
                    _pos++;
                    if (_pos >= _text.Length || _text[_pos] < '0' || _text[_pos] > '9')
                    {
                        error = string.Format(CultureInfo.InvariantCulture, "Invalid fractional number at position {0}.", start);
                        return false;
                    }

                    while (_pos < _text.Length && _text[_pos] >= '0' && _text[_pos] <= '9')
                    {
                        _pos++;
                    }
                }

                if (_pos < _text.Length && (_text[_pos] == 'e' || _text[_pos] == 'E'))
                {
                    isFloat = true;
                    _pos++;
                    if (_pos < _text.Length && (_text[_pos] == '+' || _text[_pos] == '-'))
                    {
                        _pos++;
                    }

                    if (_pos >= _text.Length || _text[_pos] < '0' || _text[_pos] > '9')
                    {
                        error = string.Format(CultureInfo.InvariantCulture, "Invalid exponent in number at position {0}.", start);
                        return false;
                    }

                    while (_pos < _text.Length && _text[_pos] >= '0' && _text[_pos] <= '9')
                    {
                        _pos++;
                    }
                }

                string raw = _text.Substring(start, _pos - start);
                if (!isFloat && long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long longVal))
                {
                    value = longVal;
                    return true;
                }

                if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double doubleVal) &&
                    !double.IsNaN(doubleVal) && !double.IsInfinity(doubleVal))
                {
                    value = doubleVal;
                    return true;
                }

                error = string.Format(CultureInfo.InvariantCulture, "Failed to parse number '{0}' at position {1}.", raw, start);
                return false;
            }

            private void SkipWhitespace()
            {
                while (_pos < _text.Length)
                {
                    char c = _text[_pos];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n')
                    {
                        _pos++;
                    }
                    else
                    {
                        break;
                    }
                }
            }
        }
    }
}
