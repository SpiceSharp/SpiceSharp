using NUnit.Framework;
using SpiceSharp.Simulations.Histories;

namespace SpiceSharpTest.Simulations;

[TestFixture]
public class NodeHistoryTests
{
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(4)]
    public void When_DefaultValue_Expect_AllPointsInitialized(int length)
    {
        var history = new NodeHistory<double>(length, 3.0);

        Assert.That(history.Value, Is.EqualTo(3.0));
        Assert.That(history, Has.Exactly(length).EqualTo(3.0));
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(4)]
    public void When_Generator_Expect_IndexIsPointsBack(int length)
    {
        var history = new NodeHistory<int>(length, i => i + 10);

        for (int i = 0; i < length; i++)
            Assert.That(history.GetPreviousValue(i), Is.EqualTo(i + 10));

        // Accepting cycles the oldest point to the front
        history.Accept();
        Assert.That(history.Value, Is.EqualTo(length - 1 + 10));
        Assert.That(history.GetPreviousValue(length - 1), Is.EqualTo(length == 1 ? 10 : length - 2 + 10));
    }
}
