using Avalonia.Input.Platform;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Mambo;
using SkiaSharp;
using System.Diagnostics;
using System.Text.Json;
using static Avalonia.Input.RawInputModifiers;
using static Mambo.UI;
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
void Shot(string name)
{
    Pump();
    using var frame = w.CaptureRenderedFrame() ?? throw new Exception("Missing Skia frame");
    frame.Save(Path.Combine(output, name + ".png"));
}
Pump();
Shot("workspace");
w.Select(0);
Shot("whiteboard");
w.Select(1);
Shot("graph");
Console.WriteLine("Native window and Skia initialized");

int passed = 0;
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
var b = w.Pad.Board;
var graph = w.Network.Graph;
Click(212, 26);
Check(b.IsEffectivelyVisible && !graph.IsEffectivelyVisible, "Whiteboard tab");
var down = new P(200, 320);
var last = new P(850, 320);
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
Mouse(new(500, 280), new(500, 352));
Check(b.Items.Single().Cuts?.Length > 0 && !Ink.Hit(b.Items[0], new(500, 268), 2), "Round cut");
KeyTap(Key.D3, RawInputModifiers.Shift);
Mouse(new(340, 320), new(340, 360));
Check(b.Items.Length == 2 && b.Selected.Count == 1, "Select and drag an erased fragment");
Check(b.Items.Any(x => Ink.Hit(x, new(340, 308), 1)) && b.Items.Any(x => Ink.Hit(x, new(640, 268), 1)), "Untouched fragment stays in place");
KeyTap(Key.Z, RawInputModifiers.Control);
Check(b.Items.Length == 1, "Undo fragment move");
KeyTap(Key.Y, RawInputModifiers.Control);
Check(b.Items.Length == 2, "Redo");
KeyTap(Key.A, RawInputModifiers.Control);
Check(b.Selected.Count == 2, "Ctrl+A");
Shot("select");
using (var select = SKBitmap.Decode(Path.Combine(output, "select.png")))
{
    Check(select.GetPixel(480, 340).Red < 85, "Transparent selection");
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
ClickControl(Find("Hình"));
Shot("table-form");
ClickControl(Find("Chèn bảng"));
Check(b.Only is { Kind: "table", Rows: 3, Columns: 4 }, "Create table");
Shot("table");
var corner = b.View.Screen(b.Only!.Bounds).BottomRight + new P(0, 52);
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
Check(b.Editing != null, "Text tool");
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
ClickControl(Find("Sửa ô chữ"));
KeyTap(Key.Escape);
Check(b.Editing == null, "Cancel edit");
b.All();
b.Delete();
b.Choose(Tool.Pen);
w.MouseWheel(down, new Vector(0, -1), RawInputModifiers.Shift);
Pump();
KeyTap(Key.LeftShift);
Check(b.Mode == Tool.Eraser, "Quick tool wheel");
b.Choose(Tool.Pen);
Mouse(down, last, RawInputModifiers.Shift);
Check(b.Items.Single().Points!.Length == 2, "Shift straight line");
b.Choose(Tool.Eraser);
b.Square = true;
Mouse(new(410, 315), new(412, 324));
Check(b.Items[0].Cuts![0].Shape == "square", "Square eraser");
Mouse(new(650, 312), new(650, 325), RawInputModifiers.Shift);
Check(b.Items.Length == 0, "Shift erase entire stroke");
b.Choose(Tool.Pen);
Click(318, 501);
Check(b.Items.Length == 1 && Ink.Hit(b.Items[0], new P(318, 449), 1), "Single dot");
Mouse(new(200, 440), new(300, 490), 0, MouseButton.Middle);
Check(b.View.X == 100 && b.View.Y == 50, "Middle pan");
Reduced = true;
w.MouseWheel(new P(200, 400), new Vector(0, 25));
Pump();
Check(b.View.Scale > 1 && Len(b.View.Screen(new P(100, 298)) - new P(200, 348)) < 1e-5, "Wheel anchors at cursor");
b.Fit();
Check(Len(b.View.Screen(b.Items[0].Bounds.Center) - b.Center) < 1, "Fit");
b.All();
b.Delete();
b.Choose(Tool.Pen);
b.SetView(View.Default);
Reduced = false;


var nativeItems = Document.Decode(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "../../../../../branding/preview/whiteboard.mambo-board")));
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
File.WriteAllBytes(Path.Combine(output, "roundtrip.mambo-board"), encoded);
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
Check(b.Only?.Text == "Kiểm thử", "Paste plain text");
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
Mouse(area0.BottomRight + new P(0, 52), area0.BottomRight + new P(100, 119), RawInputModifiers.Shift);
var area1 = Item.Extent(b.Items);
Check(area1.Width > area0.Width && Math.Abs(area0.Width / area0.Height - area1.Width / area1.Height) < .01, "Shift proportional resize");
var knob = new P(area1.Center.X, area1.Y + 30);
Mouse(knob, knob + new P(99, 40));
Check(Math.Abs(b.Items[0].Matrix.M12) > .01, "Rotate selection");
KeyTap(Key.Escape);
Check(b.Selected.Count == 0, "Escape deselect");
b.All();
b.Delete();
b.Choose(Tool.Pen);


var dense = Enumerable.Range(0, 1000).Select(i => new Item
{
    Kind = "ink",
    Color = Tones.All.Keys.ElementAt(i % 12),
    Width = 2 + i % 3,
    Points = Enumerable.Range(0, 24).Select(k => new P(8 + i % 40 * 35 + k * 1.2, 18 + i / 40 * 33 + Math.Sin((i + k) * .32) * 11)).ToArray()
}).ToArray();
b.History.Load(dense);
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
    w.MouseUp(new P(300, 340), MouseButton.Middle);
    b.View = View.Default;
    w.MouseDown(new(191, 216), MouseButton.Left);
    w.MouseMove(new(753, 376), LeftMouseButton);
    TimeFrames("1000 strokes + live pen", 90, i => b.Snapshot()(surface));
    w.MouseUp(new(832, 430), MouseButton.Left);
    Check(b.Items.Length == 1001, "Heavy board pen commit");
    var heavy = new GraphModel();
    Check(heavy.Parse(string.Join("\n", Enumerable.Range(0, 400).Select(i => $"{i % 100} {(i * 3 + i / 100 + 1) % 100}"))), "Graph 100 nodes/400 edges");
    TimeFrames("100 vertices 400 edges physics", 160, i => heavy.Tick(null));
    Check(heavy.Nodes.Values.All(n => double.IsFinite(n.Position.X + n.Position.Y)), "Physics stable");
    Check(!heavy.Parse(heavy.Source() + "\n1 1") && heavy.Edges.Count == 400, "Reject 401st edge");
}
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
    CompareFrame(hundred, new(11.2, -4.8, 1), 1.25f, "pan at 125% DPI");
    CompareFrame(hundred, new(-320, -96, 5), 1.25f, "zoom to 500%");
    CompareFrame([.. hundred.Skip(1), green], new(-320, -96, 5), 1.25f, "replace same count");
    CompareFrame(hundred, new(-43.5, 27.2, 1.26), 1.5f, "fractional zoom and pan");
}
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
Mouse(new P(700, 122), new P(700, 762));
Check(b.Items.Single().Cuts?.Length > 0, "Erase across intersecting curves");
Shot("crossing-erased");
using (var im = SKBitmap.Decode(Path.Combine(output, "crossing-erased.png")))
{
    Check(!Enumerable.Range(181, 500).Any(y => im.GetPixel(700, y).Blue > 96), "Eraser leaves clean gap");
}
KeyTap(Key.Z, RawInputModifiers.Control);
Check(b.Items[0].Cuts == null, "Undo eraser");
b.History.Load([green]);
b.Eraser = 156;
Mouse(new P(305, 277), new P(305, 326));
Check(b.Items.Single() == green, "Missed cuts leave history alone");
b.History.Load([green.Move(new P(280, 326))]);
Mouse(new P(223, 411), new P(467, 411));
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
P NodePoint(string id) => graph.Actual.Screen(g.Nodes[id].Position) + new P(0, 52);
void TapNode(string id) { var p = NodePoint(id); Click(p.X, p.Y); }
var target = graph.Actual.Screen(new P(112, 78)) + new P(0, 52);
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
Mouse(NodePoint("8"), target + new P(37, 35));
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
KeyTap(Key.Home);
Check(w.Split == .34, "Splitter keyboard minimum");
Mouse(new P(285, 341), new P(385, 441));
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
Check(old.Tab == 2 && old.Split == .34 && old.Colors[3] == "#989356", "Latest autosave wins");
var other = new Studio(storage) { Width = 1310, Height = 710 };
other.Show();
Pump();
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
Check(Len(b.View.Screen(b.Items[0].Points![0]) + new P(0, 52) - zoomTarget) < .01, "Pointer matches 500% zoom");
b.SetView(artZoom);
b.History.Load(nativeItems);
b.Fit();
b.Refresh();
Pump();
ClickControl(Find("Cài đặt"));
Shot("settings");
KeyTap(Key.Escape);
ClickControl(Find("Tùy chọn"));
Shot("options");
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
Check(b.Bounds.Width > 250 && graph.Bounds.Width > 250, "Minimum window size");
w.Close();
Pump();
Console.WriteLine($"PASS {passed} native checks");

