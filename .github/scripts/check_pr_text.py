"""Looks for hidden characters in the lines a pull request adds.

Reads the list of changed files, as GitHub's API returns it, from standard input:

    gh api --paginate --slurp repos/OWNER/REPO/pulls/NUMBER/files | python3 check_pr_text.py

It only reads text. Nothing from the pull request is ever run, so it is safe on a pull request nobody has
looked at yet. It fails on characters that make code read differently from what it does, and lists what a
reviewer should read twice: build files, scripts, workflows, and files GitHub shows no text for.

    python3 check_pr_text.py --self-test
"""
import json
import os
import re
import sys
import unicodedata

# These have no place in source code. Written as escapes ("\u200b") they are fine: the check sees letters.
FORBIDDEN = [
    (0x202A, 0x202E, "changes the direction of the text"),
    (0x2066, 0x2069, "changes the direction of the text"),
    (0x200E, 0x200F, "changes the direction of the text"),
    (0x061C, 0x061C, "changes the direction of the text"),
    (0x200B, 0x200B, "invisible"),
    (0x2060, 0x2064, "invisible"),
    (0x00AD, 0x00AD, "invisible"),
    (0x180E, 0x180E, "invisible"),
    (0xFEFF, 0xFEFF, "invisible"),
    (0x115F, 0x1160, "invisible, and allowed in a name"),
    (0x3164, 0x3164, "invisible, and allowed in a name"),
    (0xFFA0, 0xFFA0, "invisible, and allowed in a name"),
    (0xE0000, 0xE007F, "invisible, can carry hidden text"),
    (0x0000, 0x0008, "control character"),
    (0x000B, 0x000C, "control character"),
    (0x000E, 0x001F, "control character"),
    (0x007F, 0x009F, "control character"),
]

# Emoji and some languages need the joiners, so they are only mentioned.
JOINERS = {0x200C, 0x200D}

# A Greek or Cyrillic letter next to a Latin one: "a" and "\u0430" look the same.
LOOKALIKE = re.compile("[A-Za-z][\u0370-\u03ff\u0400-\u04ff]|[\u0370-\u03ff\u0400-\u04ff][A-Za-z]")

READ_TWICE = re.compile(
    r"(^|/)\.github/|(^|/)\.config/"
    r"|\.(csproj|props|targets|sln|slnx|sh|bash|ps1|psm1|bat|cmd|py|js|cjs|mjs|yml|yaml|rsp)$"
    r"|(^|/)(nuget\.config|global\.json|packages\.lock\.json|dotnet-tools\.json|launchSettings\.json"
    r"|\.gitattributes|\.gitmodules|\.editorconfig|Makefile|Dockerfile)$",
    re.IGNORECASE)

HUNK = re.compile(r"^@@ -\d+(?:,\d+)? \+(\d+)")


def why_forbidden(char):
    code = ord(char)
    return next((why for first, last, why in FORBIDDEN if first <= code <= last), None)


def describe(char):
    return f"U+{ord(char):04X} {unicodedata.name(char, 'unnamed')}"


def added_lines(patch):
    """The added lines of a patch, with their numbers in the new file."""
    number = 0
    # Only "\n" ends a line here: splitlines() would also split at some of the characters we look for.
    for line in patch.split("\n"):
        hunk = HUNK.match(line)
        if hunk:
            number = int(hunk.group(1))
        elif line.startswith("+"):
            yield number, line[1:]
            number += 1
        elif not line.startswith(("-", "\\")):
            number += 1


def check(files):
    """Returns (problems, notes), each a list of (file, line, text)."""
    problems, notes = [], []
    for file in files:
        name = file["filename"]
        for char in sorted(set(name)):
            if why := why_forbidden(char):
                problems.append((name, 0, f"The file name has {describe(char)}: {why}"))
        if READ_TWICE.search(name):
            notes.append((name, 0, f"Read twice: a build file, script or workflow was {file['status']}"))
        patch = file.get("patch")
        if patch is None:
            if file["status"] != "removed" and file.get("changes", 1) != 0 or file["status"] == "added":
                notes.append((name, 0, "GitHub shows no text for this file: it is binary, empty or very large"))
            continue
        for number, line in added_lines(patch):
            if number == 1 and line.startswith("\ufeff"):
                line = line[1:]  # a byte order mark, where it belongs
            line = line[:-1] if line.endswith("\r") else line
            for char in sorted(set(line)):
                if why := why_forbidden(char):
                    problems.append((name, number, f"{describe(char)}: {why}"))
                elif ord(char) in JOINERS:
                    notes.append((name, number, f"{describe(char)}: right in emoji, wrong in a name"))
            if LOOKALIKE.search(line):
                notes.append((name, number, "A Greek or Cyrillic letter touches a Latin one: they can look the same"))
    return problems, notes


def printable(text):
    """Text of a stranger, made safe to show: no hidden characters, no Markdown, no commands."""
    return "".join(c if c.isprintable() and not why_forbidden(c) else f"<U+{ord(c):04X}>" for c in text).replace("`", "'")


def annotation(kind, name, number, text):
    """A line that GitHub shows beside the code. Its own separators are escaped."""
    text = text.replace("%", "%25").replace("\r", "%0D").replace("\n", "%0A")
    name = printable(name).replace("%", "%25").replace(":", "%3A").replace(",", "%2C")
    return f"::{kind} file={name}" + (f",line={number}" if number else "") + f"::{text}"


def report(problems, notes, count):
    out = ["## Hidden characters", ""]
    out.append(f"{len(problems)} found." if problems else f"None in the added lines of {count} files.")
    for title, items in (("", problems), ("### For the reviewer", notes)):
        if items and title:
            out += ["", title]
        out += [""] if items else []
        out += [f"- `{printable(name)}`" + (f" line {number}" if number else "") + f": {text}" for name, number, text in items]
    return "\n".join(out) + "\n"


def self_test():
    def one(patch, name="a.cs", status="modified"):
        return check([{"filename": name, "status": status, "patch": patch, "changes": 1}])

    clean = "@@ -1,2 +1,3 @@\n line\n+\tvar box = \"\u2502 \u2190 \u00e9 \u03b1\u03b2\u03b3 \U0001f600\";\r\n line"
    assert one(clean) == ([], []), one(clean)
    assert one("@@ -5 +7,2 @@\n line\n+a\u202eb")[0] == [("a.cs", 8, "U+202E RIGHT-TO-LEFT OVERRIDE: changes the direction of the text")]
    assert one("@@ -1 +1 @@\n-a\u200bb\n+ab") == ([], []), "a removed line is not a problem"
    for char in "\u200b\u2060\u2066\u3164\ufeff\U000e0041\x1b\x00\x85":
        assert len(one(f"@@ -1 +2 @@\n+a{char}b")[0]) == 1, describe(char)
    assert one("@@ -0,0 +1 @@\n+\ufeffusing System;") == ([], []), "a byte order mark may start a file"
    assert one("@@ -1 +1 @@\n+\"\\u200b\"") == ([], []), "an escape is not a hidden character"
    assert len(one("@@ -1 +1 @@\n+p\u0430ssword")[1]) == 1
    assert len(one("@@ -1 +1 @@\n+\U0001f468\u200d\U0001f469")[1]) == 1
    assert len(one("@@ -1 +1 @@\n+x", "tools/x.csproj")[1]) == 1
    assert len(one("@@ -1 +1 @@\n+x", ".github/workflows/x.yml")[1]) == 1
    assert len(one("@@ -1 +1 @@\n+x", "a\u202egnp.cs")[0]) == 1
    assert len(one(None, "a.dll", "added")[1]) == 1
    assert one(None, "a.png", "removed") == ([], [])
    assert "\n" not in annotation("error", "a\n::error::b", 1, "x") and "::error::b" not in annotation("error", "a\n::error::b", 1, "x")
    print("self test passed")


def main():
    if "--self-test" in sys.argv:
        self_test()
        return 0
    data = json.load(sys.stdin)
    files = [file for page in data for file in page] if data and isinstance(data[0], list) else data
    problems, notes = check(files)
    for kind, items in (("error", problems), ("notice", notes)):
        for item in items:
            print(annotation(kind, *item))
    text = report(problems, notes, len(files))
    print(text)
    if path := os.environ.get("GITHUB_STEP_SUMMARY"):
        with open(path, "a", encoding="utf-8") as summary:
            summary.write(text)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
