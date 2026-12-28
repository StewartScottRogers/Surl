# Surl.Cryptography.Dsa.UnitLibrary

Holds `FipsDsa`: DSA signing and verifying (FIPS 186-4, sections 4.6 and 4.7), hand-built with
`System.Numerics.BigInteger` because the platform's DSA on macOS now and then fails to sign a
valid key's data or rejects a right signature (ADR-0235). `Sign` draws k from
`RandomNumberGenerator` (8 bytes more than q's length, reduced modulo q - 1) and takes the whole
hash, cutting it to q's length. `Verify` answers `false`, never an exception, for r or s outside
1 to q - 1 and for values that form no DSA key, and refuses p over 10,000 bits and q over 256.
It does not prove p and q prime. `DsaPrivateKey` and `DsaPublicKey` hold the numbers; the
base class library's `DSAParameters` is read as a plain holder of them.

Reading key files and encoding r and s (SSH's 40 bytes, TLS's DER `Dss-Sig-Value`) belong to
the libraries that use it: `Surl.Protocol.Ssh.UnitLibrary` and `Surl.TlsSrp.UnitLibrary`.

**Not constant-time.** It is acceptable here: Surl is a test server, and DSA is served only with
`--allow-weak-ssh-algorithms` or a certificate its caller chose.

It references nothing. Bytes and numbers in, numbers out: never open a socket or a file, and
never read a clock.

Every expected value in its tests comes from RFC 6979, appendix A.2, or is worked by hand from a
toy key; the platform's DSA is used as an independent check outside macOS. Never the Curl port
(ADR-0003).
