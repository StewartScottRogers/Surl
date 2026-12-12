# Surl.Compression.UnitLibrary

The hand-built codecs and checksums any server may use (ADR-0105, decision 4, which adds this
library to ADR-0002 decision 3's table). It references nothing.

- `SnappyDecoder` and `SnappyEncoder`: raw Snappy (google/snappy `format_description.txt`).
- `XerialSnappyFraming`: snappy-java's xerial stream framing, which Kafka's Java producer
  writes; `DecodeFramedOrRaw` lets the magic choose between it and raw Snappy.
- `Lz4FrameDecoder` and `Lz4FrameEncoder`: one LZ4 frame (lz4 `doc/lz4_Frame_format.md`,
  `doc/lz4_Block_format.md`), every checksum present checked on decode.
- `XxHash32`: XXH32 with seed 0, for the LZ4 checksums.
- `ZstdFrameDecoder`: zstd (RFC 8878) - every frame in the input, contents joined, skippable
  frames skipped, a non-zero dictionary id refused, the content checksum checked when present, and an
  optional raw prefix dictionary (RFC 8878, section 5) that each frame's matches may reach into.
  Its parts are internal: `ZstdLiteralsSection` (Raw, RLE, Huffman in one or four streams,
  Treeless), `ZstdSequencesSection` (Predefined, RLE, FSE_Compressed and Repeat tables, the repeat
  offsets), `ZstdHuffmanTable`, `ZstdFiniteStateEntropyTable` and `ZstdBackwardBitReader`. A match
  never reaches into an earlier frame, only the prefix; the window size is not enforced, the output bound is.
- `XxHash64`: XXH64 with seed 0; a zstd content checksum is its lowest 32 bits.
- `BrotliCompoundDictionaryDecoder` (BL-2832): Brotli (RFC 7932) with an optional raw LZ77 dictionary
  (RFC 9841, section 3.2), to check `dcb` bodies (ADR-0214). It reads every meta-block kind, prefix codes,
  context maps, block types, the built-in static dictionary with its 121 transforms, and windows of 10 to
  24 bits. With a dictionary, a distance past the window and no further than window plus dictionary length
  copies from it (and on from the output's first byte if it runs off the dictionary's end); beyond that it is a
  static word, whose word ID is counted from after the dictionary. Not read: the large-window header,
  custom static dictionaries and the framing format (all RFC 9841); bytes after the stream are refused. Its
  parts are internal: `BrotliBitReader`, `BrotliPrefixCode` and `BrotliPrefixCodeReader` (with
  `BrotliCodeLengthAccumulator`), `BrotliBlockCategory`, `BrotliContextMap`, `BrotliContextLookup` (the RFC's
  Lut0 to Lut2), `BrotliLengthCodes`, `BrotliDistanceRing`, `BrotliCompressedMetaBlock` (the header),
  `BrotliCommandDecoder`, `BrotliStaticDictionary` (the 122,784 bytes of RFC 7932 appendix A, parsed from
  the RFC's hexadecimal text into the embedded `BrotliStaticDictionary.bin`; `.gitattributes` marks it
  `-text` because it holds CR and LF bytes) and `BrotliWordTransforms` (appendix B). The tests pin the
  dictionary and each table to the length and CRC-32 the RFC prints. Unverified: whether a distance that
  reaches into the dictionary is pushed onto the last-distance ring (decided yes, as RFC 9841 calls it a
  regular LZ77 copy), and where "the beginning" is once the output has passed the window; no
  compound-dictionary-capable decoder was available to cross-check either.
- `BrotliCompoundDictionaryEncoder` (BL-2833): `Encode(input, dictionary)` writes one compressed meta-block (one block
  type per category, NPOSTFIX 0, NDIRECT 0, context mode 0, Huffman-coded literals, commands and distances) whose
  copies may reach into a raw dictionary (RFC 9841, section 3.2). It never refers to the static dictionary, because
  every distance is at most the output so far plus the dictionary's length and the window holds the whole input
  (the smallest of 10 to 24 bits for dictionary plus input, at most 2^24 - 16 bytes, else `ArgumentException`).
  A copy from the dictionary stops at its end. Same bytes on every run; without a dictionary it is plain Brotli.
  Its parts are internal: `BrotliMatchPlanner` (greedy hash matcher over dictionary plus input), `BrotliBitWriter`,
  `BrotliHuffmanLengths`, `BrotliPrefixCodeWriter` (simple code for one symbol, else the complex form with zero
  runs as symbol 17), and `EncodeInsertAndCopy` / `EncodeExplicit` beside the decoder's tables in `BrotliLengthCodes`
  and `BrotliDistanceRing`. The tests decode every stream with `BrotliCompoundDictionaryDecoder` given the
  dictionary, and with the BCL `BrotliDecoder` when there is none. Memory: the sum plus 12 bytes per command.

Rules:

- Every decoder takes the most bytes it may write and returns a `DecompressionResult`; past
  the bound it is `OutputBoundPassed`, and malformed input is `Malformed` or
  `ChecksumMismatch`, never an exception out of the library. `DecompressionRefusedException`
  is internal and is caught by each decoder's public method.
- Expected bytes in the tests come from the format documents and their published vectors,
  never from the Curl port (ADR-0003, ADR-0083).
- zstd test frames are written by the test project's `ZstdTestFrames`, `ZstdHuffmanLiteralsWriter`,
  `ZstdFseDescriptionWriter` and `ZstdSequencesWriter`, each following the RFC section it names;
  the predefined FSE tables are pinned to the RFC's Appendix A.
- `ZstdFrameEncoder` writes one single-segment frame with `Frame_Content_Size`, no checksum and no
  dictionary, in blocks of 128 KiB: RLE for one byte repeated, Compressed (Raw literals and
  Predefined_Mode sequences) when smaller, Raw otherwise. Its parts are internal:
  `ZstdSequenceFinder` (`GreedyMatchFinder` plus the repeat offsets), `ZstdSequencesEncoder`,
  `ZstdFiniteStateEntropyEncodingTable` and `ZstdBackwardBitWriter`. `ZstdRepeatOffsets` is shared
  with the decoder, so both update the repeat offsets the same way; a block kept Raw or RLE
  leaves them as they were. `Encode(input, prefix)` (BL-2835) writes a non-single-segment frame
  (Window_Descriptor for the smallest window holding prefix plus input, 4-byte `Frame_Content_Size`)
  whose matches may reach into the prefix; prefix plus input is at most 8 MiB, else `ArgumentException`;
  an empty prefix gives the same bytes as `Encode(input)`.
