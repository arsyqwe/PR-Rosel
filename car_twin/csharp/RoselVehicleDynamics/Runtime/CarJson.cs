using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Rosel.VehicleDynamics
{
    /// <summary>Just enough JSON for the car files: objects, number arrays, numbers and strings.</summary>
    static class CarJson
    {
        public static void Fill(object target, string text)
        {
            int i = 0;
            if (text.Length > 0 && text[0] == '\uFEFF') i++;
            ReadObject(target, text, ref i);
        }

        static void ReadObject(object target, string t, ref int i)
        {
            Expect(t, ref i, '{');
            if (Peek(t, ref i) == '}') { i++; return; }
            while (true)
            {
                Peek(t, ref i);
                string key = ReadString(t, ref i);
                Expect(t, ref i, ':');
                char c = Peek(t, ref i);
                if (key.StartsWith("_", StringComparison.Ordinal))
                {
                    if (c != '"') throw Error("comment entries must be text", i);
                    ReadString(t, ref i);
                }
                else
                {
                    var field = target.GetType().GetField(key);
                    if (field == null || field.IsLiteral) throw Error($"unknown entry '{key}'", i);
                    if (c == '{')
                    {
                        object child = Activator.CreateInstance(field.FieldType);
                        ReadObject(child, t, ref i);
                        field.SetValue(target, child);
                    }
                    else if (c == '[') field.SetValue(target, ReadNumbers(t, ref i));
                    else if (c == '"') field.SetValue(target, ReadString(t, ref i));
                    else field.SetValue(target, ReadNumber(t, ref i));
                }
                c = Peek(t, ref i);
                i++;
                if (c == '}') return;
                if (c != ',') throw Error("expected ',' or '}'", i);
            }
        }

        static double[] ReadNumbers(string t, ref int i)
        {
            var list = new List<double>();
            Expect(t, ref i, '[');
            while (true)
            {
                list.Add(ReadNumber(t, ref i));
                char c = Peek(t, ref i);
                i++;
                if (c == ']') return list.ToArray();
                if (c != ',') throw Error("expected ',' or ']'", i);
            }
        }

        static double ReadNumber(string t, ref int i)
        {
            Peek(t, ref i);
            int start = i;
            while (i < t.Length && "+-.0123456789eE".IndexOf(t[i]) >= 0) i++;
            if (!double.TryParse(t.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                throw Error("expected a number", start);
            return v;
        }

        static string ReadString(string t, ref int i)
        {
            Expect(t, ref i, '"');
            var sb = new StringBuilder();
            while (i < t.Length && t[i] != '"')
            {
                if (t[i] == '\\') i++;
                if (i < t.Length) sb.Append(t[i++]);
            }
            Expect(t, ref i, '"');
            return sb.ToString();
        }

        static char Peek(string t, ref int i)
        {
            while (i < t.Length && char.IsWhiteSpace(t[i])) i++;
            if (i >= t.Length) throw Error("unexpected end of file", i);
            return t[i];
        }

        static void Expect(string t, ref int i, char c)
        {
            if (Peek(t, ref i) != c) throw Error($"expected '{c}'", i);
            i++;
        }

        static FormatException Error(string what, int i) => new FormatException($"Car file, character {i}: {what}");
    }
}
