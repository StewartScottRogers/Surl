# ADR-0231 - The repository holds everything needed to work on Surl

- **Status:** Accepted
- **Date:** 2026-12-23
- **Decided by:** Stewart (the rule); how it is kept decided by Claude under Stewart's delegation (root `CLAUDE.md`,
  "Decisions")
- **Oracle:** none. This is about how the repository is worked on and adds no protocol behaviour, so no upstream curl run
  is involved.

## Context

Stewart, 2026-12-23: the repository can be pulled down and run on any computer, everything used to manage it must be
portable to another computer, and an old computer can be retired and never worked on again.

On that day this was not so. Standing decisions, the release steps and the handoff between sessions were in Claude's own
memory folder in one Windows profile. The integration lock and queue were written as `Z:\repos\Surl.lanes`. Unfinished
branches and stashes were on one disk, and nothing checked whether a computer could be given up.

## Decision

1. **A clone of the public GitHub repository and the documented setup are enough** to build, test, work the board, merge
   and release, given the person's own sign-ins.
2. **Lasting knowledge is committed.** A rule goes in `CLAUDE.md`, a decision in an ADR, open work on the task board, and
   what a session needs to know to run the repository in
   [Running the Surl repository](../../Wiki/Running-The-Repository.md). Claude's memory folder is a convenience for one
   computer: nothing is kept only there.
3. **No fixed machine path.** A script finds folders from the repository it is in, an environment variable or a parameter
   with such a default. The pinned upstream curl builds keep the install paths in `UpstreamCurlBuilds.json`, because a pin
   names one file by path and SHA-256 (ADR-0003); the setup says how to put them there.
4. **Work is pushed.** A commit, stash or uncommitted change that is only on one computer is temporary, and is pushed or
   given up on purpose before the computer is retired.
5. **Secrets are never committed.** The setup names each sign-in that is needed and never holds one. The repository is
   public, so neither does it hold personal details that are not already published on purpose.
6. **It is checked, not assumed.** One script reports what a computer lacks, one reports what would be lost by retiring it,
   and both only read.

## Consequences

- BL-2974 to BL-2978 brought the repository to this state. For building, testing and the board scripts, decision 1 was
  shown on 2026-12-23 (BL-2978): a new clone from GitHub, in a folder with another name and spaces in its path and with an
  empty NuGet package folder, built without a warning, passed every fast test, and its scripts found the clone's own
  folders. Not shown: installing the tools on a bare computer, the sign-ins, and merging or releasing from another
  computer. The clone was on a computer that already had git, the SDK and the rest.
- The integrate lock and queue sit beside one main checkout, so two clones, or two computers, do not see each other's.
  Work the board from one at a time. When two do push, git refuses the second push until it has the first one's commits,
  so nothing is overwritten, but the check inside the lock (ADR-0202) is not shared.
- The setup is described for Windows, the shell the tooling is written for. The code itself is tested on Windows, Linux and
  macOS by CI.

## Alternatives considered

- **Copy Claude's memory folder between computers.** Rejected: it depends on the old computer still being there, and nobody
  reviews or sees what it says.
- **Commit the memory folder as it is.** Rejected: the notes hold machine details and finished handoffs, and the repository
  is public.
