using Avalonia.Input.Platform;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OnlyNho;
using SkiaSharp;
using System.Diagnostics;
using System.Text.Json;
using static Avalonia.Input.RawInputModifiers;
using static OnlyNho.UI;
using P = Avalonia.Point;

AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .WithInterFont().SetupWithoutStarting();
string output = Path.GetFullPath(args.Length == 0 ? "artifacts" : args[0]);
Directory.CreateDirectory(output);
var w = new Studio(null) { Width = 1440, Height = 900 };
w.Show();
void Pump()
{
    Dispatcher.UIThread.RunJobs();
    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    Dispatcher.UIThread.RunJobs();
}
void Until(Func<bool> done)
{
    var clock = Stopwatch.StartNew();
    while (!done() && clock.ElapsedMilliseconds < 1500) { Thread.Sleep(8); Pump(); }
}
void Shot(string name)
{
    Pump();
    using var frame = w.CaptureRenderedFrame() ?? throw new Exception("Missing Skia frame");
    frame.Save(Path.Combine(output, name + ".png"));
}
Pump();
if (args.Contains("--graph-bench"))
{
    w.Select(1);
    Pump();
    w.Width += 1440 - w.Network.Graph.Bounds.Width;
    w.Height += 848 - w.Network.Graph.Bounds.Height;
    Pump();
    GraphBench.Run(w.Network.Graph);
    w.Close();
    return;
}
if (!w.Pad.Board.IsEffectivelyVisible || w.Network.Graph.IsEffectivelyVisible)
    throw new Exception("Expected whiteboard at startup");
int passed = 0;
void CheckHeader()
{
    var buttons = w.Pad.GetVisualDescendants().OfType<Button>().Where(x => x.IsEffectivelyVisible);
    Rect Location(string tip)
    {
        var button = buttons.First(x => ToolTip.GetTip(x)?.ToString()?.StartsWith(tip) == true);
        return new Rect(button.TranslatePoint(default, w.Pad)!.Value,
            button.TranslatePoint(new P(button.Bounds.Width, button.Bounds.Height), w.Pad)!.Value);
    }
    var ordered = (English ? new[] { "Select", "Pan", "Pen   ", "Eraser", "Line", "Text", "Table", "Undo", "Redo", "Open board", "Save and export" }
        : new[] { "Chọn đối tượng", "Kéo bảng", "Bút vẽ", "Tẩy nét", "Đường thẳng", "Chèn ô chữ", "Tạo bảng", "Hoàn tác", "Làm lại", "Mở bảng", "Lưu và xuất" }).Select(Location).ToArray();
    Check(ordered.All(r => r.Left >= 0 && r.Right <= w.Pad.Bounds.Width + 1 && Math.Abs(r.Center.Y - 26) < 2 && r.Width > 12)
        && ordered.Zip(ordered.Skip(1)).All(pair => pair.First.Right <= pair.Second.Left + 1), $"One header row at {w.Pad.Bounds.Width}px");
}
CheckHeader();
Shot("workspace");
w.Width = 1180;
w.Height = 800;
Shot("compact");
CheckHeader();
w.Width = 1440;
w.Height = 900;
Pump();
w.Select(0);
Shot("whiteboard");
w.Select(1);
Shot("graph");
Console.WriteLine("Native window and Skia initialized");

void Check(bool success, string name)
{
    if (!success)
        throw new Exception("FAIL: " + name);
    Console.WriteLine($"OK {++passed} {name}");
}
void Mouse(P from, P to, RawInputModifiers mods = 0, MouseButton button = MouseButton.Left)
{
    w.MouseMove(from, mods);
    w.MouseDown(from, button, mods);
    w.MouseMove(to, mods | (button == MouseButton.Left ? LeftMouseButton : MiddleMouseButton));
    w.MouseUp(to, button, mods);
    Pump();
}
void Click(double x, double y) => Mouse(new P(x, y), new P(x, y));
void KeyTap(Key key, RawInputModifiers mods = 0)
{
    w.KeyPress(key, mods, PhysicalKey.None, "");
    w.KeyRelease(key, mods, PhysicalKey.None, "");
    Pump();
}
void ClickControl(Control c)
{
    var p = c.TranslatePoint(new P(c.Bounds.Width / 2, c.Bounds.Height / 2), w) ?? throw new Exception("Control not attached");
    Click(p.X, p.Y);
}
Button Find(string name) => w.GetVisualDescendants().OfType<Button>().First(x => x.IsEffectivelyVisible && ToolTip.GetTip(x)?.ToString()?.StartsWith(name) == true);
Check(w.Title == "OnlyNho" && typeof(Studio).Assembly.GetName().Name == "OnlyNho", "OnlyNho window and assembly");
Check(typeof(Studio).Assembly.GetName().Version == new Version(3, 1, 1, 0), "OnlyNho 3.1.1 assembly version");
var b = w.Pad.Board;
var graph = w.Network.Graph;
P BoardPoint(P p) => b.TranslatePoint(p, w)!.Value;
P GraphPoint(P p) => graph.TranslatePoint(p, w)!.Value;
ClickControl(Find("Bảng vẽ"));
Check(b.IsEffectivelyVisible && !graph.IsEffectivelyVisible, "Whiteboard tab");
w.MouseMove(BoardPoint(new(320, 240)));
Pump();
int TipDiameter()
{
    using var bitmap = new SKBitmap(400, 300);
    using var canvas = new SKCanvas(bitmap);
    b.Snapshot()(canvas);
    var bright = Enumerable.Range(280, 80).Where(x => bitmap.GetPixel(x, 240).Blue > 120).ToArray();
    return bright.Length == 0 ? 0 : bright[^1] - bright[0] + 1;
}
Check(TipDiameter() == 4, "Default pen cursor matches stroke diameter");
b.ResizeTool(6);
Check(TipDiameter() == 10, "Stationary pen cursor follows width");
b.SetView(new(0, 0, 2));
Check(TipDiameter() == 20, "Pen cursor follows zoom");
foreach (var tone in new[] { "grandmaster", "pupil", "#2345ed", "#101010" })
{
    b.Colorize(tone);
    var ink = Tones.Get(tone);
    foreach (var background in new[] { SKColors.White, SKColors.Black })
    {
        using var bitmap = new SKBitmap(400, 300);
        using var canvas = new SKCanvas(bitmap);
        // At 2x zoom this stroke covers the entire cursor.
        b.History.Load([new Item { Kind = "ink", Width = 20, Color = background == SKColors.White ? "#ffffff" : "#000000",
            Points = [new(140, 120), new(180, 120)] }]);
        b.Snapshot()(canvas);
        var rim = bitmap.GetPixel(329, 240);
        Check(Math.Abs(rim.Red - ink.Red) + Math.Abs(rim.Green - ink.Green) + Math.Abs(rim.Blue - ink.Blue) < 100,
            $"Pen cursor follows {tone} on {background}");
        Check(bitmap.GetPixel(320, 240) == background, "Pen ring stays hollow");
    }
}
b.History.Load([]);
b.Colorize("expert");
b.Choose(Tool.Line);
Check(TipDiameter() == 0 && b.Items.Length == 0, "Pen overlay disappears on tool switch without drawing");
b.SetView(View.Default);
b.Choose(Tool.Pen);
b.ResizeTool(-6);
var down = BoardPoint(new(200, 268));
var last = BoardPoint(new(850, 268));
Mouse(down, last);
Check(b.Items.Length == 1 && b.Items[0].Points![0] == new P(200, 268) && b.Items[0].Points![^1] == new P(850, 268), "Pen positions include final pointer and exclude header");
KeyTap(Key.OemPlus, RawInputModifiers.Control | RawInputModifiers.Shift);
KeyTap(Key.Add, RawInputModifiers.Control);
Check(b.WidthPx == 6 && b.View.Scale == 1, "Ctrl + and keypad +");
KeyTap(Key.OemMinus, RawInputModifiers.Control);
KeyTap(Key.Subtract, RawInputModifiers.Control);
Check(b.WidthPx == 4, "Ctrl - and keypad -");
KeyTap(Key.D2, RawInputModifiers.Shift);
Check(b.Mode == Tool.Eraser, "Shift 2");
KeyTap(Key.Add, RawInputModifiers.Control);
Check(b.Eraser == 28, "Eraser width");
w.MouseWheel(down, new Vector(0, -1), RawInputModifiers.Control);
Pump();
Check(b.Eraser == 24 && b.View.Scale == 1, "Ctrl wheel eraser");
Mouse(BoardPoint(new(500, 228)), BoardPoint(new(500, 300)));
Check(b.Items.Single().Cuts?.Length > 0 && !Ink.Hit(b.Items[0], new(500, 268), 2), "Round cut");
KeyTap(Key.D3, RawInputModifiers.Shift);
Mouse(BoardPoint(new(340, 268)), BoardPoint(new(340, 308)));
bool SplitStroke(Item[] items) => items.Length == 2 &&
    items.Single(x => Ink.Hit(x, new(340, 308), 1)) != items.Single(x => Ink.Hit(x, new(640, 268), 1)) &&
    !items.Any(x => Ink.Hit(x, new(640, 308), 1) || Ink.Hit(x, new(340, 268), 1));
Check(b.Selected.Count == 1 && SplitStroke(b.Items), "Move one erased fragment independently");
Check(SplitStroke(Document.Decode(Document.Encode(b.Items))), "Reload preserves separate fragments");
KeyTap(Key.Z, RawInputModifiers.Control);
Check(b.Items.Length == 1, "Undo fragment move");
KeyTap(Key.Y, RawInputModifiers.Control);
Check(SplitStroke(b.Items), "Redo fragment move");
KeyTap(Key.A, RawInputModifiers.Control);
Check(b.Selected.Count == 2, "Ctrl+A selects both fragments");
Shot("select");
using (var select = SKBitmap.Decode(Path.Combine(output, "select.png")))
{
    Check(select.GetPixel((int)BoardPoint(new(480, 288)).X, (int)BoardPoint(new(480, 288)).Y).Red < 85, "Transparent selection");
}
ClickControl(Find("Lật ngang"));
Check(b.Items.All(x => x.Matrix.M11 < 0), "Flip X");
ClickControl(Find("Lật dọc"));
Check(b.Items.All(x => x.Matrix.M22 < 0), "Flip Y");
KeyTap(Key.C, RawInputModifiers.Control);
Thread.Sleep(80);
Pump();
KeyTap(Key.V, RawInputModifiers.Control);
Thread.Sleep(90);
Pump();
Check(b.Items.Length == 4, "Clipboard selection copy and paste");
KeyTap(Key.X, RawInputModifiers.Control);
Thread.Sleep(80);
Pump();
Check(b.Items.Length == 2, "Clipboard selection cut");
KeyTap(Key.A, RawInputModifiers.Control);
KeyTap(Key.Delete);
Check(b.Items.Length == 0, "Delete all");
b.Choose(Tool.Select);
var pair = new[] { 220, 450 }.Select(x => new Item { Kind = "ink", Width = 6,
    Points = [new(x, 280), new(x + 90, 280)] }).ToArray();
b.History.Load(pair);
var firstPoint = BoardPoint(new(260, 280));
var secondPoint = BoardPoint(new(490, 280));
KeyTap(Key.OemPlus, RawInputModifiers.Control | RawInputModifiers.Shift);
Mouse(firstPoint, firstPoint);
Mouse(secondPoint, secondPoint);
Check(b.MultiSelect && b.Selected.Count == 2, "Ctrl plus accumulates selection");
Mouse(firstPoint, firstPoint);
Check(b.Only == pair[1], "Toggle one object off");
KeyTap(Key.Add, RawInputModifiers.Control);
Mouse(firstPoint, firstPoint, RawInputModifiers.Control);
Check(!b.MultiSelect && b.Selected.Count == 2, "Keypad plus exits and Ctrl click adds");
Mouse(secondPoint, secondPoint + new P(0, 40));
Check(b.Items.All(i => i.Bounds.Center.Y == 320), "Drag selected pair together");
KeyTap(Key.Add, RawInputModifiers.Control);
KeyTap(Key.Escape);
Check(!b.MultiSelect && b.Selected.Count == 0, "Escape clears multi-select");
b.History.Load([]);
b.Refresh();
Pump();
ClickControl(Find("Tạo bảng"));
var form = w.OwnedWindows.Single();
using (var frame = form.CaptureRenderedFrame()!)
    frame.Save(Path.Combine(output, "table-form.png"));
var insertButton = form.GetVisualDescendants().OfType<Button>().Single(x => ToolTip.GetTip(x)?.ToString() == "Chèn bảng");
var insertPoint = insertButton.TranslatePoint(new P(18,18), form)!.Value;
form.MouseMove(insertPoint);
form.MouseDown(insertPoint, MouseButton.Left);
form.MouseUp(insertPoint, MouseButton.Left);
Pump();
Check(b.Only is { Kind: "table", Rows: 3, Columns: 4 }, "Create table");
Shot("table");
foreach (double scale in new[] { .5, 1, 2, 5 })
{
    var bounds = b.Only!.Bounds.Inflate(b.Only.LineWidth / 2);
    b.SetView(new View(500 - bounds.X * scale, 250 - bounds.Y * scale, scale));
    using var pixels = new SKBitmap(600, 300);
    using var canvas = new SKCanvas(pixels);
    b.Snapshot()(canvas);
    bool BorderAt(int x, int y) => pixels.GetPixel(x, y).Green > 100;
    Check(BorderAt(496, 244) && !BorderAt(502, 244) && BorderAt(506, 244) && !BorderAt(496, 247),
        $"Dashed frame with 6 DIP gap at {scale:P0}");
}
b.SetView(View.Default);
Pump();
var corner = BoardPoint(b.View.Screen(b.Only!.Bounds.Inflate(b.Only.LineWidth / 2)).Inflate(6).BottomRight);
w.MouseMove(corner);
var diagonal = b.Cursor;
Check(diagonal != null && diagonal != Cursor.Default, "Hover table resize handle");
w.MouseDown(corner, MouseButton.Left);
w.MouseMove(corner + new P(46, 37), LeftMouseButton);
Check(b.Cursor == diagonal, "Keep diagonal cursor during resize");
w.MouseUp(corner + new P(46, 37), MouseButton.Left);
w.MouseMove(corner);
Check(b.Cursor == Cursor.Default, "Restore arrow away from handle");
Pump();
var fields = w.GetVisualDescendants().OfType<TextBox>().Where(t => t.IsEffectivelyVisible).ToArray();
fields[0].Text = "50";
fields[1].Text = "1";
ClickControl(Find("Cập nhật bảng"));
Check(b.Only is { Rows: 50, Columns: 1 }, "Table edit limits");
KeyTap(Key.Delete);
KeyTap(Key.D4, RawInputModifiers.Shift);
Click(440, 330);
Pump();
Check(b.Editing?.FontFamily == "Consolas", "New text defaults to Consolas");
w.KeyTextInput("1");
Pump();
var digit = b.Editing!;
Check(digit.Width < 35 && digit.Height < 48, "Single digit fits compact box");
var liveBox = w.GetVisualDescendants().OfType<TextBox>().Single(x => x.IsEffectivelyVisible && x.AcceptsReturn);
liveBox.Text = "123456\n78";
Pump();
Check(b.Editing!.Width > digit.Width && b.Editing.Height > digit.Height, "Multiline editor grows in both dimensions");
liveBox.Text = "";
Pump();
Check(b.Editing.Width <= digit.Width && b.Editing.Height == digit.Height, "Editor shrinks after deletion");
w.KeyTextInput("Lập trình");
Pump();
KeyTap(Key.Tab);
w.KeyTextInput("DP");
Pump();
Check(b.Editing!.Text == "Lập trình    DP", "Vietnamese and four space tab");
var editor = w.GetVisualDescendants().OfType<TextBox>().Single(x => x.IsEffectivelyVisible && x.AcceptsReturn);
editor.SelectionStart = 0;
editor.SelectionEnd = 3;
ClickControl(Find("pupil"));
Check(b.Editing!.TextColors?[1] == "pupil" && b.Editing!.TextColors?[5] == null, "Selected text color");
KeyTap(Key.Enter, RawInputModifiers.Control);
Check(b.Only?.Text == "Lập trình    DP" && b.Editing == null, "Ctrl Enter commit");
Shot("note");
var beforeScale = b.Only!;
var noteHandle = BoardPoint(b.View.Screen(beforeScale.Bounds).Inflate(6).BottomRight);
Mouse(noteHandle, noteHandle + new P(beforeScale.Width, beforeScale.Height));
var enlarged = b.Only!;
Check(enlarged.Size == beforeScale.Size * 2 && enlarged.Width > beforeScale.Width &&
    enlarged.Height > beforeScale.Height && enlarged.Bounds.TopLeft == beforeScale.Bounds.TopLeft, "Resize scales text from fixed top left");
Check(Document.Decode(Document.Encode(b.Items)).Single().Size == enlarged.Size, "Save resized font");
KeyTap(Key.Z, RawInputModifiers.Control);
Check(b.Items.Single().Size == beforeScale.Size, "Undo text resize");
b.All();
Pump();
ClickControl(Find("Sửa ô chữ"));
KeyTap(Key.Escape);
Check(b.Editing == null, "Cancel edit");
Check(MathSymbols.Groups.All(g => g.Keys.Length == g.Signs.Length && g.Signs.All(c => Ink.SymbolFace.Value.ContainsGlyph(c))),
    "All math palette entries have shortcuts and embedded glyphs");
ClickControl(Find("Sửa ô chữ"));
var mathBox = w.Pad.GetVisualDescendants().OfType<TextBox>().Single(x => x.AcceptsReturn);
mathBox.SelectionStart = 13;
mathBox.SelectionEnd = 15;
ClickControl(Find("Ký hiệu toán học"));
ClickControl(Find("√    "));
Check(mathBox.IsFocused && mathBox.Text == "Lập trình    √" && mathBox.CaretIndex == 14 && b.Editing!.TextColors?[0] == "pupil",
    "Insert a root over selected text without losing colors or editor focus");
w.KeyTextInput("x");
ClickControl(Find("Chỉ số"));
ClickControl(Find("²    "));
ClickControl(Find("Tập hợp"));
ClickControl(Find("∈    "));
ClickControl(Find("ℝ    "));
Check(mathBox.Text == "Lập trình    √x²∈ℝ", "Repeated symbol insertion across categories");
KeyTap(Key.Escape);
Check(b.Editing != null && mathBox.IsFocused, "Escape dismisses only the symbol palette");
KeyTap(Key.Escape);
Check(b.Only?.Text == "Lập trình    DP", "Second escape discards edits");
b.All();
b.Delete();
b.Choose(Tool.Text);
Click(466, 318);
w.KeyTextInput(@"x^2");
KeyTap(Key.Tab);
w.KeyTextInput(@" + y_1");
KeyTap(Key.Tab);
w.KeyTextInput(@" \leq");
KeyTap(Key.Tab);
w.KeyTextInput(@" \pi");
KeyTap(Key.Tab);
Check(b.Editing?.Text == "x² + y₁ ≤ π", "Tab converts math commands and script shortcuts");
KeyTap(Key.M, RawInputModifiers.Control);
Shot("math");
ClickControl(Find("Hy Lạp"));
ClickControl(Find("Δ    "));
ClickControl(Find("Giải tích"));
ClickControl(Find("∑    "));
var formulaEditor = w.Pad.GetVisualDescendants().OfType<TextBox>().Single(x => x.AcceptsReturn);
formulaEditor.CaretIndex = 1;
ClickControl(Find("∫    "));
Check(formulaEditor.Text == "x∫² + y₁ ≤ πΔ∑" && formulaEditor.CaretIndex == 2, "Insert at an interior caret");
KeyTap(Key.Enter, RawInputModifiers.Control);
var mathNote = Document.Decode(Document.Encode(b.Items)).Single();
Check(mathNote.Text == "x∫² + y₁ ≤ πΔ∑" && b.Editing == null, "Math characters survive apply and reload");
using (var png = SKBitmap.Decode(Ink.Export([mathNote])))
    Check(png.Pixels.Count(c => c.Alpha > 0) > 300, "Export mixed math as PNG");
b.All();
b.Delete();
b.Choose(Tool.Pen);
w.MouseWheel(down, new Vector(0, -1), RawInputModifiers.Shift);
Pump();
KeyTap(Key.LeftShift);
Check(b.Mode == Tool.Eraser, "Quick tool wheel");
Reduced = true;
w.MouseWheel(down, new Vector(0, -1), RawInputModifiers.Shift);
Pump();
Shot("quick");
var quickMenu = w.Pad.GetVisualDescendants().OfType<Grid>().Single(x => x.IsEffectivelyVisible && x.GetType().Name == "ToolStrip" && x.Bounds.Height > 100);
Check(quickMenu.GetVisualDescendants().OfType<Button>().Count() == 5 && !quickMenu.GetVisualDescendants().OfType<TextBlock>().Any(), "Quick menu uses five icons only");
KeyTap(Key.Escape);
Check(b.Mode == Tool.Eraser && !quickMenu.IsEffectivelyVisible, "Escape cancels tool preview");
b.Choose(Tool.Pen);
w.MouseWheel(down, new Vector(0, 1), RawInputModifiers.Shift);
Pump();
KeyTap(Key.LeftShift);
var creation = w.OwnedWindows.Single();
var dims = creation.GetVisualDescendants().OfType<TextBox>().ToArray();
Check(dims.Length == 2, "Quick table dialog has rows and columns");
void EnterTable()
{
    creation.KeyPress(Key.Enter, 0, PhysicalKey.None, "");
    (creation.IsVisible ? creation : w).KeyRelease(Key.Enter, 0, PhysicalKey.None, "");
    Pump();
}
dims[0].Text = "0";
dims[1].Text = "7";
EnterTable();
Check(creation.IsVisible && b.Items.Length == 0, "Reject zero rows");
dims[0].Text = "5";
EnterTable();
Check(b.Only is { Rows: 5, Columns: 7 }, "Quick table dimensions");
b.Delete();
Reduced = false;
b.Choose(Tool.Pen);
Mouse(down, last, RawInputModifiers.Shift);
Check(b.Items.Single().Points!.Length == 2, "Shift straight line");
b.Choose(Tool.Eraser);
b.Square = true;
Mouse(BoardPoint(new(410, 263)), BoardPoint(new(412, 272)));
Check(b.Items[0].Cuts![0].Shape == "square", "Square eraser");
Mouse(BoardPoint(new(650, 260)), BoardPoint(new(650, 273)), RawInputModifiers.Shift);
Check(b.Items.Length == 0, "Shift erase entire stroke");
b.Choose(Tool.Pen);
Mouse(BoardPoint(new(318, 449)), BoardPoint(new(318, 449)));
Check(b.Items.Length == 1 && Ink.Hit(b.Items[0], new P(318, 449), 1), "Single dot");
// A single headless dispatcher pump can deliver many display frames.
var panFrames = new List<(double X, bool Held)>();
bool observePan = true;
void SamplePan(TimeSpan now)
{
    if (!observePan) return;
    panFrames.Add((b.View.X, b.Held));
    w.RequestAnimationFrame(SamplePan);
}
w.MouseDown(new(200, 440), MouseButton.Middle);
w.RequestAnimationFrame(SamplePan);
w.MouseMove(new(250, 465), MiddleMouseButton);
Pump();
w.MouseUp(new(300, 490), MouseButton.Middle);
Check(b.State().View == new View(100, 50, 1), "Release saves exact destination");
var panTimer = Stopwatch.StartNew();
while (b.View.X < 100 && panTimer.ElapsedMilliseconds < 1500)
    Pump();
observePan = false;
Check(panFrames.Any(f => f.Held && f.X > 0 && f.X < 50), "Pan interpolates while held");
Check(panFrames.Where(f => !f.Held && f.X > 50 && f.X < 100).Select(f => f.X).Distinct().Count() >= 3 &&
    panFrames.Zip(panFrames.Skip(1)).All(pair => pair.Second.X >= pair.First.X) &&
    b.View == new View(100, 50, 1), "Middle pan eases to exact release position over multiple frames");
b.Choose(Tool.Pan);
w.MouseDown(new(200, 440), MouseButton.Left);
w.MouseUp(new(280, 440), MouseButton.Left);
Check(b.State().View.X == 180, "Hand tool tracks release target");
b.SetView(new(100, 50, 1));
Pump();
Check(b.View == new View(100, 50, 1), "Explicit viewport change cancels queued motion");
b.Choose(Tool.Pen);
Reduced = true;
Mouse(new(220, 440), new(230, 440), 0, MouseButton.Middle);
Check(b.View.X == 110, "Reduced motion pans immediately");
b.SetView(new(100, 50, 1));
w.MouseWheel(BoardPoint(new(200, 348)), new Vector(0, 25));
Pump();
Check(b.View.Scale > 1 && Len(b.View.Screen(new P(100, 298)) - new P(200, 348)) < 1e-5, "Wheel anchors at cursor");
b.Fit();
Check(Len(b.View.Screen(b.Items[0].Bounds.Center) - b.Center) < 1, "Fit");
b.All();
b.Delete();
b.Choose(Tool.Pen);
b.SetView(View.Default);
Reduced = false;


void CheckZoomButton(string title, double expected)
{
    Pump();
    var value = (TextBlock)Find("Đặt lại 100%").Content!;
    var shown = new HashSet<string>();
    bool synced = true, pulse = false;
    void Observe(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property != TextBlock.TextProperty) return;
        shown.Add(value.Text!);
        synced &= value.Text == Math.Round(b.View.Scale * 100) + "%";
        pulse |= value.RenderTransform is Avalonia.Media.ScaleTransform { ScaleX: > 1.05 };
    }
    value.PropertyChanged += Observe;
    ClickControl(Find(title));
    var clock = Stopwatch.StartNew();
    while (clock.ElapsedMilliseconds < 1500 && (Math.Abs(b.View.Scale - expected) > .000001 ||
        value.RenderTransform is Avalonia.Media.ScaleTransform { ScaleX: > 1 }))
    { Thread.Sleep(10); Pump(); }
    value.PropertyChanged -= Observe;
    Console.WriteLine($"Zoom {title} {synced} {pulse} {shown.Count} {b.View.Scale} {value.Text}");
    Check(synced && pulse && shown.Count > 2 && Math.Abs(b.View.Scale - expected) < .000001 &&
        value.RenderTransform is Avalonia.Media.ScaleTransform { ScaleX: 1 }, "Animated percentage and final scale " + title);
}
CheckZoomButton("Phóng to", 1.25);
CheckZoomButton("Thu nhỏ", 1);
b.SetView(new(24, 13, .46));
CheckZoomButton("Đặt lại 100%", 1);
b.SetView(new(-55, 175, .46));
CheckZoomButton("Vừa khung", 1);
Check(b.View == View.Default, "Fit also animates the offset");
b.ZoomButton(1.25);
b.ZoomButton(1.25);
Check(b.State().View.Scale == 1.5625, "Rapid button clicks accumulate");
b.SetView(View.Default);
Reduced = true;
ClickControl(Find("Thu nhỏ"));
Check(b.View.Scale == .8, "Reduced motion applies zoom immediately");
Reduced = false;
b.SetView(View.Default);

// A raw sample remains the tip until its next neighbour arrives. Neither
// live nor committed strokes should lag behind the pen to filter jitter.
P[] Zigzag(bool smooth)
{
    b.Smooth = smooth;
    b.Tone = "expert";
    b.History.Load([]);
    b.SetView(View.Default);
    b.Choose(Tool.Pen);
    P Sample(int i) => new(188 + i * 2, 317 + (i % 2 == 0 ? -1 : 1));
    w.MouseDown(BoardPoint(Sample(0)), MouseButton.Left);
    for (int i = 1; i < 124; i++)
        w.MouseMove(BoardPoint(Sample(i)), LeftMouseButton);
    using var live = new SKBitmap(640, 420);
    using var paint = new SKCanvas(live);
    b.Snapshot()(paint);
    Check(live.GetPixel(434, 318).Blue > 120, "Pen cursor leaves the live tip visible");
    b.Snapshot(showCursor: false)(paint);
    Check(live.GetPixel(434, 318).Blue > 120, "Live tip reaches the last sample");
    w.MouseUp(BoardPoint(Sample(124)), MouseButton.Left);
    var points = b.Items.Single().Points!;
    Check(points.Length == 125 && points[0] == Sample(0) && points[^1] == Sample(124), "Both pen endpoints preserved");
    return points;
}
var rawStroke = Zigzag(false);
var smoothStroke = Zigzag(true);
double Jitter(P[] points) => points[1..^1].Average(p => Math.Abs(p.Y - 317));
Check(Jitter(rawStroke) == 1 && Jitter(smoothStroke) < .45, "Smoothing reduces alternating one-pixel noise");
Check(Document.Decode(Document.Encode(b.Items)).Single().Points!.SequenceEqual(smoothStroke), "Smoothed points survive save and load");
b.History.Load([]);
b.Refresh();
Pump();

var nativeItems = Document.Decode(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "whiteboard.mambo-board")));
Check(nativeItems.Length > 0 && Document.Decode(Document.Encode(nativeItems)).Length == nativeItems.Length, "Web file round trip");
void Reject(byte[] bytes)
{
    bool failed = false;
    try
    { Document.Decode(bytes); }
    catch (Exception) { failed = true; }
    Check(failed, "Reject invalid board");
}
Reject("invalid"u8.ToArray());
Reject(Document.Encode([nativeItems[0], nativeItems[0]]));
Reject(Document.Encode([new Item { Kind = "ink", Color = "not a color", Width = 4, Points = [default] }]));
var history = new History();
for (int i = 0; i < 600; i++) history.Commit([.. history.Items, nativeItems[0]]);
for (int i = 0; i < 600; i++) history.Replay(false);
Check(history.Items.Length == 88, "History bounded to 512 actions");

var green = new Item { Kind = "ink", Width = 6, Color = "pupil", Points = [new(8, 33.3), new(65, 33.3), new(137, 33.3)] };
foreach (var dpi in new[] { 1.0, 1.25, 1.5, 2.0 })
{
    foreach (double zoom in new[] { .9, 1.26, 5.0 })
    {
        float density = (float)(dpi * zoom);
        using var map = new SKBitmap(1500, 430);
        using var canvas = new SKCanvas(map);
        canvas.Clear(SKColors.Transparent);
        canvas.Scale(density);
        using var paint = Ink.Pen(SKColors.Blue, 1);
        Ink.DrawItem(canvas, green, paint);
        var alpha = Enumerable.Range(0, 430).Select(y => map.GetPixel((int)(45 * density), y).Alpha).ToArray();
        var pixels = alpha.Sum(v => (double)v / 255);
        Console.WriteLine($"physical width target={6 * density} actual={pixels:F3}");
        Check(alpha.Count(v => v > 0 && v < 255) <= 2 && Math.Abs(pixels - 6 * density) < .26, $"Crisp 6 px at {zoom:P0} DPI {dpi:P0}");
    }
}
b.SetView(new View(-450, -135, 5));
b.WidthPx = 6;
b.Tone = "pupil";
b.Refresh();
w.MouseDown(new(150, 347), MouseButton.Left);
for (int i = 1; i <= 650; i++) w.MouseMove(new(150 + 1.7 * i, 347 + Math.Sin(i * .02) * 112), LeftMouseButton);
Shot("zoom-live");
w.MouseUp(new(1255, 347 + Math.Sin(650 * .02) * 112), MouseButton.Left);
Pump();
Check(b.Items.Length == 1 && b.Items[0].Points!.Length > 600, "Long input preserved at 500%");
Shot("zoom");
using (var im = SKBitmap.Decode(Path.Combine(output, "zoom.png")))
{
    var count = Enumerable.Range(200, 340).Count(y => im.GetPixel(650, y).Green > 180);
    Check(count >= 29 && count < 60, "On-screen zoomed curve width");
}
b.All();
b.Delete();
b.Choose(Tool.Pen);
b.SetView(new(0, 0, .9));
b.WidthPx = 19;
b.Tone = "expert";
b.Refresh();
w.MouseDown(new(100, 404), MouseButton.Left);
for (int i = 0; i < 160; i++) w.MouseMove(new(i % 2 == 0 ? 1250 : 100, i % 2 == 0 ? 220 + i : 460 + i), LeftMouseButton);
foreach (var mode in new[] { "live", "released" })
{
    if (mode == "released")
        w.MouseUp(new(100, 619), MouseButton.Left);
    Shot("fast-" + mode);
    using var im = SKBitmap.Decode(Path.Combine(output, "fast-" + mode + ".png"));
    int changed = 0;
    for (int x = 100; x < 1350; x++)
    for (int y = 650; y < 815; y++)
    if (im.GetPixel(x, y).Blue > 95)
        changed++;
    Check(changed == 0, "No vertical leaks " + mode);
}
b.SetView(View.Default);
b.History.Load(nativeItems);
b.Fit();
b.Refresh();
Shot("art");
var sampleImage = "data:image/png;base64," + Convert.ToBase64String(Ink.Export([green]));
var combined = new Item[]{green,new(){Kind="text",Text="Tiếng Việt 123",Width=285,Height=54,X=170,Y=26,FontSize=25},new(){Kind="image",Width=136,Height=40,X=35,Y=77,Src=sampleImage},
    new(){Kind="table",X=210,Y=89,Width=166,Height=80,Rows=3,Columns=4,LineWidth=1}};
var encoded = Document.Encode(combined);
File.WriteAllBytes(Path.Combine(output, "roundtrip.onlynho-board"), encoded);
using (var exported = SKBitmap.Decode(Ink.Export(Document.Decode(encoded))))
{
    Check(exported.GetPixel(0, 0).Alpha == 0 && exported.Pixels.Count(c => c.Alpha > 0) > 4000, "Transparent PNG with text, images and tables");
}
b.History.Load([]);
b.SetView(View.Default);
b.Choose(Tool.Pen);
Pump();
w.Clipboard!.SetTextAsync("Kiểm thử").GetAwaiter().GetResult();
KeyTap(Key.V, RawInputModifiers.Control);
Pump();
Check(b.Only is { Text: "Kiểm thử", FontFamily: "Consolas", Width: < 200 }, "Paste plain text");
using (var pic = new Avalonia.Media.Imaging.Bitmap(new MemoryStream(Ink.Export([green]))))
{
    w.Clipboard!.SetBitmapAsync(pic).GetAwaiter().GetResult();
    KeyTap(Key.V, RawInputModifiers.Control);
    Thread.Sleep(120);
    Pump();
    Check(b.Only?.Kind == "image", "Paste clipboard image");
}
b.All();
var area0 = Item.Extent(b.Items);
Mouse(BoardPoint(area0.Inflate(6).BottomRight), BoardPoint(area0.Inflate(6).BottomRight + new P(100, 67)), RawInputModifiers.Shift);
var area1 = Item.Extent(b.Items);
Check(area1.Width > area0.Width && Math.Abs(area0.Width / area0.Height - area1.Width / area1.Height) < .01, "Shift proportional resize");
var knob = BoardPoint(new(area1.Center.X, area1.Y - 28));
w.MouseMove(knob);
var rotationCursor = b.Cursor;
Check(rotationCursor != null && rotationCursor != Cursor.Default && rotationCursor != diagonal, "Rotation handle cursor");
w.MouseMove(knob + new P(20, 0));
Check(b.Cursor == Cursor.Default, "Leaving rotation handle restores arrow");
w.MouseDown(knob, MouseButton.Left);
var endRotation = knob + new P(99, 40);
w.MouseMove(endRotation, LeftMouseButton);
Check(b.Cursor == rotationCursor, "Keep rotation cursor during drag");
w.MouseUp(endRotation, MouseButton.Left);
Pump();
Check(b.Cursor == Cursor.Default, "Restore cursor after rotation");
Check(Math.Abs(b.Items[0].Matrix.M12) > .01, "Rotate selection");
KeyTap(Key.Escape);
Check(b.Selected.Count == 0, "Escape deselect");
b.All();
b.Delete();
b.Choose(Tool.Pen);


{
    var image = new Item { Kind = "image", Src = sampleImage, Width = 240, Height = 120, X = 220, Y = 192 };
    b.History.Load([image]);
    b.All();
    Pump();
    var center = BoardPoint(image.Box.Center);
    var handle = center - new P(0, 88);
    var phase = b.DashPhase;
    w.MouseDown(handle, MouseButton.Left);
    w.MouseMove(center + new P(88, 0), LeftMouseButton);
    Until(() => b.DashPhase != phase);
    Check(phase != b.DashPhase, "Dash phase advances while rotating an image");
    w.MouseUp(center + new P(88, 0), MouseButton.Left);
    Pump();
    var rotated = b.Only!;
    var fixedCorner = rotated.Box.TopLeft * rotated.Matrix;
    var sizing = center + new P(-66,126);
    phase = b.DashPhase;
    w.MouseDown(sizing, MouseButton.Left);
    w.MouseMove(sizing + new P(-20, 60), LeftMouseButton);
    Until(() => b.DashPhase != phase);
    Check(phase != b.DashPhase, "Dash phase advances on rotated resize");
    w.MouseUp(sizing + new P(-20,60), MouseButton.Left);
    Pump();
    Check(Math.Abs(b.Only!.Width - 300) < .01 && Math.Abs(b.Only.Height - 140) < .01 &&
        Len(b.Only.Box.TopLeft * b.Only.Matrix - fixedCorner) < .01, "Rotated resize keeps opposite corner fixed");
    Shot("rotated-image");
    phase = b.DashPhase;
    Thread.Sleep(35);
    Pump();
    Check(b.DashPhase == phase, "Dash animation stops on release");
    b.Delete();
    b.Choose(Tool.Pen);
}
{
    // Reuse an edge layer, then move, repaint and remove one link. A stale
    // bitmap would leave a horizontal line at the old position.
    using var frame = new SKBitmap(380, 190);
    using var paint = new SKCanvas(frame);
    var layer = new GraphLayer();
    GraphLink LinkAt(int y, string? tone = null) => new(new(20,y), new(330,y), 0, -1, tone, "", false);
    GraphLink[] links = [LinkAt(45), .. Enumerable.Repeat(LinkAt(150),79)];
    void PaintLinks(View v) => layer.Paint(paint, new Size(380,190), v, links, false, false);
    PaintLinks(View.Default);
    PaintLinks(View.Default);
    var expected = frame.GetPixel(151,45);
    PaintLinks(new View(0,10,1));
    Check(frame.GetPixel(151,55) == expected && frame.GetPixel(151,45) != expected, "Edge cache tracks pan and does not ghost");
    links = [LinkAt(76), .. links.Skip(1)];
    PaintLinks(View.Default);
    links = [LinkAt(85), .. links.Skip(1)];
    PaintLinks(View.Default);
    Check(frame.GetPixel(151,85) == expected && frame.GetPixel(151,76) != expected, "Live edges move over stationary layer");
    links = [LinkAt(85,"rose"), .. links.Skip(1)];
    PaintLinks(View.Default);
    Check(frame.GetPixel(151,85).Red > expected.Red, "Recolor invalidates cached edge");
    links = [];
    PaintLinks(View.Default);
    Check(frame.GetPixel(151,85) == SKColor.Parse(GraphPaper), "Clearing graph clears cached edges");
}
var dense = Enumerable.Range(0, 1000).Select(i => new Item
{
    Kind = "ink",
    Color = Tones.All.Keys.ElementAt(i % 12),
    Width = 2 + i % 3,
    Points = Enumerable.Range(0, 24).Select(k => new P(8 + i % 40 * 35 + k * 1.2, 18 + i / 40 * 33 + Math.Sin((i + k) * .32) * 11)).ToArray()
}).ToArray();
b.History.Load(dense);
// Compare the same canvas size across window layouts.
w.Width += 1440 - b.Bounds.Width;
w.Height += 848 - b.Bounds.Height;
Pump();
Check(b.Bounds.Size == new Size(1440, 848), "Fixed 1440x848 bench viewport");
using (var bitmap = new SKBitmap(1440, 848))
using (var surface = new SKCanvas(bitmap))
{
    void TimeFrames(string name, int n, Action<int> draw)
    {
        for (int i = 0; i < 4; i++)
            draw(i);
        var times = new double[n];
        for (int i = 0; i < n; i++)
        {
            long t0 = Stopwatch.GetTimestamp();
            draw(i);
            surface.Flush();
            times[i] = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        }
        Array.Sort(times);
        Console.WriteLine($"BENCH {name}: {n} frames, p50={times[n / 2]:F2} ms, p95={times[n * 95 / 100]:F2} ms");
    }
    b.View = View.Default;
    b.Snapshot()(surface);
    w.MouseDown(new P(300, 340), MouseButton.Middle);
    TimeFrames("1000 strokes pan", 45, i => { b.View = new View(i * 3, -i * 2, 1); b.Snapshot()(surface); });
    TimeFrames("1000 strokes fractional pan", 45, i => { b.View = new View(i * 3 + .35, -i * 2 + .6, 1); b.Snapshot()(surface); });
    w.MouseUp(new P(300, 340), MouseButton.Middle);
    b.View = View.Default;
    w.MouseDown(new(191, 216), MouseButton.Left);
    w.MouseMove(new(753, 376), LeftMouseButton);
    TimeFrames("1000 strokes + live pen", 90, i => b.Snapshot()(surface));
    w.MouseUp(new(832, 430), MouseButton.Left);
    Check(b.Items.Length == 1001, "Heavy board pen commit");
    // Measure actual pointer events plus the Skia CPU paint, not just mask queries.
    b.History.Load(dense);
    b.SetView(View.Default);
    b.WidthPx = 5;
    b.Choose(Tool.Pen);
    Pump();
    P Writing(int i) => BoardPoint(new P(170 + i * 3, 370 + 85 * Math.Sin(i * .07)));
    w.MouseDown(Writing(0), MouseButton.Left);
    int sample = 0;
    TimeFrames("1000 strokes + moving pen (input and paint)", 320, _ =>
    {
        w.MouseMove(Writing(++sample), LeftMouseButton);
        b.Snapshot()(surface);
    });
    w.MouseUp(Writing(sample), MouseButton.Left);
    Check(b.Items.Length == 1001 && b.Items[^1].Points!.Length == sample + 1, "Dense pen retains every sampled position");
    b.History.Load(dense);
    b.Choose(Tool.Eraser);
    b.Eraser = 30;
    b.Square = false;
    Pump();
    var dragTimes = new List<double>();
    var releaseTimes = new List<double>();
    for (int sweep = 0; sweep < 5; sweep++)
    {
        P At(int i) => BoardPoint(new P(106 + i * 9, 188 + 88 * sweep + Math.Sin(i * .1) * 57));
        w.MouseDown(At(0), MouseButton.Left);
        for (int i = 1; i <= 110; i++)
        {
            var start = Stopwatch.GetTimestamp();
            w.MouseMove(At(i), LeftMouseButton);
            b.Snapshot()(surface);
            surface.Flush();
            dragTimes.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
        var stop = Stopwatch.GetTimestamp();
        w.MouseUp(At(110), MouseButton.Left);
        b.Snapshot()(surface);
        surface.Flush();
        releaseTimes.Add(Stopwatch.GetElapsedTime(stop).TotalMilliseconds);
    }
    dragTimes.Sort();
    releaseTimes.Sort();
    Console.WriteLine($"BENCH 1000 strokes + live eraser: {dragTimes.Count} samples, p50={dragTimes[dragTimes.Count / 2]:F2} ms, p95={dragTimes[dragTimes.Count * 95 / 100]:F2} ms, release median={releaseTimes[2]:F2} ms");
    var modified = b.Items;
    Check(modified != dense && modified.Any(x => x.Cuts is { Length: > 0 }), "Dense erase persisted");
    for (int i = 0; i < 5; i++) b.Replay(false);
    Check(b.Items == dense, "Undo all dense eraser gestures");
    for (int i = 0; i < 5; i++) b.Replay(true);
    Check(b.Items == modified, "Redo all dense eraser gestures");
    b.Choose(Tool.Pen);
    var physicsPair = new GraphModel();
    physicsPair.Parse("1 2");
    physicsPair.Lock(false);
    var anchor = physicsPair.Nodes["1"].Position;
    var free = physicsPair.Nodes["2"].Position;
    physicsPair.Tick("1", .5);
    var halfway = physicsPair.Nodes["2"].Position;
    physicsPair.Tick("1", .5);
    Check(physicsPair.Nodes["1"].Position == anchor && halfway != free && physicsPair.Nodes["2"].Position != halfway,
        "Pinned graph moves neighbors on each 120 Hz frame");
    GraphModel Pair(string edges = "1 2")
    {
        var model = new GraphModel();
        model.Parse(edges);
        model.Nodes["1"] = new Node("1", new P(315, 240));
        model.Nodes["2"] = new Node("2", new P(445, 240));
        return model;
    }
    void Pull(GraphModel model, P delta, double dt)
    {
        var before = model.Nodes["1"];
        model.Nodes["1"] = before with { Position = before.Position + delta };
        model.Tick("1", dt, delta);
        if (model.Nodes["1"].Position != before.Position + delta)
            throw new Exception("Solver shifted pinned vertex");
    }
    var pulled = Pair();
    Pull(pulled, new P(8, 0), 1);
    Check(pulled.Nodes["2"].Position.X > 446, "Adjacent vertex follows within the first drag frame");
    var parallel = Pair("1 2\n2 1\n2 1\n1 1");
    Pull(parallel, new P(8, 0), 1);
    Check(Math.Abs(parallel.Nodes["2"].Position.X - pulled.Nodes["2"].Position.X) < .5,
        "Parallel and reversed edges do not multiply drag velocity");
    var lockedPair = Pair();
    lockedPair.Lock(true);
    Pull(lockedPair, new P(-10, 20), .5);
    Check(lockedPair.Nodes["2"].Position == new P(445, 240) && lockedPair.Nodes["2"].Velocity == default,
        "Locked neighbor ignores drag and velocity");
    var separate = Pair("1\n2");
    Pull(separate, new P(0, 8), 1);
    Check(Math.Abs(separate.Nodes["2"].Position.Y - 240) < .1, "Unconnected vertices receive no drag coupling");
    P MoveAt(double dt)
    {
        var pair = Pair();
        for (double time = 0; time < 12; time += dt) Pull(pair, new P(-4, 1) * dt, dt);
        return pair.Nodes["2"].Position;
    }
    Check(Len(MoveAt(1) - MoveAt(.5)) < .01 && Len(MoveAt(2) - MoveAt(.5)) < .01,
        "Neighbor response is consistent at 30, 60 and 120 Hz");
    var jump = Pair();
    Pull(jump, new P(130, 0), .25);
    Check(Len(jump.Nodes["2"].Position - new P(445,240)) < 5, "Crossing a vertex caps the transmitted impulse");
    for (int i = 0; i < 520; ++i) jump.Tick(null);
    Check(jump.Tick(null) < .15, "Overlapping vertices settle after release");
    var rewired = Pair();
    rewired.Parse("2 2\n1");
    Pull(rewired, new P(0, 8), 1);
    Check(Math.Abs(rewired.Nodes["2"].Position.Y - 240) < .1, "Changing links at the same edge count rebuilds endpoints");
    var heavy = new GraphModel();
    Check(heavy.Parse(string.Join("\n", Enumerable.Range(0, 400).Select(i => $"{i % 100} {(i * 3 + i / 100 + 1) % 100}"))), "Graph 100 nodes/400 edges");
    TimeFrames("100 vertices 400 edges physics", 160, i => heavy.Tick(null));
    Check(heavy.Nodes.Values.All(n => double.IsFinite(n.Position.X + n.Position.Y)), "Physics stable");
    Check(!heavy.Parse(heavy.Source() + "\n1 1") && heavy.Edges.Count == 400, "Reject 401st edge");
}
w.Width = 1440;
w.Height = 900;
b.History.Load([]);
b.Refresh();
Pump();

using (var bitmap = new SKBitmap(1440, 848))
using (var surface = new SKCanvas(bitmap))
{
    var layer = new BoardLayer();

    void CompareFrame(Item[] current, View camera, float dpi, string description)
    {
        surface.ResetMatrix();
        surface.Clear(SKColors.Transparent);
        surface.Scale(dpi, dpi);
        var size = new Size(1440 / dpi, 848 / dpi);
        layer.Paint(surface, size, camera, current, false);
        surface.Flush();
        var full = bitmap.Pixels;
        surface.Clear(SKColors.Transparent);
        layer.Paint(surface, size, camera, current, true);
        surface.Flush();
        Check(full.SequenceEqual(bitmap.Pixels), "Compare vector vs cached pixels " + description);
    }
    var hundred = dense[..100];
    CompareFrame(hundred, View.Default, 1, "initial");
    var original = bitmap.Pixels;
    for (int i = 0; i < 30; i++)
    {
        var pan = new View(i * 4, i * 2, 1);
        surface.Clear(SKColors.Transparent);
        layer.Paint(surface, new Size(1440, 848), pan, hundred, true, true);
    }
    surface.Clear(SKColors.Transparent);
    layer.Paint(surface, new Size(1440, 848), View.Default, hundred, true, true);
    Check(original.SequenceEqual(bitmap.Pixels), "Pan preview never accumulates artifacts");
    CompareFrame(hundred, new(48, 15, 1), 1, "pan right down");
    CompareFrame(hundred, new(-62, -12, 1), 1, "pan left up");
    CompareFrame(hundred, View.Default, 1, "pan back to origin");
    CompareFrame([.. hundred, green], View.Default, 1, "new stroke");
    CompareFrame(hundred, View.Default, 1, "undo");
    CompareFrame(hundred, View.Default, 1.25f, "DPI change");
    surface.Translate(.4f, .2f);
    var fractionalSize = new Size(1151, 677);
    layer.Paint(surface, fractionalSize, View.Default, hundred, true);
    foreach (var offset in new[] { 31.7, -31.7 })
    {
        surface.Clear(SKColors.Transparent);
        layer.Paint(surface, fractionalSize, new View(offset, -offset, 1), hundred, true, true);
        Check(Enumerable.Range(2, 843).All(y => bitmap.GetPixel(40, y).Alpha == 255 &&
            bitmap.GetPixel(1399, y).Alpha == 255) &&
            Enumerable.Range(2, 1435).All(x => bitmap.GetPixel(x, 40).Alpha == 255 &&
            bitmap.GetPixel(x, 806).Alpha == 255), "No seams during diagonal pan at 125% DPI " + offset);
    }
    CompareFrame(hundred, new(11.2, -4.8, 1), 1.25f, "pan at 125% DPI");
    CompareFrame(hundred, new(-320, -96, 5), 1.25f, "zoom to 500%");
    CompareFrame([.. hundred.Skip(1), green], new(-320, -96, 5), 1.25f, "replace same count");
    CompareFrame(hundred, new(-43.5, 27.2, 1.26), 1.5f, "fractional zoom and pan");
}
// Cover both passes over the cache: transient, composited ink and the
// authoritative re-render of a committed, possibly transformed, cut.
var scene = dense.Concat(combined).ToArray();
var longStroke = new Item { Kind = "ink", Width = 14, Points = [new(100, 320), new(800, 320)] };
scene = [.. scene, longStroke.Apply(new Matrix(-1, 0, 0, 1, 1120, 0))];
var sweepTest = new EraserStroke(scene);
sweepTest.Sweep(new(525, 260), new(525, 330), 28, false, false);
var firstTrail = sweepTest.Trail;
sweepTest.Sweep(new(525, 330), new(525, 455), 28, false, false);
var result = sweepTest.Commit();
Check(combined.All(item => result.Any(x => ReferenceEquals(item, x))), "Eraser preserves unrelated content");
Check(!Ink.Hit(result[^1], new(525, 320), 1) && Ink.Hit(result[^1], new(476, 320), 1), "Mirrored ink has a local cut");
Check(Ink.Hit(scene[^1], new(525, 320), 1), "Original hit mask is independent of the gesture");
Check(!Ink.Hit(Document.Decode(Document.Encode(result))[^1], new(525, 320), 1), "Mirrored gap survives reload");
using (var bitmap = new SKBitmap(1080, 740))
using (var surface = new SKCanvas(bitmap))
{
    var layer = new BoardLayer();
    var size = new Size(864, 592);
    surface.Scale(1.25f);
    layer.Paint(surface, size, View.Default, scene, true);
    var original = bitmap.Pixels;
    layer.Preview(surface, size, View.Default, scene, firstTrail);
    layer.Paint(surface, size, View.Default, scene, true);
    layer.Preview(surface, size, View.Default, scene, sweepTest.Trail);
    Check(bitmap.GetPixel(656, 400).Blue < 96, "Live eraser clears ink at 125% DPI");
    layer.Paint(surface, size, View.Default, scene, true);
    layer.Preview(surface, size, View.Default, scene, null);
    Check(original.SequenceEqual(bitmap.Pixels), "Cancelling an erase restores the original frame");
    layer.Paint(surface, size, View.Default, result, true, patch: new BoardPatch(scene, result, sweepTest.Damage));
    var partial = bitmap.Pixels;
    layer.Paint(surface, size, View.Default, result, false);
    var differences = bitmap.Pixels.Zip(partial).Count(pair => pair.First != pair.Second);
    Check(differences == 0, $"Partial repaint equals full vector redraw ({differences} differing pixels)");

    var underlay = combined[3] with { X = 230, Y = 205, LineWidth = 5, Color = "pupil" };
    var over = longStroke.Move(new P(0, -115));
    Item[] layered = [underlay, over];
    var mixed = new EraserStroke(layered);
    mixed.Sweep(new(272, 173), new(272, 232), 24, true, false);
    layer.Paint(surface, size, View.Default, layered, true);
    layer.Preview(surface, size, View.Default, layered, mixed.Trail);
    Check(bitmap.GetPixel(340, 256).Green > 225, "Live erase reveals a table beneath the stroke");
    var remaining = mixed.Commit();
    Check(ReferenceEquals(remaining[0], underlay) && remaining[1].Cuts?.Length == 1, "Square cut affects only ink");
    var throughGap = new EraserStroke(remaining);
    throughGap.Sweep(new(272, 203), new(272, 208), 10, false, true);
    Check(!throughGap.Changed, "Whole-stroke eraser ignores an existing gap");
}
var many = Enumerable.Range(0, 10000).Select(i => new Item
{
    Kind = "ink", Width = 4, Points = [new(i % 100 * 80, i / 100 * 80), new(i % 100 * 80 + 40, i / 100 * 80)]
}).ToArray();
var stress = Stopwatch.StartNew();
var sweepGrid = new EraserStroke(many);
for (int i = 0; i < 1000; i++)
    sweepGrid.Sweep(new(30, i * 8 - 4), new(30, i * 8 + 4), 20, false, false);
var swept = sweepGrid.Commit();
Console.WriteLine($"BENCH 10000 strokes: index + 1000 partial sweeps + commit {stress.Elapsed.TotalMilliseconds:F2} ms");
Check(swept.Count(i => i.Cuts != null) == 100, "10k spatial index visits exactly the intersecting strokes");
var wholeGrid = new EraserStroke(many);
wholeGrid.Sweep(new(30, -5), new(30, 7999), 20, false, true);
Check(wholeGrid.Commit().Length == 9900, "Fast whole-stroke sweep spans the grid");
var stack = Enumerable.Range(0, 200).Select(i => longStroke with
{
    Id = i.ToString(), Points = [new(40, 200 + i), new(680, 400 - i)]
}).ToArray();
var overlap = new EraserStroke(stack);
stress.Restart();
overlap.Sweep(new(360, 250), new(360, 350), 26, false, false);
var gaps = overlap.Commit();
Console.WriteLine($"BENCH 200 crossing strokes: cold sweep and commit {stress.Elapsed.TotalMilliseconds:F2} ms");
Check(gaps.Length == stack.Length && gaps.All(i => i.Cuts?.Length == 1 && !Ink.Hit(i, new(360, 300), 1)), "Cut 200 overlapping strokes");

var tangle = new Item
{
    Kind = "ink",
    Width = 19,
    Color = "expert",
    Points = Enumerable.Range(0, 420).Select(i => new P(
    730 + 610 * Math.Sin(i * 2.52), 398 + 285 * Math.Cos(i * .83))).ToArray()
};
b.History.Load([tangle]);
b.Choose(Tool.Eraser);
b.Square = false;
b.Eraser = 25;
Pump();
var timer = Stopwatch.StartNew();
var mask = Ink.Mask(tangle);
Console.WriteLine($"BENCH 420-point crossing stroke mask {timer.Elapsed.TotalMilliseconds:F2} ms");
var sampleCut = new Cut(new P(710, 370), new P(730, 390), 25, "round");
using (var path = Ink.Sweep(sampleCut))
{
    timer.Restart();
    int hits = 0;
    for (int i = 0; i < 1000; i++)
    if (mask.Touches(path))
        hits++;
    Console.WriteLine($"BENCH 1000 eraser hits {timer.Elapsed.TotalMilliseconds:F2} ms");
    Check(hits == 1000, "Eraser hit test with self-intersections");
}
var originalState = w.WindowState;
var originBeforeFocus = BoardPoint(default);
var headerHeights = new HashSet<double>();
w.Pad.RowDefinitions[0].PropertyChanged += (_, args) =>
{
    var height = w.Pad.RowDefinitions[0].Height.Value;
    if (height is > 0 and < 52) headerHeights.Add(height);
};
KeyTap(Key.F11);
Until(() => BoardPoint(default) == default);
Check(headerHeights.Count > 2, "F11 animates the toolbar out");
headerHeights.Clear();
Check(w.WindowState == WindowState.FullScreen && BoardPoint(default) == default && b.Bounds.Height > 0, "F11 expands the board to the screen origin");
Check(Find("Vừa khung") != null, "Zoom controls stay accessible");
Shot("fullscreen");
Mouse(BoardPoint(new(700, 70)), BoardPoint(new(700, 710)));
Check(b.Items.Single().Cuts?.Length > 0, "Erase across intersecting curves");
Shot("crossing-erased");
using (var im = SKBitmap.Decode(Path.Combine(output, "crossing-erased.png")))
{
    Check(!Enumerable.Range(129, 500).Any(y => im.GetPixel((int)BoardPoint(new(700, 0)).X, (int)BoardPoint(new(700, y)).Y).Blue > 96), "Eraser leaves clean gap");
}
KeyTap(Key.F11);
Until(() => BoardPoint(default) == originBeforeFocus);
Check(headerHeights.Count > 2, "F11 animates the toolbar back in");
Check(w.WindowState == originalState && BoardPoint(default) == originBeforeFocus, "Restore original window and header positions");
KeyTap(Key.Z, RawInputModifiers.Control);
Check(b.Items[0].Cuts == null, "Undo eraser");
b.History.Load([green]);
b.Eraser = 156;
Mouse(new P(305, 277), new P(305, 326));
Check(b.Items.Single() == green, "Missed cuts leave history alone");
b.History.Load([green.Move(new P(280, 326))]);
Mouse(BoardPoint(new(223, 359)), BoardPoint(new(467, 359)));
Check(b.Items.Length == 0, "Completely erased transformed stroke removed");
b.Choose(Tool.Pen);
b.WidthPx = 4;
b.Refresh();
Pump();
Slider PenSlider() => w.Pad.GetVisualDescendants().OfType<Slider>().Single(c => c.IsEffectivelyVisible);
PenSlider().Value = 5;
KeyTap(Key.OemMinus, RawInputModifiers.Control);
Check(b.WidthPx == 4 && PenSlider().Value == 4, "Slider then Ctrl- stays synchronized");
KeyTap(Key.OemMinus, RawInputModifiers.Control);
w.MouseWheel(new P(530, 243), new Vector(0, 1), RawInputModifiers.Control);
Pump();
Check(b.WidthPx == 4 && PenSlider().Value == 4, "Ctrl wheel pen");
w.MouseDown(new(211, 310), MouseButton.Left);
w.MouseMove(new(318, 341), LeftMouseButton);
KeyTap(Key.Escape);
w.MouseUp(new(406, 308), MouseButton.Left);
Check(!b.Held && b.Items.Length == 0, "Cancel mid-stroke and release capture");
b.Choose(Tool.Line);
Mouse(new(179, 310), new(811, 462));
Check(b.Items.Single().Points!.Length == 2, "Line tool");
b.Choose(Tool.Select);
Mouse(new(119, 260), new(877, 507));
Check(b.Selected.Count == 1, "Marquee selection");
ClickControl(Find("rose"));
Check(b.Only?.Color == "rose", "Recolor selection");
KeyTap(Key.Delete);
b.Choose(Tool.Pen);
Pump();
ClickControl(Find("Ô nhớ màu"));
ClickControl(Find("Mặc định"));
Check(w.Pad.Colors[0] == "rose", "Store custom palette slot");
ClickControl(Find("sky"));
ClickControl(Find("rose"));
Check(b.Tone == "rose", "Switch pen color");
var dialog = Pick(w, "#9b7fe4");
Pump();
var picker = w.OwnedWindows.Single();
var color = picker.GetVisualDescendants().OfType<ColorView>().Single();
color.Color = Avalonia.Media.Color.Parse("#acbead");
Pump();
var accept = picker.GetVisualDescendants().OfType<Button>().Single(c => ToolTip.GetTip(c)?.ToString() == "OK");
var okPoint = accept.TranslatePoint(new P(accept.Bounds.Width / 2, accept.Bounds.Height / 2), picker)!.Value;
picker.MouseMove(okPoint);
picker.MouseDown(okPoint, MouseButton.Left);
picker.MouseUp(okPoint, MouseButton.Left);
Pump();
Check(dialog.IsCompletedSuccessfully && dialog.Result == "#acbead", "Color picker dialog");
b.Choose(Tool.Pen);
Pump();



w.Select(1);
Pump();
{
    var initialGraph = w.Network.State();
    var sample = new GraphState(
        [new("a", new(154, 156), true), new("b", new(434, 156), true),
         new("c", new(434, 356), true), new("d", new(154, 356), true)],
        [new("a","b"), new("a","b"), new("b","c"), new("c","d"), new("d","d")],
        false, null, "", false, View.Default, 760, 480, GraphMode.Move, false);
    w.Network.Restore(sample);
    graph.Focus();
    Pump();
    var model = graph.Model;
    var oldView = graph.View;
    var wheelAt = GraphPoint(graph.Actual.Screen(new P(245, 230)));
    w.MouseWheel(wheelAt, new Vector(0, 1), RawInputModifiers.Shift);
    Pump();
    Check(w.Network.Previewing && graph.Mode == GraphMode.Move && graph.View == oldView, "Graph Shift wheel previews without zoom");
    Shot("graph-quick");
    KeyTap(Key.LeftShift);
    Check(!w.Network.Previewing && graph.Mode == GraphMode.Pointer, "Shift release selects graph pointer");
    w.MouseWheel(wheelAt, new Vector(0, -1), RawInputModifiers.Shift);
    KeyTap(Key.Escape);
    KeyTap(Key.LeftShift);
    Check(!w.Network.Previewing && graph.Mode == GraphMode.Pointer, "Escape cancels graph tool preview");
    P At(double x, double y) => GraphPoint(graph.Actual.Screen(new P(x, y)));
    var fromBox = At(485, 213);
    var endBox = At(110, 102);
    w.MouseDown(fromBox, MouseButton.Left);
    w.MouseMove(endBox, LeftMouseButton);
    Pump();
    Shot("graph-pointer");
    w.MouseUp(endBox, MouseButton.Left);
    Pump();
    Check(graph.VertexCount == 2 && graph.EdgeCount == 2 && graph.View == oldView,
        "Reverse marquee selects both parallel edges and vertices");
    Mouse(At(105, 285), At(200, 390), RawInputModifiers.Control);
    Check(graph.VertexCount == 3 && graph.EdgeCount == 3, "Ctrl marquee adds vertex and loop");
    w.MouseDown(fromBox, MouseButton.Left);
    w.MouseMove(endBox, LeftMouseButton);
    KeyTap(Key.Escape);
    w.MouseUp(endBox, MouseButton.Left);
    Check(graph.Count == 6, "Escape during marquee preserves selection");
    Mouse(wheelAt, wheelAt + new P(41, 22), 0, MouseButton.Middle);
    Until(() => Len(At(245,230) - wheelAt - new P(41,22)) < .01);
    Check(graph.Count == 6 && Len(At(245,230) - wheelAt - new P(41,22)) < .01, "Middle pan preserves marquee selection");
    graph.SetView(oldView);
    Mouse(wheelAt, wheelAt);
    Check(graph.Count == 0, "Pointer click on background deselects");
    graph.Choose(GraphMode.Move);
    Pump();
    Mouse(fromBox, endBox);
    Check(graph.VertexCount == 2 && graph.EdgeCount == 2 && graph.SavedView == oldView,
        "Move tool selects on background without panning");
    Mouse(wheelAt, wheelAt);
    void TogglePoint(P world)
    {
        var screen = GraphPoint(graph.Actual.Screen(world));
        Mouse(screen, screen, RawInputModifiers.Control);
    }
    void ToggleNode(string id) => TogglePoint(model.Nodes[id].Position);
    void ToggleEdge(int i)
    {
        var e = model.Edges[i];
        TogglePoint(LinkCurve.Of(model.Nodes[e.A].Position, model.Nodes[e.B].Position, e, false).Label);
    }
    ToggleNode("a");
    ToggleNode("b");
    ToggleEdge(0);
    ToggleEdge(1);
    ToggleEdge(0);
    ToggleEdge(4);
    Check(graph.VertexCount == 2 && graph.EdgeCount == 2, "Ctrl click toggles nodes, parallel edges and self-loops independently");
    ClickControl(Find("Màu của phần tử"));
    ClickControl(Find("sky"));
    ClickControl(Find("rose"));
    Check(model.Edges.Select(e => e.Tone).SequenceEqual(new string?[] { null, "rose", null, null, "rose" }) &&
        model.Nodes.Values.Where(n => n.Tone == "rose").Select(n => n.Label).SequenceEqual(["a","b"]), "Repeated mixed recoloring preserves exact edge identity");
    Shot("graph-selection");
    ClickControl(Find("Mở khóa đỉnh đã chọn"));
    Check(!model.Nodes["a"].Locked && !model.Nodes["b"].Locked && model.Nodes["c"].Locked && model.Nodes["d"].Locked, "Unlock only selected vertices");
    ClickControl(Find("Khóa đỉnh đã chọn"));
    Check(model.Nodes.Values.All(n => n.Locked), "Lock selected vertices");
    KeyTap(Key.Delete);
    Check(model.Nodes.Count == 2 && model.Edges.Single().Key == "c\nd\n" && graph.Count == 0, "Delete mixed selection and incident edges only");
    w.Network.Restore(sample);
    model = graph.Model;
    KeyTap(Key.A, RawInputModifiers.Control | RawInputModifiers.Shift);
    Check(graph.VertexCount == 4 && graph.EdgeCount == 0, "Ctrl Shift A selects vertices only");
    KeyTap(Key.A, RawInputModifiers.Control | RawInputModifiers.Alt);
    Check(graph.VertexCount == 4 && graph.EdgeCount == 0, "Ctrl Alt A no longer selects edges");
    w.KeyPress(Key.Tab, RawInputModifiers.Control, PhysicalKey.Tab, "");
    Pump();
    Check(graph.IsFocused && graph.VertexCount == 4, "Ctrl Tab preserves graph focus and selection");
    KeyTap(Key.A, RawInputModifiers.Control);
    Check(graph.VertexCount == 0 && graph.EdgeCount == 5, "Ctrl Tab A selects edges only");
    w.KeyRelease(Key.Tab, RawInputModifiers.Control, PhysicalKey.Tab, "");
    KeyTap(Key.A, RawInputModifiers.Control);
    Check(graph.Count == 9, "Ctrl A selects the whole graph");
    graph.Colorize("sky");
    Check(model.Nodes.Values.All(x => x.Tone == "sky") && model.Edges.All(x => x.Tone == "sky"), "Apply one color to all graph elements");
    KeyTap(Key.Escape);
    ClickControl(Find("Danh sách cạnh"));
    var list = w.Network.GetVisualDescendants().OfType<TextBox>().Single(t => t.AcceptsReturn);
    list.Focus();
    KeyTap(Key.A, RawInputModifiers.Control);
    Check(graph.Count == 0 && list.SelectedText.Length > 0, "Ctrl A stays in the edge list editor");
    graph.Choose(GraphMode.Pointer);
    var original = model.Nodes["a"].Position;
    var samples = new List<P>();
    bool tracking = true;
    void SampleTree(TimeSpan now)
    {
        if (!tracking) return;
        samples.Add(graph.DisplayPosition("a"));
        w.RequestAnimationFrame(SampleTree);
    }
    w.RequestAnimationFrame(SampleTree);
    ClickControl(Find("Xếp dạng cây"));
    var goal = model.Nodes["a"].Position;
    Until(() => graph.DisplayPosition("a") == goal && graph.SavedView == graph.View);
    tracking = false;
    Check(list.IsEffectivelyVisible && w.Network.State().ShowData && model.Tree, "Tree button keeps edge list open");
    Check(samples.Where(x => x != original && x != goal).Distinct().Count() >= 3 && graph.DisplayPosition("a") == goal, "Tree layout interpolates between node positions");
    Check(model.Nodes.Values.All(n => GraphPoint(graph.Actual.Screen(n.Position)).X < list.TranslatePoint(default, w)!.Value.X), "Tree avoids the open panel");
    Shot("graph-tree-open");
    var panel = list.GetVisualAncestors().OfType<Border>().First(border => border.Parent == w.Network);
    bool fading = false;
    panel.PropertyChanged += (_, args) => { if (args.Property == Visual.OpacityProperty && panel.Opacity is > 0 and < 1 && !panel.IsHitTestVisible) fading = true; };
    KeyTap(Key.Escape);
    Until(() => !list.IsEffectivelyVisible);
    Check(fading && !w.Network.State().ShowData && !list.IsEffectivelyVisible, "Closing edge list fades and stops taking clicks");
    Until(() => graph.View == graph.FitView());
    Check(graph.View == graph.FitView(), "Closing the tree panel centers an untouched layout");
    graph.Fit();
    var startPan = GraphPoint(graph.Center);
    var endPan = startPan + new P(110, 34);
    var offsets = new List<double>();
    bool following = true;
    void SampleGraphPan(TimeSpan now)
    {
        if (!following) return;
        offsets.Add(graph.View.X);
        w.RequestAnimationFrame(SampleGraphPan);
    }
    w.MouseDown(startPan, MouseButton.Middle);
    w.RequestAnimationFrame(SampleGraphPan);
    w.MouseUp(endPan, MouseButton.Middle);
    var expected = graph.SavedView;
    Until(() => graph.View == expected);
    following = false;
    Check(offsets.Where(x => x > 0 && x < expected.X).Distinct().Count() >= 3 &&
        Len(graph.Actual.Screen(new P(380,240)) - graph.Center - new P(110,34)) < .001, "Graph glides to middle-button release without snapping");
    graph.Fit();
    var emptyArea = GraphPoint(graph.Actual.Screen(new P(80, 230)));
    var beforeDrag = graph.Actual.Screen(new P(0, 0));
    Mouse(emptyArea, emptyArea + new P(80, 10));
    Until(() => graph.View == graph.SavedView);
    Check(graph.Mode == GraphMode.Pointer && graph.Actual.Screen(new P(0, 0)) == beforeDrag,
        "Tree layout retains pointer and left drag keeps the view fixed");
    graph.Add(new P(-2700, 1600));
    graph.Add(new P(4500, -3200));
    var far = model.Nodes[graph.Vertex!].Position;
    Check(far == new P(4500,-3200) && model.Nodes.Values.Any(n => n.Position == new P(-2700,1600)), "Place nodes outside all four old boundaries");
    graph.Fit();
    Check(model.Nodes.Values.All(n => graph.Area.Contains(graph.Actual.Screen(n.Position))), "Fit includes distant vertices");
    w.Network.Restore(initialGraph);
    graph.Focus();
    Pump();
}
var g = graph.Model;
Check(g.Nodes.Count == 7 && g.Edges.Count == 10, "Graph example");
graph.Choose(GraphMode.Edge);
KeyTap(Key.Tab);
KeyTap(Key.Enter);
KeyTap(Key.Tab);
KeyTap(Key.Space);
Check(g.Edges.Count == 11 && graph.Edge is { A: "1", B: "2" }, "Connect by keyboard");
KeyTap(Key.Delete);
graph.Choose(GraphMode.Move);
KeyTap(Key.Tab, RawInputModifiers.Shift);
Check(graph.Edge == g.Edges.Last(), "Reverse edge traversal");
KeyTap(Key.Escape);
Check(graph.Edge == null && graph.Vertex == null, "Clear graph selection");
ClickControl(Find("Khóa tất cả"));
Check(g.Nodes.Values.All(n => n.Locked), "Lock all");
ClickControl(Find("Thêm đỉnh"));
Reduced = true;
P NodePoint(string id) => GraphPoint(graph.Actual.Screen(g.Nodes[id].Position));
void TapNode(string id) { var p = NodePoint(id); Click(p.X, p.Y); }
var target = GraphPoint(graph.Actual.Screen(new P(112, 78)));
Click(target.X, target.Y);
Check(graph.Vertex == "8" && Len(NodePoint("8") - target) < 1, "Create vertex at pointer");
ClickControl(Find("Nối cạnh"));
TapNode("8");
TapNode("1");
Check(g.Edges.Count == 11 && graph.Edge is { A: "8", B: "1" }, "Connect edge");
ClickControl(Find("Màu của phần tử"));
ClickControl(Find("grandmaster"));
Check(g.Edges[^1].Tone == "grandmaster", "Edge color");
KeyTap(Key.Delete);
Check(g.Edges.Count == 10, "Delete single edge");
ClickControl(Find("Di chuyển"));
var dragStart = NodePoint("8");
w.MouseDown(dragStart, MouseButton.Left);
w.MouseMove(dragStart + new P(1, 1), LeftMouseButton);
var queuedFrame = graph.Snapshot();
for (int i = 2; i <= 25; i++)
    w.MouseMove(dragStart + new P(i, i), LeftMouseButton);
Check(Len(NodePoint("8") - dragStart - new P(25, 25)) < .001,
    "Pinned node uses latest input before the next simulation tick");
{
    using var frame = new SKBitmap((int)graph.Bounds.Width, (int)graph.Bounds.Height);
    using var canvas = new SKCanvas(frame);
    queuedFrame(canvas);
    var inside = graph.Actual.Screen(g.Nodes["8"].Position + new P(14, 6));
    Check(frame.GetPixel((int)inside.X, (int)inside.Y) == SKColor.Parse(Gold),
        "A queued graph frame draws the newest position of the grabbed node");
}
w.MouseUp(target + new P(37, 35), MouseButton.Left);
Pump();
Check(Len(NodePoint("8") - target - new P(37, 35)) < 1, "Drag vertex");
KeyTap(Key.L);
Check(!g.Nodes["8"].Locked, "Unlock with L");
KeyTap(Key.L);
Check(g.Nodes["8"].Locked, "Lock with L");
ClickControl(Find("sky"));
Check(g.Nodes["8"].Tone == "sky", "Vertex color");
KeyTap(Key.Delete);
Check(g.Nodes.Count == 7, "Delete vertex");
ClickControl(Find("Danh sách cạnh"));
var input = w.Network.GetVisualDescendants().OfType<TextBox>().Single(t => t.AcceptsReturn);
var root = w.Network.GetVisualDescendants().OfType<TextBox>().Single(t => !t.AcceptsReturn);
input.Text = "1 2 5\n2 3 \"a b\"\n2 3 -7\n3 1\n3 3\n4";
Pump();
Check(g.Nodes.Count == 4 && g.Edges.Count == 5 && g.Edges[1].Weight == "a b" && g.Edges[1].Bend != g.Edges[2].Bend, "Parallel, weighted edges, loops, isolated vertex");
var text = g.Source();
input.Text = "bad$ 5";
Pump();
Check(g.Error != "" && g.Source() == text, "Invalid input preserves current graph");
input.Text = text;
Pump();
var directed = w.Network.GetVisualDescendants().OfType<CheckBox>().Single();
ClickControl(directed);
Check(g.Directed, "Directed graph");
Shot("graph-data");
root.Text = "44";
root.Focus();
KeyTap(Key.Enter);
Check(!g.Tree, "Reject missing root");
root.Text = "2";
KeyTap(Key.Enter);
Check(g.Tree && g.Root == "2" && g.Nodes["2"].Position.Y < g.Nodes["1"].Position.Y && g.Nodes.Values.All(n => n.Locked), "Tree with specified root");
Shot("tree");
ClickControl(Find("Mở khóa tất cả"));
Check(!g.Tree && g.Nodes.Values.All(n => !n.Locked), "Free layout");
ClickControl(Find("Khóa tất cả"));
graph.Focus();
var pos = NodePoint("2");
w.MouseWheel(pos, new Vector(0, 1));
Pump();
Check(graph.View.Scale > 1 && Len(NodePoint("2") - pos) < .001, "Graph zoom anchor");
Mouse(new P(330, 260), new P(400, 280), 0, MouseButton.Middle);
Check(Len(NodePoint("2") - pos - new P(70, 20)) < .001, "Graph middle button pan");
graph.Fit();
ClickControl(Find("Không gian tiện ích"));
Check(graph.IsEffectivelyVisible && b.IsEffectivelyVisible, "Workspace tab");
Mouse(new P(720, 407), new P(923, 407));
Check(w.Split > .63 && w.Split < .65, "Workspace splitter");
KeyTap(Key.End);
Check(w.Split == .66, "Splitter keyboard maximum");
CheckHeader();
KeyTap(Key.Home);
Check(w.Split == .34, "Splitter keyboard minimum");
Mouse(BoardPoint(new(285, 289)), BoardPoint(new(385, 389)));
Check(b.Items.Single().Points![0] == new P(285, 289), "Workspace pen position");
KeyTap(Key.A, RawInputModifiers.Control);
Check(b.Selected.Count == 1, "Workspace board shortcuts");
Click(1270, 315);
KeyTap(Key.Delete);
Check(b.Items.Length == 1, "Workspace focus isolation");
b.History.Load(nativeItems);
b.Choose(Tool.Pen);
b.Fit();
Pump();
Shot("split");
w.Pad.Colors[3] = "#989356";
var folder = Path.Combine(output, Guid.NewGuid().ToString("N"));
var storage = new Storage(folder);
Task.WhenAll(storage.Save(w.Snapshot() with { Tab = 0 }), storage.Save(w.Snapshot())).GetAwaiter().GetResult();
var old = storage.Read()!;
var legacyDraft = JsonSerializer.Serialize(old, Document.Json).Replace(",\"smooth\":true", "");
Check(!legacyDraft.Contains("\"smooth\"") && JsonSerializer.Deserialize<Session>(legacyDraft, Document.Json)!.Smooth, "Legacy draft defaults to smoothing");
Check(JsonSerializer.Deserialize<Session>(JsonSerializer.Serialize(old with { Smooth = false }, Document.Json), Document.Json)!.Smooth == false, "Raw pen setting survives reopening");
Check(old.Tab == 2 && old.Split == .34 && old.Colors[3] == "#989356", "Latest autosave wins");
var other = new Studio(storage) { Width = 1310, Height = 710 };
other.Show();
Pump();
Check(other.Pad.Board.IsEffectivelyVisible && !other.Network.Graph.IsEffectivelyVisible, "Split draft opens in whiteboard mode");
Check(other.Pad.Board.Items.Length == nativeItems.Length && other.Pad.Board.View == b.View, "Reopen drawing and viewport");
Check(other.Network.Graph.Model.Source() == g.Source() && other.Network.Graph.Model.Directed, "Reopen directed graph");
Check(!Directory.EnumerateFiles(folder, "*.tmp").Any(), "No temporary saves left");
var backup = new Storage(Path.Combine(folder, "invalid"));
backup.Save(old).GetAwaiter().GetResult();
File.WriteAllText(Path.Combine(folder, "invalid", "workspace.json"), "broken");
var recovered = new Studio(backup);
Check(Directory.EnumerateFiles(Path.Combine(folder, "invalid"), "*.bak").Any() && recovered.Pad.Board.Items.Length == 0, "Preserve corrupt draft");
recovered.Close();
other.Close();
Pump();
w.Select(0);
Pump();
var artZoom = b.View;
b.SetView(View.Default);
b.History.Load([]);
b.Choose(Tool.Pen);
b.WidthPx = 6;
b.Tone = "pupil";
var zoomTarget = new P(413, 360);
b.SetView(new(-350, -120, 5));
Mouse(zoomTarget, new P(740, 485));
Check(Len(BoardPoint(b.View.Screen(b.Items[0].Points![0])) - zoomTarget) < .01, "Pointer matches 500% zoom");
b.SetView(artZoom);
b.History.Load(nativeItems);
b.Fit();
b.Refresh();
Pump();
ClickControl(Find("Phím tắt"));
Shot("shortcuts");
bool MenuTitle(string title) => w.GetVisualDescendants().OfType<TextBlock>()
    .Any(t => t.IsEffectivelyVisible && t.Text == title);
ClickControl(Find("Phím tắt"));
Until(() => !MenuTitle("Phím tắt"));
Check(!MenuTitle("Phím tắt"), "Second shortcuts click closes the panel");
ClickControl(Find("Cài đặt"));
Check(MenuTitle("Cài đặt"), "Settings button opens the panel");
ClickControl(Find("Cài đặt"));
Until(() => !MenuTitle("Cài đặt"));
Check(!MenuTitle("Cài đặt"), "Second settings click closes the panel");
ClickControl(Find("Phím tắt"));
ClickControl(Find("Cài đặt"));
Check(MenuTitle("Cài đặt") && !MenuTitle("Phím tắt"), "Switch shortcuts to settings in one click");
ClickControl(Find("Phím tắt"));
Check(MenuTitle("Phím tắt") && !MenuTitle("Cài đặt"), "Switch settings to shortcuts in one click");
KeyTap(Key.Escape);
ClickControl(Find("Cài đặt"));
Shot("settings");
var smoother = w.GetVisualDescendants().OfType<CheckBox>().First(c => c.Content?.ToString() == "Làm mượt nét vẽ");
ClickControl(smoother);
Check(!b.Smooth && !w.Snapshot().Smooth, "Smooth setting reaches the active pen and draft");
ClickControl(smoother);
Check(b.Smooth && w.Snapshot().Smooth, "Re-enable smoothing");
var language = w.GetVisualDescendants().OfType<ComboBox>().Single(c => c.IsEffectivelyVisible);
language.SelectedIndex = 1;
Pump();
Check(English && Find("Workspace") != null && Find("Eraser") != null, "English localization");
w.Select(2);
Pump();
Check(Find("Add vertex") != null, "Graph localization");
w.Width = 810;
w.Height = 550;
Pump();
Shot("min");
CheckHeader();
Check(b.Area.Contains(b.View.Screen(Item.Extent(b.Items))), "Fitted drawing stays in view on resize");
KeyTap(Key.F11);
Check(BoardPoint(default).Y == 0 && GraphPoint(default).Y == 0 &&
    !w.GetVisualDescendants().OfType<Button>().Any(x => x.IsEffectivelyVisible && ToolTip.GetTip(x)?.ToString()?.StartsWith("Eraser") == true), "Full screen hides both split headers");
{
    Button GraphButton(string tip) => w.Network.GetVisualDescendants().OfType<Button>()
        .First(c => c.IsEffectivelyVisible && ToolTip.GetTip(c)?.ToString() == tip);
    var edgeBox = w.Network.GetVisualDescendants().OfType<TextBox>().Single(t => t.AcceptsReturn);
    Check(edgeBox.IsEffectivelyVisible && !GraphButton("rose").IsEffectivelyEnabled, "F11 keeps both panels open with no selection");
    ClickControl(GraphButton("Edge list"));
    KeyTap(Key.Escape);
    ClickControl(GraphButton("Element color"));
    KeyTap(Key.A, RawInputModifiers.Control);
    ClickControl(GraphButton("Edge list"));
    Check(edgeBox.IsEffectivelyVisible && GraphButton("rose").IsEffectivelyEnabled, "F11 opens edge list without closing palette");
    var edgePanel = edgeBox.GetVisualAncestors().OfType<Border>().First(x => x.Parent == w.Network);
    var colorPanel = GraphButton("rose").GetVisualAncestors().OfType<Border>().First(x => x.Parent == w.Network);
    Check(edgePanel.Bounds.Bottom <= colorPanel.Bounds.Top && colorPanel.Bounds.Height > 0, "Compact split panels do not overlap");
    ClickControl(GraphButton("rose"));
    Check(graph.Count > 0 && graph.SelectedTones.All(t => t == "rose") && edgeBox.IsEffectivelyVisible, "Color a selection without closing edge list");
    ClickControl(GraphButton("Element color"));
    Check(edgeBox.IsEffectivelyVisible && !colorPanel.IsVisible, "Hide only palette in full screen");
    ClickControl(GraphButton("Element color"));
    Check(edgeBox.IsEffectivelyVisible && colorPanel.IsVisible, "Open palette over existing edge list");
    Shot("graph-both-compact");
    w.Width = 1440;
    w.Height = 900;
    Pump();
    Shot("graph-both-fullscreen");
    KeyTap(Key.F11);
    Check(colorPanel.IsVisible && edgeBox.IsEffectivelyVisible, "Both panels survive leaving full screen");
    ClickControl(GraphButton("Edge list"));
    Check(!edgeBox.IsEffectivelyVisible && colorPanel.IsVisible, "Hide only edge list in windowed mode");
    ClickControl(GraphButton("Edge list"));
    Check(edgeBox.IsEffectivelyVisible && colorPanel.IsVisible, "Both panels in windowed mode");
    KeyTap(Key.Escape);
    w.Width = 810;
    w.Height = 550;
    Pump();
}
Check(Find("Eraser") != null, "Restore header tools");
KeyTap(Key.F1);
Check(Find("Close") != null, "Keyboard shortcut reference");
var shortcuts = Find("Close").FindAncestorOfType<ScrollViewer>()!;
var lastKey = shortcuts.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "F11");
Check(shortcuts.Bounds.Width - lastKey.TranslatePoint(new P(lastKey.Bounds.Width, 0), shortcuts)!.Value.X >= 21,
    "Scroll bar has its own gutter outside shortcut labels");
Shot("shortcuts-compact");
KeyTap(Key.Escape);
ClickControl(Find("Pen color"));
ClickControl(Find("rose"));
Check(b.Tone == "rose", "Compact palette selection");
Check(b.Bounds.Width > 250 && graph.Bounds.Width > 250, "Minimum window size");
b.SetView(View.Default);
b.Choose(Tool.Text);
Click(75, 181);
w.KeyTextInput("A");
ClickControl(Find("Math symbols"));
ClickControl(Find("Scripts"));
Shot("math-compact");
ClickControl(Find("ₓ    "));
Check(b.Editing?.Text == "Aₓ", "Math symbols in a narrow English split pane");
KeyTap(Key.Enter, RawInputModifiers.Control);
Check(b.Only?.Text == "Aₓ", "Compact panel closes on commit");
if (OperatingSystem.IsLinux()) LinuxChecks.Run(Check);
w.Close();
Pump();
Console.WriteLine($"PASS {passed} native checks");

