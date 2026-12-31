#!/usr/bin/env python3
"""Hand-written C in place of functions IL2C generated (docs/c-overrides.md).

An override is a file overrides/<game>/<name>.c (or overrides/all/<name>.c for every game)
that defines one generated C function by its exact name. When a game is built, the
generated definition is renamed to <name>__mgrt_generated (static, so the override can still
call it) and the override is compiled in its place, in the same translation unit as the
generated code (it sees every type, header and static helper the generated code sees).

Each override records a hash of the generated function it was written against, and
overrides/<game>/<name>.generated.c keeps that generated text. When the C# code changes and
IL2C generates something else, the build stops and names the function: compare the new
generated function with the .generated.c copy, port the change into the override, then
`accept` the new version.

  coverride.py new    <gen> <dir> <name>   copy a generated function into <dir> to edit
  coverride.py apply  <gen> <bundle> <out> <dir>...   rename and write <out> (the build does this)
  coverride.py accept <gen> <dir> <name>   record the current generated version as reviewed
  coverride.py find   <gen> <part>         list generated functions whose name contains <part>

<gen> is build/games/<game>/gen; names may be given in part when they are unique.
"""
import hashlib
import os
import re
import sys

HEADER_RE = re.compile(r"/\*\s*mgrt override\s*\n(.*?)\*/", re.S)
APPLIED = "mgrt_overrides.applied"   # in <gen>: file|name lines, to undo the renames


def die(msg):
    sys.stderr.write("coverride: " + msg + "\n")
    sys.exit(1)


def sources(gen):
    for root, _, files in os.walk(os.path.join(gen, "src")):
        for f in files:
            if f.endswith(".c"):
                yield os.path.join(root, f)


def definition_re(name):
    # IL2C: the signature on one line from column 0, "{" alone on the next, "}" at column 0 ends it
    return re.compile(r"^(?!static )([^\s#/][^\n]*?\b)" + re.escape(name) + r"(\([^\n]*\))\n\{\n.*?\n\}\n", re.M | re.S)


def find_definition(gen, name):
    found = []
    pattern = definition_re(name)
    for path in sources(gen):
        text = open(path, encoding="utf-8-sig").read()
        if name not in text:
            continue
        for m in pattern.finditer(text):
            found.append((path, m.start(), m.end(), m.group(0)))
    return found


def all_function_names(gen):
    names = set()
    sig = re.compile(r"^(?!static )[^\s#/][^\n]*?\b([A-Za-z_][A-Za-z0-9_]*)\([^\n]*\)\n\{\n", re.M)
    for path in sources(gen):
        for m in sig.finditer(open(path, encoding="utf-8-sig").read()):
            names.add(m.group(1))
    return names


def resolve(gen, part):
    names = all_function_names(gen)
    if part in names:
        return part
    hits = sorted(n for n in names if part in n)
    if len(hits) == 1:
        return hits[0]
    if not hits:
        die("no generated function matches '%s' (coverride.py find)" % part)
    die("'%s' matches %d functions, give more of the name:\n  " % (part, len(hits)) + "\n  ".join(hits[:40]))


def digest(text):
    return hashlib.sha256(text.encode("utf-8")).hexdigest()[:16]


def without_lines(text):
    """The function as IL2C writes it without DEBUG_LINES=1: no #line directives and none of the
    IL comments that come with them, so an override matches both variants."""
    return "".join(l for l in text.splitlines(True)
                   if not l.startswith("#line ") and not re.match(r"\s*/\* .* \*/\s*$", l))


def parse_header(path):
    text = open(path, encoding="utf-8").read()
    m = HEADER_RE.search(text)
    if not m:
        die("%s: no '/* mgrt override' header (see docs/c-overrides.md)" % path)
    fields = {}
    for line in m.group(1).splitlines():
        line = line.strip().lstrip("*").strip()
        if ":" in line:
            k, v = line.split(":", 1)
            fields[k.strip()] = v.strip()
    for k in ("function", "generated"):
        if k not in fields:
            die("%s: the header has no '%s:' line" % (path, k))
    return fields, text


def undo(gen):
    """Puts back the generated names renamed by an earlier apply (the gen tree is reused)."""
    log = os.path.join(gen, APPLIED)
    if not os.path.exists(log):
        return
    for line in open(log, encoding="utf-8"):
        line = line.rstrip("\n")
        if not line:
            continue
        path, name = line.split("|")
        text = open(path, encoding="utf-8-sig").read()
        text = re.sub(r"^static __attribute__\(\(unused\)\) ([^\n]*?\b)" + re.escape(name) + r"__mgrt_generated\(",
                      lambda m: m.group(1) + name + "(", text, flags=re.M)
        open(path, "w", encoding="utf-8").write(text)
    os.remove(log)


def cmd_find(gen, part):
    for n in sorted(n for n in all_function_names(gen) if part in n):
        print(n)


def cmd_new(gen, directory, part):
    undo(gen)
    name = resolve(gen, part)
    found = find_definition(gen, name)
    if len(found) != 1:
        die("%s: %d definitions found" % (name, len(found)))
    path, _, _, text = found[0]
    os.makedirs(directory, exist_ok=True)
    target = os.path.join(directory, name + ".c")
    if os.path.exists(target):
        die(target + " exists already")
    rel = os.path.relpath(path, os.path.join(gen, "src"))
    header = ("/* mgrt override\n"
              " * function:  %s\n"
              " * generated: %s\n"
              " * from:      %s\n"
              " *\n"
              " * Hand-written in place of what IL2C generated (docs/c-overrides.md). The generated\n"
              " * version is %s__mgrt_generated (callable here); its text at the time of\n"
              " * writing is in %s.generated.c. Compiled for every platform: guard platform code\n"
              " * with #ifdef _arch_dreamcast, use sh4zam for math. */\n\n") % (name, digest(text), rel, name, name)
    open(target, "w", encoding="utf-8").write(header + text)
    open(os.path.join(directory, name + ".generated.c"), "w", encoding="utf-8").write(
        "/* What IL2C generated for %s (hash %s): the version %s.c was written against. */\n\n" % (name, digest(text), name) + text)
    print("coverride: wrote %s (edit it; the generated text is in %s.generated.c)" % (target, name))


def cmd_accept(gen, directory, part):
    undo(gen)
    name = resolve(gen, part)
    target = os.path.join(directory, name + ".c")
    fields, text = parse_header(target)
    found = find_definition(gen, name)
    if len(found) != 1:
        die("%s: %d definitions found" % (name, len(found)))
    new = digest(found[0][3])
    text = re.sub(r"(\* generated:\s*)[0-9a-f]+", r"\g<1>" + new, text, count=1)
    open(target, "w", encoding="utf-8").write(text)
    open(os.path.join(directory, name + ".generated.c"), "w", encoding="utf-8").write(
        "/* What IL2C generated for %s (hash %s): the version %s.c was written against. */\n\n" % (name, new, name) + found[0][3])
    print("coverride: %s now matches generated version %s" % (name, new))


def cmd_apply(gen, bundle, out, directories):
    undo(gen)
    overrides = {}
    for d in directories:   # later directories (the game's) win over earlier ones (all)
        if not os.path.isdir(d):
            continue
        for f in sorted(os.listdir(d)):
            if f.endswith(".c") and not f.endswith(".generated.c"):
                fields, _ = parse_header(os.path.join(d, f))
                # overrides/all: for every game, but a game may not use (or keep) the function
                fields["optional"] = os.path.basename(os.path.normpath(d)) == "all"
                overrides[fields["function"]] = (os.path.join(d, f), fields)
    stale, missing, log, skipped = [], [], [], []
    for name, (path, fields) in sorted(overrides.items()):
        found = find_definition(gen, name)
        if not found and fields["optional"]:
            skipped.append(name)
            continue
        if len(found) != 1:
            missing.append("%s (%s): %d generated definitions" % (name, path, len(found)))
            continue
        src, start, end, text = found[0]
        if digest(text) != fields["generated"] and digest(without_lines(text)) != fields["generated"]:
            stale.append("%s (%s): generated %s, written against %s" % (name, path, digest(text), fields["generated"]))
            continue
        renamed = "static __attribute__((unused)) " + text.replace(name + "(", name + "__mgrt_generated(", 1)
        whole = open(src, encoding="utf-8-sig").read()
        whole = whole[:start] + renamed + whole[end:]
        open(src, "w", encoding="utf-8").write(whole)
        log.append(src + "|" + name)
    if log:
        open(os.path.join(gen, APPLIED), "w", encoding="utf-8").write("\n".join(log) + "\n")
    if missing or stale:
        undo(gen)
        msg = ""
        if missing:
            msg += "overrides for functions IL2C no longer generates:\n  " + "\n  ".join(missing) + "\n"
        if stale:
            msg += ("the generated code changed under these overrides; compare the function with its "
                    ".generated.c copy, port the change, then `make override-accept GAME=... FUNC=...`:\n  "
                    + "\n  ".join(stale) + "\n")
        die(msg.rstrip())
    used = sorted(n for n in overrides if n not in skipped)
    with open(out, "w", encoding="utf-8") as f:
        f.write("/* The game's C: IL2C's bundle, then the hand-written overrides (tools/coverride). */\n")
        f.write('#include "%s"\n' % os.path.abspath(bundle))
        for name in used:
            f.write('#include "%s"\n' % os.path.abspath(overrides[name][0]))
    if used:
        print("coverride: %d function(s) hand-written: %s" % (len(used), ", ".join(used)))


def main(argv):
    if len(argv) >= 3 and argv[1] == "find":
        cmd_find(argv[2], argv[3] if len(argv) > 3 else "")
    elif len(argv) == 5 and argv[1] == "new":
        cmd_new(argv[2], argv[3], argv[4])
    elif len(argv) == 5 and argv[1] == "accept":
        cmd_accept(argv[2], argv[3], argv[4])
    elif len(argv) >= 5 and argv[1] == "apply":
        cmd_apply(argv[2], argv[3], argv[4], argv[5:])
    else:
        sys.stderr.write(__doc__)
        sys.exit(2)


if __name__ == "__main__":
    main(sys.argv)
