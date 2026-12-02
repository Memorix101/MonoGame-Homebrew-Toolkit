#!/usr/bin/env python3
"""Compares the output of a conformance test with the reference (real MonoGame on .NET).

usage: compare.py reference.txt translated.txt

Lines must match token by token. Numbers may differ by 2e-5 (relative to their size above 1):
the translated C code may keep float intermediates in double precision, which ECMA-335
allows (I.12.1.3), while the .NET JIT rounds them to float."""
import re
import sys

NUM = re.compile(r'^-?\d+\.\d+$')
TOL = 2e-5


def tokens(line):
    return re.findall(r'-?\d+\.\d+|[^\s()\[\]{}|#,]+|[()\[\]{}|#,]', line)


def main():
    ref = open(sys.argv[1]).read().splitlines()
    got = open(sys.argv[2]).read().splitlines()
    failures = 0
    for i in range(max(len(ref), len(got))):
        a = ref[i] if i < len(ref) else '<missing>'
        b = got[i] if i < len(got) else '<missing>'
        if a == b:
            continue
        ta, tb = tokens(a), tokens(b)
        same = len(ta) == len(tb)
        if same:
            for x, y in zip(ta, tb):
                if x == y:
                    continue
                if NUM.match(x) and NUM.match(y) and abs(float(x) - float(y)) <= TOL * max(1.0, abs(float(x))):
                    continue
                same = False
                break
        if not same:
            failures += 1
            print('line %d differs:\n  reference:  %s\n  translated: %s' % (i + 1, a, b))
    print('conformance: %s, %d lines, %d differ' % ('FAIL' if failures else 'ok', len(ref), failures))
    return 1 if failures else 0


if __name__ == '__main__':
    sys.exit(main())
