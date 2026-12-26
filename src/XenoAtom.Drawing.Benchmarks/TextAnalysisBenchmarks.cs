using BenchmarkDotNet.Attributes;
using XenoAtom.Drawing.Text;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>What a paragraph needs before its text is shaped. The time is that of one UTF-16 unit.</summary>
public class TextAnalysisBenchmarks
{
    private const int Length = 4096;

    private string _text = "";
    private readonly CharacterProperties[] _properties = new CharacterProperties[Length];
    private readonly TextBoundaries[] _boundaries = new TextBoundaries[Length + 1];
    private readonly byte[] _levels = new byte[Length];
    private readonly UnicodeScript[] _scripts = new UnicodeScript[Length];
    private readonly BidiResolver _resolver = new();

    [Params("English", "Arabic", "Japanese")]
    public string Language { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        var sentence = Language switch
        {
            "Arabic" => "يولد جميع الناس أحراراً متساوين في الكرامة والحقوق (المادة 1)، وقد وهبوا عقلاً وضميراً. ",
            "Japanese" => "すべての人間は、生まれながらにして自由であり、かつ、尊厳と権利とについて平等である。",
            _ => "All human beings are born free and equal in dignity and rights (article 1). They are endowed with reason. ",
        };
        _text = string.Concat(Enumerable.Repeat(sentence, Length / sentence.Length + 1))[..Length];
        UnicodeData.GetProperties(_text, _properties);
        ClusterBreaker.Find(_properties, _boundaries);
    }

    [Benchmark(OperationsPerInvoke = Length)]
    public void Properties() => UnicodeData.GetProperties(_text, _properties);

    [Benchmark(OperationsPerInvoke = Length)]
    public void Clusters() => ClusterBreaker.Find(_properties, _boundaries);

    [Benchmark(OperationsPerInvoke = Length)]
    public void Words() => WordBreaker.Find(_properties, _boundaries);

    [Benchmark(OperationsPerInvoke = Length)]
    public void Lines() => LineBreaker.Find(_properties, _boundaries, breakBetweenClusters: true);

    [Benchmark(OperationsPerInvoke = Length)]
    public void Scripts() => ScriptItemizer.Find(_text, _properties, _boundaries, _scripts);

    [Benchmark(OperationsPerInvoke = Length)]
    public byte Directions() => _resolver.Resolve(_text, _properties, null, _levels);
}
