#!/bin/sh
# Unchanged target games against real MonoGame (milestone 7): a frame of the deterministic
# run of the translated game vs. tests/expected/<game>-<frame>.png, which
# `make reference GAME=<game> REF_FRAMES=<frame>` made with MonoGame 3.8 DesktopGL.
# Skipped when the games are not fetched (games/fetch.sh). TEST_PLATFORM=sdl2: the SDL2 build
# instead of the PC's.
#
#   tests/games_test.sh <game>:<frame>[:<pad script>]...
#
# With a pad script (MGRT_PAD, see docs/building.md) the expected image is
# tests/expected/<game>-<frame>-pad.png. For games that cannot run unchanged under MonoGame on
# Linux (the 2D Platformer opens "Content\\Levels\\..." with Windows separators) it is a
# screenshot of the runtime itself (a regression test, not a comparison with MonoGame).
set -e
cd "$(dirname "$0")/.."
BUILD=build
P=${TEST_PLATFORM:-pc}

if [ ! -d games/monogame_space_invaders-desktop ] || [ ! -d games/XNAGameStudio/Samples ]; then
    echo "games-test: games not fetched (games/fetch.sh), skipped"
    exit 0
fi

for test in "$@"; do
    game=$(echo "$test" | cut -d: -f1)
    frame=$(echo "$test" | cut -d: -f2)
    pad=$(echo "$test" | cut -d: -f3-)
    expected="tests/expected/$game-$frame${pad:+-pad}.png"
    make --no-print-directory game GAME="$game" PLATFORM="$P" > /dev/null
    MGRT_NOAUDIO=1 MGRT_PAD="$pad" MGRT_DATA="$BUILD/$P/$game/data" MGRT_FRAMES="$frame" \
        MGRT_SCREENSHOT="$BUILD/$P/$game/frame$frame.png" "./$BUILD/$P/$game/$game" > /dev/null
    printf '%s frame %s%s: ' "$game" "$frame" "${pad:+ (pad)}"
    python3 tests/compare_png.py "$expected" "$BUILD/$P/$game/frame$frame.png" \
        24 0.5 "$BUILD/$P/$game/diff$frame.png"
done
