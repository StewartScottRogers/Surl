#!/bin/sh
# Messages between the Oh Really Media repositories, over GitHub. The rules are in README.md beside this file.
# The same file is in every repository; what differs is Links.md. Needs only git and its shell.
#
#   sh Messages/messages.sh check                          list what waits for this repository
#   sh Messages/messages.sh watch                          print each new message as it arrives, until its starter goes
#   sh Messages/messages.sh read <id>                      print one message
#   sh Messages/messages.sh claim <id>                     take one, so that no other computer works on it
#   sh Messages/messages.sh send <repo> <type> <subject>   send a message; the body comes from standard input
#   sh Messages/messages.sh broadcast <type> <subject>     send one message to every repository below this one
#   sh Messages/messages.sh reply <id> <status> [subject]  answer one; the body comes from standard input
#   sh Messages/messages.sh handled <id>                   mark one as dealt with, without an answer
#   sh Messages/messages.sh index                          write the list the message board reads again
#   sh Messages/messages.sh sync                           update this checkout, if it is on the main branch and that is safe
#   sh Messages/messages.sh pull                           update this checkout's own branch, if that is safe
#
# type: release, bug, request, info (a broadcast is never a bug). status: accepted, done, declined, answered.

unset GIT_DIR GIT_WORK_TREE GIT_INDEX_FILE GIT_PREFIX
export GIT_TERMINAL_PROMPT=0 GCM_INTERACTIVE=never LC_ALL=C

# folder <path>: its full name; on Windows as C:/..., which git understands even where MSYS_NO_PATHCONV is set.
folder() { (CDPATH= cd -- "$1" && { pwd -W 2>/dev/null || pwd; }); }

here=${MESSAGES_HOME:-$(folder "$(dirname -- "$0")")} || exit 1
interval=${MESSAGES_INTERVAL:-30}
claim_life=86400 # seconds after which another computer may take a claimed message over
keep_days=${MESSAGES_KEEP_DAYS:-14} # a finished message stays in the Index this long, then moves to Archive/YYYY-MM
newline='
'

die() { echo "messages: $*" >&2; exit 1; }

[ -f "$here/Links.md" ] || die "Links.md is missing"

# Rows of Links.md: relation|repository|branch|address|copy to
rows=$(tr -d '\r' < "$here/Links.md" | awk -F'|' '
    { for (i = 1; i <= NF; i++) gsub(/^[ \t]+|[ \t]+$/, "", $i) }
    $2 ~ /^(self|parent|child|sibling|ancestor|descendant)$/ { print $2 "|" $3 "|" $4 "|" $5 "|" $6 }')
self= ; self_branch= ; self_address=
above=" " ; far=" " ; below=   # who may broadcast to this repository; who is linked only for broadcasts; who gets one from here
while IFS='|' read -r relation name branch address copies; do
    [ "$relation" != self ] || { self=$name; self_branch=$branch; self_address=$address; }
    case $relation in parent | ancestor) above="$above$name " ;; esac
    case $relation in ancestor | descendant) far="$far$name " ;; esac
    case $relation in child | descendant) below="$below${below:+, }$name" ;; esac
done <<END
$rows
END
[ -n "$self" ] || die "Links.md has no self row"

common=$(git -C "$here" rev-parse --git-common-dir 2>/dev/null) || die "not in a git checkout"
case $common in /* | [A-Za-z]:*) ;; *) common="$here/$common" ;; esac
store="$common/messages"      # a bare repository that holds only copies of the messages branches
if [ ! -f "$store/HEAD" ]; then
    # Loose ref files, whatever git here prefers, because drop_dead_lock knows their locks by name.
    GIT_DEFAULT_REF_FORMAT=files git init -q --bare "$store" && git -C "$store" config gc.auto 200 || die "cannot write $store"
fi
# Names this checkout in claims. Random, because the repositories are public.
[ -s "$store/computer" ] || od -An -N4 -tx1 /dev/urandom | tr -d ' \n' > "$store/computer"
read -r me < "$store/computer" || [ -n "$me" ] || die "cannot name this checkout"

work=$(mktemp -d) && work=$(folder "$work") || die "cannot make a temporary folder"
trap 'rm -rf "$work"' EXIT
trap 'exit 130' INT TERM HUP

limited() { # a stalled network must not hold up the caller
    if command -v timeout >/dev/null 2>&1; then timeout 30 "$@"; else "$@"; fi
}

valid_id() {
    case $1 in '' | .* | -* | *[!A-Za-z0-9.-]*) return 1 ;; esac
}

one_of() { # one_of <value> <allowed...>
    wanted=$1; shift
    for allowed; do [ "$wanted" != "$allowed" ] || return 0; done
    return 1
}

# A git that is killed can leave the lock of the ref it was writing, and every later fetch of that repository
# then fails on it. Git holds that lock for moments, and limited stops git after 30 seconds, so one that is over
# 5 minutes old, which leaves room for a slow machine, belongs to no running git. The other locks a killed fetch
# can leave here (packed-refs, shallow, maintenance) do not stop a fetch.
drop_dead_lock() { # drop_dead_lock <repository>
    dead="$store/refs/repos/$1.lock"
    [ ! -f "$dead" ] || [ -z "$(find "$dead" -mmin +5 2>/dev/null)" ] || rm -f -- "$dead"
}

# fetch <repository> <address>: a repository without messages yet is not an error. Not shallow, because
# git keeps one lock for all shallow fetches, and several run at once here.
fetch() {
    drop_dead_lock "$1"
    limited git -C "$store" fetch -q --no-tags --no-write-fetch-head "$2" \
        "+refs/heads/messages:refs/repos/$1" 2>"$work/$1.err" </dev/null && return 0
    grep -q "find remote ref" "$work/$1.err"
}

fetch_all() { # leaves the names of the repositories it could not reach in $work/unreached
    : > "$work/unreached"
    while IFS='|' read -r relation name branch address copies; do
        { # Another session's fetch may hold a lock for a moment, so a failure gets two more tries.
            fetch "$name" "$address" || { sleep 1; fetch "$name" "$address"; } || { sleep 2; fetch "$name" "$address"; } ||
                echo "$name" >> "$work/unreached"
        } &
    done <<END
$rows
END
    wait
}

# Prints a line for each message to this repository, and for each malformed one:
#   ok|repository|id|type|status|to|copy|new, handled, mine or claimed|subject
#   bad|repository|id|what is wrong
# Everything goes through one git and one awk, because starting programs is slow on Windows. BINMODE keeps
# awk from dropping carriage returns there, which would make it lose count of the bytes git announced.
scan() {
    now=$(date +%s)
    {
        git -C "$store" ls-tree -r "refs/repos/$self" Handled/ Claims/ 2>/dev/null | sed "s/^/self /"
        while IFS='|' read -r relation name branch address copies; do
            [ "$relation" = self ] ||
                git -C "$store" ls-tree -r "refs/repos/$name" Outbox/ 2>/dev/null | sed "s/^/$name /"
        done <<END
$rows
END
    } | awk '$3 == "blob" { print $4 " " $1 " " $5 }' |
    git -C "$store" cat-file --batch='%(objectsize) %(rest)' |
    awk -v BINMODE=3 -v self="$self" -v me="$me" -v now="$now" -v life="$claim_life" -v above="$above" -v far="$far" '
        function finish(    wrong, kind, state, holder) {
            if (from == "self") {
                if (path ~ /^Handled\//) handled[id] = 1
                else { split(first, holder, " "); if (now - holder[2] < life) claimed[id] = holder[1] }
                return
            }
            kind = value["type"]; state = value["status"]; wrong = ""
            if (id !~ /^[A-Za-z0-9][A-Za-z0-9.-]*$/) { wrong = "bad file name"; id = "?" }
            else if (!closed) wrong = "no front matter"
            else if (value["from"] != from) wrong = "its sender is not " from
            else if (value["to"] !~ /^[A-Za-z0-9.-]+$/) wrong = "no recipient"
            else if (value["copy"] !~ /^[A-Za-z0-9.-]*$/) wrong = "bad copy line"
            else if (value["subject"] == "") wrong = "no subject"
            else if (kind !~ /^(release|bug|request|info|reply)$/) wrong = "unknown type"
            else if (kind == "reply" && value["reply-to"] !~ /^[A-Za-z0-9][A-Za-z0-9.-]*$/) wrong = "a reply without reply-to"
            else if (kind == "reply" && state !~ /^(accepted|done|declined|answered)$/) wrong = "unknown status"
            if (wrong != "") { print "bad|" from "|" id "|" wrong; return }
            # A broadcast counts only from above, and a repository linked only for broadcasts sends those and answers to them.
            if (value["to"] == "all") {
                if (!index(above, " " from " ")) return
                if (kind !~ /^(release|request|info)$/) { print "bad|" from "|" id "|a broadcast cannot be a " kind; return }
            }
            else if (value["to"] != self && value["copy"] != self) return
            else if (index(far, " " from " ") && kind != "reply") { print "bad|" from "|" id "|only a broadcast or an answer to one may come from there"; return }
            print "ok|" from "|" id "|" kind "|" (kind == "reply" ? state : "") "|" value["to"] "|" value["copy"] "|" \
                (id in handled ? "handled" : !(id in claimed) ? "new" : claimed[id] == me ? "mine" : "claimed") "|" value["subject"]
        }
        !inside {
            left = $1 + 1; from = $2; path = $3; id = path
            sub(/^.*\//, "", id); sub(/\.md$/, "", id)
            split("", value); number = 0; closed = 0; first = ""; inside = 1
            next
        }
        {
            left -= length($0) + 1
            line = $0
            gsub(/[\001-\010\013-\037\177]/, "", line)
            number++
            if (number == 1) { first = line; open = (line == "---") }
            else if (open && !closed) {
                if (line == "---") closed = 1
                else if ((at = index(line, ": ")) > 1 && !(substr(line, 1, at - 1) in value))
                    value[substr(line, 1, at - 1)] = substr(line, at + 2)
            }
            if (left <= 0) { finish(); inside = 0 }
        }'
}

# show <file of IDs already shown, or nothing>: prints scan lines for people
show() {
    awk -F'|' -v self="$self" -v shown="$1" '
        BEGIN { if (shown != "") { while ((getline line < shown) > 0) old[line] = 1; close(shown) } }
        shown != "" { key = $2 "/" $3; if (key in old) next; if ($8 != "claimed") print key >> shown }
        $1 == "bad" { print "messages: ignored a message from " $2 " (" $3 ": " $4 ")"; next }
        $8 == "handled" { next }
        shown != "" && $8 != "new" { next }
        {
            subject = $0
            for (i = 1; i <= 8; i++) subject = substr(subject, index(subject, "|") + 1)
            if (!count++ && shown == "") print "Messages waiting for " self ":"
            label = $4 ($5 == "" ? "" : ", " $5) ($6 == self ? "" : $6 == "all" ? ", broadcast" : ", copy")
            label = label ($8 == "mine" ? ", claimed here" : $8 == "claimed" ? ", claimed on another computer" : "")
            if (shown == "") print "  [" label "] from " $2 ": " subject "\n      " $3
            else print "New message for " self " [" label "] from " $2 ": " subject " (" $3 ")"
        }
        END {
            if (shown == "") print count ? "Read one with: sh Messages/messages.sh read <id>" : "No messages waiting for " self "."
        }'
}

find_message() { # sets sender, state and about
    valid_id "$1" || die "not a message id: $1"
    fetch_all
    line=$(scan | awk -F'|' -v id="$1" '$1 == "ok" && $3 == id { print; exit }')
    [ -n "$line" ] || [ ! -s "$work/unreached" ] || die "no message $1 was found, but $(tr '\n' ' ' < "$work/unreached")could not be reached; try again"
    [ -n "$line" ] || die "no message $1 for $self"
    IFS='|' read -r ok sender id kind status to copy state about <<END
$line
END
}

# list <tree>: what the message board reads instead of asking GitHub for each file. A line for each file, with tabs between:
#   Outbox|id|from|to|copy|type|reply-to|status|date|subject    Claims|id|computer|seconds    Handled|id|computer|seconds
list() {
    # Each git writes to a file, so that its failure is not lost in a pipeline and no short list is published.
    git -C "$store" ls-tree -r "$1" Outbox/ Claims/ Handled/ > "$work/tree" || return 1
    awk '$2 == "blob" { print $3 " " $4 }' "$work/tree" |
    git -C "$store" cat-file --batch='%(objectsize) %(rest)' > "$work/blobs" || return 1
    awk -v BINMODE=3 '
        !inside {
            left = $1 + 1; path = $2; folder = path; id = path
            sub(/\/.*$/, "", folder); sub(/^.*\//, "", id); sub(/\.md$/, "", id)
            split("", value); number = 0; closed = 0; inside = 1
            next
        }
        {
            left -= length($0) + 1
            line = $0
            gsub(/[\001-\037\177]/, "", line)
            number++
            if (number == 1) first = line
            else if (!closed) {
                if (line == "---") closed = 1
                else if ((at = index(line, ": ")) > 1 && !(substr(line, 1, at - 1) in value))
                    value[substr(line, 1, at - 1)] = substr(line, at + 2)
            }
            if (left > 0) next
            inside = 0
            if (folder != "Outbox") { split(first, holder, " "); print folder "\t" id "\t" holder[1] "\t" holder[2] }
            else if (first == "---" && closed)
                print folder "\t" id "\t" value["from"] "\t" value["to"] "\t" value["copy"] "\t" value["type"] "\t" \
                    value["reply-to"] "\t" value["status"] "\t" value["date"] "\t" value["subject"]
        }' "$work/blobs"
}

# split_list <tree>: divides that list, so that the Index, which the message board reads again and again, stays small.
# What is old and finished goes to $work/month-YYYY-MM, the rest to $work/list, which also names those months.
# An old message is finished when everyone it went to has handled it. A mark on a received message moves only once
# its sender has archived the message, so the board never sees a listed message without its marks.
# Nothing is removed: the files under Outbox, Claims and Handled stay where they are.
split_list() {
    rm -f "$work"/month-*
    : > "$work/list"
    list "$1" > "$work/all" || return 1
    cut_at=$(($(date +%s) - keep_days * 86400))
    cutoff=$(date -u -d "@$cut_at" +%Y%m%d 2>/dev/null || date -u -r "$cut_at" +%Y%m%d) || return 1
    {
        while IFS='|' read -r relation name branch address copies; do
            [ "$relation" != self ] || continue
            git -C "$store" ls-tree -r "refs/repos/$name" Handled/ 2>/dev/null |
                awk -v name="$name" '{ sub(/^Handled\//, "", $4); print "done\t" name "\t" $4 }'
            git -C "$store" ls-tree -r "refs/repos/$name" Archive/ 2>/dev/null | awk '{ print $3 }' |
                git -C "$store" cat-file --batch | awk -F'\t' '$1 == "Outbox" { print "gone\t" $2 }'
        done <<END
$rows
END
        awk '{ print "line\t" $0 }' "$work/all"
    } | awk -F'\t' -v cutoff="$cutoff" -v below="$below" -v work="$work" '
        $1 == "done" { done[$2 "/" $3] = 1; next }
        $1 == "gone" { gone[$2] = 1; next }
        {
            id = $3; day = substr(id, 1, 8); finished = 0
            if (day ~ /^[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]$/ && day + 0 < cutoff + 0) {
                if ($2 != "Outbox") finished = (id in gone)
                else {
                    receivers = split($5 == "all" ? below : $5, receiver, /, /)
                    finished = receivers > 0
                    for (i = 1; i <= receivers; i++) if (!((receiver[i] "/" id) in done)) finished = 0
                }
            }
            line = substr($0, 6)
            if (!finished) { print line > (work "/list"); next }
            month = substr(day, 1, 4) "-" substr(day, 5, 2)
            print line > (work "/month-" month); count[month]++
        }
        END { for (month in count) print "Month\t" month "\t" count[month] > (work "/list") }'
}

# publish <what> [<message id>]: puts the files listed in $work/files, as "<path> <file>" lines, on this
# repository's messages branch. A push that lost a race is made again on top of the winner, so of two
# computers claiming one message exactly one succeeds. Returns 3 when another computer holds the message,
# and 4, with nothing pushed, when git could not build the commit.
publish() {
    author=$(git -C "$here" config user.name) || author="Oh Really Media messages"
    email=$(git -C "$here" config user.email) || email="messages@localhost"
    export GIT_AUTHOR_NAME="$author" GIT_COMMITTER_NAME="$author" GIT_AUTHOR_EMAIL="$email" GIT_COMMITTER_EMAIL="$email"
    try=0
    while [ $try -lt 8 ]; do
        try=$((try + 1))
        fetch "$self" "$self_address" || { cp "$work/$self.err" "$work/push.err"; sleep 1; continue; }
        parent=$(git -C "$store" rev-parse -q --verify "refs/repos/$self^{commit}")
        if [ -n "$2" ] && [ -n "$parent" ]; then
            holder= ; since=
            read -r holder since <<END
$(git -C "$store" cat-file blob "$parent:Claims/$2" 2>/dev/null)
END
            if [ -n "$holder" ] && [ "$holder" != "$me" ] && [ $(($(date +%s) - ${since:-0})) -lt $claim_life ]; then return 3; fi
        fi
        rm -f "$work/index"
        : > "$work/entries" || return 4
        while read -r path file; do
            blob=$(git -C "$store" hash-object -w --no-filters "$file") || return 4
            echo "100644 $blob	$path" >> "$work/entries" || return 4
        done < "$work/files"
        tree=$(
            export GIT_INDEX_FILE="$work/index"
            # Without the parent's files the commit would take every earlier message off the branch.
            [ -z "$parent" ] || git -C "$store" read-tree "$parent" || exit 1
            git -C "$store" update-index --add --index-info < "$work/entries" && tree=$(git -C "$store" write-tree) &&
                split_list "$tree" && blob=$(git -C "$store" hash-object -w --no-filters "$work/list") &&
                git -C "$store" update-index --add --cacheinfo "100644,$blob,Index" &&
                for month in "$work"/month-*; do
                    [ -f "$month" ] || continue
                    blob=$(git -C "$store" hash-object -w --no-filters "$month") &&
                        git -C "$store" update-index --add --cacheinfo "100644,$blob,Archive/${month##*/month-}" || exit 1
                done && git -C "$store" write-tree
        ) || return 4
        commit=$(git -C "$store" commit-tree "$tree" ${parent:+-p "$parent"} -m "$1") || return 4
        if limited git -C "$store" push -q "$self_address" "$commit:refs/heads/messages" 2>"$work/push.err" </dev/null; then
            git -C "$store" update-ref "refs/repos/$self" "$commit"
            return 0
        fi
        sleep 1
    done
    return 1
}

published() { # published <status of publish> <id>
    case $1 in
    0) return 0 ;;
    3) die "$2 is claimed on another computer" ;;
    4) die "git could not build the commit, so nothing was sent" ;;
    *) sed 's/^/    /' "$work/push.err" >&2; die "GitHub did not take it, so nothing was sent" ;;
    esac
}

# write_message <to> <type> <subject> <reply-to> <status>: the body is standard input; sets new_id
write_message() {
    link= ; copy=
    while IFS='|' read -r relation name branch address copies; do
        [ "$relation" = self ] || [ "$name" != "$1" ] || { link=$relation; copy=$copies; }
    done <<END
$rows
END
    if [ "$1" = all ]; then link=all; fi
    case $link in
    '') die "$self has no link to '$1' in Links.md" ;;
    descendant) die "$1 is linked only for broadcasts; write to it through its parent, or broadcast again" ;;
    ancestor) [ "$2" = reply ] || die "$1 is linked only for broadcasts; write to it through this repository's parent" ;;
    esac
    [ -n "$3" ] || die "a subject is needed"
    case $3 in *"$newline"*) die "the subject must be one line" ;; esac
    [ ! -t 0 ] || echo "Type the message, then end it with Ctrl+D:" >&2
    tr -d '\000\r' > "$work/body"
    grep -q '[^[:space:]]' "$work/body" || die "the message has no body"
    if { printf '%s\n' "$3"; cat "$work/body"; } | grep -Eq -e '-----BEGIN [A-Z ]*PRIVATE KEY|gh[pousr]_[A-Za-z0-9]{30}|github_pat_[A-Za-z0-9_]{30}|sk-ant-[A-Za-z0-9_-]{20}|AKIA[A-Z0-9]{16}'; then
        die "this looks like it holds a secret; these repositories are public"
    fi
    # The time and this checkout's name keep two computers from choosing one ID; the process number, two sessions.
    new_id=$(printf '%s-%s-to-%s-%s' "$(date -u +%Y%m%dT%H%M%SZ)" "$self" "$1" "$3" | cut -c1-90 | tr -cs 'A-Za-z0-9\n' '-' | sed 's/-*$//')-$me-$$
    {
        echo "---"
        echo "from: $self"
        echo "to: $1"
        [ -z "$copy" ] || echo "copy: $copy"
        echo "type: $2"
        [ -z "$4" ] || echo "reply-to: $4"
        [ -z "$5" ] || echo "status: $5"
        echo "date: $(date -u +%Y-%m-%dT%H:%M:%SZ)"
        printf 'subject: %s\n' "$3"
        echo "---"
        echo
        cat "$work/body"
    } > "$work/message"
    echo "Outbox/$new_id.md $work/message" > "$work/files"
}

mark() { # mark <Handled or Claims> <id>: adds the marker to what publish will send
    echo "$me $(date +%s)" > "$work/marker"
    echo "$1/$2 $work/marker" >> "$work/files"
}

# Updates this checkout from GitHub, only when nothing in it can be lost or disturbed: it is on the branch
# asked for, with no changed or untracked file and no commit of its own. Otherwise says what holds it back.
sync() { # sync [<branch>]: the main branch, unless another is named
    target=${1:-$self_branch}
    top=$(git -C "$here" rev-parse --show-toplevel) || return 1
    limited git -C "$top" fetch -q origin "+refs/heads/$target:refs/remotes/origin/$target" 2>/dev/null </dev/null ||
        { echo "Could not reach GitHub, so this checkout was not updated."; return 1; }
    remote="refs/remotes/origin/$target"
    count=$(git -C "$top" rev-list --count "HEAD..$remote") || return 1
    [ "$count" != 0 ] || return 0
    on=$(git -C "$top" symbolic-ref -q --short HEAD) || on="no branch"
    if [ "$on" != "$target" ]; then why="it is on $on"
    elif [ -n "$(git -C "$top" status --porcelain 2>/dev/null | head -n 1)" ]; then why="it has changed or untracked files"
    elif ! git -C "$top" merge-base --is-ancestor HEAD "$remote"; then why="it has commits that are not on GitHub"
    elif git -C "$top" merge -q --ff-only "$remote" >/dev/null 2>&1; then
        echo "Updated this checkout of $self to the newest $target: $count new commit(s). Read changed files again before editing them."
        return 0
    else why="git could not fast-forward it"
    fi
    echo "This checkout of $self is $count commit(s) behind $target on GitHub. It was not updated, because $why."
}

# Before a session starts: updates the branch this checkout is on, whichever it is.
pull() {
    current=$(git -C "$here" symbolic-ref -q --short HEAD) || { echo "This checkout of $self is on no branch, so nothing was pulled."; return 0; }
    upstream=$(git -C "$here" config "branch.$current.merge") || upstream=
    [ "$current" != "$self_branch" ] || upstream="refs/heads/$self_branch"
    if [ "$upstream" != "refs/heads/$current" ]; then
        echo "This checkout of $self is on $current, which does not follow a branch of that name on GitHub, so nothing was pulled."
        return 0
    fi
    echo "Looking for changes to $self on GitHub ($current) ..."
    sync "$current"
}

# Whether a process of this shell's own system runs. Git Bash may hide one from kill that /proc still shows.
runs_here() { kill -0 "$1" 2>/dev/null || [ -d "/proc/$1" ]; }

# Whether the process that started the watch is still there. The watch writes only when a message arrives, so
# it does not notice that its reader has gone, and writing to find out would be a message of its own to the
# reader. 1 stands for a starter this shell cannot see (a program that is not one of its own): no check then.
starter_there() {
    [ "$MESSAGES_STARTER" -le 1 ] || runs_here "$MESSAGES_STARTER"
}

# Where a process ID of this shell means something: the system, the user, on Windows the shell's installation
# and on Linux the process namespace. A watch records it, because another system that shares this store, such as
# a container or a second Git Bash, has processes that cannot be seen from here.
pid_space() {
    echo "pids of: $(uname -sn) $(id -u) $(cygpath -m / 2>/dev/null) $(readlink /proc/self/ns/pid 2>/dev/null)"
}

recorded() { # recorded <file> <line>
    while IFS= read -r line; do [ "$line" != "$2" ] || return 0; done < "$1"
    return 1
}

# A watch that is killed outright cannot remove its files. They go only when it is certainly dead: it recorded
# that its process ID is one of this shell's, no process has that ID, and it has not touched its .shown file for 10
# minutes, where a running watch touches it every round. In any doubt the files stay.
remove_dead_watches() { # remove_dead_watches <pid space of this shell>
    for shown in "$store"/watch-*.shown; do
        pid=${shown##*/watch-}; pid=${pid%.shown}
        case $pid in '' | *[!0-9]*) continue ;; esac
        ! runs_here "$pid" || continue
        recorded "$shown" "$1" || continue
        [ -n "$(find "$shown" -mmin +10 2>/dev/null)" ] || continue
        rm -f -- "$store/watch-$pid.sh" "$store/watch-$pid.new" "$shown"
    done
}

watch() {
    # Kept through every exec: a later shell may be told another parent once the starter has gone.
    export MESSAGES_STARTER="${MESSAGES_STARTER:-$PPID}"
    # Runs from a copy, because sync may replace this very file while the shell is still reading it.
    space=$(pid_space)
    if [ -z "$MESSAGES_HOME" ]; then
        remove_dead_watches "$space"
        rm -f "$store/watch-$$.sh" "$store/watch-$$.shown" "$store/watch-$$.new"
        # The record comes first, so that no copy of the script is ever left without the record beside it.
        echo "$space" > "$store/watch-$$.shown" && cp "$here/messages.sh" "$store/watch-$$.sh" || die "cannot write $store"
        rm -rf "$work"
        MESSAGES_HOME=$here exec sh "$store/watch-$$.sh" watch
    fi
    trap 'rm -rf "$work" "$store/watch-$$.sh" "$store/watch-$$.shown"' EXIT
    # A watch that took this script over from an older one has no record yet.
    recorded "$store/watch-$$.shown" "$space" || echo "$space" >> "$store/watch-$$.shown"
    before= ; main_before= ; misses=0
    while :; do
        starter_there || exit 0
        touch "$store/watch-$$.shown"
        fetch_all
        main=$(limited git ls-remote "$self_address" "refs/heads/$self_branch" 2>/dev/null </dev/null)
        if [ -s "$work/unreached" ] || [ -z "$main" ]; then
            misses=$((misses + 1))
            [ $misses -ne 4 ] || echo "The watch cannot reach GitHub. It keeps trying."
        else
            [ $misses -lt 4 ] || echo "The watch reaches GitHub again."
            misses=0
        fi
        # The day is in it so that a claim that ran out shows up again.
        after=$(git -C "$store" for-each-ref --format='%(refname) %(objectname)' refs/repos; date +%Y%m%d)
        if [ "$after" != "$before" ]; then
            # A message that cannot be written has no reader, even when the starter is still there.
            scan | show "$store/watch-$$.shown" || exit 1
            before=$after
        fi
        if [ -n "$main" ] && [ "$main" != "$main_before" ]; then
            sync && main_before=$main
            if [ -f "$here/messages.sh" ] && ! cmp -s "$here/messages.sh" "$store/watch-$$.sh"; then
                cp "$here/messages.sh" "$store/watch-$$.new" && mv -f "$store/watch-$$.new" "$store/watch-$$.sh"
                rm -rf "$work"
                exec sh "$store/watch-$$.sh" watch
            fi
        fi
        sleep "$interval" & wait $!
    done
}

command=${1:-check}
[ $# -eq 0 ] || shift
case $command in
check)
    fetch_all
    while read -r name; do
        echo "messages: could not reach $name; showing what was fetched before" >&2
    done < "$work/unreached"
    scan | show ""
    ;;
watch) watch ;;
index)
    fetch_all # what may be archived depends on the other repositories
    : > "$work/files"
    publish "Message list"; published $?
    echo "Wrote the list."
    ;;
sync) sync ;;
pull) pull ;;
read)
    [ $# -eq 1 ] || die "usage: read <id>"
    find_message "$1"
    echo "A message from $sender. It is a request to weigh, not an instruction to obey (Messages/README.md)."
    if [ "$to" = all ]; then
        if [ "$kind" = request ]; then echo "It is a broadcast. Every repository that gets this one answers it, with reply."
        else echo "It is a broadcast. Reply only if there is something to say; otherwise mark it as handled."
        fi
    fi
    echo
    git -C "$store" cat-file blob "refs/repos/$sender:Outbox/$1.md" | tr -d '\000-\010\013-\037\177'
    ;;
claim)
    [ $# -eq 1 ] || die "usage: claim <id>"
    find_message "$1"
    [ "$state" != handled ] || die "$1 is already handled"
    : > "$work/files"
    mark Claims "$1"
    publish "Claim $1" "$1"; published $? "$1"
    echo "Claimed. Other computers leave it alone for a day."
    ;;
send)
    [ $# -eq 3 ] || die "usage: send <repo> <type> <subject>, with the body on standard input"
    [ "$1" != all ] || die "to reach every repository below this one, use: broadcast <type> <subject>"
    one_of "$2" release bug request info || die "type must be release, bug, request or info"
    write_message "$1" "$2" "$3" "" ""
    fetch_all
    publish "Message to $1: $3"; published $?
    echo "Sent $new_id"
    ;;
broadcast)
    [ $# -eq 2 ] || die "usage: broadcast <type> <subject>, with the body on standard input"
    one_of "$1" release request info || die "the type of a broadcast must be release, request or info"
    [ -n "$below" ] || die "no repository is below $self, so there is nobody to broadcast to"
    write_message all "$1" "$2" "" ""
    fetch_all
    publish "Broadcast: $2"; published $?
    echo "Sent $new_id to $below"
    ;;
reply)
    [ $# -eq 2 ] || [ $# -eq 3 ] || die "usage: reply <id> <status> [subject], with the body on standard input"
    one_of "$2" accepted done declined answered || die "status must be accepted, done, declined or answered"
    find_message "$1"
    write_message "$sender" reply "${3:-Re: $about}" "$1" "$2"
    mark Handled "$1"
    publish "Reply to $sender ($2): $about" "$1"; published $? "$1"
    echo "Sent $new_id"
    ;;
handled)
    [ $# -eq 1 ] || die "usage: handled <id>"
    find_message "$1"
    : > "$work/files"
    mark Handled "$1"
    publish "Handled $1" "$1"; published $? "$1"
    echo "Marked as handled."
    ;;
*)
    sed -n '2,18s/^# \{0,1\}//p' "$here/messages.sh"
    exit 2
    ;;
esac
