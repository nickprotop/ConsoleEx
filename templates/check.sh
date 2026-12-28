#!/bin/bash
# Creates every template the way a user does, builds it against the library in this repository, and starts it.
# Usage: templates/check.sh
set -u
root=$(cd "$(dirname "$0")/.." && pwd)
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
hive=(--debug:custom-hive "$work/hive")
library="$root/SharpConsoleUI/SharpConsoleUI.csproj"
failed=0

fail() { echo "FAIL $1"; failed=1; }

# Runs a program in a terminal of its own, presses Ctrl+Q, and expects it to draw and to end by itself.
starts() {
    python3 - "$@" <<'PY'
import fcntl, os, pty, select, struct, sys, termios, time
command, expected = sys.argv[1], sys.argv[2]
pid, terminal = pty.fork()
if pid == 0:
    os.environ["TERM"] = "xterm-256color"
    os.execv(command, [command])
fcntl.ioctl(terminal, termios.TIOCSWINSZ, struct.pack("HHHH", 32, 110, 0, 0))
output, started, asked = b"", time.time(), False
while time.time() - started < 30:
    if select.select([terminal], [], [], 0.2)[0]:
        try: output += os.read(terminal, 65536)
        except OSError: break
    if not asked and time.time() - started > 5:
        os.write(terminal, b"\x11")
        asked = True
    if os.waitpid(pid, os.WNOHANG)[0]: pid = 0; break
else:
    os.kill(pid, 9)
    sys.exit("did not end after Ctrl+Q")
status = os.waitpid(pid, 0)[1] if pid else 0
if status: sys.exit(f"ended with status {status}")
if expected.encode() not in output: sys.exit(f"never showed '{expected}'")
PY
}

# Runs a program with no terminal, as AGENTS.md says to, and expects its diagnostics socket.
runs_headless() {
    local socket="$work/headless.sock" up=1
    rm -f "$socket"
    SHARPCONSOLEUI_DIAGNOSTICS_SOCKET="$socket" "$1" --headless < /dev/null > /dev/null 2>&1 &
    local app=$!
    for _ in $(seq 40); do [ -S "$socket" ] && { up=0; break; }; sleep 0.25; done
    kill "$app" 2>/dev/null; wait "$app" 2>/dev/null
    return $up
}

dotnet build "$library" -f net10.0 -v q --nologo -p:GeneratePackageOnBuild=false || exit 1
for template in "$root"/templates/content/*/ "$root"/tools/schost/templates/*/; do
    dotnet new install "$template" "${hive[@]}" > /dev/null || fail "install $template"
done

# short name, and a word its first screen shows
while read -r name word; do
    project="App${name//-/}"
    dotnet new "$name" -n "$project" -o "$work/$project" "${hive[@]}" > /dev/null || { fail "$name: create"; continue; }
    file="$work/$project/$project.csproj"
    grep -q '<TargetFramework>net10.0<' "$file" || fail "$name: default framework"
    grep -rqE 'Tui(App|Dashboard|MultiWindow|Workbench)|ProjectName|PROJECT_TITLE' "$work/$project" --include=*.cs --include=*.csproj && fail "$name: template name left in the project"

    if [ "$name" != schost-app ]; then
        dotnet new "$name" -n Older -o "$work/$project-older" --Framework net8.0 "${hive[@]}" > /dev/null
        grep -q '<TargetFramework>net8.0<' "$work/$project-older/Older.csproj" || fail "$name: --Framework is ignored"
    fi

    sed -i "s|<PackageReference Include=\"SharpConsoleUI\"[^>]*/>|<ProjectReference Include=\"$library\" />|" "$file"
    if ! dotnet build "$file" -v q --nologo -warnaserror:CS -p:GeneratePackageOnBuild=false > "$work/$project.log" 2>&1; then
        grep -E 'error' "$work/$project.log" | sort -u | head -5
        fail "$name: build"
        continue
    fi
    program="$work/$project/bin/Debug/net10.0/$project"
    if [ "$name" != schost-app ]; then
        grep -q "bin/Debug/net10.0/$project --headless" "$work/$project/AGENTS.md" || fail "$name: AGENTS.md does not name the project"
        runs_headless "$program" || fail "$name: --headless does not start"
    fi
    if message=$(starts "$program" "$word" 2>&1); then echo "ok   $name"; else fail "$name: $message"; fi
done <<'LIST'
tui-app Tasks
tui-dashboard Services
tui-multiwindow Servers
tui-workbench Workbench
schost-app Welcome
LIST

[ "$(ls -d "$root"/templates/content/*/ | wc -l)" -eq 4 ] || fail "a template is missing from the list in this script"
exit $failed
