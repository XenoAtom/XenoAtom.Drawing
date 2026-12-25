using XenoAtom.Collections;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Tests.Unicode;

[TestClass]
public sealed class AnalysisAllocationTests
{
    [TestMethod]
    public void Analysis_DoesNotAllocate_AfterTheFirstText()
    {
        var text = string.Concat(Enumerable.Repeat("The quick (שועל \u2067abc 12\u2069 חום) fox — かな漢字、e\u0301 \U0001F600\u200D\U0001F600 ที่นี่.\n", 20));
        var properties = new CharacterProperties[text.Length];
        var boundaries = new TextBoundaries[text.Length + 1];
        var levels = new byte[text.Length];
        var order = new int[text.Length];
        var runs = new UnsafeList<ScriptRun>();
        var resolver = new BidiResolver();
        Analyze();

        var before = GC.GetAllocatedBytesForCurrentThread();
        Analyze();
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Analyze()
        {
            boundaries.AsSpan().Clear();
            UnicodeData.GetProperties(text, properties);
            ClusterBreaker.Find(properties, boundaries);
            WordBreaker.Find(properties, boundaries);
            LineBreaker.Find(properties, boundaries, breakBetweenClusters: true);
            ScriptItemizer.Find(text, properties, boundaries, ref runs);
            var level = resolver.Resolve(text, properties, null, levels);
            BidiResolver.ApplyLineRules(properties, level, levels);
            BidiResolver.GetVisualOrder(levels, order);
        }
    }
}
