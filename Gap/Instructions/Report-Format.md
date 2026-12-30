# The report block

An analyst's reply ends with one fenced block, its opening and closing fences at the start of a line.
`Gap/Tools/Write-GapFindings.ps1` (`-ReportPath`) reads the **last** `json` block of the file and nothing else.

```json
{
  "area": "behaviour",
  "causes": [
    {
      "title": "The suite composes no server half for file URLs",
      "severity": "Low",
      "platforms": ["win-x64", "linux-x64"],
      "items": ["no-server-half"],
      "evidence": "What was checked, with files, lines or case numbers.",
      "suggestion": "What to build or change, naming the projects and files."
    }
  ]
}
```

The example shows the shape only; it states nothing about Surl.

| Field | What the script does with it |
| --- | --- |
| `area` | `behaviour` or `protocols`, one per report; any other value and the whole report is ignored |
| `causes` | Array; each entry below |
| `title` | One line, needed: it names the finding and makes its key, `<area>:<slug of the title>`. Cut at 150 characters; a final full stop is dropped |
| `severity` | `Critical`, `High`, `Medium` or `Low`; anything else is read as `Medium` |
| `platforms` | Platform names, spelled as measured |
| `items` | Skip reasons or `failed` (`behaviour`), or schemes (`protocols`), spelled as measured, case included |
| `evidence` | One string, not an array. Written quoted under the measured lines, cut at 4,000 characters |
| `suggestion` | One string, not an array. Written quoted as the finding's `## Suggestion`, cut at 4,000 characters |

A cause takes every listed item on every listed platform that measures `gap` or `unmeasured` and that no finding
lists yet (a `rejected` finding's items count as listed on every platform). A cause that takes none is dropped.
Where two causes name one item and platform, the first takes it. A cause whose key is an open finding's is added to
that finding, whose title, severity, evidence and suggestion stay. What no cause takes is grouped by area and reason
with severity `Medium`.
