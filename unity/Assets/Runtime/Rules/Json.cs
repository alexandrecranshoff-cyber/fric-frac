// Lecteur JSON minimal, sans dépendance : il garde l'ordre des clés comme Godot, ce dont dépendent
// la mise en place (ordre des tables, des élèves) et donc l'identité des parties avec la version Godot.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace FricFrac
{
    /// Objet JSON : dictionnaire qui garde l'ordre d'insertion (jamais de retrait suivi d'ajout).
    public sealed class JObj : Dictionary<string, object>
    {
        public JObj O(string k) => this[k] as JObj;
        public List<object> A(string k) => this[k] as List<object>;
        public int I(string k) => Json.ToInt(this[k]);
        public double D(string k) => Json.ToDouble(this[k]);
        public string S(string k) => Json.ToStr(this[k]);
        public object Get(string k, object fallback = null) => TryGetValue(k, out var v) ? v : fallback;
        public JObj ObjOrEmpty(string k) => TryGetValue(k, out var v) && v is JObj o ? o : new JObj();
    }

    public static class Json
    {
        public static object Parse(string text)
        {
            int i = 0;
            var v = Value(text, ref i);
            Skip(text, ref i);
            if (i != text.Length) throw new FormatException("JSON : texte en trop à " + i);
            return v;
        }

        public static JObj ParseObj(string text) => (JObj)Parse(text);

        /// Écrit une valeur (JObj, listes, nombres, chaînes, booléens) en JSON compact.
        public static string Write(object v)
        {
            var sb = new StringBuilder();
            WriteTo(sb, v);
            return sb.ToString();
        }

        static void WriteTo(StringBuilder sb, object v)
        {
            switch (v)
            {
                case null: sb.Append("null"); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case string s:
                    sb.Append('"');
                    foreach (var c in s)
                    {
                        if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                        else if (c == '\n') sb.Append("\\n");
                        else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                    }
                    sb.Append('"');
                    break;
                case int i: sb.Append(i.ToString(CultureInfo.InvariantCulture)); break;
                case long l: sb.Append(l.ToString(CultureInfo.InvariantCulture)); break;
                case double d: sb.Append(d == Math.Floor(d) && Math.Abs(d) < 1e15 ? ((long)d).ToString(CultureInfo.InvariantCulture) : d.ToString("R", CultureInfo.InvariantCulture)); break;
                case float f: WriteTo(sb, (double)f); break;
                case System.Collections.IDictionary dict:
                    sb.Append('{'); bool first = true;
                    foreach (System.Collections.DictionaryEntry kv in dict)
                    {
                        if (!first) sb.Append(','); first = false;
                        WriteTo(sb, kv.Key.ToString()); sb.Append(':'); WriteTo(sb, kv.Value);
                    }
                    sb.Append('}');
                    break;
                case System.Collections.IEnumerable list:
                    sb.Append('['); bool f1 = true;
                    foreach (var x in list) { if (!f1) sb.Append(','); f1 = false; WriteTo(sb, x); }
                    sb.Append(']');
                    break;
                default: WriteTo(sb, Convert.ToString(v, CultureInfo.InvariantCulture)); break;
            }
        }

        /// int() de GDScript sur un nombre JSON (toujours flottant chez Godot) : troncature.
        public static int ToInt(object v)
        {
            switch (v)
            {
                case int i: return i;
                case long l: return (int)l;
                case double d: return (int)d;
                case bool b: return b ? 1 : 0;
                case string s: return int.Parse(s, CultureInfo.InvariantCulture);
                default: throw new InvalidCastException("Pas un nombre : " + v);
            }
        }

        public static double ToDouble(object v)
        {
            switch (v)
            {
                case int i: return i;
                case long l: return l;
                case double d: return d;
                default: throw new InvalidCastException("Pas un nombre : " + v);
            }
        }

        public static string ToStr(object v)
        {
            switch (v)
            {
                case string s: return s;
                case double d: return d == Math.Floor(d) ? ((long)d).ToString(CultureInfo.InvariantCulture) + ".0" : d.ToString("R", CultureInfo.InvariantCulture);
                case bool b: return b ? "true" : "false";
                case null: return "<null>";
                default: return Convert.ToString(v, CultureInfo.InvariantCulture);
            }
        }

        static void Skip(string t, ref int i)
        {
            while (i < t.Length && char.IsWhiteSpace(t[i])) i++;
        }

        static object Value(string t, ref int i)
        {
            Skip(t, ref i);
            if (i >= t.Length) throw new FormatException("JSON : fin inattendue");
            char c = t[i];
            if (c == '{')
            {
                var o = new JObj(); i++;
                Skip(t, ref i);
                if (t[i] == '}') { i++; return o; }
                while (true)
                {
                    Skip(t, ref i);
                    string k = Str(t, ref i);
                    Skip(t, ref i);
                    if (t[i] != ':') throw new FormatException("JSON : « : » attendu à " + i);
                    i++;
                    o[k] = Value(t, ref i);
                    Skip(t, ref i);
                    if (t[i] == ',') { i++; continue; }
                    if (t[i] == '}') { i++; return o; }
                    throw new FormatException("JSON : « , » ou « } » attendu à " + i);
                }
            }
            if (c == '[')
            {
                var a = new List<object>(); i++;
                Skip(t, ref i);
                if (t[i] == ']') { i++; return a; }
                while (true)
                {
                    a.Add(Value(t, ref i));
                    Skip(t, ref i);
                    if (t[i] == ',') { i++; continue; }
                    if (t[i] == ']') { i++; return a; }
                    throw new FormatException("JSON : « , » ou « ] » attendu à " + i);
                }
            }
            if (c == '"') return Str(t, ref i);
            if (t.Length - i >= 4 && string.CompareOrdinal(t, i, "true", 0, 4) == 0) { i += 4; return true; }
            if (t.Length - i >= 5 && string.CompareOrdinal(t, i, "false", 0, 5) == 0) { i += 5; return false; }
            if (t.Length - i >= 4 && string.CompareOrdinal(t, i, "null", 0, 4) == 0) { i += 4; return null; }
            int s = i;
            while (i < t.Length && "+-0123456789.eE".IndexOf(t[i]) >= 0) i++;
            if (s == i) throw new FormatException("JSON : valeur inattendue à " + i);
            return double.Parse(t.Substring(s, i - s), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        static string Str(string t, ref int i)
        {
            if (t[i] != '"') throw new FormatException("JSON : chaîne attendue à " + i);
            i++;
            var sb = new StringBuilder();
            while (t[i] != '"')
            {
                char c = t[i++];
                if (c != '\\') { sb.Append(c); continue; }
                char e = t[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u': sb.Append((char)Convert.ToInt32(t.Substring(i, 4), 16)); i += 4; break;
                    default: sb.Append(e); break;
                }
            }
            i++;
            return sb.ToString();
        }
    }
}
