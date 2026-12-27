using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Hexabeat.Core;

/// <summary>
/// JSON written in as few characters as will still be plain text. There are no quote marks, colons or spaces:
/// <list type="bullet">
/// <item>An object is <c>{</c>, each key straight before its value, <c>}</c>. An array is <c>[</c>, its values, <c>]</c>, with a comma only between two numbers.</item>
/// <item>A key in <see cref="Keys"/> or a word in <see cref="Words"/> is one letter. Any other is written out between bars: <c>|word|</c>.</item>
/// <item>True is <c>+</c>, false is <c>/</c> and null is <c>~</c>.</item>
/// </list>
/// So <c>{"Q":1,"R":-2,"Kind":"Arrow"}</c> is <c>{q1r-2kA}</c>. It all follows <see cref="Mark"/>, which no JSON starts with.
/// </summary>
public static class CompactJson
{
    /// <summary>The version of the format, for telling it from JSON.</summary>
    public const char Mark = '1';

    // Saves are read by these, so a letter must never change or be used again. Add new ones at will.
    private static readonly Table Keys = new(
        "gGrid", "tBpm", "uBeatUnit", "eEngines", "sSounds", "fEffects", "cCells",
        "qQ", "rR", "kKind", "lLinks", "nEnabled",
        "wWays", "dDir", "hWeight", "vEvery", "oOffset", "iLife", "jSequential", "zRest", "aFill", "yDecay", "xStaysFull",
        "SSound", "pPitch", "bBeats", "WWave", "DDrum",
        "EEnvelope", "FFilter", "mSweeps", "AAttack", "USustain", "RRelease", "MEmpty",
        "TType", "CCutoff", "QResonance", "PSweep", "LFull",
        "HHoldMin", "XHoldMax");

    private static readonly Table Words = new(
        "EEmitter", "AArrow", "KKill", "CCup", "UPause",
        "eE", "fSE", "gSW", "wW", "vNW", "uNE",
        "ttone", "ddrum", "rguitar",
        "SSine", "ZSaw", "BBass", "PClap", "RSnare", "NNoise",
        "aAdsr", "FFilter", "LLowPass", "HHighPass", "IBandPass");

    /// <summary>Words, each given with the letter that stands for it in front.</summary>
    private sealed class Table
    {
        private readonly Dictionary<string, char> _letters;
        private readonly Dictionary<char, string> _words;

        public Table(params string[] entries)
        {
            _letters = entries.ToDictionary(e => e[1..], e => e[0]);
            _words = entries.ToDictionary(e => e[0], e => e[1..]);
        }

        public void Write(string word, StringBuilder to)
        {
            if (_letters.TryGetValue(word, out char letter)) to.Append(letter);
            else to.Append('|').Append(word.Replace("\\", "\\\\").Replace("|", "\\|")).Append('|');
        }

        public string Word(char letter) => _words.TryGetValue(letter, out var word) ? word : throw new JsonException($"No word for '{letter}'.");
    }

    public static string Write(JsonNode? json)
    {
        var to = new StringBuilder().Append(Mark);
        Write(json, to);
        return to.ToString();
    }

    private static void Write(JsonNode? node, StringBuilder to)
    {
        switch (node)
        {
            case null: to.Append('~'); break;
            case JsonObject o:
                to.Append('{');
                foreach (var (key, value) in o)
                {
                    Keys.Write(key, to);
                    Write(value, to);
                }
                to.Append('}');
                break;
            case JsonArray a:
                to.Append('[');
                for (int i = 0; i < a.Count; i++)
                {
                    if (i > 0 && IsNumber(a[i - 1]) && IsNumber(a[i])) to.Append(',');
                    Write(a[i], to);
                }
                to.Append(']');
                break;
            default:
                switch (node.GetValueKind())
                {
                    case JsonValueKind.String: Words.Write(node.GetValue<string>(), to); break;
                    case JsonValueKind.True: to.Append('+'); break;
                    case JsonValueKind.False: to.Append('/'); break;
                    // As a decimal, it never has an exponent, whose E would be taken for a key.
                    default: to.Append(decimal.Parse(node.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)); break;
                }
                break;
        }
    }

    private static bool IsNumber(JsonNode? node) => node?.GetValueKind() == JsonValueKind.Number;

    /// <summary>What <see cref="Write(JsonNode?)"/> wrote, or ordinary JSON.</summary>
    /// <exception cref="JsonException">It is neither.</exception>
    public static JsonNode? Read(string text)
    {
        if (!text.StartsWith(Mark)) return JsonNode.Parse(text);
        var reader = new Reader(text);
        var json = reader.Value(0);
        if (!reader.AtEnd) throw new JsonException("More after the end.");
        return json;
    }

    private sealed class Reader
    {
        private const int MaxDepth = 32;
        private readonly string _text;
        private int _at = 1;

        public Reader(string text) => _text = text;

        public bool AtEnd => _at == _text.Length;
        private char Peek => AtEnd ? throw new JsonException("Cut short.") : _text[_at];

        private char Next()
        {
            char c = Peek;
            _at++;
            return c;
        }

        public JsonNode? Value(int depth)
        {
            if (depth > MaxDepth) throw new JsonException("Too deep.");
            char c = Peek;
            if (c == '-' || char.IsAsciiDigit(c)) return Number();
            if (c == '|' || char.IsAsciiLetter(c)) return JsonValue.Create(Word(Words));
            _at++;
            switch (c)
            {
                case '~': return null;
                case '+': return JsonValue.Create(true);
                case '/': return JsonValue.Create(false);
                case '{':
                    var o = new JsonObject();
                    while (Peek != '}')
                    {
                        string key = Word(Keys);
                        o[key] = Value(depth + 1);
                    }
                    _at++;
                    return o;
                case '[':
                    var a = new JsonArray();
                    while (Peek != ']')
                    {
                        if (a.Count > 0 && Peek == ',') _at++;
                        a.Add(Value(depth + 1));
                    }
                    _at++;
                    return a;
                default: throw new JsonException($"Nothing starts with '{c}'.");
            }
        }

        private string Word(Table table)
        {
            char c = Next();
            if (c != '|') return table.Word(c);
            var word = new StringBuilder();
            while ((c = Next()) != '|') word.Append(c == '\\' ? Next() : c);
            return word.ToString();
        }

        private JsonNode Number()
        {
            int from = _at++;
            while (!AtEnd && (char.IsAsciiDigit(_text[_at]) || _text[_at] == '.')) _at++;
            return decimal.TryParse(_text.AsSpan(from, _at - from), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                ? JsonValue.Create(number)
                : throw new JsonException("Not a number.");
        }
    }
}
