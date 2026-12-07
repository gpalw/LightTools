using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace LightTools
{
    internal enum JsonKind { Object, Array, String, Number, Boolean, Null }
    internal enum JsonInk { Punctuation, Key, String, Number, Boolean, Null }
    internal sealed class JsonToken
    {
        internal int Start, Length;
        internal JsonInk Ink;
    }
    internal sealed class JsonNode
    {
        internal JsonSpans Document;
        internal JsonNode Parent;
        internal string Key;
        internal int Index, Start, Length;
        internal JsonKind Kind;
        internal readonly List<JsonNode> Children = new List<JsonNode>();
        internal string Pointer()
        {
            Stack<string> segments = new Stack<string>();
            for (JsonNode n = this; n.Parent != null; n = n.Parent)
                segments.Push(n.Parent.Kind == JsonKind.Array ? n.Index.ToString(System.Globalization.CultureInfo.InvariantCulture) : n.Key.Replace("~", "~0").Replace("/", "~1"));
            return segments.Count == 0 ? "" : "/" + String.Join("/", segments.ToArray());
        }
    }
    internal sealed class JsonProblem : Exception
    {
        internal readonly int Offset, Line, Column;
        internal JsonProblem(string text, int offset, string reason) : base(reason)
        {
            Offset = Math.Min(offset, text.Length); Line = Column = 1;
            for (int i = 0; i < Offset; i++)
            {
                if (text[i] == '\r') { if (i + 1 < Offset && text[i + 1] == '\n') i++; Line++; Column = 1; }
                else if (text[i] == '\n') { Line++; Column = 1; }
                else Column++;
            }
        }
        internal string Description { get { return "第 " + Line + " 行，第 " + Column + " 列：" + Message; } }
    }
    // No numeric conversion or dictionary roundtrip: source lexemes and duplicate properties are retained.
    internal sealed class JsonSpans
    {
        internal const int MaxCharacters = 2 * 1024 * 1024, MaxNodes = 50000, MaxDepth = 128;
        internal readonly string Text;
        internal readonly List<JsonToken> Tokens = new List<JsonToken>();
        internal readonly List<int> Lines = new List<int>();
        internal JsonNode Root;
        private readonly CancellationToken cancellation;
        private int position, nodes;
        private JsonSpans(string text, CancellationToken token) { Text = text; cancellation = token; }
        internal static JsonSpans Parse(string text, CancellationToken cancellation)
        {
            if (text == null) throw new ArgumentNullException("text");
            if (text.Length > MaxCharacters) throw new JsonProblem(text, 0, "文本过大，最多支持 2 Mi 个 UTF-16 字符。");
            JsonSpans doc = new JsonSpans(text, cancellation); doc.Lines.Add(0);
            for (int i = 0; i < text.Length; i++)
            {
                if ((i & 1023) == 0) cancellation.ThrowIfCancellationRequested();
                if (text[i] == '\r') { if (i + 1 < text.Length && text[i + 1] == '\n') i++; doc.Lines.Add(i + 1); }
                else if (text[i] == '\n') doc.Lines.Add(i + 1);
            }
            doc.Space(); doc.Root = doc.Value(null, null, 0, 0); doc.Space();
            if (doc.position != text.Length) doc.Error("值后有多余内容。"); return doc;
        }
        internal void Location(int offset, out int line, out int column)
        {
            int at = Lines.BinarySearch(offset); if (at < 0) at = ~at - 1;
            line = at + 1; column = offset - Lines[at] + 1;
        }
        private void Check() { if ((position & 1023) == 0) cancellation.ThrowIfCancellationRequested(); }
        private void Error(string reason) { throw new JsonProblem(Text, position, reason); }
        private char Current { get { return position < Text.Length ? Text[position] : '\0'; } }
        private void Space() { while (Current == ' ' || Current == '\t' || Current == '\r' || Current == '\n') { position++; Check(); } }
        private void Token(int start, JsonInk ink) { Tokens.Add(new JsonToken { Start = start, Length = position - start, Ink = ink }); }
        private void Punctuation(char expected)
        { if (Current != expected) Error("应为 “" + expected + "”。"); int start = position++; Token(start, JsonInk.Punctuation); }
        private JsonNode Value(JsonNode parent, string key, int index, int depth)
        {
            cancellation.ThrowIfCancellationRequested();
            if (depth > MaxDepth) Error("嵌套超过 128 层，请拆分 JSON。");
            if (++nodes > MaxNodes) Error("节点超过 50000 个，请拆分 JSON。");
            Space(); JsonNode node = new JsonNode { Document = this, Parent = parent, Key = key, Index = index, Start = position };
            char first = Current;
            if (first == '{' || first == '[')
            {
                bool obj = first == '{'; node.Kind = obj ? JsonKind.Object : JsonKind.Array; Punctuation(first); Space(); char end = obj ? '}' : ']';
                if (Current != end)
                {
                    int child = 0;
                    while (true)
                    {
                        string name = null;
                        if (obj) { if (Current != '"') Error("对象键必须是双引号字符串。"); name = String(JsonInk.Key); Space(); Punctuation(':'); }
                        node.Children.Add(Value(node, name, child++, depth + 1)); Space();
                        if (Current != ',') break; Punctuation(','); Space();
                        if (Current == end) Error("不支持结尾多余的逗号。");
                    }
                }
                Punctuation(end);
            }
            else if (first == '"') { node.Kind = JsonKind.String; String(JsonInk.String); }
            else if (first == '-' || (first >= '0' && first <= '9')) { node.Kind = JsonKind.Number; Number(); }
            else if (first == 't') { node.Kind = JsonKind.Boolean; Literal("true", JsonInk.Boolean); }
            else if (first == 'f') { node.Kind = JsonKind.Boolean; Literal("false", JsonInk.Boolean); }
            else if (first == 'n') { node.Kind = JsonKind.Null; Literal("null", JsonInk.Null); }
            else Error("需要 JSON 对象、数组、字符串、数字、true、false 或 null。");
            node.Length = position - node.Start; return node;
        }
        private void Literal(string value, JsonInk ink)
        {
            int start = position;
            foreach (char c in value) { if (Current != c) Error("无效的 JSON 值。"); position++; }
            Token(start, ink);
        }
        private bool Digit { get { return Current >= '0' && Current <= '9'; } }
        private void Number()
        {
            int start = position; if (Current == '-') position++;
            if (Current == '0') { position++; if (Digit) Error("数字不能有多余的前导零。"); }
            else { if (Current < '1' || Current > '9') Error("数字无效。"); while (Digit) { position++; Check(); } }
            if (Current == '.') { position++; if (!Digit) Error("小数点后需要数字。"); while (Digit) { position++; Check(); } }
            if (Current == 'e' || Current == 'E') { position++; if (Current == '+' || Current == '-') position++; if (!Digit) Error("指数后需要数字。"); while (Digit) { position++; Check(); } }
            Token(start, JsonInk.Number);
        }
        private char Hex()
        {
            if (position + 4 > Text.Length) { Error("Unicode 转义不完整。"); return '\0'; }
            int value = 0;
            for (int i = 0; i < 4; i++)
            {
                char c = Text[position++]; int part = c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1;
                if (part < 0) throw new JsonProblem(Text, position - 1, "Unicode 转义必须包含四位十六进制数。"); value = value * 16 + part;
            }
            return (char)value;
        }
        private string String(JsonInk ink)
        {
            int start = position++; StringBuilder decoded = new StringBuilder();
            while (position < Text.Length)
            {
                Check(); char c = Text[position++];
                if (c == '"') { Token(start, ink); return decoded.ToString(); }
                if (c < 0x20) throw new JsonProblem(Text, position - 1, "字符串内不能有未转义的换行或控制字符。");
                if (c == '\\')
                {
                    if (position >= Text.Length) Error("字符串转义不完整。"); c = Text[position++];
                    if (c == 'u')
                    {
                        c = Hex();
                        if (Char.IsHighSurrogate(c))
                        {
                            decoded.Append(c); if (position + 6 > Text.Length || Text[position] != '\\' || Text[position + 1] != 'u') Error("Unicode 高代理项缺少低代理项。"); position += 2;
                            c = Hex(); if (!Char.IsLowSurrogate(c)) Error("Unicode 代理项不匹配。"); decoded.Append(c); continue;
                        }
                        if (Char.IsLowSurrogate(c)) Error("Unicode 低代理项缺少高代理项。");
                    }
                    else if (c == 'b') c = '\b'; else if (c == 'f') c = '\f'; else if (c == 'n') c = '\n'; else if (c == 'r') c = '\r'; else if (c == 't') c = '\t';
                    else if (c != '"' && c != '\\' && c != '/') throw new JsonProblem(Text, position - 1, "无效的字符串转义。");
                }
                else if (Char.IsHighSurrogate(c))
                { decoded.Append(c); if (position >= Text.Length || !Char.IsLowSurrogate(Text[position])) Error("Unicode 代理项不完整。"); decoded.Append(Text[position++]); continue; }
                else if (Char.IsLowSurrogate(c)) Error("Unicode 代理项不完整。");
                decoded.Append(c);
            }
            Error("字符串缺少结束双引号。"); return null;
        }
        internal string Format(bool compact)
        {
            StringBuilder result = new StringBuilder(Text.Length + Math.Min(Text.Length, 65536)); int indent = 0;
            Action newline = delegate { result.Append('\n'); result.Append(' ', indent * 2); };
            for (int i = 0; i < Tokens.Count; i++)
            {
                if ((i & 255) == 0) cancellation.ThrowIfCancellationRequested();
                JsonToken t = Tokens[i]; char first = Text[t.Start]; bool punctuation = t.Ink == JsonInk.Punctuation;
                if (!compact && punctuation && (first == '}' || first == ']')) { indent--; if (i > 0 && Text[Tokens[i - 1].Start] != '{' && Text[Tokens[i - 1].Start] != '[') newline(); }
                result.Append(Text, t.Start, t.Length);
                if (!compact && punctuation)
                {
                    if (first == '{' || first == '[') { indent++; if (i + 1 < Tokens.Count && Text[Tokens[i + 1].Start] != '}' && Text[Tokens[i + 1].Start] != ']') newline(); }
                    else if (first == ',') newline(); else if (first == ':') result.Append(' ');
                }
                if (result.Length > MaxCharacters) throw new InvalidOperationException("格式化结果超过文本上限，请压缩或拆分文本。");
            }
            return result.ToString();
        }
    }
    internal static class TextBase64
    {
        private static readonly UTF8Encoding Strict = new UTF8Encoding(false, true);
        internal static string Encode(string text) { if (text.Length > JsonSpans.MaxCharacters) throw new InvalidOperationException("文本过大。"); try { return Convert.ToBase64String(Strict.GetBytes(text)); } catch (EncoderFallbackException) { throw new InvalidOperationException("文本包含不完整的 Unicode 字符。"); } }
        internal static string Decode(string text)
        {
            if (text.Length > 4 * JsonSpans.MaxCharacters) throw new InvalidOperationException("Base64 文本过大。");
            try { byte[] bytes = Convert.FromBase64String(text); if (bytes.Length > 4 * JsonSpans.MaxCharacters) throw new InvalidOperationException("解码结果过大。"); string decoded = Strict.GetString(bytes); if (decoded.Length > JsonSpans.MaxCharacters) throw new InvalidOperationException("解码文本过大。"); return decoded; }
            catch (FormatException) { throw new InvalidOperationException("Base64 格式无效，请检查字符和末尾填充。"); }
            catch (DecoderFallbackException) { throw new InvalidOperationException("Base64 字节不是有效的 UTF-8 文本。"); }
        }
    }
}
