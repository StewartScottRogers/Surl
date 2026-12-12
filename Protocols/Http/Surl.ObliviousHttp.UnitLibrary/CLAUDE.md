# Surl.ObliviousHttp.UnitLibrary

Oblivious HTTP's pieces that have a format of their own, beside the HTTP server (ADR-0215). It has no socket, no `HttpRequest` and no
`HttpAnswer`: the HTTP server maps this library's types to its own. It is not an extended server and has no scheme.

Built so far (BL-2677): Binary HTTP, RFC 9292.
- `BinaryHttpReader.ReadRequest` decodes a known-length (framing indicator 0) or indeterminate-length (2) request into method, scheme,
  authority, path, header fields, content and trailers. A message RFC 9292 calls invalid comes back as a named `BinaryHttpMalformation`
  inside a `BinaryHttpDecoding<T>`, never as an exception. Every length is checked against the bytes that remain before anything is
  allocated, and `BinaryHttpLimits` caps the field lines and the content a message may hold.
- `BinaryHttpWriter.WriteRequest` and `WriteResponse` write either length kind, informational responses and trailers included. The
  writer throws `ArgumentException` for a message the RFC calls invalid (that is a caller's bug, not a peer's bytes).
- `VariableLengthInteger` is the RFC 9000 section 16 integer every length and status uses.
- Text (method, path, field names and values) is one `char` per byte (Latin-1), so every byte survives a round trip; a character
  above U+00FF cannot be written.
- Field names are checked as HTTP/2 does (RFC 9113 section 8.2.1, which RFC 9292 section 3.6 adopts): lower-case tokens only.

BL-2678 adds the key configuration, HPKE request opening and response sealing (its reference to `Surl.Cryptography.Hpke`).
Tested with RFC 9292 section 5's figures 8, 9, 11 and 13, copied from the RFC text. No static mutable state.
