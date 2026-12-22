---
id: BL-2830
title: Compose the device authorization endpoint into the instance's OpenID provider
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2637]
touches: [Application/Surl.Composition.UnitLibrary/OAuth2Composition.cs, Application/Surl.Composition.UnitTests/OAuth2CompositionTests.cs, Application/Surl.Composition.UnitTests/OAuth2StoreCompositionTests.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2830 — Compose the device authorization endpoint into the instance's OpenID provider

## Goal

When an instance runs the OpenID Connect level of the provider, its HTTP/1.x, HTTP/2 and HTTP/3 servers answer `POST /oauth2/device`. The level is turned on by any ADR-0211 decision 4 option, for example `--oauth2-public-client`. Its token endpoint then answers the device code grant, and its `oauth2` store offers `list_device_codes`, `approve_device` and `deny_device`. A test can run the RFC 8628 device flow against `surl`, `Surl.Api` or `surl-mcp`.

## Context

BL-2635 (Done) built the device grant in `Protocols/Http/Surl.OpenIdProvider.UnitLibrary`:
- `OAuth2DeviceCodeBook(TimeProvider, IProviderRandom)`;
- `OAuth2DeviceAuthorizationEndpoint(OAuth2ClientBook, OAuth2DeviceCodeBook)`, at the fixed `DevicePath` `/oauth2/device`;
- the `devices:` parameter of `ClientCredentialsTokenEndpoint` (the device code grant);
- the `device:` parameter of `OpenIdProvider`, which claims the path, names `device_authorization_endpoint` in discovery and exposes `Devices`.

BL-2635 also found that nothing outside tests passes `device:` or `devices:`. The provider itself is already composed. `Application/Surl.Composition.UnitLibrary/OAuth2Composition.cs` (`Compose`, BL-2627) makes one `OpenIdProvider` per instance when `--oauth2-client` is given. The HTTP and HTTP/3 registrations share it through `ComposedProtocolServices.OpenIdProvider`. `SurlServerComposition.Stores.cs` registers the `oauth2` store, whose `OAuth2StoreRegistration.Operations` already adds the device operations when `provider.Devices` is not null. `Surl.Api` (`SurlServerOptions.OAuth2Clients`, BL-2629) and `surl-mcp` (`start_server` `arguments`) already reach that composition. So the gap is the `Compose` call alone, not a new host path or a new option.

What `Compose` must do (ADR-0211 decisions 2, 4, 5 and 8):
- When any decision 4 option is present, make one `OAuth2DeviceCodeBook` on the injected `TimeProvider`. A decision 4 option is one of the options BL-2637 adds, among them `--oauth2-public-client`, `--oauth2-redirect-uri`, `--oauth2-user` and `--oauth2-signing-key`; ADR-0211 decision 2 says those options claim `/oauth2/device`. The book takes the same `IProviderRandom` the token book gets, so `--oauth2-seed` makes user codes repeatable.
- Pass that one book to both the token endpoint (`devices:`) and a new `OAuth2DeviceAuthorizationEndpoint` over the same client book, and pass the endpoint to `OpenIdProvider` (`device:`).
- Pass the ID token signer BL-2637 composes, so a device grant with scope `openid` gets an ID token.
- With `--oauth2-client` alone, keep the client credentials level exactly as BL-2627 made it. `/oauth2/device` is not claimed, and the store has no device operation.

BL-2637 adds the decision 4 options and composes the authorization endpoint in the same method. Read what it left in `Compose` first and extend it; do not undo it.

Stand-in:
- Store: the existing `oauth2` store. The device operations come from `OAuth2StoreRegistration` with no change.
- Events: an approval or denial is published as a `StoreChangedEvent` for `oauth2` named `device/<user code>`, from the book's `Changed` event. `OAuth2StoreRegistration.For` already subscribes to it.
- Seed and reset: a reset drops every device code (`provider.Devices?.Reset()`, already in the registration).
- Faults: `refuse-login` at the token endpoint's client authentication applies to the device poll as to any grant (ADR-0211 decision 6.4). No new fault.
- Time comes from `TimeProvider`, and the interval and expiry are fixed constants (600 s, interval 5).

## Acceptance criteria

- [x] `OAuth2CompositionTests`: with `--oauth2-client` and a decision 4 option, the composed provider claims `/oauth2/device` and `Devices` is not null. With `--oauth2-client` alone, it does not claim `/oauth2/device` and `Devices` is null.
- [x] `OAuth2CompositionTests`: a device flow through the composed provider, with no network: device authorization, then a poll answered `authorization_pending`, then `approve_device`, then a poll that gets an access token. The clock is a manual `TimeProvider`.
- [x] `OAuth2StoreCompositionTests`: `DescribeStores` lists `approve_device`, `deny_device` and `list_device_codes` for the `oauth2` store only at the OpenID Connect level, and an approval publishes one `StoreChangedEvent` named `device/<user code>`.
- [x] The same `--oauth2-seed` gives the same user code across two composed instances (test).
- [x] `Application/Surl.Composition.UnitLibrary/CLAUDE.md`'s OpenID provider paragraph says when the device endpoint is composed.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Composition.UnitLibrary` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. The OpenID level composes the device authorization endpoint: /oauth2/device, the device code grant and the oauth2 store's device operations.
