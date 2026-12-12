using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// <see cref="NamedPipeBindRules"/> (ADR-0217, decisions 2, 4 and 5): pure decisions, fast tests on every platform.
/// </summary>
[TestClass]
public sealed class NamedPipeBindRulesTests
{
    [TestMethod]
    public void FindRefusalBeforeBinding_Windows_IsNone()
    {
        Assert.IsNull(NamedPipeBindRules.FindRefusalBeforeBinding(true));
    }

    [TestMethod]
    public void FindRefusalBeforeBinding_AnyOtherPlatform_IsNamedPipeUnsupported()
    {
        Assert.AreEqual(ListenerBindFailure.NamedPipeUnsupported, NamedPipeBindRules.FindRefusalBeforeBinding(false));
    }

    [TestMethod]
    public void ChooseName_IsSurlAnd32LowercaseHexDigits()
    {
        var name = NamedPipeBindRules.ChooseName(new Random(1));

        Assert.StartsWith(NamedPipeBindRules.ChosenNamePrefix, name, StringComparison.Ordinal);
        Assert.AreEqual(5 + 32, name.Length);
        Assert.IsTrue(name[5..].All(character => char.IsAsciiDigit(character) || (character is >= 'a' and <= 'f')));
        Assert.IsTrue(NamedPipeAddress.TryCreate(name, out _, out _));
    }

    [TestMethod]
    public void ChooseName_SameSeed_GivesTheSameNameAndAnotherSeedAnother()
    {
        var first = NamedPipeBindRules.ChooseName(new Random(7));

        Assert.AreEqual(first, NamedPipeBindRules.ChooseName(new Random(7)));
        Assert.AreNotEqual(first, NamedPipeBindRules.ChooseName(new Random(8)));
    }

    [TestMethod]
    public void ChooseName_NoRandomSource_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => NamedPipeBindRules.ChooseName(null!));
    }

    [TestMethod]
    public void ClassifyFirstInstanceFailure_NamesEachKindOfFailure()
    {
        Assert.AreEqual(ListenerBindFailure.AddressInUse, NamedPipeBindRules.ClassifyFirstInstanceFailure(new UnauthorizedAccessException()));
        Assert.AreEqual(ListenerBindFailure.AddressInUse, NamedPipeBindRules.ClassifyFirstInstanceFailure(new IOException()));
        Assert.AreEqual(ListenerBindFailure.NamedPipeNameInvalid, NamedPipeBindRules.ClassifyFirstInstanceFailure(new ArgumentException()));
        Assert.AreEqual(ListenerBindFailure.Other, NamedPipeBindRules.ClassifyFirstInstanceFailure(new InvalidOperationException()));
    }
}
