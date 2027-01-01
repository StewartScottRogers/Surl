---
id: AF-0013
title: DTLS (coaps) accepts a server-authentication-only certificate as a client certificate under --cacert
auditor: security
severity: Critical
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: security:Cryptography/Surl.Dtls.UnitLibrary/DtlsClientCertificate.cs:chain-check-ignores-client-authentication-eku
task: BL-3234
tasks: BL-3234
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0013 - DTLS (coaps) accepts a server-authentication-only certificate as a client certificate under --cacert

## Summary

The security auditor reported this at severity Critical: DTLS (coaps) accepts a server-authentication-only certificate as a client certificate under --cacert

## Evidence

Location: `Cryptography/Surl.Dtls.UnitLibrary/DtlsClientCertificate.cs:125`

ThrowUnlessChains builds the X509Chain with CustomRootTrust, no revocation check and a verification time, but never adds the client-authentication OID (1.3.6.1.5.5.7.3.2) to ChainPolicy.ApplicationPolicy. Foundation/Surl.Networking.UnitLibrary/ClientCertificateVerifier.cs and Application/Surl.Composition.UnitLibrary/QuicClientCertificateTrust.cs both add it. A leaf whose only extended key usage is serverAuth, issued by a --cacert anchor, is therefore accepted as a client on coaps: any holder of a server certificate from the same CA gets past the client certificate check. Reproduced by calling DtlsClientCertificate.Validate by reflection, which returned ACCEPTED: CN=server-only. Phase 2, explained by nothing: ADR-0010 section 5 requires the client-authentication EKU when the certificate carries an EKU extension, and ADR-0087 says client certificates follow ADR-0010 section 5 unchanged.

## Reproduction

Run from the repository root:

```powershell
dotnet build Cryptography/Surl.Dtls.UnitLibrary -c Release -m:2 -v q | Out-Null; $a=[Reflection.Assembly]::LoadFrom((Resolve-Path Cryptography/Surl.Dtls.UnitLibrary/bin/Release/net10.0/Surl.Dtls.UnitLibrary.dll).Path); $now=[DateTimeOffset]::UtcNow; $ck=[Security.Cryptography.ECDsa]::Create([Security.Cryptography.ECCurve+NamedCurves]::nistP256); $cr=[Security.Cryptography.X509Certificates.CertificateRequest]::new('CN=ca',$ck,'SHA256'); $cr.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509BasicConstraintsExtension]::new($true,$false,0,$true)); $ca=$cr.CreateSelfSigned($now.AddDays(-1),$now.AddDays(1)); $lk=[Security.Cryptography.ECDsa]::Create([Security.Cryptography.ECCurve+NamedCurves]::nistP256); $lr=[Security.Cryptography.X509Certificates.CertificateRequest]::new('CN=server-only',$lk,'SHA256'); $o=[Security.Cryptography.OidCollection]::new(); [void]$o.Add([Security.Cryptography.Oid]::new('1.3.6.1.5.5.7.3.1')); $lr.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension]::new($o,$false)); $leaf=$lr.Create($ca,$now.AddHours(-1),$now.AddHours(1),[byte[]](1,2,3)); $anchors=[Security.Cryptography.X509Certificates.X509Certificate2Collection]::new(); [void]$anchors.Add($ca); $m=$a.GetType('Surl.Dtls.DtlsClientCertificate').GetMethod('Validate'); $chain=[Collections.Generic.List[byte[]]]::new(); $chain.Add($leaf.RawData); try { $r=$m.Invoke($null,[object[]]@($chain,$anchors,$now)); "ACCEPTED: $($r.Leaf.Subject)" } catch { "REFUSED: $($_.Exception.InnerException.Message)" }
```

- Expected: REFUSED: the certificate's extended key usage does not allow client authentication.
- Actual: ACCEPTED: CN=server-only

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
