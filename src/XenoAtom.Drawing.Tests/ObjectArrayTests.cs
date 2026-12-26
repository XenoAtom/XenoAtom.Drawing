using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Tests;

[TestClass]
public sealed class ObjectArrayTests
{
    [TestMethod]
    public void ObjectWithoutMemory_LeavesNoEmptyPlace()
    {
        string[] items = ["0"];
        var badIndex = 2;
        Assert.ThrowsExactly<OutOfMemoryException>(() => Fill(4));
        CollectionAssert.AreEqual((string[])["0", "1"], items);

        badIndex = -1;
        var first = items[0];
        Fill(4);
        CollectionAssert.AreEqual((string[])["0", "1", "2", "3"], items);
        Assert.AreSame(first, items[0]);

        void Fill(int count)
        {
            while (items.Length < count)
            {
                ObjectArray.Add(ref items, Create(items.Length));
            }
        }

        string Create(int index) => index == badIndex ? throw new OutOfMemoryException() : $"{index}";
    }
}
