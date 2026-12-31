namespace Surl.Protocol.Abstractions;

/// <summary>What a reviewed place that reads or carries exception text does with it (ADR-0207 Amendment 4).</summary>
internal enum ExceptionTextUse
{
    /// <summary>The text goes only to the operator: the exchange log, an event, a callback or a start-up message.</summary>
    OperatorOnly,

    /// <summary>The place reads a type or an inner exception, never its text.</summary>
    TypeTestOnly,

    /// <summary>The text is a sentence surl wrote and may send, such as an AMQP reply text; no runtime message is in it.</summary>
    SurlAuthored,

    /// <summary>The text is a value the peer itself sent, for example the recipient address it named.</summary>
    PeerOwnValue,
}

/// <summary>
/// One member that reads exception text, or carries text in an exception, and the place that proves what a peer is sent.
/// </summary>
/// <param name="Path">The file, relative to the repository root, with '/' separators.</param>
/// <param name="Member">The member the scan names in <c>exception value in &lt;member&gt;</c>.</param>
/// <param name="Use">What the member's text is used for.</param>
/// <param name="ProofProject">
/// The <c>.UnitTests</c> folder, relative to the repository root, whose <c>PeerDisclosureTests</c> (layer 2) plants an
/// exception message behind the server path that reaches the member.
/// </param>
internal sealed record PeerDisclosureExceptionTextSite(string Path, string Member, ExceptionTextUse Use, string ProofProject)
{
    /// <summary>The rule text the scan gives a hit at this site.</summary>
    public string Rule => $"{PeerDisclosureSourceScan.ExceptionValueRulePrefix} in {Member}";
}

/// <summary>
/// ADR-0207 Amendment 4: every place under <c>Protocols/</c> or <c>Foundation/</c> where exception text is read outside a
/// catch block, or an exception class carries a string, listed one by one. A place that is not here fails the scan, so a
/// later server cannot route exception text through a property or helper unseen. A row is an edit to this file, visible in
/// review, and names the layer-2 project that proves the peer's bytes.
/// </summary>
internal static class PeerDisclosureExceptionTextSites
{
    private const string Ftp = "Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests";
    private const string Http = "Protocols/Http/Surl.Protocol.Http.UnitTests";
    private const string HttpProxy = "Protocols/Http/Surl.Protocol.HttpProxy.UnitTests";
    private const string McpServer = "Protocols/Http/Surl.Extended.Protocol.McpServer.UnitTests";
    private const string Coap = "Protocols/Http/Surl.Extended.Protocol.Coap.UnitTests";
    private const string Ssh = "Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests";
    private const string S3 = "Protocols/FileTransfer/Surl.Extended.Protocol.S3.UnitTests";
    private const string Smtp = "Protocols/Mail/Surl.Protocol.Smtp.UnitTests";
    private const string Imap = "Protocols/Mail/Surl.Protocol.Imap.UnitTests";
    private const string Ldap = "Protocols/Messaging/Surl.Protocol.Ldap.UnitTests";
    private const string Amqp0 = "Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitTests";
    private const string Kafka = "Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitTests";
    private const string Nats = "Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitTests";
    private const string Stomp = "Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests";
    private const string Xmpp = "Protocols/Messaging/Surl.Extended.Protocol.Xmpp.UnitTests";
    private const string DnsQuery = "Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests";

    internal static readonly PeerDisclosureExceptionTextSite[] All =
    [
        new("Foundation/Surl.Authentication.UnitLibrary/LdapCheckRefusedException.cs", "Reason", ExceptionTextUse.OperatorOnly, Ldap),
        new("Foundation/Surl.Compression.UnitLibrary/DecompressionRefusedException.cs", "ToResult", ExceptionTextUse.SurlAuthored, Http),
        new("Foundation/Surl.Content.UnitLibrary/LinkRecordsLoadException.cs", "FilePath", ExceptionTextUse.OperatorOnly, Ssh),
        new("Foundation/Surl.Content.UnitLibrary/ObjectMetadataIndexLoadException.cs", "FilePath", ExceptionTextUse.OperatorOnly, S3),
        new("Foundation/Surl.Content.UnitLibrary/OwnerRecordsLoadException.cs", "FilePath", ExceptionTextUse.OperatorOnly, Ssh),
        new("Foundation/Surl.Core.UnitLibrary/LoggedFailure.cs", "Describe", ExceptionTextUse.OperatorOnly, Http),
        new("Foundation/Surl.Core.UnitLibrary/SurlEventSubscription.cs", "ReportFilterFailureOnce", ExceptionTextUse.OperatorOnly, Http),
        new("Foundation/Surl.Networking.UnitLibrary/AcceptFailureClassifier.cs", "Describe", ExceptionTextUse.OperatorOnly, Http),
        new("Foundation/Surl.Networking.UnitLibrary/AcceptedSocketLostException.cs", "AcceptedSocketLostException", ExceptionTextUse.OperatorOnly, Http),
        new("Foundation/Surl.Networking.UnitLibrary/ClientTrustAnchorFileLoader.cs", "IsMissingFile", ExceptionTextUse.TypeTestOnly, HttpProxy),
        new("Foundation/Surl.Networking.UnitLibrary/DatagramDemultiplexer.cs", "IoFailureBehind", ExceptionTextUse.TypeTestOnly, DnsQuery),
        new("Foundation/Surl.Networking.UnitLibrary/ServerTlsHandshake.cs", "CauseOf", ExceptionTextUse.OperatorOnly, Ftp),
        new("Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreLoadException.cs", "FilePath", ExceptionTextUse.OperatorOnly, Smtp),
        new("Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreLoadException.cs", "Reason", ExceptionTextUse.OperatorOnly, Smtp),
        new("Foundation/Surl.Protocol.Abstractions.UnitLibrary/TlsHandshakeException.cs", "OperatorReason", ExceptionTextUse.OperatorOnly, Ftp),
        new("Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/ScpDownloadHandler.cs", "RefuseAfterFailureAsync", ExceptionTextUse.OperatorOnly, Ssh),
        new("Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/ScpUploadHandler.cs", "RefuseAfterFailureAsync", ExceptionTextUse.OperatorOnly, Ssh),
        new("Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpSession.Writes.cs", "RefuseOpening", ExceptionTextUse.OperatorOnly, Ssh),
        new("Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpSession.Writes.cs", "DiscardAsync", ExceptionTextUse.OperatorOnly, Ssh),
        new("Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpSessionEndedException.cs", "Reason", ExceptionTextUse.OperatorOnly, Ssh),
        new("Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpWriteFailure.cs", "SftpWriteFailure", ExceptionTextUse.OperatorOnly, Ssh),
        new("Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SshDisconnectRequiredException.cs", "Description", ExceptionTextUse.SurlAuthored, Ssh),
        new("Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SshExchangeEndedException.cs", "Note", ExceptionTextUse.OperatorOnly, Ssh),
        new("Protocols/Http/Surl.Extended.Protocol.Coap.UnitLibrary/CoapMessageReader.cs", "Fault", ExceptionTextUse.SurlAuthored, Coap),
        new("Protocols/Http/Surl.Http2.UnitLibrary/Http2ConnectionServer.cs", "ThrownNote", ExceptionTextUse.OperatorOnly, Http),
        new("Protocols/Http/Surl.McpServing.UnitLibrary/McpSessionOptions.cs", "ReportHandlerFailure", ExceptionTextUse.OperatorOnly, McpServer),
        new("Protocols/Http/Surl.Protocol.HttpProxy.UnitLibrary/HttpProxyExchange.Ftp.cs", "AnswerFtpFailureAsync", ExceptionTextUse.SurlAuthored, HttpProxy),
        new("Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary/DnsOverQuicProtocolException.cs", "Reason", ExceptionTextUse.OperatorOnly, DnsQuery),
        new("Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary/DnsZoneFileException.cs", "Fault", ExceptionTextUse.OperatorOnly, DnsQuery),
        new("Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary/DnsZoneLoadException.cs", "DnsZoneLoadException", ExceptionTextUse.OperatorOnly, DnsQuery),
        new("Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary/DnsZoneLoadException.cs", "FilePath", ExceptionTextUse.OperatorOnly, DnsQuery),
        new("Protocols/Mail/Surl.MailStore.UnitLibrary/MailRouteException.cs", "Address", ExceptionTextUse.PeerOwnValue, Smtp),
        new("Protocols/Mail/Surl.MailStore.UnitLibrary/MailStoreFiles.cs", "StorageFailureText", ExceptionTextUse.OperatorOnly, Imap),
        new("Protocols/Mail/Surl.MailStore.UnitLibrary/MailStoreLoadException.cs", "MailStoreLoadException", ExceptionTextUse.OperatorOnly, Imap),
        new("Protocols/Mail/Surl.MailStore.UnitLibrary/MailStoreLoadException.cs", "FilePath", ExceptionTextUse.OperatorOnly, Imap),
        new("Protocols/Mail/Surl.MailStore.UnitLibrary/MailboxStore.cs", "DeleteMessageFiles", ExceptionTextUse.OperatorOnly, Imap),
        new("Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitLibrary/Amqp0ChannelException.cs", "ReplyText", ExceptionTextUse.SurlAuthored, Amqp0),
        new("Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitLibrary/Amqp0ExchangeLoadException.cs", "FilePath", ExceptionTextUse.OperatorOnly, Amqp0),
        new("Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitLibrary/Amqp0ExchangeLoadException.cs", "Because", ExceptionTextUse.OperatorOnly, Amqp0),
        new("Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitLibrary/KafkaMalformedRequestException.cs", "Reason", ExceptionTextUse.OperatorOnly, Kafka),
        new("Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitLibrary/NatsProtocolViolationException.cs", "ErrorText", ExceptionTextUse.SurlAuthored, Nats),
        new("Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitLibrary/StompProtocolViolationException.cs", "WithReceipt", ExceptionTextUse.OperatorOnly, Stomp),
        new("Protocols/Messaging/Surl.Extended.Protocol.Xmpp.UnitLibrary/XmppStreamErrorException.cs", "Condition", ExceptionTextUse.SurlAuthored, Xmpp),
        new("Protocols/Messaging/Surl.Extended.Protocol.Xmpp.UnitLibrary/XmppStreamReader.cs", "Classified", ExceptionTextUse.OperatorOnly, Xmpp),
        new("Protocols/Messaging/Surl.MessageBus.UnitLibrary/MessageBusLoadException.cs", "FilePath", ExceptionTextUse.OperatorOnly, Amqp0),
        new("Protocols/Messaging/Surl.MessageBus.UnitLibrary/MessageBusLoadException.cs", "Because", ExceptionTextUse.OperatorOnly, Amqp0),
        new("Protocols/Messaging/Surl.Protocol.Ldap.UnitLibrary/LdapDirectory.cs", "SeedRefusal", ExceptionTextUse.OperatorOnly, Ldap),
        new("Protocols/Messaging/Surl.Protocol.Ldap.UnitLibrary/LdapDirectoryLoadException.cs", "FilePath", ExceptionTextUse.OperatorOnly, Ldap),
        new("Protocols/Messaging/Surl.Protocol.Ldap.UnitLibrary/LdapDirectoryLoadException.cs", "Because", ExceptionTextUse.OperatorOnly, Ldap),
    ];
}
