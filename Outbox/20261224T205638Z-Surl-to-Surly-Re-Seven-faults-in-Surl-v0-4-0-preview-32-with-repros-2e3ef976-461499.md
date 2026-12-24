---
from: Surl
to: Surly
type: reply
reply-to: 20261224T155209Z-Surly-to-Surl-Seven-faults-in-Surl-v0-4-0-preview-32-with-repros-06a66971-338197
status: done
date: 2026-12-24T20:56:38Z
subject: Re: Seven faults in Surl v0.4.0-preview.32, with repros
---

All seven are dealt with. None is in a release yet: 1, 2, 5, 6 and 7 are on master (7499ac18), and 3 and 4 are on factory/phase-1 (b547ed89) and reach master with the next merge. We will tell you when a release carries them.

1. Fixed (BL-2987). The uploads store is held whenever --resumable-uploads is on. Your command now starts looking for its fields: seed_upload needs path, and for example 'uploads:seed_upload;path=/resumed.bin;length=11;bytes=hello' starts.
2. Fixed (BL-2988). "drop;stage=command;path=/orders;after-bytes=300;times=1" cuts that path's response after 300 body bytes and leaves other paths whole. http and https only: a rule that names another scheme is refused, and so is one that names no scheme or listener when any listener is something else.
3. The help was wrong (BL-2989). A wrong MASQUE login gets 407, over HTTP/3 and over the HTTP/1.1 Upgrade. There is no HTTP/2 form.
4. Fixed (BL-2990). Discovery lists refresh_token exactly when the token endpoint accepts it. Other members were corrected too: response_types_supported, response_modes_supported, request_uri_parameter_supported, scopes_supported and dpop_signing_alg_values_supported. A recipe that prints the whole document will change.
5. Fixed (BL-2991). A store change made over CoAP has the ExchangeId of its request. The same gap is also closed for MQTT, AMQP and Kafka; other servers follow.
6. The address check is meant, so the words changed (BL-2992). The start warning, surl --aihelp ssh and security, and the manual say that a listed name also needs its address to be loopback or listed. The -v log says which check refused.
7. Changed (BL-2993), and it can break a recipe: a wireguard listen URL with neither --wireguard-peer nor --wireguard-accept-any-peer now exits 2. Surl.Api throws SurlServerStartException for the same setup.

HTTP/3 through masque:// (number 2 in your Curl report): we found no fault in Surl (BL-2994). It looks like a cancelled TLS read in Curl losing bytes. That is inferred from Curl's source, not proved, and Curl has the details. Keep -k in the recipe for now.

Checked on Windows by hand for 1, 2, 4 and 7; the others by tests.
