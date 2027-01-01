using System.Diagnostics;
using System.Globalization;

namespace Easy.Template.XCS.Benchmarks;

/// <summary>
/// Time and allocation of every scenario at each of its sizes, with the exponent of the growth between two sizes: 1 is
/// linear, 2 is quadratic. Quick rather than precise: it is for finding curves that bend, BenchmarkDotNet is for numbers.
/// </summary>
internal static class Growth
{
    public static int Run(string? filter)
    {
        WarmUp();
        Console.WriteLine($"{Environment.Version}\n{"scenario",-28}{"size",8}{"ms",12}{"exp",7}{"MB",11}{"exp",7}{"gc ms",10}");
        bool Selected(string name) => filter is null || filter.Split(',').Any(part => name.Contains(part, StringComparison.Ordinal));
        foreach (var scenario in Scenarios.All.Where(scenario => Selected(scenario.Name)))
        {
            Report(scenario.Name, scenario.Sizes, size =>
            {
                var work = scenario.Create(size);
                var data = Scenarios.Json(work.Data);
                return () => Runner.Run(new TemplateHandler(), work, data);
            });
        }

        // The same loop over every kind of data: how an item is found must not depend on how many there are.
        foreach (var form in DataForms.All.Where(form => Selected("data-" + form.Name)))
        {
            Report("data-" + form.Name, [100, 1000, 10000], size =>
            {
                var work = Scenarios.Get("loop-rows").Create(size);
                var data = form.Create(size);
                return () => Runner.Run(new TemplateHandler(), work, data);
            });
        }
        return 0;
    }

    private static void Report(string name, int[] sizes, Func<int, Action> prepare)
    {
        (int Size, double Time, double Bytes)? previous = null;
        foreach (var size in sizes)
        {
            var (time, bytes, pause) = Measure(prepare(size));
            string Exponent(double now, double? before) => previous is null ? "" :
                (Math.Log(now / before!.Value) / Math.Log((double)size / previous.Value.Size)).ToString("0.00", CultureInfo.InvariantCulture);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{name,-28}{size,8}{time,12:0.000}{Exponent(time, previous?.Time),7}{bytes / 1e6,11:0.000}{Exponent(bytes, previous?.Bytes),7}{pause,10:0.00}"));
            previous = (size, time, bytes);
        }
    }

    /// <summary>Gives the JIT time to optimize what every scenario shares, so that the first ones are not measured cold.</summary>
    private static void WarmUp()
    {
        var work = Scenarios.Get("loop-nested").Create(10);
        var data = Scenarios.Json(work.Data);
        for (var budget = Stopwatch.StartNew(); budget.ElapsedMilliseconds < 3000;)
            Runner.Run(new TemplateHandler(), work, data);
    }

    /// <summary>The median time of a call in ms (after a warm-up), the bytes it allocates, and the ms the collector pauses it.</summary>
    private static (double Time, double Bytes, double Pause) Measure(Action action)
    {
        var budget = Stopwatch.StartNew();
        do
        {
            action();
        }
        while (budget.ElapsedMilliseconds < 400);

        var times = new List<double>();
        GC.Collect();
        var paused = GC.GetTotalPauseDuration();
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        budget.Restart();
        do
        {
            var start = Stopwatch.GetTimestamp();
            action();
            times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
        while (budget.ElapsedMilliseconds < 800 || times.Count < 3);

        times.Sort();
        return (times[times.Count / 2], (GC.GetAllocatedBytesForCurrentThread() - allocated) / (double)times.Count, (GC.GetTotalPauseDuration() - paused).TotalMilliseconds / times.Count);
    }
}
