using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace LightTools
{
    internal static class TextTests
    {
        private const string Sample = "{\"备注\":\"中文🙂\",\"items\":[{\"id\":9007199254740993},{\"id\":202,\"a/b~c\":{\"id\":303}}]}";
        private static JsonSpans Parse(string text) { return JsonSpans.Parse(text, CancellationToken.None); }
        private static void Need(bool value, string message) { if (!value) throw new Exception(message); }
        private static void Invalid(Action action) { try { action(); } catch (JsonProblem) { return; } catch (InvalidOperationException) { return; } throw new Exception("invalid input accepted"); }
        private static JsonNode Target(JsonSpans doc) { return doc.Root.Children[1].Children[1].Children[1].Children[0]; }
        private static TreeNode Child(TreeNode parent, int at) { parent.Expand(); return parent.Nodes[at]; }
        private static void Pump(int milliseconds) { Stopwatch watch = Stopwatch.StartNew(); while (watch.ElapsedMilliseconds < milliseconds) { Application.DoEvents(); Thread.Sleep(2); } }
        private sealed class Window : IWindowSession
        { internal int Opens, Disposals; public event Action SessionClosed; public void Open() { Opens++; } public void Cancel() { } public void Dispose() { Disposals++; } internal void Close() { if (SessionClosed != null) SessionClosed(); } }
        private sealed class Tool : ILightTool
        { public string Id { get { return "capture"; } } public string Name { get { return "fixture"; } } public string Shortcut { get { return "fixture"; } } public string Description { get { return "fixture"; } } public ToolAction[] Actions { get { return new[] { new ToolAction("fixture", delegate { }) }; } } public Control CreateSettings() { return Shell.Column(); } public void SaveSettings() { } public void Dispose() { } }
        internal static void Run(Action<string, Action> test, string evidence)
        {
            test("startup settings diagnostics and exit do not construct the text window", delegate
            {
                int opened = 0;
                using (Toolkit kit = new Toolkit(delegate { return new Tool(); }, delegate { throw new Exception("audio eagerly loaded"); }, delegate { throw new Exception("conversion eagerly loaded"); }, delegate { opened++; return new Window(); }))
                using (SettingsWindow settings = new SettingsWindow(kit.Modules, new LightAudio.StartupRegistration(Path.Combine(evidence, "text-startup"), "LightTools", "轻工具")))
                { settings.SelectPage("text"); Need(kit.DiagnosticState().Contains("text-loaded=False") && kit.BeginExit() && opened == 0, "text window eagerly created"); }
            });
            test("text module is lazy, reused, released on close, and never loaded by diagnostics", delegate
            {
                int count = 0; Window window = null;
                using (TextTool tool = new TextTool(delegate { count++; window = new Window(); return window; }))
                {
                    using (Control settings = tool.CreateSettings()) { } tool.CancelWork(); Need(!tool.Loaded && count == 0, "settings/exit loaded text");
                    tool.Open(); tool.Open(); Need(count == 1 && window.Opens == 2, "duplicate window"); Window first = window; first.Close(); Need(!tool.Loaded && first.Disposals == 1, "closed text retained"); tool.Open(); Need(count == 2, "text cannot reopen");
                }
                Need(window.Disposals == 1 && Program.Route(new[] { "--text" }) == 8, "text disposal/route failed");
            });
            test("JSON spans and escaped pointer identify 303 after Chinese emoji and repeated id keys", delegate
            {
                JsonSpans doc = Parse(Sample); JsonNode node = Target(doc);
                Need(node.Pointer() == "/items/1/a~1b~0c/id", "wrong JSON Pointer"); Need(doc.Text.Substring(node.Start, node.Length) == "303", "wrong span");
                Need(doc.Text.Substring(doc.Root.Children[1].Children[0].Children[0].Start, 16) == "9007199254740993", "large integer changed");
                string crlf = doc.Format(false).Replace("\n", "\r\n"); doc = Parse(crlf); node = Target(doc); int line, column; doc.Location(node.Start, out line, out column);
                Need(crlf.Substring(node.Start, node.Length) == "303" && line > 1 && column > 1, "CRLF span invalid");
            });
            test("format and compact preserve large integers, exponents, negative zero, escapes and duplicate keys", delegate
            {
                string raw = "{\"n\":9007199254740993,\"n\":-0,\"a\":1.234567890123456789e+300,\"b\":\"\\u4e2d\\u6587\\ud83d\\ude42\"}";
                for (int i = 0; i < 3; i++) { string formatted = Parse(raw).Format(false); Need(Parse(formatted).Format(true) == raw, "lexical roundtrip changed input"); }
                Need(Parse(Parse(Sample).Format(false)).Format(true) == Sample, "acceptance sample changed");
            });
            test("tree click uses actual displayed UTF16 spans including CRLF without rebuilding or searching", delegate
            {
                using (TextWindow window = new TextWindow())
                {
                    window.Show(); window.SetAndParseForTest(Parse(Sample).Format(false).Replace("\n", "\r\n"));
                    JsonSpans doc = window.Document; TreeNode root = window.Tree.Nodes[0];
                    TreeNode target = Child(Child(Child(Child(root, 1), 1), 1), 0);
                    window.Tree.SelectedNode = target; Application.DoEvents();
                    Need(window.Editor.SelectedText == "303", "tree did not select exact 303");
                    Need(Object.ReferenceEquals(doc, window.Document) && Object.ReferenceEquals(root, window.Tree.Nodes[0]), "click rebuilt document/tree");
                    Need(window.Document.Text == window.Editor.Text && Target(doc).Pointer() == "/items/1/a~1b~0c/id", "not based on displayed text");
                    string before = window.Editor.Text; window.SetAndParseForTest(Parse(before).Format(true));
                    Need(!window.Navigate(Target(doc)), "stale span remained valid after compact"); Need(window.Navigate(Target(window.Document)) && window.Editor.SelectedText == "303", "new compact span failed");
                    window.Close();
                }
            });
            test("duplicate sibling and nested keys navigate to their own occurrences", delegate
            {
                using (TextWindow window = new TextWindow())
                {
                    window.Show(); window.SetAndParseForTest("{\"id\":111,\"nested\":{\"id\":222},\"id\":333}"); TreeNode root = window.Tree.Nodes[0];
                    window.Tree.SelectedNode = Child(root, 0); Need(window.Editor.SelectedText == "111", "first duplicate mismatch");
                    window.Tree.SelectedNode = Child(root, 2); Need(window.Editor.SelectedText == "333", "last duplicate searched first key");
                    window.Tree.SelectedNode = Child(Child(root, 1), 0); Need(window.Editor.SelectedText == "222", "nested duplicate mismatch"); window.Close();
                }
            });
            test("editing immediately invalidates old nodes and reparse restores positions", delegate
            {
                using (TextWindow window = new TextWindow())
                {
                    window.SetAndParseForTest(Sample); JsonNode old = Target(window.Document); window.Editor.AppendText(" invalid"); Need(!window.Navigate(old) && window.Document == null, "edited text used stale spans");
                    window.SetAndParseForTest("\r\n" + Sample); Need(!window.Navigate(old) && window.Navigate(Target(window.Document)) && window.Editor.SelectedText == "303", "edit/reparse binding failed");
                }
            });
            test("JSON error offsets report exact CRLF line and column and reject malformed syntax", delegate
            {
                string broken = "{\r\n  \"x\":true,\r\n}";
                try { Parse(broken); throw new Exception("trailing comma accepted"); } catch (JsonProblem e) { Need(e.Offset == broken.Length - 1 && e.Line == 3 && e.Column == 1, "wrong error location"); }
                try { Parse("\"a\nb\""); throw new Exception("control accepted"); } catch (JsonProblem e) { Need(e.Offset == 2 && e.Line == 1 && e.Column == 3, "wrong string error location"); }
                foreach (string input in new[] { "01", "-", "1.", "1e", "NaN", "{x:1}", "[1,]", "true false", "\"\\q\"", "\"\\uXY12\"", "/*x*/{}", "\"\\uD800\"", "\"\\uDE42\"" }) Invalid(delegate { Parse(input); });
            });
            test("JSON parser bounds size nodes depth and supports cancellation", delegate
            {
                Invalid(delegate { Parse(new string(' ', JsonSpans.MaxCharacters + 1)); });
                Invalid(delegate { Parse(new string('[', JsonSpans.MaxDepth + 1) + "0" + new string(']', JsonSpans.MaxDepth + 1)); });
                Invalid(delegate { Parse("[" + String.Join(",", Enumerable.Repeat("0", JsonSpans.MaxNodes).ToArray()) + "]"); });
                using (CancellationTokenSource cancelled = new CancellationTokenSource()) { cancelled.Cancel(); try { JsonSpans.Parse(Sample, cancelled.Token); throw new Exception("cancel ignored"); } catch (OperationCanceledException) { } }
            });
            test("text window opens inside the monitor work area even with oversized preferred dimensions", delegate
            {
                using (TextWindow window = new TextWindow())
                {
                    Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
                    window.ClientSize = new Size(window.ClientSize.Width, workArea.Height + 100);
                    window.Show(); Pump(100);
                    Need(workArea.Contains(window.Bounds), "text window is clipped: " + window.Bounds + " does not fit " + workArea);
                    window.Close();
                }
            });
            test("visible JSON syntax colours distinguish keys strings numbers booleans and null", delegate
            {
                using (TextWindow window = new TextWindow())
                {
                    window.Show(); window.SetAndParseForTest("{\"text\":\"hello\",\"num\":123,\"yes\":true,\"empty\":null}"); Pump(300);
                    JsonSpans doc = window.Document; Need(doc != null, "colouring invalidated parse");
                    int[] colours = new[] { JsonInk.Key, JsonInk.String, JsonInk.Number, JsonInk.Boolean, JsonInk.Null }.Select(kind => { JsonToken token = doc.Tokens.First(t => t.Ink == kind); window.Editor.Select(token.Start, token.Length); return window.Editor.SelectionColor.ToArgb(); }).ToArray();
                    Need(colours.Distinct().Count() == 5, "syntax colours not differentiated");
                    using (Bitmap bitmap = new Bitmap(window.Width, window.Height)) { window.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(Path.Combine(evidence, "text-json-ui.png")); }
                    window.Close();
                }
            });
            test("UTF8 Base64 roundtrip handles Chinese emoji and reports invalid base64 or UTF8", delegate
            {
                string source = "中文🙂\r\n{\"id\":9007199254740993}"; string encoded = TextBase64.Encode(source); Need(TextBase64.Decode(encoded) == source && TextBase64.Decode(" \r\n" + encoded) == source, "UTF8 Base64 mismatch");
                Invalid(delegate { TextBase64.Decode("invalid!?="); }); Invalid(delegate { TextBase64.Decode("/w=="); }); Invalid(delegate { TextBase64.Encode("\ud800"); });
                Need(TextBase64.Decode(TextBase64.Encode("<script>synthetic text</script>")) == "<script>synthetic text</script>", "result changed");
            });
            test("opening JSON reads bounded UTF8 only without evaluating content", delegate
            {
                string root = Path.Combine(evidence, "text-inputs"); Directory.CreateDirectory(root); string file = Path.Combine(root, "fixture.json"); File.WriteAllText(file, Sample, new UTF8Encoding(true)); Need(TextWindow.ReadUtf8(file) == Sample, "UTF8 BOM handling failed");
                File.WriteAllBytes(file, new byte[] { 255, 254, 255 }); Invalid(delegate { TextWindow.ReadUtf8(file); });
                using (FileStream large = File.Create(file)) large.SetLength(4L * JsonSpans.MaxCharacters + 1); Invalid(delegate { TextWindow.ReadUtf8(file); });
            });
            test("explicit plain paste preserves Unicode and rejects oversize without truncating existing text", delegate
            {
                using (JsonEditorBox box = new JsonEditorBox())
                {
                    string issue = null; box.PasteIssue = delegate(string message) { issue = message; }; box.InsertPlain(Sample); Need(box.Text == Sample, "plain Unicode paste changed");
                    string before = box.Text; box.InsertPlain(new string('x', JsonSpans.MaxCharacters)); Need(box.Text == before && issue != null, "oversize paste truncated source");
                }
            });
            test("large deep synthetic JSON parses and paged tree remains bounded with direct navigation", delegate
            {
                StringBuilder source = new StringBuilder("{\"deep\":"); source.Append('[', 64).Append('0').Append(']', 64).Append(",\"items\":[");
                for (int i = 0; i < 6000; i++) { if (i != 0) source.Append(','); source.Append("{\"id\":9007199254740993,\"备注\":\"中文🙂\",\"a/b~c\":{\"id\":").Append(i).Append("}}"); } source.Append("]}");
                string text = source.ToString(); Stopwatch watch = Stopwatch.StartNew(); JsonSpans doc = Parse(text); long parseMs = watch.ElapsedMilliseconds;
                watch.Restart(); string formatted = doc.Format(false); long formatMs = watch.ElapsedMilliseconds; Need(Parse(formatted).Format(true) == text, "large source changed after formatting");
                File.WriteAllLines(Path.Combine(evidence, "text-performance-progress.txt"), new[] { "parse_ms=" + parseMs, "format_ms=" + formatMs, "starting_ui=true" });
                using (TextWindow window = new TextWindow())
                {
                    window.Show(); watch.Restart(); window.SetAndParseForTest(text); TreeNode array = Child(window.Tree.Nodes[0], 1); array.Expand(); long treeMs = watch.ElapsedMilliseconds;
                    File.AppendAllText(Path.Combine(evidence, "text-performance-progress.txt"), "tree_ms=" + treeMs + Environment.NewLine);
                    Need(array.Nodes.Count == TextWindow.PageSize + 1 && window.Tree.GetNodeCount(true) < 600, "tree eagerly built all children");
                    watch.Restart();
                    for (int i = 0; i < 20; i++) { int index = 5999 - i * 211; JsonNode target = window.Document.Root.Children[1].Children[index].Children[2].Children[0]; Need(window.Navigate(target) && window.Editor.SelectedText == index.ToString(), "large direct navigation failed"); } long navigationMs = watch.ElapsedMilliseconds;
                    File.WriteAllLines(Path.Combine(evidence, "text-performance.txt"), new[] { "synthetic_only=true", "characters=" + text.Length, "items=6000; depth=65; nodes_about=30068", "parse_ms=" + parseMs, "format_ms=" + formatMs, "parse_and_initial_tree_ms=" + treeMs, "twenty_direct_navigations_ms=" + navigationMs, "visible_tree_nodes=" + window.Tree.GetNodeCount(true) }); window.Close();
                    Need(parseMs < 10000 && treeMs < 10000 && navigationMs < 10000, "unbounded interactive regression: parse=" + parseMs + "; tree=" + treeMs + "; navigation=" + navigationMs);
                }
            });
        }
    }
}
