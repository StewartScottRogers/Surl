# Method: the `protocols` area

Items are URL schemes. A `gap` is one `surl` did not report listening for; `unmeasured` is one `surl` could not be
started for. A `match` says only that `surl` listens, not that it behaves.

1. Read the measured entries in `Gap/Measurements/protocols.json` (`reason`, `exitCode`, `message`), how they are
   measured in `Gap/Tools/Measure-SchemeGap.ps1`, and `Gap/Baselines/scheme-exclusions.json`.
2. For each scheme in the prompt, find how `surl` picks a server for it (`ComposeProtocolServers` in
   `Application/Surl.Composition*`) and whether a server library exists under `Protocols/`.
3. Group by what would have to be built or changed, and name the projects and files in the suggestion, so that the
   task filed for the cause can be given its `touches`.
4. A scheme no server can answer is still a cause: say so. Excluding it is a change to the baseline with a reason,
   never yours.
