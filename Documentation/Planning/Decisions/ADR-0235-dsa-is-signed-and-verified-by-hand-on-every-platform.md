# ADR-0235 — DSA is signed and verified by hand on every platform, in `Surl.Cryptography.Dsa`

- **Status:** Accepted
- **Date:** 2026-12-27
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-27,
  in BL-3063.
- **Amends:** [ADR-0002](ADR-0002-mirror-the-curl-ports-project-map.md) decision 3 (its table
  gains the row below and `Surl.TlsSrp`'s row gains the new library);
  [ADR-0051](ADR-0051-the-ssh-transport-host-keys-and-user-authentication.md) (which code checks
  an `ssh-dss` user signature and which user keys it checks).

## Context

The platform's DSA on macOS now and then fails on a valid key: it has rejected a right signature
(BL-1388, BL-2402) and, in the release run of `v0.4.0-preview.37`, `DSA.SignData` threw "ASN1
corrupted data". `SshDsaHostKey` already signed by hand. Two places in the product still used the
platform: the check of a client's `ssh-dss` login (only with `--allow-weak-ssh-algorithms`) and
`TlsSrpServerCertificate.Sign` with a DSA certificate.

Root `CLAUDE.md`, "Decisions", isolates each hand-built piece in its own library. Two libraries
that may not reference each other need this one.

## Decision

1. **`Surl.Cryptography.Dsa.UnitLibrary`** holds `FipsDsa`: signing and verifying as FIPS 186-4,
   sections 4.6 and 4.7, over a hash the caller made. It references nothing and joins ADR-0002's
   table:

   | Horizontal library | May itself reference |
   | --- | --- |
   | `Surl.Cryptography.Dsa.UnitLibrary` (ADR-0235) | nothing |

   `Surl.Protocol.Ssh` and `Surl.TlsSrp` reference it. Encoding r and s stays with them: SSH's 40
   bytes and TLS's DER `Dss-Sig-Value`.
2. **Per-signature secrets** come from `RandomNumberGenerator`: 8 bytes more than q's length,
   reduced modulo q - 1, plus 1, so the bias is below 2^-64 (FIPS 186-4, appendix B.2.1). r or s
   of zero draws another k.
3. **Verifying takes values from anywhere** and answers "not verified", without throwing, for r or
   s outside 1 to q - 1; p or q even; q not between 1 and p; g or y not between 1 and p; p over
   10,000 bits (OpenSSL's limit, which bounds the work a peer can ask for); or q over 256 bits.
   p and q are not tested for primality, as the platforms did not; q is inverted by Fermat's
   little theorem, so a composite q verifies nothing a signer would make.
4. **An `ssh-dss` user key** is checked only with q of exactly 160 bits, the size its 40-byte
   signature holds, and p of at least 512 bits.
5. **The platform's DSA types remain** where no signature is made or checked: reading a
   `--hostkey` DSA key (whose `DSA.Create(parameters)` still refuses, at start, the sizes the
   platform will not load) and holding TLS-SRP's DSA key. Tests use the platform's DSA only as an
   independent check of the hand-made code, never on macOS.

## What changes that a peer or caller can see

- **A user's `ssh-dss` key** was accepted as far as the platform's DSA would load it, which
  differs by platform (Windows' CNG refuses p over 1024 bits with a 160-bit q; OpenSSL does not).
  Now every platform accepts p of 512 to 10,000 bits with a 160-bit q. So Windows now verifies a
  login with an authorized key of, say, 2048 bits, and no platform verifies one whose q is under
  160 bits. Host keys are unchanged.
- **`TlsSrpServerCertificate` with a DSA key** now needs the key to export its private value;
  before, the platform signed without exporting it. `surl` gives TLS-SRP only an RSA key
  (`ServerTlsComposition`), so nothing `surl` serves changes.
- Signatures are as valid as before for every client; they were never deterministic.

## Consequences

- The arithmetic is `System.Numerics.BigInteger` and **not constant-time**. Accepted: a test
  server, and DSA is weak, off by default on SSH.
- TLS-SRP signing with a fixed DSA key is now tested on macOS too.

## Alternatives considered

- **Retry the platform call on macOS.** Rejected: a wrong "not verified" cannot be told from a
  wrong signature.
- **Put the arithmetic in `Surl.Cryptography`.** Rejected: CLAUDE.md gives each hand-built piece
  its own library, and `Surl.TlsSrp` and SSH would gain MD4, DES and the rest with it.
