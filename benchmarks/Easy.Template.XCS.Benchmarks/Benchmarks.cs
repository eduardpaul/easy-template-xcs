using System.Text.Json.Nodes;
using BenchmarkDotNet.Attributes;
using Easy.Template.XCS.Interop;

namespace Easy.Template.XCS.Benchmarks;

/// <summary>Every scenario at the largest of its sizes that is at most 1000, with json data as the bindings pass it.</summary>
[MemoryDiagnoser]
public class ScenarioBenchmarks
{
    private Work work = null!;
    private JsonNode? data;

    public static IEnumerable<string> Names => Scenarios.All.Select(scenario => scenario.Name);

    [ParamsSource(nameof(Names))]
    public string Scenario { get; set; } = string.Empty;

    [GlobalSetup]
    public void Setup()
    {
        var scenario = Scenarios.Get(Scenario);
        work = scenario.Create(scenario.Sizes.Last(size => size <= 1000));
        data = Scenarios.Json(work.Data);
    }

    [Benchmark]
    public object? Run() => Runner.Run(new TemplateHandler(), work, data);
}

/// <summary>The same loop over 1000 table rows with the data in every form the library accepts.</summary>
[MemoryDiagnoser]
public class DataBenchmarks
{
    private readonly Work work = Scenarios.Get("loop-rows").Create(1000);
    private object? data;

    public static IEnumerable<string> Names => DataForms.All.Select(form => form.Name);

    [ParamsSource(nameof(Names))]
    public string Form { get; set; } = string.Empty;

    [GlobalSetup]
    public void Setup() => data = DataForms.All.Single(form => form.Name == Form).Create(1000);

    [Benchmark]
    public object? Run() => Runner.Run(new TemplateHandler(), work, data);
}

/// <summary>A document of everyday size through the contract of the language bindings: bytes and json text in, bytes out.</summary>
[MemoryDiagnoser]
public class InteropBenchmarks
{
    private readonly Work work = Scenarios.Get("loop-rows").Create(10);
    private string json = string.Empty;
    private nint document;

    [GlobalSetup]
    public void Setup()
    {
        json = Scenarios.JsonText(work.Data)!;
        TemplateInterop.DocumentOpen(work.Template, out document);
    }

    [GlobalCleanup]
    public void Cleanup() => TemplateInterop.DocumentClose(document);

    [Benchmark]
    public int OpenAndClose()
    {
        TemplateInterop.DocumentOpen(work.Template, out var opened);
        TemplateInterop.DocumentClose(opened);
        return (int)opened;
    }

    [Benchmark]
    public int Process()
    {
        TemplateInterop.DocumentProcess(document, json, null, out var output);
        return output.Length;
    }

    [Benchmark]
    public int Tags()
    {
        TemplateInterop.DocumentTags(document, null, out var tags);
        return tags.Length;
    }

    /// <summary>A handler per call, as the bindings do, without a document.</summary>
    [Benchmark]
    public object CreateHandler() => new TemplateHandler();
}
