---
id: AF-0016
title: SM2 scalar multiplication branches on the bits of the secret scalar
auditor: security
severity: High
status: deferred
reason: The library accepts it while the key lasts one handshake. Surly Cookbook Author approved on 2027-01-01.
key: security:Cryptography/Surl.Cryptography.Sm2.UnitLibrary/Sm2PointArithmetic.cs:multiply-branches-on-secret-scalar
task: none
tasks:
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0016 - SM2 scalar multiplication branches on the bits of the secret scalar

## Summary

The security auditor reported this at severity High: SM2 scalar multiplication branches on the bits of the secret scalar

## Evidence

Location: `Cryptography/Surl.Cryptography.Sm2.UnitLibrary/Sm2PointArithmetic.cs:113`

Multiply does left-to-right double-and-add with 'if (!(scalar >> bit).IsEven) accumulator = Add(accumulator, addend);' and loops scalar.GetBitLength() times. The scalar is the server's private key in the TLS 1.3 curveSM2 and curveSM2MLKEM768 key agreement (Cryptography/Surl.Tls13.UnitLibrary/TlsKeyExchange.cs:176). Found by reading the code; no timing was measured. The library's CLAUDE.md states it is not constant time and accepts that because the keys are ephemeral, one per handshake, which limits the reach.

## Reproduction

Run from the repository root:

```powershell
Select-String -Path Cryptography/Surl.Cryptography.Sm2.UnitLibrary/Sm2PointArithmetic.cs -Pattern 'if \(!\(scalar >> bit\)\.IsEven\)'
```

- Expected: No match: the ladder selects by mask and runs a fixed number of steps.
- Actual: Sm2PointArithmetic.cs:113: if (!(scalar >> bit).IsEven)

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> deferred. The library accepts it while the key lasts one handshake. Surly Cookbook Author approved on 2027-01-01.
