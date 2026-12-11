#!/bin/sh
# The PC's tests on the web build (make game PLATFORM=web), run in headless Firefox by
# tests/web_run.py: the same expected screenshots and outputs. The conformance references are
# the ones `make test` wrote (build/conformance/math).
#
#   tests/web_test.sh [test...]     (default: all)
cd "$(dirname "$0")/.."
B=build/web
CONF=build/conformance/math
fail=0

build() { make --no-print-directory game GAME="$1" PLATFORM=web 2>&1 | grep -E " error|Error " ; }
check() { if "$@"; then :; else fail=1; fi; }

# shot <game> <frames> [NAME=value...]: the frame against tests/expected/<game>-<frames>.png
shot() {
    game=$1; frames=$2; shift 2
    build "$game"
    printf '%s frame %s: ' "$game" "$frames"
    python3 tests/web_run.py $B/$game $B/$game/output.txt --screenshot $B/$game/frame$frames.png \
        MGRT_FRAMES=$frames MGRT_NOAUDIO=1 "$@" || { fail=1; return; }
    case "$*" in *MGRT_PAD*) expected=tests/expected/$game-$frames-pad.png ;; *) expected=tests/expected/$game-$frames.png ;; esac
    check python3 tests/compare_png.py $expected $B/$game/frame$frames.png 24 0.5 $B/$game/diff$frames.png
}

# text <game> <output name> [web_run arguments]: what it prints, without the runtime's own lines
text() {
    game=$1; out=$2; shift 2
    python3 tests/web_run.py $B/$game $B/$game/raw.txt "$@" || fail=1
    grep -v '^mgrt: ' $B/$game/raw.txt > $B/$game/$out
}

run() {
    case $1 in
    smoke)
        build hello
        python3 tests/web_run.py $B/hello $B/hello/output.txt --screenshot $B/hello/smoke.png MGRT_FRAMES=120 || fail=1
        check python3 tests/smoke/check_pixel.py $B/hello/smoke.png 100 149 237 ;;
    conformance)
        build mathtest
        text mathtest translated.txt
        check python3 tests/conformance/compare.py $CONF/reference.txt $B/mathtest/translated.txt ;;
    conformance-save)
        build savetest
        rm -rf $B/savetest-profile
        text savetest run1.txt --profile $B/savetest-profile --port 8765
        text savetest run2.txt --profile $B/savetest-profile --port 8765
        cat $B/savetest/run1.txt $B/savetest/run2.txt > $B/savetest/translated.txt
        rm -rf $B/savetest-profile
        check python3 tests/conformance/compare.py $CONF/save-reference.txt $B/savetest/translated.txt ;;
    conformance-audio)
        build audiotest
        text audiotest translated.txt
        check python3 tests/conformance/compare.py $CONF/audio-reference.txt $B/audiotest/translated.txt
        text audiotest silent.txt MGRT_NOAUDIO=1
        check python3 tests/conformance/compare.py $CONF/audio-reference.txt $B/audiotest/silent.txt ;;
    input)
        build input
        text input output.txt MGRT_FRAMES=60 MGRT_WINDOW=800x600 "MGRT_MOUSE=5-9:10,20,0;10-12:10,20,1;13-14:399,299,4,240;40-59:-3,350,2"
        check diff tests/smoke/InputGame/expected.txt $B/input/output.txt && echo "input: ok" ;;
    xact)
        build xact
        python3 tests/web_run.py $B/xact $B/xact/raw.txt MGRT_FRAMES=150 || fail=1
        grep '^xact:' $B/xact/raw.txt > $B/xact/output.txt
        check diff tests/smoke/XactGame/expected.txt $B/xact/output.txt && echo "xact: ok" ;;
    skinnedmodel) shot skinnedmodel 40 ;;
    sprites|scene3d|effects3d|envmap3d|skinned3d|level|targets) shot $1 10 ;;
    games-test)
        if [ ! -d games/monogame_space_invaders-desktop ] || [ ! -d games/XNAGameStudio/Samples ]; then
            echo "games-test: games not fetched (games/fetch.sh), skipped"
            return
        fi
        shot spaceinvaders 60; shot spaceinvaders 300; shot spaceinvaders640 60; shot spaceinvaders640 300
        shot platformer 10; shot platformer 300
        shot platformer2d 150 "MGRT_PAD=20-22:4096;60-250:8;100-110:4096"
        shot spacepatrol 60; shot spacepatrol 240 ;;
    *) echo "web_test: unknown test $1"; fail=1 ;;
    esac
}

[ $# -gt 0 ] || set -- smoke conformance conformance-save conformance-audio input xact sprites scene3d effects3d envmap3d \
    skinned3d skinnedmodel level targets games-test
for t in "$@"; do run "$t"; done
[ $fail -eq 0 ] && echo "web-test: ok" || { echo "web-test: FAILED"; exit 1; }
