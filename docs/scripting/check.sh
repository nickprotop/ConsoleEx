#!/bin/bash
# Builds every script template against the library in this repository, and uses it as a script would: with
# pipes for its input and output, and a terminal of its own to draw on.
# Usage: docs/scripting/check.sh
set -u
root=$(cd "$(dirname "$0")/../.." && pwd)
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# One project for all of them builds the library once.
for script in "$root"/docs/scripting/templates/*.cs; do
    name=$(basename "$script" .cs)
    mkdir -p "$work/$name"
    grep -v '^#' "$script" > "$work/$name/Program.cs"
    cat > "$work/$name/$name.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <OutputPath>$work/bin/</OutputPath>
    <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>
  </PropertyGroup>
  <ItemGroup><ProjectReference Include="$root/SharpConsoleUI/SharpConsoleUI.csproj" /></ItemGroup>
</Project>
XML
    dotnet build "$work/$name" -v q --nologo -warnaserror:CS -p:GeneratePackageOnBuild=false > "$work/log" 2>&1 ||
        { grep error "$work/log" | sort -u | head -5; echo "FAIL $name does not build"; exit 1; }
done

python3 - "$work/bin" <<'PY'
import concurrent.futures, fcntl, os, pty, select, struct, subprocess, sys, termios, time
bin, DOWN, ENTER, QUIT = sys.argv[1], "\x1b[B", "\r", "\x11"

def run(name, args, stdin, keys):
    """Runs a script with a terminal to draw on. Returns its exit code, stdout, and what it drew."""
    terminal, side = pty.openpty()
    fcntl.ioctl(terminal, termios.TIOCSWINSZ, struct.pack("HHHH", 30, 100, 0, 0))
    def own_terminal():
        os.setsid()
        fcntl.ioctl(side, termios.TIOCSCTTY, 0)
    process = subprocess.Popen([f"{bin}/{name}", *args], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
        stderr=subprocess.DEVNULL, pass_fds=[side], preexec_fn=own_terminal, env={**os.environ, "TERM": "xterm-256color"})
    os.close(side)
    process.stdin.write(stdin.encode()); process.stdin.close()
    screen, started, keys = b"", time.time(), list(keys)
    next_key = started + 3
    while process.poll() is None and time.time() - started < 25:
        if select.select([terminal], [], [], 0.05)[0]:
            try: screen += os.read(terminal, 65536)
            except OSError: break
        if keys and time.time() > next_key:
            os.write(terminal, keys.pop(0).encode()); next_key += 0.6
    try: process.wait(3)
    except subprocess.TimeoutExpired: process.kill(); return "never ended", "", screen
    return process.returncode, process.stdout.read().decode(), screen

def without_terminal(name, args, stdin):
    done = subprocess.run([f"{bin}/{name}", *args], input=stdin.encode(), capture_output=True, start_new_session=True, timeout=20)
    return done.returncode, done.stdout.decode(), done.stderr

rows = '[{"id":1,"name":"a"},{"id":2,"name":"[b]"}]'
cases = [  # what, script, arguments, input, keys, exit code, output
    ("first line with Enter",      "picker", [], "one\ntwo\n", [ENTER], 0, "one\n"),
    ("second line",                "picker", [], "one\ntwo\n", [DOWN, ENTER], 0, "two\n"),
    ("a line with brackets",       "picker", [], "[red]x[/] [0]\n", [ENTER], 0, "[red]x[/] [0]\n"),
    ("cancelled",                  "picker", [], "one\n", [QUIT], 1, ""),
    ("empty input",                "picker", [], "\n", [], 1, ""),
    ("two of three",               "multi-picker", [], "one\n[two]\nthree\n", [" ", DOWN, " ", "\t", ENTER], 0, "one\n[two]\n"),
    ("nothing selected",           "multi-picker", [], "one\n", ["\t", ENTER], 1, ""),
    ("yes",                        "confirm", ["--message", "Sure [y]?"], "", [ENTER], 0, ""),
    ("no",                         "confirm", [], "", ["\t", ENTER], 1, ""),
    ("typed text",                 "prompt", ["--prompt", "Name: "], "", ["Nick", ENTER], 0, "Nick\n"),
    ("default text",               "prompt", ["--default", "Bob"], "", [ENTER], 0, "Bob\n"),
    ("masked text",                "prompt", ["--mask"], "", ["secret", ENTER], 0, "secret\n"),
    ("first row with Enter",       "table-select", [], rows, [ENTER], 0, '{"id":1,"name":"a"}\n'),
    ("second row",                 "table-select", [], rows, [DOWN, ENTER], 0, '{"id":2,"name":"[b]"}\n'),
    ("not JSON",                   "table-select", [], "nope", [], 2, ""),
    ("output and exit code",       "progress", ["--", "sh", "-c", "echo done; exit 4"], "", [], 4, "done\n"),
    ("cancelled command",          "progress", ["--", "sh", "-c", "sleep 60; echo late"], "", [QUIT], 1, ""),
]
failed = 0
def report(what, ok, detail):
    global failed
    failed += not ok
    print("ok  " if ok else "FAIL", what, "" if ok else detail)

with concurrent.futures.ThreadPoolExecutor(6) as pool:
    for case, (code, output, screen) in zip(cases, pool.map(lambda c: run(*c[1:5]), cases)):
        what, name, _, _, _, expected_code, expected = case
        ok = code == expected_code and output == expected and not (name == "prompt" and b"secret" in screen)
        report(f"{name}: {what}", ok, f"exit {code}, output {output!r}")

for name, args, stdin in [("picker", [], "one\n"), ("multi-picker", [], "one\n"), ("confirm", [], ""), ("prompt", [], ""),
                          ("table-select", [], rows), ("progress", ["--", "true"], "")]:
    try: code, output, errors = without_terminal(name, args, stdin)
    except subprocess.TimeoutExpired: code, output, errors = "never ended", "", b""
    report(f"{name}: no terminal", code == 3 and output == "" and b"no terminal" in errors, f"exit {code}, {len(output)} characters of output")
sys.exit(failed > 0)
PY
