# Freeze

Paths no new task may touch while an area is being refactored, and the task IDs allowed through
(Documentation/Planning/Project-Split-Plan.md, section 5; rules in .claude/skills/task-board/SKILL.md).
`next` and `capacity` skip every ready task whose touches overlap a frozen path unless its ID is
listed under Allowed tasks. Nothing is frozen while Frozen paths has no items.

## Frozen paths

- Application/Surl.Cli.UnitLibrary
- Application/Surl.Cli.UnitTests
- Application/Surl.Console
- Application/Surl.Console.UnitTests
- Application/Surl.Mcp.UnitLibrary

## Allowed tasks

- BL-2552
- BL-2555
- BL-2558
- BL-2559
- BL-2560
- BL-2561