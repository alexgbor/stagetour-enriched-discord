using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace StageTourPresence
{
    /// <summary>
    /// The little JSON this app needs: escaping strings for Discord payloads, and reading the
    /// string array the game logs (tokenIds) plus a few top-level fields of Discord replies.
    /// Hand-written so the exe has no dependencies on .NET Framework.
    /// </summary>
    public static class Json
    {
        public static string Quote(string s)
        {
            var sb = new StringBuilder(s.Length + 2);
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        /// <summary>Parses a JSON array of strings, e.g. ["a", "b'c"]. Non-string items are skipped.</summary>
        public static List<string> ParseStringArray(string json)
        {
            var result = new List<string>();
            int i = 0;
            SkipWs(json, ref i);
            if (i >= json.Length || json[i] != '[') return result;
            i++;
            while (i < json.Length)
            {
                SkipWs(json, ref i);
                if (i >= json.Length || json[i] == ']') break;
                if (json[i] == '"')
                {
                    var s = ReadString(json, ref i);
                    if (s == null) break;
                    result.Add(s);
                }
                else
                {
                    while (i < json.Length && json[i] != ',' && json[i] != ']') i++;
                }
                SkipWs(json, ref i);
                if (i < json.Length && json[i] == ',') i++;
            }
            return result;
        }

        /// <summary>
        /// Finds the string value of a top-level-ish field ("key":"value") anywhere in a JSON object.
        /// Good enough for reading "evt", "cmd" and "message" from Discord replies.
        /// </summary>
        public static string FindStringField(string json, string key)
        {
            foreach (var value in FindStringFields(json, key)) return value;
            return null;
        }

        /// <summary>Every string value of fields named <paramref name="key"/>, at any depth, in document order.</summary>
        public static IEnumerable<string> FindStringFields(string json, string key)
        {
            var needle = "\"" + key + "\"";
            int at = json.IndexOf(needle, StringComparison.Ordinal);
            while (at >= 0)
            {
                int i = at + needle.Length;
                SkipWs(json, ref i);
                if (i < json.Length && json[i] == ':')
                {
                    i++;
                    SkipWs(json, ref i);
                    if (i < json.Length && json[i] == '"')
                    {
                        var value = ReadString(json, ref i);
                        if (value != null) yield return value;
                    }
                }
                at = json.IndexOf(needle, at + 1, StringComparison.Ordinal);
            }
        }

        static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        /// <summary>Reads a JSON string starting at the opening quote; leaves i after the closing quote.</summary>
        static string ReadString(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++; // opening quote
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) return null;
                char e = s[i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length) return null;
                        if (!int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                            return null;
                        sb.Append((char)code);
                        i += 4;
                        break;
                    default: sb.Append(e); break;
                }
            }
            return null; // unterminated
        }
    }
}
