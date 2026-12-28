# ADR-0218 — How Surl listens on a Hyper-V socket or a vsock

- **Status:** Accepted
- **Date:** 2026-12-11
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-11, in BL-2697, from the Surly
  book's request list (`Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 9).
- **Builds on:** [ADR-0217](ADR-0217-surl-listens-on-a-windows-named-pipe.md) (the model: one listen URL on an operating-system
  specific stream endpoint, read everywhere and bound only where it exists), [ADR-0094](ADR-0094-how-surl-listens-on-a-unix-domain-socket.md),
  [ADR-0210](ADR-0210-how-surl-serves-what-only-the-curl-ports-client-options-ask-for.md) (decision 3: a transport option of
  `Surl.Networking`, not an extended server), [ADR-0004](ADR-0004-the-listener-seam-and-the-exchange-context.md),
  [ADR-0006](ADR-0006-hardening-for-internet-facing-use.md), [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md),
  [ADR-0099](ADR-0099-one-server-composition-for-surl-and-surl-api-and-surl-apis-programming-interface.md) and [ADR-0103](ADR-0103-surl-mcp-its-tools-and-the-mcp-core-it-shares-with-the-extended-mcp-server.md).
- **Amends:** ADR-0006 section 1 as ADR-0094 and ADR-0217 did: `--max-connections-per-address` counts IP peers only, so it does
  not apply to a virtual machine socket listener (decision 8).
- **Acted on by:** the tasks filed in decision 11.

## Context

Upstream curl 8.21.0 (reference build in `UpstreamCurlBuilds.json`, SHA-256 `0E773709...8778`, `--help all` read 2026-12-11) has
`--unix-socket` and `--abstract-unix-socket` and no vsock or Hyper-V option. So, as ADR-0210 decision 3 says, this is kind C: no
oracle in upstream curl, judged by the specification. The Curl port is never evidence.

The specification, fetched 2026-12-11:

- Microsoft, "Make your own integration services" (learn.microsoft.com, Hyper-V sockets): address family `AF_HYPERV`, type
  `SOCK_STREAM`, protocol `HV_PROTOCOL_RAW`; the address `SOCKADDR_HV { ADDRESS_FAMILY Family; USHORT Reserved; GUID VmId; GUID
  ServiceId; }`; the VM id wildcards `HV_GUID_ZERO` and `HV_GUID_WILDCARD` (all zero: accept from all partitions), `HV_GUID_CHILDREN`
  (`90db8b89-0d35-4f79-8ce9-49ea0ac8b7cd`: this partition's children), `HV_GUID_LOOPBACK` (`e0e16197-dd56-4a10-9195-5ee7a155a838`:
  the same partition), `HV_GUID_PARENT` (`a42e7cda-d03f-480c-9cc2-a4de20abb878`: the parent partition, a VM's host);
  "the application must be registered with the Hyper-V Host's registry" under `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\
  Virtualization\GuestCommunicationServices\<service GUID>` with an `ElementName` value; a Linux guest addresses by `svm_cid` and
  `svm_port`, and the host reaches a guest port with the template GUID `00000000-facb-11e6-bd58-64006a7986d3` whose first group is
  the port (`00000ac9` is port 2761); a Linux guest kernel needs `CONFIG_VSOCKET` and `CONFIG_HYPERV_VSOCKETS`.
- Linux `vsock(7)` (man7.org): `AF_VSOCK`, `SOCK_STREAM` (and `SOCK_DGRAM`, hypervisor dependent); `struct sockaddr_vm { svm_family;
  svm_reserved1 (0); svm_port; svm_cid; svm_zero[] }` (16 bytes, port and cid in host byte order); `VMADDR_CID_ANY` = -1U (bind only),
  `VMADDR_CID_HYPERVISOR` = 0, `VMADDR_CID_LOCAL` = 1 (loopback; works in a guest and, since Linux 5.6, on a host), `VMADDR_CID_HOST`
  = 2, `VMADDR_PORT_ANY` = -1U; ports under 1024 need `CAP_NET_BIND_SERVICE`; transports VMCI (3.9), virtio (4.8), Hyper-V (4.14).

Verified 2026-12-11 in BL-2844 against both pages as published: every constant, GUID and layout above is as the pages state (the
`sockaddr_vm` zero padding fills the structure to 16 bytes; `HV_GUID_BROADCAST`, all `F`, also exists and is not offered; a Linux guest
uses protocol `0`, as decision 4's `ProtocolType.Unspecified`; `VMADDR_CID_LOCAL` works in a guest and on a host since Linux 5.6, earlier
only in a guest with the VMCI and virtio transports). No amendment was needed.

Not verified, and pinned by tests where it can be (neither page states the numbers, re-checked in BL-2844): the numeric `AF_VSOCK` (40 on Linux) and `AF_HYPERV` (34 on Windows) and
`HV_PROTOCOL_RAW` (1), which neither page states and which come from the platform headers as remembered; whether a registered-service
bind needs an administrator; the exact Winsock error for an unregistered service (decision 5 maps every bind failure, so no code depends
on it); whether the BCL `Socket` accepts these raw families on every runtime (the Linux integration test of decision 10 proves it, and
is the first thing the implementation task runs). BL-2699 found, reading dotnet/runtime's `pal_networking.c` (`main` and `release/10.0`, 2026-12-12), that the answer for `AF_VSOCK` on Linux is no: the shim converts only a fixed set of families and the `Socket` constructor throws `AddressFamilyNotSupported` for 40, so decision 4's vsock construction cannot work as written and is reported `VmSocketFamilyUnavailable` until BL-2867 amends it (`AF_VSOCK` = 40 itself is confirmed by the kernel's `include/linux/socket.h`).

The stand-in need (ADR-0124): a test of a guest agent or a host service that talks over a VM socket starts the server in process, on
a port or service it did not have to pick, many instances side by side, and reads what the client sent from the event stream. The
Linux `local` CID makes that possible with no VM at all.

## Decision

1. **The option and its grammar.** `--vm-socket <endpoint>`, one value, read like `--unix-socket`; the last one given wins. Two
   families, told apart by the prefix before the first colon:
   - `hyperv:<vm>:<service>`, where `<vm>` is a VM id GUID, or `children`, `parent`, `loopback` (the three named wildcards above), or
     `any` (the all-zero GUID, every partition); and `<service>` is a service GUID, or a decimal port `0` to `4294967295`, which stands
     for the template GUID with that port in its first group (so `hyperv:children:2761` is service
     `00000ac9-facb-11e6-bd58-64006a7986d3`, the one a Linux guest's `vsock` port 2761 answers to).
   - `vsock:<cid>:<port>`, where `<cid>` is a decimal context id, or `local` (1), `host` (2) or `any` (`VMADDR_CID_ANY`); and
     `<port>` is a decimal port or `*` (`VMADDR_PORT_ANY`: the kernel picks one).
   Both parts are required: there is no default endpoint. Keywords are matched without regard to case; GUIDs in any form `Guid.TryParseExact`
   takes with format `D`. It is refused (`FailedInit`, exit 2, `option --vm-socket: <reason>`, with the try-help line) when the family is
   unknown, a part is missing or extra, a GUID or number does not parse or is out of range, `<cid>` is 0 (the hypervisor), or `<service>` is `*`
   (a Hyper-V service id cannot be chosen, because it must be registered first; decision 5). Its `OptionArgumentType` is an endpoint, and it is
   in the `listen-urls` and `security` categories.
2. **Which listen URLs it pairs with.** As `--named-pipe` (ADR-0217 decision 3), through the one shared stream-endpoint check:
   exactly one listen URL; a scheme that listens on a stream; `--http3` and `-x`/`--proxy` listen URLs refused; and it may not be given with
   `--unix-socket`, `--abstract-unix-socket` or `--named-pipe` (`FailedInit`, `option --vm-socket: cannot be used with <option>`), because one
   listen URL has one endpoint. The listen URL's host and port are what the `Host` header and the status line say; they bind nothing. HTTP is the
   first server served; the others as ADR-0094 and ADR-0217 serve them, the not yet served ones listed in the `listen-urls` topic.
3. **Each family is bound only where it exists, and read everywhere.** The grammar and the refusals of decisions 1 and 2 hold on every
   platform, so their tests pass everywhere. A bind then refuses with `SurlExitCode.BindFailed` (45): `hyperv:` off Windows with
   `(45) Hyper-V sockets exist only on Windows`; `vsock:` off Linux with `(45) vsock sockets exist only on Linux` (macOS has an `AF_VSOCK`
   for its own virtualization framework, which is not what this ADR specifies or can test, so it is refused until a task and a test say
   otherwise). On the right platform, a machine without the family (no `vsock` kernel modules, Hyper-V not enabled) fails the `Socket`
   constructor or the bind with an address family or address-not-available error; it is reported as `(45) The <family> address family is
   not available on this machine` with a hint (`load the vsock modules`, `enable the Hyper-V feature`). `VmSocketBindRules` in
   `Surl.Networking` takes `isWindows` and `isLinux` as parameters, so those arms are covered on any platform.
4. **Raw families and a hand-built endpoint, BCL only.** `Surl.Networking` constructs `new Socket((AddressFamily)34, SocketType.Stream,
   (ProtocolType)1)` for Hyper-V and `new Socket((AddressFamily)40, SocketType.Stream, ProtocolType.Unspecified)` for vsock (the numeric
   values are named constants beside a comment that says where they come from), and binds them through `VmSocketEndPoint : EndPoint`, whose
   `AddressFamily`, `Serialize()` and `Create(SocketAddress)` write and read the native `sockaddr`: `sockaddr_vm`, 16 bytes (family,
   reserved 0, port, cid, zero padding), and `SOCKADDR_HV`, 36 bytes (family, reserved 0, `VmId`, `ServiceId`, each GUID in `Guid.ToByteArray()`
   order, which is the Windows GUID memory layout). No P/Invoke, no package. Only `Surl.Networking` constructs these sockets.
5. **The Hyper-V service must be registered first, and `surl` never writes the registry.** Microsoft requires the service GUID under
   `GuestCommunicationServices` before a socket may use it. Registration is the machine owner's, done once with an administrator's
   PowerShell (the snippet is in the `listen-urls` topic and in the Product docs: `New-Item` the key, set `ElementName`). `surl` never
   writes, reads or deletes the registry, in any host (`Surl.Api`, `Surl.Mcp`, `start_server` included). A bind that fails because the
   service is not registered or the caller may not use it is `(45) Could not bind hyperv:<vm>:<service>: <system message>; register the
   service GUID under GuestCommunicationServices first (see --aihelp listen-urls)`, whatever the system's exact error is, so nothing depends on
   an unverified error code. The Linux template-GUID services (decision 1's port form) are the host's own to register as Microsoft says; `surl`
   adds nothing.
6. **Who may connect, by default.** Nobody a test did not name, as secure by default requires. There is no default endpoint, and the wide
   forms are loosenings, off until asked and warned on standard error (`warning: --vm-socket <endpoint> accepts connections from every
   partition`, and the same through the `Surl.Api` log and `surl-mcp`): `hyperv:any:<service>` (all partitions) and `vsock:any:<port>`
   (`VMADDR_CID_ANY`, any local address). The narrow forms are safe as written: a VM id GUID accepts only that VM; `hyperv:children` only this
   host's own VMs; `hyperv:parent` only the host of the VM `surl` runs in; `hyperv:loopback` and `vsock:local:<port>` only the same
   partition; `vsock:host:<port>` only connections addressed to the host (what a guest's connect to CID 2 reaches), and `vsock:<cid>:<port>` only
   that local address. Enforcement is the operating system's, and `surl` adds one check of its own after accept: when the endpoint
   names a specific VM id GUID, a peer whose `VmId` differs is closed unanswered (counted as a refused connection in the event stream, as a `PeerRefusedEvent`: Amendment 1); this
   makes the narrow form hold on a kernel that matches a wildcard. A per-peer allow list is not offered now; it would be a new option, off
   until asked, in an amendment (configuration only grows).
7. **Local, for `StartServerSafetyCheck`.** An endpoint reaches only this partition when it is `hyperv:loopback:...` or `vsock:local:...`;
   those count as loopback. Every other endpoint reaches another partition (a VM, the host or any), so `start_server` treats it as a
   non-loopback bind and refuses it unless the host settings allow non-loopback listeners, as it refuses `0.0.0.0`. The endpoint is a
   string with no path, so `PathConfinement` has nothing to confine. A test or an agent that wants a VM-facing server in `surl-mcp` therefore
   needs the host's one deliberate setting, and the warning of decision 6 applies to `any` regardless.
8. **What is shown, and the limits.**
   - the **status line** is `Listening on http://localhost:80/ over hyperv://<vm>/<service>` or `over vsock://<cid>:<port>` (a `*`
     port or `any` shown as the system reports it, the port as bound), beside the Unix socket's `over unix://<path>`;
   - **`BoundUrls`** holds the listen URL's own `Uri`, as it does for a Unix socket and a named pipe; the endpoint is the new
     `SurlServer.BoundVmSocket` (string, in decision 1's grammar with the port resolved and the service in GUID form), and `start_server`'s
     result gains `vm_socket`, the same string, so the one thing a peer must learn - where to connect - is a property;
   - **the client's address** in the event stream and the exchange context is a new `VmSocketPeer : EndPoint` in `Surl.Protocol.Abstractions`
     whose `ToString()` is `vsock:<cid>:<port>` or `hyperv:<vm id>:<service id>` (the peer's own address). Local-address tests treat a peer
     as local only when decision 7 does;
   - **`--max-connections`** (default 1024) counts these connections and every timeout holds as on TCP; `--max-connections-per-address`
     does not apply (no IP address), as ADR-0094 and ADR-0217 decided.
9. **Nothing is left behind, and nothing else changes.** A closed listener leaves nothing to delete (no file, no registry value).
   `SURL_EXTENSIONS=0` does not affect it (ADR-0210 decision 3), and the Curl port is never its client in a unit test; its client may
   connect as a live client in an `Integration` test only (ADR-0083's exception), and its output is not proof.
10. **How tests prove it.**
    - **Without a VM, on every platform (fast tests):** the option grammar and every refusal; `VmSocketEndPoint.Serialize` and `Create` as bytes
      (a vsock `local:5000` and `any:*` give the exact 16 bytes, a Hyper-V `children` with the template service gives the exact 36 bytes, both
      round-trip), taking the family number as a value so the byte tests do not depend on the platform; the template-GUID arithmetic;
      `VmSocketBindRules` with `isWindows` and `isLinux` as parameters; the keyword, warning and `start_server` loopback decisions; the status line
      and `VmSocketPeer.ToString()`.
    - **`Integration` (not in the fast run), with an `[OSCondition]` and `Assert.Inconclusive` when the family is missing:** on Linux, an HTTP
      exchange over `vsock:local:<port>` and over `vsock:local:*` with 20 instances side by side (needs the `vsock_loopback` module, Linux
      5.6 or later, and no VM); on Windows, an exchange over `hyperv:loopback:<service>` with a service the test machine's owner registered
      (the test skips with a message naming the registry key when it is not); and a **real VM** test, run by hand, of a guest connecting to the host
      (`hyperv:children:<service>` and `vsock:host:<port>`) and of a host reaching a guest. These never run in CI. The off-platform arms are
      pinned by `[OSCondition(ConditionMode.Exclude, ...)]` fast tests (bind refused, exit 45).
11. **Where it lives, and the tasks.**
    - **Abstractions:** `VmSocketAddress` (the parsed, validated endpoint, a sibling of `UnixSocketAddress`), `ListenUrl.VmSocket`, `VmSocketPeer`,
      and the `ListenerBindFailure` members `VmSocketUnsupported`, `VmSocketFamilyUnavailable`, `VmSocketServiceNotRegistered` and `VmSocketEndpointInvalid`.
    - **`Surl.Networking`:** `VmSocketEndPoint`, `VmSocketBindRules`, `VmSocketConnectionListener` (the only code that constructs the raw-family sockets).
    - **`Surl.Cli`:** the option, the shared stream-endpoint check, the loosening warning, `--aihelp` facts and prose in the `listen-urls` topic
      (the registration snippet; examples refused off the platform with exit 45).
    - **`Surl.Composition`, `Surl.Api`, `Surl.Mcp`:** `SurlServerOptions.VmSocket` (`string?`, the option's grammar, null by default, refused together
      with `UnixSocket`, `NamedPipe` or their arguments), `SurlServer.BoundVmSocket`, and `start_server`'s `vm_socket` and its reach (decision 7).
    - Build tasks: BL-2844 (contract types), BL-2845 (`Surl.Networking`), BL-2846 (`Surl.Cli`), BL-2847 (composition, `Surl.Api` and `Surl.Mcp`, with `start_server`), BL-2848 (the `Integration` tests).

## Consequences

- A test suite can serve a guest agent, a host service or a Linux loopback client with a real server, a seeded-free endpoint (`vsock:local:*`)
  and an event stream, on Linux CI with no VM, and the same suite can aim at `hyperv:` on a Windows host with a registered service.
- The listener seam is unchanged; only `Surl.Networking` knows the raw families, and no protocol server changes.
- A cross-platform suite must choose the endpoint by platform, as with named pipes; a refusal with exit 45 says why, so a test is never
  green for the wrong reason.
- The first proof of the real transports is in `Integration` tests; the fast tests prove the grammar, the refusals and the exact address bytes
  on Windows, Linux and macOS alike.

## Alternatives considered

- **Two options, `--hyperv-socket` and `--vsock`.** Rejected: one endpoint, one option, one pairing rule (decision 2); the prefix names the family.
- **Writing the service GUID to the registry for the user.** Rejected (decision 5): a server that edits the machine's registry is not secure by default
  and needs an administrator; the owner registers once.
- **A default of any partition, for convenience.** Rejected (decision 6): secure by default; the wide form is named `any` and warned.
- **A random Hyper-V service GUID for port 0.** Rejected: an unregistered GUID cannot be used; vsock has `*` because a port needs no registration.
- **Serving vsock on macOS.** Deferred, not refused for ever: decision 3 names the condition (a task and a test).
- **A new extended server.** Rejected by ADR-0210 decision 3: it is a transport.

## Amendment 1 - the event that carries a refused peer (BL-2865)

Decided by Claude under Stewart's delegation (2026-12-12). Decision 6 said a wrong-VM peer is "counted as a refused connection in the
event stream", but no event for it existed: the serving engine's connection-limit refusals are a log note outside any exchange (ADR-0028),
not an event, and no other listener refuses a peer of its own. This names the event and the seam.

1. **The event is `PeerRefusedEvent`** (`Surl.Protocol.Abstractions`; kind `peer_refused`, `SurlEventKind.PeerRefused`): `ListenUrl` (as the
   instance reports it, bound port included), `Scheme`, `Client` (the peer's end point, a `VmSocketPeer`, or none when it could not be
   read) and `Reason`, `wrong-virtual-machine` or `peer-unreadable`. It has no exchange ID, account or bytes. It is a new event
   kind rather than a reuse of `FaultAppliedEvent`, which says a fault rule fired, or `ExchangeStartedEvent`, which would make a refused
   peer count as an exchange. It reaches `Surl.Api`, `Surl.Mcp` and the control endpoint as every event kind does (control JSON member `reason`).
2. **The seam is `IConnectionListener.ReportRefusedPeersTo(Action<EndPoint?, string>)`**, a default interface member that does nothing,
   so every other listener and test double is unchanged. The serving engine calls it once for each connection listener it starts, before
   accepting; the report publishes the event on the instance's event stream and writes a note outside any exchange.
   `VmSocketConnectionListener` calls it for each connection it closes unanswered, and for none it admits (an endpoint that
   names no VM, `any` included, publishes none).
3. Connections past `--max-connections` stay a log note, as ADR-0028 has them; this event is only for a peer the listener itself refuses.
## Amendment 2 - a Linux vsock is made by the C library (BL-2867)

Decided by Claude under Stewart's delegation (2026-12-12). It amends decision 4, whose `new Socket((AddressFamily)40, SocketType.Stream,
ProtocolType.Unspecified)` cannot work: BL-2699 read dotnet/runtime's `pal_networking.c` (`release/10.0`) and found that `SystemNative_Socket`
converts the address family through a fixed table, so 40 is refused `EAFNOSUPPORT` and the constructor throws `AddressFamilyNotSupported`.
Hyper-V sockets are untouched: Winsock takes any family, so decision 4's constructor stands for `AF_HYPERV` on Windows.

Read in dotnet/runtime `release/10.0` on 2026-12-12 (`Socket.cs`, `SocketAddress.cs`, `SocketAddressPal.Unix.cs`, `pal_networking.c`) and then measured:

- `new Socket(SafeSocketHandle)` loads the family, type and blocking mode from the descriptor. `SystemNative_GetSocketType` reads `SO_DOMAIN` and, for a
  family it cannot convert, reports `AddressFamily.Unknown` instead of failing, so the constructor accepts a vsock descriptor. The socket's
  `AddressFamily` is `Unknown`, and it takes the `_rightEndPoint` null until a bind.
- `Bind(EndPoint)` calls `endPoint.Serialize()` and hands the bytes to `bind(2)` unchecked, so a `VmSocketEndPoint` binds as written.
  `Listen`, `Accept`, `AcceptAsync`, `Connect` and the receive and send calls never look at the family.
- `LocalEndPoint` and `RemoteEndPoint` build `new SocketAddress(_rightEndPoint.AddressFamily, size)`, and on Unix `SocketAddress` converts a family other than
  `Unknown` through `SystemNative_SetAddressFamily`, which throws `PlatformNotSupportedException` for 40. So the endpoint must report `AddressFamily.Unknown`
  (which skips the conversion) while its bytes still carry 40 and the kernel's own answer is read back through `Create(SocketAddress)`.

1. **How the socket is made.** `VsockSocketFactory` (`Surl.Networking`, internal) calls `socket(40, SOCK_STREAM | SOCK_CLOEXEC, 0)` through
   `NativeSocketCall`, a `[LibraryImport("libc", SetLastError = true)]` P/Invoke of three `int`s (source generated, no runtime marshalling, native-AOT
   safe, no package), wraps the descriptor in `new SafeSocketHandle(fd, ownsHandle: true)` and then in `new Socket(handle)`; a wrap that throws releases
   the handle. A negative result is a `SocketException` whose code names the `errno` (`EAFNOSUPPORT` is `AddressFamilyNotSupported`, which decision 3 already
   reports as `VmSocketFamilyUnavailable`). `Surl.Networking.UnitLibrary` gains `AllowUnsafeBlocks`, which the generator requires; nothing else uses it.
   A missing `libc` or `socket` export is reported as `EAFNOSUPPORT`, so it too is `VmSocketFamilyUnavailable` and never an unhandled exception.
2. **The endpoint.** `VmSocketEndPoint` takes `hidesFamilyFromSocket` (default `false`, so Hyper-V and every existing caller are unchanged); when set, its
   `AddressFamily` is `AddressFamily.Unknown` and `Create(SocketAddress)` keeps the flag. Its bytes are as decision 4 wrote them. The vsock listener and a
   test's vsock client both set it. This is the only place the numeric 40 is named besides `VmSocketBindRules.VsockAddressFamily`.
3. **Where it lives.** Only `Surl.Networking` calls into libc, and only `VmSocketConnectionListener` (and the tests' own client) make a vsock socket, so
   "only `Surl.Networking` constructs sockets" holds. The descriptor call and the wrapping are parameters of an internal `Create`, so the fast tests prove
   the call's arguments, the `errno` mapping and the release of the handle on every platform; `NativeSocketCall`, the one line that reaches libc, is excluded
   from coverage with that reason and is reached by the Linux `Integration` tests.
4. **Proof.** On 2026-12-12 a self-contained linux-x64 build of the listener ran under WSL 2 (Ubuntu, kernel 6.6.87.2-microsoft-standard-WSL2, `modprobe
   vsock_loopback` as root; the real libc, no mock): `VmSocketConnectionListener.StartAsync` on `vsock:local:*` bound and reported the port the kernel chose, a vsock
   client made the same way connected to it, `AcceptAsync` returned a connection whose peer was `vsock:1:<port>`, and `ping` and `pong` crossed both ways. Without the
   module the bind fails `EADDRNOTAVAIL` (`AddressNotAvailable`), as decision 3 expects, and the Linux tests are Inconclusive then.
5. **Not changed.** The option grammar, `VmSocketBindRules`, the wrong-VM check, the event stream and every other listener. macOS still refuses `vsock:` (decision 3).
   The factory is the extension point if a later task serves another family the shim does not know.