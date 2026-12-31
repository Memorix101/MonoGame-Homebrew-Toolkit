#!/usr/bin/env python3
"""After IL2C --debug=full (make ... DEBUG_LINES=1): ends the reach of its #line directives.

IL2C writes `#line <n> "<file.cs>"` before the statements of a method that has source lines,
and nothing after the method, so the C that follows in the file (methods without source
lines, tables) would count as lines of that C# file too. This puts a #line with the C file's
own position after every function that has such directives.

    line_reset.py <generated directory>
"""
import os
import sys


def reset(path):
    out, mapped = [], False
    for line in open(path, encoding="utf-8-sig"):
        out.append(line)
        if line.startswith("#line "):
            mapped = True
        elif mapped and line.rstrip("\n") == "}":
            # the directive is line len(out) + 1; it names the line after itself
            out.append('#line %d "%s"\n' % (len(out) + 2, os.path.abspath(path)))
            mapped = False
    open(path, "w", encoding="utf-8").write("".join(out))


def main():
    count = 0
    for root, _, files in os.walk(sys.argv[1]):
        for name in files:
            if name.endswith(".c"):
                reset(os.path.join(root, name))
                count += 1
    print("line_reset: %d files" % count)


if __name__ == "__main__":
    main()
