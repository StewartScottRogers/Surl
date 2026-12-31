namespace Surl.Cli.Help;

/// <summary>
/// What <c>surl --manual</c> writes (ADR-0034 decision 6): the long text, section by section,
/// every line within 79 columns and none with trailing spaces. Each statement is true of the
/// code it describes; work that changes that code updates the section in the same change.
/// </summary>
public static partial class ManualText
{
    private static readonly string[] Lines =
    [
        .. NameSection,
        .. SynopsisSection,
        .. DescriptionSection,
        .. ConfigFilesSection,
        .. ListenUrlsSection,
        .. DeploymentChecklistSection,
        .. DataDirectorySection,
        .. InMemoryModeSection,
        .. SharesAndBucketsSection,
        .. TopicsAndQueuesSection,
        .. AccountsSection,
        .. MailSection,
        .. AmqpOptionsSection,
        .. Amqp1OptionsSection,
        .. DnsOptionsSection,
        .. EchOptionsSection,
        .. HttpOptionsSection,
        .. KafkaOptionsSection,
        .. LdapOptionsSection,
        .. McpOptionsSection,
        .. MemcachedOptionsSection,
        .. MqttOptionsSection,
        .. Mqtt5OptionsSection,
        .. NatsOptionsSection,
        .. OciOptionsSection,
        .. ProxyOptionsSection,
        .. RtspOptionsSection,
        .. S3OptionsSection,
        .. SmbOptionsSection,
        .. SshOptionsSection,
        .. StompOptionsSection,
        .. SyslogOptionsSection,
        .. TlsSrpOptionsSection,
        .. WebsocketOptionsSection,
        .. LooseningOptionsSection,
        .. ControlEndpointSection,
        .. LogLevelsSection,
        .. LimitsSection,
        .. ExitCodesSection,
        .. SeeAlsoSection,
    ];

    /// <summary>The whole manual, each line followed by <see cref="Environment.NewLine"/>.</summary>
    public static string Text { get; } = string.Concat(Lines.Select(line => line + Environment.NewLine));
}
