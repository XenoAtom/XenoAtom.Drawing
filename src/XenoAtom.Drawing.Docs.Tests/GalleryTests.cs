using System.Globalization;
using Gallery;

namespace XenoAtom.Drawing.Docs.Tests;

/// <summary>The docs show each page of the sample Gallery as it is.</summary>
[TestClass]
public class GalleryTests(TestContext context)
{
    /// <summary>A page that is new or has changed needs a new picture: <c>dotnet run --project samples/Gallery -c Release -- docs</c> draws it.</summary>
    [TestMethod]
    public void Pages_LookAsInTheDocs()
    {
        using var drawer = PageDrawer.CreateWithoutGpu();
        var (problems, differences) = DocPictures.Find(Repository.Root).Check(drawer);

        // How much room each computer leaves to the limit. As a warning, the CI shows it also if all is well
        var largest = differences.OrderByDescending(static item => item.Difference).Take(3).Select(static item => string.Create(CultureInfo.InvariantCulture, $"{item.Difference:0.000} ({item.Page})"));
        context.DisplayMessage(MessageLevel.Warning, $"Gallery without a GPU: the largest differences are {string.Join(", ", largest)} of {DocPictures.MaxDifference}");

        Assert.AreEqual("", string.Join(Environment.NewLine, problems));
    }
}
