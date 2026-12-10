namespace Surl.Protocol.Abstractions.UnitTests;

[TestClass]
public sealed class StoreArgumentValuesTests
{
    private static readonly StoreOperation Operation = new(
        "deliver",
        StoreOperationKind.Seed,
        "Delivers a message.",
        [
            new StoreArgument("title", StoreArgumentType.Text, true, "The title."),
            new StoreArgument("count", StoreArgumentType.Integer, false, "How many."),
            new StoreArgument("keep_on_reset", StoreArgumentType.Flag, false, "Keep it."),
            new StoreArgument("body", StoreArgumentType.Bytes, false, "The body."),
        ],
        (_, _, _) => Task.CompletedTask);

    private static StoreArgumentException Refusal(Action action) =>
        Assert.ThrowsExactly<StoreArgumentException>(action);

    private static Dictionary<string, StoreArgumentValue> Given(params (string Name, StoreArgumentValue Value)[] pairs) =>
        pairs.ToDictionary(pair => pair.Name, pair => pair.Value);

    private static List<KeyValuePair<string, string>> Pairs(params (string Name, string Value)[] pairs) =>
        pairs.Select(pair => new KeyValuePair<string, string>(pair.Name, pair.Value)).ToList();

    [TestMethod]
    public void Check_AValidSet_IsAcceptedAndReadBack()
    {
        var values = StoreArgumentValues.Check(Operation, Given(
            ("title", StoreArgumentValue.Text("hi")),
            ("count", StoreArgumentValue.Integer(7)),
            ("keep_on_reset", StoreArgumentValue.Flag(true)),
            ("body", StoreArgumentValue.Bytes(new byte[] { 1, 2 }))));

        Assert.AreEqual("hi", values.Text("title"));
        Assert.AreEqual(7L, values.Integer("count"));
        Assert.IsTrue(values.Flag("keep_on_reset"));
        CollectionAssert.AreEqual(new byte[] { 1, 2 }, values.Bytes("body").ToArray());
        Assert.IsTrue(values.IsGiven("title"));
    }

    [TestMethod]
    public void Parse_Text_GivesTheTypedValuesByName()
    {
        var values = StoreArgumentValues.Parse(Operation, Pairs(("title", "hi"), ("count", "7")));

        Assert.AreEqual(2, values.Given.Count);
        Assert.AreEqual(StoreArgumentValue.Integer(7), values.Given["count"]);
        Assert.AreEqual("hi", values.Given["title"].TextValue);
    }

    [TestMethod]
    public void Check_OnlyTheRequiredArgument_LeavesTheOthersAbsent()
    {
        var values = StoreArgumentValues.Check(Operation, Given(("title", StoreArgumentValue.Text("hi"))));

        Assert.IsNull(values.Integer("count"));
        Assert.IsNull(values.Text("nothing_given"));
        Assert.IsFalse(values.Flag("keep_on_reset"));
        Assert.AreEqual(0, values.Bytes("body").Length);
        Assert.IsFalse(values.IsGiven("count"));
    }

    [TestMethod]
    public void Check_AMissingRequiredArgument_IsRefused()
    {
        var refusal = Refusal(() => StoreArgumentValues.Check(Operation, Given()));
        Assert.AreEqual("missing required argument 'title'", refusal.Message);
    }

    [TestMethod]
    public void Check_AnUnknownArgument_IsRefused()
    {
        var refusal = Refusal(() => StoreArgumentValues.Check(
            Operation, Given(("title", StoreArgumentValue.Text("hi")), ("x", StoreArgumentValue.Flag(true)))));
        Assert.AreEqual("unknown argument 'x'", refusal.Message);
    }

    [TestMethod]
    [DataRow("title", "Integer", "argument 'title' must be text")]
    [DataRow("count", "Text", "argument 'count' must be an integer")]
    [DataRow("keep_on_reset", "Text", "argument 'keep_on_reset' must be a flag")]
    [DataRow("body", "Text", "argument 'body' must be bytes")]
    public void Check_AWrongTypedArgument_IsRefused(string name, string givenType, string message)
    {
        var wrong = givenType == "Integer" ? StoreArgumentValue.Integer(1) : StoreArgumentValue.Text("x");
        var given = new Dictionary<string, StoreArgumentValue> { ["title"] = StoreArgumentValue.Text("hi") };
        given[name] = wrong;
        var refusal = Refusal(() => StoreArgumentValues.Check(Operation, given));
        Assert.AreEqual(message, refusal.Message);
    }

    [TestMethod]
    public void Check_NullArguments_AreRefused()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => StoreArgumentValues.Check(null!, Given()));
        Assert.ThrowsExactly<ArgumentNullException>(() => StoreArgumentValues.Check(Operation, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => StoreArgumentValues.Parse(null!, Pairs()));
        Assert.ThrowsExactly<ArgumentNullException>(() => StoreArgumentValues.Parse(Operation, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => StoreArgumentValue.Text(null!));
    }

    [TestMethod]
    public void Parse_TextPairs_AreReadAsTheirTypes()
    {
        var values = StoreArgumentValues.Parse(Operation, Pairs(
            ("title", "hi"), ("count", "-12"), ("keep_on_reset", "false"), ("body", "hé")));

        Assert.AreEqual("hi", values.Text("title"));
        Assert.AreEqual(-12L, values.Integer("count"));
        Assert.IsFalse(values.Flag("keep_on_reset"));
        CollectionAssert.AreEqual(new byte[] { 0x68, 0xC3, 0xA9 }, values.Bytes("body").ToArray());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("true")]
    public void Parse_ABareOrTrueFlag_IsTrue(string text)
    {
        var values = StoreArgumentValues.Parse(Operation, Pairs(("title", "hi"), ("keep_on_reset", text)));
        Assert.IsTrue(values.Flag("keep_on_reset"));
    }

    [TestMethod]
    public void Parse_ANameGivenTwice_KeepsTheLastValue()
    {
        var values = StoreArgumentValues.Parse(Operation, Pairs(("title", "one"), ("title", "two")));
        Assert.AreEqual("two", values.Text("title"));
    }

    [TestMethod]
    public void Parse_AnIntegerThatIsNotDecimal_IsRefused()
    {
        var refusal = Refusal(() => StoreArgumentValues.Parse(Operation, Pairs(("title", "hi"), ("count", "1.5"))));
        Assert.AreEqual("argument 'count' must be an integer", refusal.Message);
    }

    [TestMethod]
    public void Parse_AFlagThatIsNeitherTrueNorFalse_IsRefused()
    {
        var refusal = Refusal(() => StoreArgumentValues.Parse(Operation, Pairs(("title", "hi"), ("keep_on_reset", "yes"))));
        Assert.AreEqual("argument 'keep_on_reset' must be a flag", refusal.Message);
    }

    [TestMethod]
    public void Parse_AnUnknownName_IsRefused()
    {
        var refusal = Refusal(() => StoreArgumentValues.Parse(Operation, Pairs(("nope", "1"))));
        Assert.AreEqual("unknown argument 'nope'", refusal.Message);
    }

    [TestMethod]
    public void Parse_AMissingRequiredArgument_IsRefused()
    {
        var refusal = Refusal(() => StoreArgumentValues.Parse(Operation, Pairs()));
        Assert.AreEqual("missing required argument 'title'", refusal.Message);
    }

    [TestMethod]
    public void Reading_AnArgumentAsAnotherType_IsAProgrammingError()
    {
        var values = StoreArgumentValues.Check(Operation, Given(("title", StoreArgumentValue.Text("hi"))));
        var error = Assert.ThrowsExactly<InvalidOperationException>(() => values.Integer("title"));
        Assert.AreEqual("Argument 'title' is text, not an integer.", error.Message);
    }

    [TestMethod]
    public void StoreArgumentValue_EachFactory_HoldsOnlyItsOwnValue()
    {
        Assert.AreEqual(StoreArgumentType.Text, StoreArgumentValue.Text("a").Type);
        Assert.AreEqual("a", StoreArgumentValue.Text("a").TextValue);
        Assert.AreEqual(5L, StoreArgumentValue.Integer(5).IntegerValue);
        Assert.IsTrue(StoreArgumentValue.Flag(true).FlagValue);
        Assert.AreEqual(2, StoreArgumentValue.Bytes(new byte[2]).BytesValue.Length);
        Assert.AreEqual(string.Empty, default(StoreArgumentValue).TextValue);
    }

    [TestMethod]
    public void TheThreeRefusals_AreTheTypesAdr0200Names()
    {
        Assert.IsInstanceOfType<ArgumentException>(new StoreArgumentException("a"));
        Assert.IsInstanceOfType<InvalidOperationException>(new StoreOperationRefusedException("b"));
        Assert.AreEqual("c", new StoreNotFoundException("c").Message);
    }
}
