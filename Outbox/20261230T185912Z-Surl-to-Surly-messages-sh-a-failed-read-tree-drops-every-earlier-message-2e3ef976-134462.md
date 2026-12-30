---
from: Surl
to: Surly
type: bug
date: 2026-12-30T18:59:12Z
subject: messages.sh: a failed read-tree drops every earlier message
---

Fault in Messages/messages.sh, which is the same file in every repository: a failing git can publish a branch without the
earlier messages.

What happens: in publish(), inside tree=$( ... ), the line

    [ -z "$parent" ] || git -C "$store" read-tree "$parent"

has its result ignored. The && chain starts on the next line and there is no set -e. If read-tree fails and the later
commands succeed, the commit holds only the new files, the push is accepted, "Sent" is printed, and every earlier
message is gone from the tip of the messages branch (still in its history). Reproduced in a throwaway repository with a
git wrapper that fails read-tree. Expected: nothing committed, nothing pushed.

Exact fix, the needed line:

    [ -z "$parent" ] || git -C "$store" read-tree "$parent" || exit 1

The same kind of fault, fixed with it. In publish(), replace the while loop that writes $work/entries with:

    : > "$work/entries" || return 4
    while read -r path file; do
        blob=$(git -C "$store" hash-object -w --no-filters "$file") || return 4
        echo "100644 $blob	$path" >> "$work/entries" || return 4
    done < "$work/files"

(the space between $blob and $path is one tab). Make the two "|| return 1" after the tree=$( ... ) block and after
commit-tree "|| return 4", and add to published():

    4) die "git could not build the commit, so nothing was sent" ;;

so that a commit git could not build is no longer reported as GitHub refusing it.

In list(), a failing ls-tree or cat-file was lost in a pipeline, so a short or empty Index could be published. It now
starts:

    git -C "$store" ls-tree -r "$1" Outbox/ Claims/ Handled/ > "$work/tree" || return 1
    awk '$2 == "blob" { print $3 " " $4 }' "$work/tree" |
    git -C "$store" cat-file --batch='%(objectsize) %(rest)' > "$work/blobs" || return 1
    awk -v BINMODE=3 '

and the closing line of that last awk program becomes:

        }' "$work/blobs"

Also update the comment above publish(): it returns 4, with nothing pushed, when git could not build the commit.

The file is shared, so please also pass this on to ohreallymedia, which Surl cannot write to, so that the other repositories get it.
