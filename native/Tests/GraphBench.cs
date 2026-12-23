using System.Diagnostics;
using OnlyNho;
using SkiaSharp;
using P = Avalonia.Point;

static class GraphBench
{
    public static void Run(Graph graph)
    {
        using var bitmap = new SKBitmap(1440, 848);
        using var canvas = new SKCanvas(bitmap);
        void Measure(string name, Action<int> update, bool draw = true)
        {
            var samples = new double[180];
            long allocated = 0;
            for (int i = -24; i < samples.Length; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                long t = Stopwatch.GetTimestamp();
                update(i);
                if (draw)
                {
                    graph.Snapshot()(canvas);
                    canvas.Flush();
                }
                if (i < 0) continue;
                samples[i] = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
                allocated += GC.GetAllocatedBytesForCurrentThread() - before;
            }
            Array.Sort(samples);
            Console.WriteLine($"BENCH {name} p50={samples[90]:F3} ms p95={samples[171]:F3} ms managed={allocated / samples.Length} B/frame");
        }
        var model = graph.Model;
        void Pan(int i) => graph.View = new View(i * .67, i * .24, 1);
        Measure("example pan", Pan);
        graph.View = View.Default;
        void Drag(string id, int i)
        {
            var previous = model.Nodes[id];
            var target = new P(380 + 200*Math.Cos(i*.05), 240 + 120*Math.Sin(i*.05));
            model.Nodes[id] = previous with { Position = target };
            model.Tick(id, 1, target - previous.Position);
        }
        Measure("example live drag", i => Drag("1", i));
        model.Parse(string.Join("\n", Enumerable.Range(0, 400).Select(i => $"{i % 100} {(i * 3 + i / 100 + 1) % 100}")));
        model.Lock(true);
        foreach (string key in model.Nodes.Keys)
        {
            int n = int.Parse(key);
            model.Nodes[key] = model.Nodes[key] with { Position = new P(65 + 70 * (n % 10), 38 + 44 * (n / 10)) };
        }
        Measure("100/400 pan", Pan);
        graph.View = View.Default;
        Measure("100/400 drag", i => model.Nodes["0"] = model.Nodes["0"] with { Position = new P(80 + i, 50 + i) });
        model.Lock(false);
        Measure("100/400 free layout", _ => model.Tick(null));
        Measure("100/400 live drag", i => Drag("0", i));
        Measure("100/400 physics only", i => Drag("0", i), false);
        model.Directed = true;
        model.Edges = model.Edges.Select((e,i) => e with { Weight = (i % 29).ToString() }).ToList();
        Measure("100/400 weighted directed drag", i => Drag("0", i));
        model.Edges.Clear();
        Measure("100 nodes only", i => Drag("0", i));
    }
}
