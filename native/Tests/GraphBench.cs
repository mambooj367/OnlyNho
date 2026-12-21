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
        void Measure(string name, Action<int> update)
        {
            var samples = new double[180];
            long allocated = 0;
            for (int i = -24; i < samples.Length; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                long t = Stopwatch.GetTimestamp();
                update(i);
                graph.Snapshot()(canvas);
                canvas.Flush();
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
    }
}
