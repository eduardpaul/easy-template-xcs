using System.Globalization;
using BenchmarkDotNet.Running;
using Easy.Template.XCS;
using Easy.Template.XCS.Benchmarks;

switch (args)
{
    // growth [name,name]: time and allocation per size, to find what grows faster than its input.
    case ["growth", ..]:
        return Growth.Run(args.Length > 1 ? args[1] : null);

    // golden <dir>: the output of every scenario and fixture, and manifest.sha256 (compare two runs with diff).
    case ["golden", var output]:
        return Golden.Run(output);

    // dump <dir>: the templates and their data as files, for bindings.mjs.
    case ["dump", var output]:
        Directory.CreateDirectory(output);
        foreach (var scenario in Scenarios.All)
        {
            foreach (var size in scenario.Sizes)
            {
                var work = scenario.Create(size);
                var path = Path.Combine(output, $"{scenario.Name}.{size}.{work.Operation}");
                File.WriteAllBytes(path + ".docx", work.Template);
                File.WriteAllText(path + ".json", Scenarios.JsonText(work.Data));
            }
        }
        return 0;

    // loop <scenario> <size> <seconds>: one scenario over and over, for a profiler to sample or to watch the memory.
    case ["loop", var name, var size, var seconds]:
        {
            var work = Scenarios.Get(name).Create(int.Parse(size, CultureInfo.InvariantCulture));
            var data = Scenarios.Json(work.Data);
            var end = Environment.TickCount64 + (long)(double.Parse(seconds, CultureInfo.InvariantCulture) * 1000);
            var calls = 0;
            for (; Environment.TickCount64 < end; calls++)
                Runner.Run(new TemplateHandler(), work, data);
            Console.WriteLine($"{calls} calls, {GC.GetTotalMemory(forceFullCollection: true) / 1e6:0.0} MB live, {Environment.WorkingSet / 1e6:0} MB working set");
            return 0;
        }

    // The arguments of BenchmarkDotNet; on .NET 11 with --inProcess, because its 0.15 does not know that runtime yet.
    default:
        BenchmarkSwitcher.FromAssembly(typeof(Scenarios).Assembly).Run(args);
        return 0;
}
