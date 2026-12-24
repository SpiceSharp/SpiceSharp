using NUnit.Framework;
using SpiceSharp.Simulations.Histories;

namespace SpiceSharpTest.Simulations;

[TestFixture]
public class ArrayHistoryTests
{
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(4)]
    public void When_Generator_Expect_IndexIsPointsBack(int length)
    {
        var history = new ArrayHistory<int>(length, i => i + 10);

        for (int i = 0; i < length; i++)
            Assert.That(history.GetPreviousValue(i), Is.EqualTo(i + 10));

        // Accepting cycles the oldest point to the front
        history.Accept();
        Assert.That(history.Value, Is.EqualTo(length - 1 + 10));
        Assert.That(history.GetPreviousValue(length - 1), Is.EqualTo(length == 1 ? 10 : length - 2 + 10));
    }
}
