namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] TopicsAndQueuesSectionLines =>
    [
        "TOPICS AND QUEUES",
        "",
        "    --topic <filter>[;retain][;qos=<0|1|2>] declares a topic filter of the",
        "    message bus the MQTT, NATS and other messaging servers share, and may be",
        "    given again. retain keeps every publish on a matching topic as its",
        "    retained message; qos=<n> carries a matching publish at QoS n at most.",
        "",
        "    --queue <name>[;durable] creates a named queue at start; durable keeps it",
        "    and its messages under --directory's .surl/bus.",
        "",
        "    --topic-map <scheme>:<name>=<scheme>:<name> makes the left side's name,",
        "    on its scheme, mean the topic the right side's name has on its scheme, so",
        "    amqp:orders=mqtt:shop/orders joins AMQP's routing key orders to MQTT's",
        "    shop/orders, both ways.",
        "",
        "    --topic-access <filter>=<member>:<pub|sub|pubsub>,... says who may",
        "    publish or subscribe, and may be given again. A member is an account name",
        "    or @ and a group's name. Once one is given, every publish and subscribe",
        "    needs a grant. The member @everyone grants every caller, anonymous ones",
        "    included, and is warned. A Kafka consumer group is named $group/<id>",
        "    and needs sub. A queue is named as the filter $queue/<name>. A queue",
        "    keeping an AMQP 1.0 durable or shared subscription (surl-subscription-...)",
        "    needs more: a get, consume, delete or purge of it by name also needs sub",
        "    on every topic filter it is bound to (a get or consume still needs its",
        "    $queue/<name> grant), and once any grant is given, one bound to no filter",
        "    is refused.",
        "",
        "    A topic, a queue, a topic map source or a --topic-access filter given",
        "    twice exits 2 as the command line is read (\"topic <filter> is given",
        "    twice\"). With -v surl notes \"* Topic <filter>\", \"* Queue <name>\",",
        "    \"* Topic map\" and \"* Topic access: <n> grants\" at start.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheTopicsAndQueuesSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(TopicsAndQueuesSectionLines.Select(line => line + NewLine)));
}
