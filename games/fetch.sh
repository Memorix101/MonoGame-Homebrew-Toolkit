#!/bin/sh
# Fetches the target games at the pinned commits into games/<name>.
# The games are never edited.
set -e
cd "$(dirname "$0")"

fetch() { # name url commit
    if [ ! -d "$1/.git" ]; then
        git init -q "$1"
        git -C "$1" remote add origin "$2"
    fi
    git -C "$1" fetch -q --depth 1 origin "$3"
    git -C "$1" checkout -q --detach FETCH_HEAD
    echo "$1 @ $3"
}

fetch UnityXNA               https://github.com/Memorix101/UnityXNA.git               4af522779203eb3d03fa95c0b5bdd79c9beabec8
fetch MonoGame_2DPlatformer  https://github.com/Memorix101/MonoGame_2DPlatformer.git  18e879b6b05cf6a99f05ecc2897a92f021bc0936

# The XNA Game Studio archive (Microsoft's XNA 4.0 samples): only the samples that are targets,
# sparse.
if [ ! -d XNAGameStudio/.git ]; then
    git init -q XNAGameStudio
    git -C XNAGameStudio remote add origin https://github.com/SimonDarksideJ/XNAGameStudio.git
fi
git -C XNAGameStudio sparse-checkout set Samples/Platformer_4_0 Samples/SkinningSample_4_0 Samples/Spacewar_4_0/Content/Audio
git -C XNAGameStudio fetch -q --depth 1 --filter=blob:none origin d1f023ea170fa758270d7aa9ddb26efd4f3bcf93
git -C XNAGameStudio checkout -q --detach FETCH_HEAD
echo "XNAGameStudio (Samples/Platformer_4_0, Samples/SkinningSample_4_0, Samples/Spacewar_4_0/Content/Audio) @ d1f023ea170fa758270d7aa9ddb26efd4f3bcf93"

# space_invaders_project holds every port of the game (2.4 GB); only the MonoGame desktop
# folder is a target. It is fetched sparse and copied to games/monogame_space_invaders-desktop.
if [ ! -d monogame_space_invaders-desktop ]; then
    rm -rf .space_invaders_project
    git init -q .space_invaders_project
    git -C .space_invaders_project remote add origin https://github.com/Memorix101/space_invaders_project.git
    git -C .space_invaders_project sparse-checkout set monogame_space_invaders-desktop
    git -C .space_invaders_project fetch -q --depth 1 --filter=blob:none origin 915743bd41843e7081496cb1cbda48ad5a208ec5
    git -C .space_invaders_project checkout -q --detach FETCH_HEAD
    cp -r .space_invaders_project/monogame_space_invaders-desktop monogame_space_invaders-desktop
    rm -rf .space_invaders_project
    echo "monogame_space_invaders-desktop @ 915743bd41843e7081496cb1cbda48ad5a208ec5"
fi
