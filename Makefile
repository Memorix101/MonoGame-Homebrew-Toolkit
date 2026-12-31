# MonoGame Homebrew Toolkit, top-level build (mirrors the Godot Retro Runtime's targets; grows with
# the milestones).
#
#   make            tools: IL2C, mgrtlink, mgrtscan, mini BCL
#   make scan       API scan of the target games (games/fetch.sh first) -> build/scan/
#   make scan-docs  same, and copy the reports to docs/api-scan/
#   make poc        milestone 1 proof of concept and feature checks on the PC
#   make raylib     download raylib into third_party/ (once, for the PC build)
#   make game GAME=hello [PLATFORM=sdl2|web|dreamcast|psp|wii|xbox]   translate and build a game
#   make run GAME=hello                         build and run it on the PC
#   make test       feature checks (PC), smoke test and the API scan

DOTNET ?= $(shell command -v dotnet 2>/dev/null || echo $(HOME)/.dotnet/dotnet)
# MSBuild tasks (MonoGame's content builder) call `dotnet` themselves.
export PATH := $(dir $(DOTNET)):$(PATH)
export DOTNET_CLI_TELEMETRY_OPTOUT := 1
BUILD  := build

IL2C    := $(BUILD)/tools/il2c/il2c.dll
XRLINK  := $(BUILD)/tools/mgrtlink/mgrtlink.dll
XRSCAN  := $(BUILD)/tools/scanner/mgrtscan.dll
BCL_DLL := $(BUILD)/framework/bcl/Mgrt.Bcl.dll
XNA_DLL := $(BUILD)/framework/xna/Mgrt.Framework.dll
XNAPIPE := $(BUILD)/tools/xnapipe/xnapipe.dll

# Content files as dependencies (names with spaces cannot be make prerequisites; their
# changes need `touch` on the Content.mgcb).
content_srcs = $(if $(1),$(shell find $(1) -maxdepth 3 -type f -not -name '* *' -not -path '*/bin/*' -not -path '*/obj/*'))
srcs = $(shell find $(1) \( -name '*.cs' -o -name '*.csproj' \) -not -name '* *' -not -path '*/obj/*' -not -path '*/bin/*')

.PHONY: override-new override-accept override-find
.PHONY: all tools serve web-test scan scan-docs poc test clean raylib minizip sh4zam stb nxdk-gles11 game run smoke conformance conformance-save conformance-audio reference sprites scene3d targets input xact effects3d envmap3d skinned3d skinnedmodel level

all: tools
tools: $(IL2C) $(XRLINK) $(XRSCAN) $(BCL_DLL) $(XNA_DLL) $(XNAPIPE)

$(IL2C): $(call srcs,tools/translator/il2c)
	$(DOTNET) build tools/translator/il2c/IL2C.Build/IL2C.Build.csproj -c Release -o $(dir $@) -nologo -v q
	@touch $@   # dotnet leaves the file untouched when only a dependency changed
$(XRLINK): $(call srcs,tools/translator/mgrtlink)
	$(DOTNET) build tools/translator/mgrtlink/mgrtlink.csproj -c Release -o $(dir $@) -nologo -v q
	@touch $@   # dotnet leaves the file untouched when only a dependency changed
$(XRSCAN): $(call srcs,tools/scanner)
	$(DOTNET) build tools/scanner/Mgrt.Scanner.csproj -c Release -o $(dir $@) -nologo -v q
	@touch $@   # dotnet leaves the file untouched when only a dependency changed
$(BCL_DLL): $(call srcs,framework/bcl)
	$(DOTNET) build framework/bcl/Mgrt.Bcl.csproj -c Release -o $(dir $@) -nologo -v q
	@touch $@   # dotnet leaves the file untouched when only a dependency changed
$(XNAPIPE): $(call srcs,tools/xnapipe)
	$(DOTNET) build tools/xnapipe/xnapipe.csproj -c Release -o $(dir $@) -nologo -v q
	@touch $@   # dotnet leaves the file untouched when only a dependency changed
	@# AssimpNet (models) opens "libdl.so", which current glibc only ships as libdl.so.2
	@ln -sf $$(ldconfig -p | sed -n 's/.*libdl.so.2 (libc6,x86-64) => //p' | head -1) $(dir $@)libdl.so
	@# libassimp.so needs libminizip.so.1: the system's, or the one `make minizip` fetched
	@if [ -f $(MINIZIP) ]; then cp $(MINIZIP) $(dir $@)libminizip.so.1; fi
$(XNA_DLL): $(call srcs,framework/xna)
	$(DOTNET) build framework/xna/Mgrt.Framework.csproj -c Release -o $(dir $@) -nologo -v q
	@touch $@   # dotnet leaves the file untouched when only a dependency changed

# The manifest is the hand-written lists in tools/scanner/manifest plus what the
# implementation provides: the public API of the mini BCL and of the XNA framework, and the
# IL2C runtime headers.
scan: $(XRSCAN) $(BCL_DLL) $(XNA_DLL)
	@test -d games/MonoGame_2DPlatformer || { echo "games missing: run games/fetch.sh"; exit 1; }
	$(DOTNET) $(XRSCAN) scan --targets tools/scanner/targets.json --manifest tools/scanner/manifest \
		--manifest-assembly $(BCL_DLL) --manifest-assembly $(XNA_DLL) --manifest-headers runtime/third_party/il2c/include --out $(BUILD)/scan

scan-docs: scan
	mkdir -p docs/api-scan
	cp $(BUILD)/scan/*.md docs/api-scan/

poc: tools
	$(MAKE) -C poc
	$(MAKE) -C poc APP=features

# --- sh4zam (math): on the Dreamcast the kos-ports build (KOS puts it on the paths; rebuild
# it with `make install clean` in $(KOS_PORTS)/sh4zam to update). On the PC the whole library
# at the commit below (its portable C back-end), fetched by `make sh4zam`; to update, change
# the commit and run `make sh4zam` again.
SH4ZAM_COMMIT := 4fb8aa074384826069528b5c767720c008f88c80
SH4ZAM        := third_party/sh4zam
SH4ZAM_SRCS    = $(SH4ZAM)/source/shz_version.c $(wildcard $(SH4ZAM)/source/sw/*.c)
sh4zam:
	rm -rf $(SH4ZAM)
	git clone -q https://github.com/gyrovorbis/sh4zam.git $(SH4ZAM)
	git -C $(SH4ZAM) checkout -q $(SH4ZAM_COMMIT)
	@echo "sh4zam $(SH4ZAM_COMMIT) in $(SH4ZAM)"

# --- stb_vorbis (songs on the PSP, Wii and Xbox): one file of the stb collection at the commit below, fetched
# by `make stb`; to update, change the commit and run `make stb` again.
STB_COMMIT := 6b5799bae8a1fe3792691ef4b72ae26434c3e799
STB        := third_party/stb
stb:
	rm -rf $(STB)
	mkdir -p $(STB)
	curl -L --fail -o $(STB)/stb_vorbis.c https://raw.githubusercontent.com/nothings/stb/$(STB_COMMIT)/stb_vorbis.c
	@echo "stb_vorbis $(STB_COMMIT) in $(STB)"

# --- nxdk-gles11 (the Xbox's graphics): OpenGL ES 1.1 on nxdk's pbkit, and the arena allocator
# it uses (its submodule), at the commits below, fetched by `make nxdk-gles11` and compiled into
# an Xbox game with it; to update, change the commits and run it again.
NXDK_GLES_COMMIT  := 8e451fa77faa35da45e44a469efa7e90a2675890
NXDK_ARENA_COMMIT := 30a1d31f19afb33d45be799dc971ee848ae26dca
NXDK_GLES         := third_party/nxdk-gles11
NXDK_GLES_SRCS     = $(wildcard $(NXDK_GLES)/*.c) $(NXDK_GLES)/lib/swizzle/swizzle.c $(NXDK_GLES)/lib/arena/arena.c
nxdk-gles11:
	rm -rf $(NXDK_GLES)
	git clone -q https://github.com/Ryzee119/nxdk-gles11.git $(NXDK_GLES)
	git -C $(NXDK_GLES) checkout -q $(NXDK_GLES_COMMIT)
	git clone -q https://github.com/Ryzee119/arena.git $(NXDK_GLES)/lib/arena
	git -C $(NXDK_GLES)/lib/arena checkout -q $(NXDK_ARENA_COMMIT)
	@echo "nxdk-gles11 $(NXDK_GLES_COMMIT) in $(NXDK_GLES)"

# --- libminizip (models): Assimp, which xnapipe uses for models, needs libminizip.so.1. With
# no system package (Ubuntu 24.04: libminizip1t64), `make minizip` fetches the Ubuntu package
# without installing it (apt-get download) and xnapipe loads it from its own directory.
MINIZIP := third_party/minizip/x/usr/lib/x86_64-linux-gnu/libminizip.so.1
minizip:
	mkdir -p third_party/minizip
	cd third_party/minizip && apt-get download libminizip1t64 && dpkg -x libminizip1t64_*.deb x
	@touch tools/xnapipe/Model.cs   # copy it next to xnapipe at the next build

# --- raylib (PC), as in the Godot Retro Runtime: its own release, GLFW built in ---------
RAYLIB_NAME := raylib-6.0_linux_amd64
RAYLIB_SHA  := 1199fb5be52a663c099ed42eae5eabba83754ca9a8d7f82e1514ae4d6623874b
RAYLIB_URL  := https://github.com/raysan5/raylib/releases/download/6.0/$(RAYLIB_NAME).tar.gz
RAYLIB      ?= third_party/$(RAYLIB_NAME)
RAYLIB_LIBS := $(RAYLIB)/lib/libraylib.a -lGL -lX11 -lm -lpthread -ldl -lrt

raylib:
	@mkdir -p third_party
	curl -L --fail -o third_party/$(RAYLIB_NAME).tar.gz $(RAYLIB_URL)
	tar xzf third_party/$(RAYLIB_NAME).tar.gz -C third_party
	@rm -f third_party/$(RAYLIB_NAME).tar.gz
	echo "$(RAYLIB_SHA) *$(RAYLIB)/lib/libraylib.a" | sha256sum -c -

# --- games ------------------------------------------------------------------------------
# A game: its project, compiled by Roslyn; mgrtlink links in the mini BCL and the XNA
# framework and removes generics; IL2C translates to C (platform independent, shared by
# all platforms); the platform's compiler builds runtime core + platform layer + C.
GAME     ?= hello
PLATFORM ?= pc
GAME_PROJ_hello := tests/smoke/HelloGame/HelloGame.csproj
GAME_PROJ_mathtest := tests/conformance/MathTest/MathTest.csproj
GAME_PROJ_savetest := tests/conformance/SaveTest/SaveTest.csproj
GAME_PROJ_audiotest := tests/conformance/AudioTest/AudioTest.csproj
GAME_PROJ_audio := tests/smoke/AudioGame/AudioGame.csproj
GAME_PROJ_input := tests/smoke/InputGame/InputGame.csproj
GAME_PROJ_xact := tests/smoke/XactGame/XactGame.csproj
GAME_CONTENT_xact := tests/smoke/XactGame/Content
GAME_PROJ_sprites := tests/smoke/SpriteGame/SpriteGame.csproj
GAME_CONTENT_sprites := tests/smoke/SpriteGame/Content
GAME_PROJ_scene3d := tests/smoke/Scene3D/Scene3D.csproj
GAME_PROJ_targets := tests/smoke/TargetGame/TargetGame.csproj
GAME_PROJ_effects3d := tests/smoke/Effects3D/Effects3D.csproj
GAME_PROJ_envmap3d := tests/smoke/EnvMap3D/EnvMap3D.csproj
GAME_CONTENT_envmap3d := tests/smoke/EnvMap3D/Content
GAME_PROJ_skinned3d := tests/smoke/Skinned3D/Skinned3D.csproj
# A skinned model through XNA's SkinnedModelProcessor (a game's own pipeline extension).
GAME_PROJ_skinnedmodel     := tests/smoke/SkinnedModelGame/SkinnedModelGame.csproj
GAME_CONTENT_skinnedmodel  := tests/smoke/SkinnedModelGame/Content
GAME_PIPELINE_skinnedmodel := games/XNAGameStudio/Samples/SkinningSample_4_0/SkinnedModelPipeline/SkinnedModelPipeline.csproj
# A level from a game's own importer, processor, writer and reader.
GAME_PROJ_level     := tests/smoke/LevelGame/LevelGame.csproj
GAME_CONTENT_level  := tests/smoke/LevelGame/Content
GAME_PIPELINE_level := tests/smoke/LevelGame/Pipeline/LevelPipeline.csproj
GAME_CONTENT_targets := tests/smoke/SpriteGame/Content
GAME_CONTENT_scene3d := tests/smoke/Scene3D/Content
# Games with an old-style project (MonoGame 3.x installer, .NET Framework): GAME_SRCPROJ_<name>;
# tools/gameproj generates an SDK project that compiles the unchanged game sources.
GAME_SRCPROJ_spaceinvaders := games/monogame_space_invaders-desktop/monogame_desktopgl_space_invaders.csproj
# 2D Platformer: Farseer and DebugView are DLLs built against MonoGame 3.5, so the game is
# compiled against that MonoGame (GAME_APIREF_<name>) and mgrtlink links the DLLs in
# (GAME_LIBS_<name>).
GAME_SRCPROJ_platformer2d := games/MonoGame_2DPlatformer/MonoGame_2DPlatformer.csproj
GAME_CONTENT_platformer2d := games/MonoGame_2DPlatformer/Content
GAME_APIREF_platformer2d  := games/MonoGame_2DPlatformer/Libs/MonoGame.Framework.dll
GAME_LIBS_platformer2d    := games/MonoGame_2DPlatformer/Libs/Debug/FarseerPhysics?MonoGame.dll \
                             games/MonoGame_2DPlatformer/Libs/Debug/DebugView?MonoGame.dll
# The game reads only the keyboard: the patch adds the gamepad (games/patches/README.md).
GAME_PATCH_platformer2d   := games/patches/platformer2d.patch
GAME_CONTENT_spaceinvaders := games/monogame_space_invaders-desktop/Content
# Variants: GAME_PATCH_<name> is applied to a copy of the game's sources under build/ (the
# clone in games/ is never changed).
# XNA 4.0 games from the XNA Game Studio archive: the Windows project (a glob, the names have
# spaces) and the XNA content project, which tools/gameproj/contentproj.py turns into a
# Content.mgcb (GAME_CONTENTPROJ_<name>).
XNA_SAMPLES := games/XNAGameStudio/Samples
GAME_SRCPROJ_platformer     := $(XNA_SAMPLES)/Platformer_4_0/Platformer/Platformer/Platformer*Windows*.csproj
GAME_CONTENTPROJ_platformer := $(XNA_SAMPLES)/Platformer_4_0/Platformer/Content/Content.contentproj
# Pericles came with XNA Game Studio (its redistributable fonts); UnityXNA ships the file.
GAME_FONTS_platformer       := games/UnityXNA/Assets/Resources/Content/Fonts
# XNA Space Patrol (3D, the author's own MonoGame 3.8 project, .obj models): SDK project.
GAME_SRCPROJ_spacepatrol := games/XNA_SpacePatrol/XNA_SpacePatrol.csproj
GAME_CONTENT_spacepatrol := games/XNA_SpacePatrol/Content
# Dreamcast variant (games/patches/README.md): 640x480, gamepad, bounding boxes computed once.
GAME_SRCPROJ_spacepatroldc := $(GAME_SRCPROJ_spacepatrol)
GAME_CONTENT_spacepatroldc := $(GAME_CONTENT_spacepatrol)
GAME_PATCH_spacepatroldc   := games/patches/spacepatroldc.patch
GAME_SRCPROJ_spaceinvaders640 := $(GAME_SRCPROJ_spaceinvaders)
GAME_CONTENT_spaceinvaders640 := $(GAME_CONTENT_spaceinvaders)
GAME_PATCH_spaceinvaders640   := games/patches/spaceinvaders640.patch
# Your own games: the same variables in local.mk (not in the repository; see the README), so
# this file stays as it is. Paths may be absolute.
-include local.mk
GAME_SRCPROJ := $(GAME_SRCPROJ_$(GAME))
GAME_PATCH   := $(GAME_PATCH_$(GAME))
ifneq ($(GAME_PATCH),)
  GAME_ORIGPROJ := $(GAME_SRCPROJ)
  GAME_SRCPROJ  := $(BUILD)/games/$(GAME)/src/$(notdir $(GAME_ORIGPROJ))
endif
ifneq ($(GAME_SRCPROJ),)
  GAME_PROJ     := $(BUILD)/games/$(GAME)/project/game.csproj
  GAME_REFPROJ  := $(BUILD)/games/$(GAME)/refproject/game.csproj
  GAME_ASM      := $(shell python3 tools/gameproj/gameproj.py --assembly-name $(or $(GAME_ORIGPROJ),$(GAME_SRCPROJ)))
  GAME_SRC_DIR  := $(dir $(GAME_SRCPROJ))
else
  GAME_PROJ     := $(GAME_PROJ_$(GAME))
  GAME_REFPROJ  := $(GAME_PROJ)
  GAME_ASM      := $(basename $(notdir $(GAME_PROJ)))
  GAME_SRC_DIR  := $(dir $(GAME_PROJ))
endif
GAME_BIN  := $(BUILD)/games/$(GAME)/bin
# DEBUG_LINES=1: the generated C says which C# line each statement comes from (#line, from the
# PDBs' sequence points), so a debugger steps through the C# sources and addr2line names C#
# lines. Its own generated code and output directories (-lines); compiler messages then point
# at the C# too, so it is not the default.
GAME_GEN  := $(BUILD)/games/$(GAME)/gen$(if $(DEBUG_LINES),-lines)
# Dreamcast media: DC_MEDIA=romdisk (default: the package inside the ELF, for a bare ELF in an
# emulator; everything in RAM) or DC_MEDIA=cd (the package on the disc, read when an asset is
# loaded; build/dreamcast-cd/<game>/<game>.cdi made by mkdcdisc).
DC_MEDIA  ?= romdisk
GAME_OUT  := $(BUILD)/$(PLATFORM)$(if $(and $(filter dreamcast,$(PLATFORM)),$(filter cd,$(DC_MEDIA))),-cd)$(if $(and $(filter psp,$(PLATFORM)),$(filter 16,$(PSP_TEXTURES))),-tex16)$(if $(and $(filter xbox,$(PLATFORM)),$(filter 16,$(XBOX_TEXTURES))),-tex16)$(if $(DEBUG_LINES),-lines)/$(GAME)
GAME_CONTENTPROJ := $(GAME_CONTENTPROJ_$(GAME))
ifneq ($(GAME_CONTENTPROJ),)
  GAME_CONTENT     := $(BUILD)/games/$(GAME)/Content
  GAME_CONTENT_SRC := $(dir $(GAME_CONTENTPROJ))
else
  GAME_CONTENT     := $(GAME_CONTENT_$(GAME))
  GAME_CONTENT_SRC := $(GAME_CONTENT)
endif
# A game's content pipeline extension (custom importers/processors, XNA 4.0 or MonoGame 3.x):
# GAME_PIPELINE_<name> is its project; tools/gameproj/pipelineproj.py builds it with the projects
# it references against MonoGame 3.8.1's pipeline, for xnapipe (--reference) and for the
# reference build (Content.mgcb /reference: points at the same DLL).
GAME_PIPELINE := $(GAME_PIPELINE_$(GAME))
ifneq ($(GAME_PIPELINE),)
  GAME_PIPELINE_DLL := $(BUILD)/games/$(GAME)/pipeline/bin/$(shell python3 tools/gameproj/gameproj.py --assembly-name $(GAME_PIPELINE)).dll
endif
GAME_ASSETS  := $(BUILD)/games/$(GAME)/assets.txt
GAME_READERS := $(BUILD)/games/$(GAME)/readers.txt
GAME_DATA := $(GAME_OUT)/data
GAME_PKG  := $(if $(GAME_CONTENT),$(GAME_DATA)/content.xpk)

IL2C_RT   := runtime/third_party/il2c
IL2C_SRCS := $(shell find $(IL2C_RT)/src -name '*.c' -not -path '*/Platform/efi/*')
IL2C_HDRS := $(shell find $(IL2C_RT)/include $(IL2C_RT)/src -name '*.h')
CORE_SRCS := $(wildcard runtime/core/*.c)
RT_CFLAGS := -std=gnu11 -DMGRT_GAME_NAME='"$(GAME)"' -Werror=implicit-function-declaration -I$(IL2C_RT)/include -I$(IL2C_RT)/src \
             -I$(GAME_GEN)/include -I$(GAME_GEN)/src -Iruntime/core

ifeq ($(PLATFORM),dreamcast)
  GAME_EXE  := $(GAME_OUT)/$(GAME).elf
  GAME_CC   := kos-cc
  PLAT_SRCS := $(wildcard runtime/platform/dreamcast/*.c) runtime/platform/mgrt_file_stdio.c
  # sh4zam from kos-ports: KOS_CFLAGS/KOS_LDFLAGS carry its paths
  PLAT_LIBS := -lsh4zam -lm
  ifeq ($(DC_MEDIA),cd)
    GAME_CFLAGS := $(RT_CFLAGS) -O2 -DIL2C_RETRO -DMGRT_DATA_DIR='"/cd"'
    GAME_DISC   := $(GAME_OUT)/$(GAME).cdi
  else
    GAME_CFLAGS := $(RT_CFLAGS) -O2 -DIL2C_RETRO -DMGRT_DATA_DIR='"/rd"'
    GAME_ROMDISK := $(if $(GAME_PKG),$(GAME_OUT)/romdisk.o)
  endif
  # DC_DEFS: extra defines, e.g. DC_DEFS=-DMGRT_DC_FBLOG (console output into the frame
  # buffer, readable when a game stops before its first frame)
  # IL2C reuses a stack variable for objects of different classes (nested usings): a plain
  # pointer assignment between object types, which GCC 14+ rejects by default
  GAME_CFLAGS += -Wno-incompatible-pointer-types $(DC_DEFS)
else ifeq ($(PLATFORM),psp)
  # PSP (pspdev, psp-config on the PATH): an ELF linked as a PRX, packed into EBOOT.PBP; the
  # package goes into data/ next to it (the game's folder on the memory stick is the current
  # directory). sh4zam: the pinned copy, its portable C back-end (`make sh4zam`), as on the PC,
  # without thread-local state (SHZ_TLS_DISABLED, one of its own settings): its default for
  # that back-end is pthread keys, a pthread_getspecific per matrix operation (every vertex),
  # and only the main thread uses its matrix.
  PSPSDK      := $(shell psp-config --pspsdk-path 2>/dev/null)
  PSPDEV_DIR  := $(shell psp-config --pspdev-path 2>/dev/null)
  GAME_EXE    := $(GAME_OUT)/EBOOT.PBP
  GAME_LINKED := $(GAME_OUT)/$(GAME).elf
  GAME_CC     := psp-gcc
  GAME_CFLAGS := $(RT_CFLAGS) -O2 -G0 -DIL2C_RETRO -DMGRT_DATA_DIR='"data"' -D_PSP_FW_VERSION=600 \
                 -I$(PSPDEV_DIR)/psp/include -I$(PSPSDK)/include -I$(SH4ZAM)/include -DSHZ_TLS_MODEL=0 \
                 -Wno-incompatible-pointer-types -Wno-int-conversion -Wno-discarded-qualifiers $(PSP_DEFS)
  PLAT_SRCS   := $(wildcard runtime/platform/psp/*.c) runtime/platform/mgrt_file_stdio.c $(SH4ZAM_SRCS) \
                 runtime/platform/mgrt_mixer.c runtime/platform/mgrt_vorbis.c
  # long songs are Ogg Vorbis, decoded by stb_vorbis (`make stb`) while they play
  GAME_CFLAGS += -I$(STB)
  PLAT_LIBS   := -L$(PSPDEV_DIR)/psp/lib -L$(PSPSDK)/lib -specs=$(PSPSDK)/lib/prxspecs \
                 -Wl,-q,-T$(PSPSDK)/lib/linkfile.prx -Wl,-zmax-page-size=128 $(PSPSDK)/lib/prxexports.o \
                 -lpspgu -lpspvram -lpspaudio -lpsputility -lpsppower -lm -lpspdebug -lpspdisplay -lpspge -lpspctrl
else ifeq ($(PLATFORM),wii)
  # Wii (devkitPro's devkitPPC and libogc, /opt/devkitpro or DEVKITPRO): an ELF made into
  # boot.dol, in the layout of the SD card: build/wii/<game>/sd/apps/<game>/ with boot.dol,
  # meta.xml (what the Homebrew Channel lists) and data/ with the package. sh4zam: the pinned
  # copy's portable back-end without thread-local state, as on the PSP.
  # WII_DEFS: -DMGRT_WII_LOG (output to the debug log: Dolphin's OSREPORT), -DMGRT_WII_LOGFILE
  # (into log.txt in the game's folder).
  DEVKITPRO   ?= /opt/devkitpro
  DEVKITPPC   ?= $(DEVKITPRO)/devkitPPC
  WII_MACHDEP := -DGEKKO -mrvl -mcpu=750 -meabi -mhard-float
  GAME_APP    := $(GAME_OUT)/sd/apps/$(GAME)
  GAME_DATA   := $(GAME_APP)/data
  GAME_PKG    := $(if $(GAME_CONTENT),$(GAME_DATA)/content.xpk)
  GAME_EXE    := $(GAME_APP)/boot.dol
  GAME_LINKED := $(GAME_OUT)/$(GAME).elf
  GAME_CC     := $(DEVKITPPC)/bin/powerpc-eabi-gcc
  GAME_CFLAGS := $(RT_CFLAGS) -O2 $(WII_MACHDEP) -DIL2C_RETRO -DMGRT_DATA_DIR='"sd:/apps/$(GAME)/data"' \
                 -isystem $(DEVKITPRO)/libogc/include -I$(SH4ZAM)/include -DSHZ_TLS_MODEL=0 \
                 -Wno-incompatible-pointer-types -Wno-int-conversion -Wno-discarded-qualifiers $(WII_DEFS)
  PLAT_SRCS   := $(wildcard runtime/platform/wii/*.c) runtime/platform/mgrt_file_stdio.c $(SH4ZAM_SRCS) \
                 runtime/platform/mgrt_mixer.c runtime/platform/mgrt_vorbis.c
  # songs are Ogg Vorbis, decoded by stb_vorbis (`make stb`) while they play
  GAME_CFLAGS += -I$(STB)
  PLAT_LIBS   := -L$(DEVKITPRO)/libogc/lib/wii -lwiiuse -lbte -lfat -logc -lm
else ifeq ($(PLATFORM),xbox)
  # Xbox (nxdk, NXDK_DIR or ~/nxdk/nxdk or ~/nxdk, built with its SDL: `make NXDK_SDL=y` in one of its
  # samples; clang and lld on the PATH): an EXE made into default.xbe by nxdk's cxbe, in the
  # layout of the disc: build/xbox/<game>/disc/ with default.xbe and data/ with the package,
  # and build/xbox/<game>/<game>.iso of it (nxdk's extract-xiso). Graphics: nxdk-gles11
  # (`make nxdk-gles11`), compiled in. sh4zam: the pinned copy's portable back-end without
  # thread-local state, as on the PSP.
  # XBOX_DEFS: -DMGRT_XBOX_LOG (output to the serial port: xemu -device lpc47m157 -serial ...),
  # -DMGRT_XBOX_LOGFILE (into D:\log.txt, for a game started from the hard disk).
  NXDK_DIR    ?= $(or $(wildcard $(HOME)/nxdk/nxdk),$(HOME)/nxdk)
  NXDK_ENV    := NXDK_DIR=$(NXDK_DIR) PATH=$(NXDK_DIR)/bin:$$PATH
  GAME_APP    := $(GAME_OUT)/disc
  GAME_DATA   := $(GAME_APP)/data
  GAME_PKG    := $(if $(GAME_CONTENT),$(GAME_DATA)/content.xpk)
  GAME_EXE    := $(GAME_APP)/default.xbe
  GAME_LINKED := $(GAME_OUT)/$(GAME).exe
  GAME_DISC   := $(GAME_OUT)/$(GAME).iso
  GAME_CC     := $(NXDK_ENV) nxdk-cc
  # -fgnuc-version: nxdk's clang says it is MSVC; the runtime's GCC paths need __GNUC__
  GAME_CFLAGS := $(RT_CFLAGS) -O2 -fgnuc-version=4.2.1 -DIL2C_RETRO -DMGRT_DATA_DIR='"D:/data"' -DMGRT_PATH_BACKSLASH \
                 -include runtime/platform/xbox/xbox_stdio.h -I$(SH4ZAM)/include -DSHZ_TLS_MODEL=0 \
                 -I$(NXDK_DIR)/lib/sdl/SDL2/include -DXBOX \
                 -I$(NXDK_GLES)/include -I$(NXDK_GLES) -I$(NXDK_GLES)/lib/swizzle -I$(NXDK_GLES)/lib/xgu \
                 -I$(NXDK_GLES)/lib/stb -I$(NXDK_GLES)/lib/arena -DARENA_DISABLE_VSNPRINTF -DARENA_ALIGNMENT_SIZE=31 \
                 -DGLI_STAGING_ARENA_SIZE=4194304 \
                 -Wno-incompatible-pointer-types -Wno-int-conversion -Wno-incompatible-pointer-types-discards-qualifiers \
                 $(XBOX_DEFS)
  PLAT_SRCS   := $(wildcard runtime/platform/xbox/*.c) runtime/platform/mgrt_file_stdio.c $(SH4ZAM_SRCS) \
                 runtime/platform/mgrt_mixer.c runtime/platform/mgrt_vorbis.c $(NXDK_GLES_SRCS)
  # songs are Ogg Vorbis, decoded by stb_vorbis (`make stb`) while they play
  GAME_CFLAGS += -I$(STB)
  # the stack: nxdk's default is 64 KB, too little for the translated code
  PLAT_LIBS   := -Wl,-include:_automount_d_drive -Wl,-stack:1048576 -Wl,-map:$(GAME_OUT)/$(GAME).map $(addprefix $(NXDK_DIR)/lib/,libSDL2.lib libpbkit.lib libwinapi.lib \
                 xboxkrnl/libxboxkrnl.lib libxboxrt.lib libpdclib.lib libnxdk_hal.lib libnxdk.lib nxdk_usb.lib \
                 libnxdk_automount_d.lib)
else ifeq ($(PLATFORM),sdl2)
  # SDL2 with OpenGL ES 2.0 (runtime/platform/sdl2): the PC's package, the shared mixer. The
  # base for what SDL2 runs on; here the host's SDL2 (sdl2-config) and libGLESv2.
  # SDL2_CC, SDL2_CFLAGS, SDL2_LIBS: another compiler and SDL2.
  PKG_PLATFORM := pc
  SDL2_CC     ?= gcc
  SDL2_CFLAGS ?= $(shell sdl2-config --cflags)
  SDL2_LIBS   ?= $(shell sdl2-config --libs) -lGLESv2 -lm
  GAME_EXE    := $(GAME_OUT)/$(GAME)
  GAME_CC     := $(SDL2_CC)
  GAME_CFLAGS := $(RT_CFLAGS) -O1 -g -Wno-discarded-qualifiers -Wno-incompatible-pointer-types -Wno-int-conversion \
                 $(SDL2_CFLAGS) -I$(SH4ZAM)/include -I$(STB)
  PLAT_SRCS   := $(wildcard runtime/platform/sdl2/*.c) runtime/platform/mgrt_file_stdio.c $(SH4ZAM_SRCS) \
                 runtime/platform/mgrt_mixer.c runtime/platform/mgrt_vorbis.c
  PLAT_LIBS   := $(SDL2_LIBS)
else ifeq ($(PLATFORM),web)
  # The browser (Emscripten, EMSDK or ~/emsdk): the SDL2 layer on Emscripten's SDL2 and WebGL,
  # build/web/<game>/index.html with .js, .wasm and .data (the package, loaded into the virtual
  # file system as /data). Asyncify lets the game's loop give way to the browser at the end of
  # a frame. Open it through a web server (`make serve GAME=...`), not as a file.
  PKG_PLATFORM := pc
  EMSDK       ?= $(HOME)/emsdk
  EMCC        := $(EMSDK)/upstream/emscripten/emcc
  GAME_EXE    := $(GAME_OUT)/index.html
  GAME_CC     := $(EMCC)
  GAME_CFLAGS := $(RT_CFLAGS) -O2 -DIL2C_RETRO -sUSE_SDL=2 -I$(SH4ZAM)/include -DSHZ_TLS_MODEL=0 -I$(STB) \
                 -Wno-incompatible-pointer-types -Wno-int-conversion -Wno-incompatible-pointer-types-discards-qualifiers \
                 $(WEB_DEFS)
  PLAT_SRCS   := $(wildcard runtime/platform/sdl2/*.c) runtime/platform/mgrt_file_stdio.c $(SH4ZAM_SRCS) \
                 runtime/platform/mgrt_mixer.c runtime/platform/mgrt_vorbis.c
  # the stack: the translated code needs more than Emscripten's 64 KB, and Asyncify keeps a
  # copy of it while the browser has the turn
  PLAT_LIBS   := -sASYNCIFY -sASYNCIFY_STACK_SIZE=1048576 -sSTACK_SIZE=1048576 -sALLOW_MEMORY_GROWTH -sINITIAL_MEMORY=67108864 \
                 -sMAX_WEBGL_VERSION=2 -sEXIT_RUNTIME=1 -lidbfs.js --pre-js runtime/platform/sdl2/web_pre.js \
                 $(if $(GAME_PKG),--preload-file $(GAME_DATA)@/data)
  GAME_PRELOAD := $(GAME_PKG) runtime/platform/sdl2/web_pre.js
else
  GAME_EXE  := $(GAME_OUT)/$(GAME)
  GAME_CC   := gcc
  # Not -w: it also turns off -Werror=implicit-function-declaration (an undeclared runtime
  # function returning a pointer was silently cut to int). Only the warnings the generated
  # code produces are off.
  GAME_CFLAGS := $(RT_CFLAGS) -O1 -g -Wno-discarded-qualifiers -Wno-incompatible-pointer-types -Wno-int-conversion \
                 -I$(RAYLIB)/include -I$(SH4ZAM)/include
  # sh4zam's portable C back-end (the whole library, fetched by `make sh4zam`)
  PLAT_SRCS := $(wildcard runtime/platform/pc/*.c) runtime/platform/mgrt_file_stdio.c $(SH4ZAM_SRCS)
  PLAT_LIBS := $(RAYLIB_LIBS)
endif

# DEBUG_LINES=1 wants debug information for the lines to end up in (the Xbox: DWARF, which
# llvm-dwarfdump --lookup=<address> <game>.exe reads; clang would write CodeView there).
ifneq ($(DEBUG_LINES),)
  GAME_CFLAGS += -g $(if $(filter xbox,$(PLATFORM)),-gdwarf-4)
endif

game: $(GAME_EXE) $(GAME_PKG) $(GAME_DISC)
	@echo "built $(or $(GAME_DISC),$(GAME_EXE))"

# Self-booting MIL-CD image: the ELF and the package (DC_MEDIA=cd).
$(GAME_OUT)/$(GAME).cdi: $(GAME_EXE) $(GAME_PKG)
	mkdcdisc -q -N --allow-overwrite -e $(GAME_EXE) $(if $(GAME_PKG),-f $(GAME_PKG)) -n "$(GAME)" -o $@

ifneq ($(GAME_PATCH),)
$(GAME_SRCPROJ): $(GAME_ORIGPROJ) $(GAME_PATCH) $(call srcs,$(dir $(GAME_ORIGPROJ)))
	rm -rf $(dir $@)
	mkdir -p $(dir $@)
	cd $(dir $(GAME_ORIGPROJ)) && find . \( -name '*.cs' -o -name '*.csproj' \) -not -path './obj/*' -not -path './bin/*' \
		-exec cp --parents {} $(CURDIR)/$(dir $@) \;
	patch -s -p1 -d $(dir $@) < $(GAME_PATCH)
	cd $(dir $(GAME_ORIGPROJ)) && for e in *; do [ -e "$(CURDIR)/$(dir $@)$$e" ] || ln -s "$$PWD/$$e" "$(CURDIR)/$(dir $@)$$e"; done
	touch $@
endif

$(BUILD)/games/$(GAME)/project/game.csproj: $(call srcs,$(GAME_SRC_DIR)) $(if $(GAME_PATCH),$(GAME_SRCPROJ)) tools/gameproj/gameproj.py
	python3 tools/gameproj/gameproj.py '$(GAME_SRCPROJ)' $@ --config Release --files-out $(BUILD)/games/$(GAME)/files.txt \
		$(if $(GAME_APIREF_$(GAME)),--api-reference $(GAME_APIREF_$(GAME)))

# The reference build uses the Debug configuration (games switch to full screen in Release).
$(BUILD)/games/$(GAME)/refproject/game.csproj: $(call srcs,$(GAME_SRC_DIR)) $(if $(GAME_PATCH),$(GAME_SRCPROJ)) tools/gameproj/gameproj.py $(if $(GAME_CONTENTPROJ),$(GAME_CONTENT)/Content.mgcb)
	python3 tools/gameproj/gameproj.py '$(GAME_SRCPROJ)' $@ --config Debug $(if $(GAME_CONTENTPROJ),--content-mgcb $(GAME_CONTENT)/Content.mgcb)

$(BUILD)/games/$(GAME)/Content/Content.mgcb: $(GAME_CONTENTPROJ) tools/gameproj/contentproj.py
	python3 tools/gameproj/contentproj.py $< $@ $(addprefix --fonts ,$(GAME_FONTS_$(GAME)))

$(GAME_BIN)/$(GAME_ASM).dll: $(GAME_PROJ) $(if $(GAME_PATCH),$(GAME_SRCPROJ),$(call srcs,$(GAME_SRC_DIR))) $(XNA_DLL)
	@test -n "$(GAME_PROJ)" || { echo "unknown GAME '$(GAME)'"; exit 1; }
	$(DOTNET) build $(GAME_PROJ) -c Release -nologo -v q -o $(GAME_BIN)
	@touch $@   # dotnet leaves it alone when only the framework changed; the link must rerun

# The names of the assets the game loads, for the content pipeline (before the content is built,
# whose XNB readers the translation then needs).
$(GAME_ASSETS): $(GAME_BIN)/$(GAME_ASM).dll $(XRLINK)
	$(DOTNET) $(XRLINK) $< $(BUILD)/games/$(GAME)/linked/assets-only.dll --assets-only --assets $@

ifneq ($(GAME_PIPELINE),)
$(GAME_PIPELINE_DLL): $(GAME_PIPELINE) tools/gameproj/pipelineproj.py tools/gameproj/gameproj.py
	python3 tools/gameproj/pipelineproj.py $(GAME_PIPELINE) $(BUILD)/games/$(GAME)/pipeline/pipeline.csproj
	$(DOTNET) build $(BUILD)/games/$(GAME)/pipeline/pipeline.csproj -c Release -nologo -v q -o $(dir $@)
	@touch $@
endif

# The readers of the content's XNBs (xnapipe --readers-out) become C as well (mgrtlink --readers).
$(GAME_GEN)/src/$(GAME_ASM)_bundle.c: $(GAME_BIN)/$(GAME_ASM).dll $(XRLINK) $(IL2C) $(BCL_DLL) $(if $(GAME_PKG),$(GAME_PKG))
	$(DOTNET) $(XRLINK) $< $(BUILD)/games/$(GAME)/linked/$(GAME_ASM).dll --entry \
		$(if $(GAME_PKG),--readers $(GAME_READERS)) \
		--lib $(BCL_DLL) --lib $(XNA_DLL) $(foreach l,$(GAME_LIBS_$(GAME)),--lib "$(subst ?, ,$(l))")
	rm -rf $(GAME_GEN)
	DOTNET_ROLL_FORWARD=Major $(DOTNET) $(IL2C) --mode=translation --debug=$(if $(DEBUG_LINES),full,none) --bundler=true \
		$(GAME_GEN) $(BUILD)/games/$(GAME)/linked/$(GAME_ASM).dll
	$(if $(DEBUG_LINES),python3 tools/translator/line_reset.py $(GAME_GEN))

# Hand-written C in place of generated functions (docs/c-overrides.md): overrides/all/ for
# every game, overrides/<game>/ for one. The build compiles <asm>_build.c, the bundle plus them.
OVERRIDE_DIRS := overrides/all overrides/$(GAME)
GAME_BUILD_C  := $(GAME_GEN)/src/$(GAME_ASM)_build.c
$(GAME_BUILD_C): $(GAME_GEN)/src/$(GAME_ASM)_bundle.c tools/coverride/coverride.py $(foreach d,$(OVERRIDE_DIRS),$(wildcard $(d)/*.c))
	python3 tools/coverride/coverride.py apply $(GAME_GEN) $< $@ $(OVERRIDE_DIRS)

# `make override-new GAME=x FUNC=name` copies a generated function into overrides/<game>/ to
# edit (FUNC=... OVERRIDE_DIR=overrides/all for every game); override-accept records the
# current generated version after a change was ported; override-find lists names.
OVERRIDE_DIR ?= overrides/$(GAME)
override-new: $(GAME_GEN)/src/$(GAME_ASM)_bundle.c
	python3 tools/coverride/coverride.py new $(GAME_GEN) $(OVERRIDE_DIR) "$(FUNC)"
override-accept: $(GAME_GEN)/src/$(GAME_ASM)_bundle.c
	python3 tools/coverride/coverride.py accept $(GAME_GEN) $(OVERRIDE_DIR) "$(FUNC)"
override-find: $(GAME_GEN)/src/$(GAME_ASM)_bundle.c
	python3 tools/coverride/coverride.py find $(GAME_GEN) "$(FUNC)"

$(or $(GAME_LINKED),$(GAME_EXE)): $(GAME_BUILD_C) $(CORE_SRCS) $(PLAT_SRCS) $(IL2C_SRCS) $(wildcard runtime/core/*.h) $(IL2C_HDRS) $(GAME_ROMDISK)
	@mkdir -p $(dir $@)
	@echo "  CC      $@"
	@$(GAME_CC) $(GAME_CFLAGS) $(IL2C_SRCS) $< $(CORE_SRCS) $(PLAT_SRCS) $(GAME_ROMDISK) -o $@ $(PLAT_LIBS)

ifeq ($(PLATFORM),web)
$(GAME_EXE): $(GAME_PRELOAD)

# A web server for the build (the browser does not load .wasm and .data from a file).
serve: game
	@echo "http://localhost:$(or $(PORT),8000)/"
	cd $(GAME_OUT) && python3 -m http.server $(or $(PORT),8000)
endif

ifeq ($(PLATFORM),psp)
$(GAME_EXE): $(GAME_LINKED)
	psp-fixup-imports $<
	psp-prxgen $< $(GAME_OUT)/$(GAME).prx
	mksfoex -d MEMSIZE=1 '$(GAME)' $(GAME_OUT)/PARAM.SFO
	pack-pbp $@ $(GAME_OUT)/PARAM.SFO NULL NULL NULL NULL NULL $(GAME_OUT)/$(GAME).prx NULL
endif

ifeq ($(PLATFORM),wii)
$(GAME_EXE): $(GAME_LINKED)
	@mkdir -p $(dir $@)
	$(DEVKITPRO)/tools/bin/elf2dol $< $@
	printf '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n<app version="1">\n  <name>%s</name>\n  <coder>MonoGame Homebrew Toolkit</coder>\n  <short_description>Translated by the MonoGame Homebrew Toolkit</short_description>\n</app>\n' '$(GAME)' > $(GAME_APP)/meta.xml
endif

ifeq ($(PLATFORM),xbox)
$(GAME_EXE): $(GAME_LINKED)
	@mkdir -p $(dir $@)
	$(NXDK_DIR)/tools/cxbe/cxbe -OUT:$@ -TITLE:'$(GAME)' $< > /dev/null

# The disc image: default.xbe and the package.
$(GAME_OUT)/$(GAME).iso: $(GAME_EXE) $(GAME_PKG)
	@rm -f $@
	$(NXDK_DIR)/tools/extract-xiso/build/extract-xiso -c $(GAME_APP) $@ > /dev/null
endif

# GC stress test (PC): a collection at every allocation, and collected objects keep their
# memory with a broken vptr (MGRT_GC_POISON), so a reference the GC missed crashes at once.
# `make gcstress GAME=x GCSTRESS_FRAMES=n`.
GCSTRESS_FRAMES ?= 3
gcstress: $(GAME_BUILD_C) $(GAME_PKG)
	@echo "  CC      $(GAME_OUT)/$(GAME)-gcstress"
	@$(GAME_CC) $(GAME_CFLAGS) -O0 -DMGRT_GC_POISON -DMGRT_GC_THRESHOLD=1u $(IL2C_SRCS) $< $(CORE_SRCS) $(PLAT_SRCS) \
		-o $(GAME_OUT)/$(GAME)-gcstress $(PLAT_LIBS)
	MGRT_NOAUDIO=1 MGRT_DATA=$(GAME_DATA) MGRT_FRAMES=$(GCSTRESS_FRAMES) ./$(GAME_OUT)/$(GAME)-gcstress
	@echo "gcstress: $(GAME) ok ($(GCSTRESS_FRAMES) frames)"

# Content: xnapipe bakes the game's Content.mgcb for the platform.
# Only the assets the game loads (mgrtlink --assets) go into the package.
$(GAME_PKG): $(XNAPIPE) $(call content_srcs,$(GAME_CONTENT_SRC)) $(GAME_ASSETS) $(GAME_PIPELINE_DLL) $(if $(GAME_CONTENTPROJ),$(GAME_CONTENT)/Content.mgcb)
	@mkdir -p $(dir $@)
	$(DOTNET) $(XNAPIPE) --platform $(or $(PKG_PLATFORM),$(PLATFORM)) --content $(GAME_CONTENT) --out $@ --assets $(GAME_ASSETS) \
		--readers-out $(GAME_READERS) $(if $(GAME_PIPELINE_DLL),--reference $(GAME_PIPELINE_DLL)) \
		$(if $(or $(and $(filter psp,$(PLATFORM)),$(filter 16,$(PSP_TEXTURES))),$(and $(filter xbox,$(PLATFORM)),$(filter 16,$(XBOX_TEXTURES)))),--textures16 1) \
		$(if $(wildcard $(BUILD)/games/$(GAME)/files.txt),--files $(BUILD)/games/$(GAME)/files.txt)

# Romdisk with the package (same steps as KallistiOS' Makefile.rules, files under build/).
$(GAME_OUT)/romdisk.o: $(GAME_PKG)
	$(KOS_GENROMFS) -f $(GAME_OUT)/romdisk.img -d $(GAME_DATA)
	$(KOS_BASE)/utils/bin2c/bin2c $(GAME_OUT)/romdisk.img $(GAME_OUT)/romdisk_tmp.c romdisk
	kos-cc -o $(GAME_OUT)/romdisk_tmp.o -c $(GAME_OUT)/romdisk_tmp.c
	$(KOS_CC) -o $@ -r $(GAME_OUT)/romdisk_tmp.o $(KOS_LIB_PATHS) -Wl,--whole-archive -lromdiskbase -nostdlib
	-rm -f $(GAME_OUT)/romdisk_tmp.c $(GAME_OUT)/romdisk_tmp.o

run: game
	MGRT_DATA=$(GAME_DATA) ./$(GAME_EXE)

# The tests run the PC build, or with PLATFORM=sdl2 (`make test PLATFORM=sdl2`) the SDL2 one.
TEST_PLATFORM := $(if $(filter sdl2,$(PLATFORM)),sdl2,pc)

# Smoke test (milestone 3): 120 frames, the screenshot must show the clear colour.
smoke:
	$(MAKE) game GAME=hello
	MGRT_FRAMES=120 MGRT_SCREENSHOT=$(BUILD)/$(TEST_PLATFORM)/hello/smoke.png ./$(BUILD)/$(TEST_PLATFORM)/hello/hello
	python3 tests/smoke/check_pixel.py $(BUILD)/$(TEST_PLATFORM)/hello/smoke.png 100 149 237

# Screenshot tests against real MonoGame (milestone 5). `make reference GAME=sprites` runs the
# game under MonoGame 3.8 DesktopGL with tests/reference/ReferenceHarness.cs (needs a display,
# WSLg works) and stores tests/expected/<game>.png; `make sprites` compares the translated game
# with it. 10 frames, deterministic.
# REF_FRAMES picks the frame; the expected file is tests/expected/<game>-<frames>.png.
REF_FRAMES ?= 10
# MGCB builds models with Assimp, which needs libdl.so and libminizip.so.1: the xnapipe
# directory has both (see $(XNAPIPE)).
reference: $(GAME_REFPROJ) $(XNAPIPE) $(GAME_PIPELINE_DLL)
	LD_LIBRARY_PATH=$(CURDIR)/$(dir $(XNAPIPE)) $(DOTNET) build $(GAME_REFPROJ) -c Release -nologo -v q -p:Reference=MonoGame -o $(BUILD)/reference/$(GAME)
	cd $(BUILD)/reference/$(GAME) && MGRT_FRAMES=$(REF_FRAMES) MGRT_SCREENSHOT=$(CURDIR)/tests/expected/$(GAME)-$(REF_FRAMES).png $(DOTNET) $(GAME_ASM).dll

sprites:
	$(MAKE) game GAME=sprites
	MGRT_DATA=$(BUILD)/$(TEST_PLATFORM)/sprites/data MGRT_FRAMES=10 MGRT_SCREENSHOT=$(BUILD)/$(TEST_PLATFORM)/sprites/screenshot.png ./$(BUILD)/$(TEST_PLATFORM)/sprites/sprites
	python3 tests/compare_png.py tests/expected/sprites-10.png $(BUILD)/$(TEST_PLATFORM)/sprites/screenshot.png 24 0.5 $(BUILD)/$(TEST_PLATFORM)/sprites/diff.png

# 3D (BasicEffect, buffers, depth, culling, fog) against real MonoGame, frame 10.
# AlphaTestEffect (and the other built-in effects) against MonoGame, frame 10.
effects3d:
	$(MAKE) game GAME=effects3d
	MGRT_FRAMES=10 MGRT_SCREENSHOT=$(BUILD)/$(TEST_PLATFORM)/effects3d/screenshot.png ./$(BUILD)/$(TEST_PLATFORM)/effects3d/effects3d
	python3 tests/compare_png.py tests/expected/effects3d-10.png $(BUILD)/$(TEST_PLATFORM)/effects3d/screenshot.png 24 0.5 $(BUILD)/$(TEST_PLATFORM)/effects3d/diff.png

# SkinnedEffect against MonoGame, frame 10.
skinned3d:
	$(MAKE) game GAME=skinned3d
	MGRT_FRAMES=10 MGRT_SCREENSHOT=$(BUILD)/$(TEST_PLATFORM)/skinned3d/screenshot.png ./$(BUILD)/$(TEST_PLATFORM)/skinned3d/skinned3d
	python3 tests/compare_png.py tests/expected/skinned3d-10.png $(BUILD)/$(TEST_PLATFORM)/skinned3d/screenshot.png 24 0.5 $(BUILD)/$(TEST_PLATFORM)/skinned3d/diff.png

# A skinned model through a game's own content processor (XNA's SkinnedModelProcessor), its
# SkinningData read from the model's Tag (XNB, readers made by mgrtlink), animated, frame 40.
skinnedmodel:
	$(MAKE) game GAME=skinnedmodel
	MGRT_DATA=$(BUILD)/$(TEST_PLATFORM)/skinnedmodel/data MGRT_FRAMES=40 MGRT_SCREENSHOT=$(BUILD)/$(TEST_PLATFORM)/skinnedmodel/screenshot.png ./$(BUILD)/$(TEST_PLATFORM)/skinnedmodel/skinnedmodel
	python3 tests/compare_png.py tests/expected/skinnedmodel-40.png $(BUILD)/$(TEST_PLATFORM)/skinnedmodel/screenshot.png 24 0.5 $(BUILD)/$(TEST_PLATFORM)/skinnedmodel/diff.png

# Content from a game's own importer, processor, writer and reader (with a texture it builds).
level:
	$(MAKE) game GAME=level
	MGRT_DATA=$(BUILD)/$(TEST_PLATFORM)/level/data MGRT_FRAMES=10 MGRT_SCREENSHOT=$(BUILD)/$(TEST_PLATFORM)/level/screenshot.png ./$(BUILD)/$(TEST_PLATFORM)/level/level
	python3 tests/compare_png.py tests/expected/level-10.png $(BUILD)/$(TEST_PLATFORM)/level/screenshot.png 24 0.5 $(BUILD)/$(TEST_PLATFORM)/level/diff.png

# EnvironmentMapEffect and TextureCube against MonoGame, frame 10.
envmap3d:
	$(MAKE) game GAME=envmap3d
	MGRT_DATA=$(BUILD)/$(TEST_PLATFORM)/envmap3d/data MGRT_FRAMES=10 MGRT_SCREENSHOT=$(BUILD)/$(TEST_PLATFORM)/envmap3d/screenshot.png ./$(BUILD)/$(TEST_PLATFORM)/envmap3d/envmap3d
	python3 tests/compare_png.py tests/expected/envmap3d-10.png $(BUILD)/$(TEST_PLATFORM)/envmap3d/screenshot.png 24 0.5 $(BUILD)/$(TEST_PLATFORM)/envmap3d/diff.png

scene3d:
	$(MAKE) game GAME=scene3d
	MGRT_DATA=$(BUILD)/$(TEST_PLATFORM)/scene3d/data MGRT_FRAMES=10 MGRT_SCREENSHOT=$(BUILD)/$(TEST_PLATFORM)/scene3d/screenshot.png ./$(BUILD)/$(TEST_PLATFORM)/scene3d/scene3d
	python3 tests/compare_png.py tests/expected/scene3d-10.png $(BUILD)/$(TEST_PLATFORM)/scene3d/screenshot.png 24 0.5 $(BUILD)/$(TEST_PLATFORM)/scene3d/diff.png

# Render targets, scissor, Clear in a viewport against real MonoGame, frame 10.
targets:
	$(MAKE) game GAME=targets
	MGRT_DATA=$(BUILD)/$(TEST_PLATFORM)/targets/data MGRT_FRAMES=10 MGRT_SCREENSHOT=$(BUILD)/$(TEST_PLATFORM)/targets/screenshot.png ./$(BUILD)/$(TEST_PLATFORM)/targets/targets
	python3 tests/compare_png.py tests/expected/targets-10.png $(BUILD)/$(TEST_PLATFORM)/targets/screenshot.png 24 0.5 $(BUILD)/$(TEST_PLATFORM)/targets/diff.png

# Conformance (milestone 4): the math types against real MonoGame 3.5 on .NET.
CONF := $(BUILD)/conformance/math
conformance:
	@test -f games/MonoGame_2DPlatformer/Libs/MonoGame.Framework.dll || { echo "MonoGame 3.5 missing: run games/fetch.sh"; exit 1; }
	$(DOTNET) build tests/conformance/MathTest -c Release -nologo -v q -p:Reference=MonoGame -o $(CONF)/reference
	$(DOTNET) $(CONF)/reference/MathTest.dll > $(CONF)/reference.txt
	$(MAKE) game GAME=mathtest
	./$(BUILD)/$(TEST_PLATFORM)/mathtest/mathtest > $(CONF)/translated.txt
	python3 tests/conformance/compare.py $(CONF)/reference.txt $(CONF)/translated.txt

# Saving (File, StreamWriter, BinaryReader/Writer, IsolatedStorage, XNA Storage): two runs on
# .NET with MonoGame 3.5 (the reference, in a scratch directory) and two translated (with a
# fresh save file); the outputs must be identical.
conformance-save:
	@test -f games/MonoGame_2DPlatformer/Libs/MonoGame.Framework.dll || { echo "MonoGame 3.5 missing: run games/fetch.sh"; exit 1; }
	$(DOTNET) build tests/conformance/SaveTest -c Release -nologo -v q -p:Reference=MonoGame -o $(CONF)/save-reference
	rm -rf $(CONF)/save-run && mkdir -p $(CONF)/save-run
	cd $(CONF)/save-run && $(DOTNET) ../save-reference/SaveTest.dll > ../save-reference.txt && $(DOTNET) ../save-reference/SaveTest.dll >> ../save-reference.txt
	$(MAKE) game GAME=savetest
	rm -f $(CONF)/save-translated.bin
	@# (the test has no content package: the runtime says so, which is not compared)
	MGRT_SAVE=$(CONF)/save-translated.bin ./$(BUILD)/$(TEST_PLATFORM)/savetest/savetest | grep -v '^mgrt: ' > $(CONF)/save-translated.txt
	MGRT_SAVE=$(CONF)/save-translated.bin ./$(BUILD)/$(TEST_PLATFORM)/savetest/savetest | grep -v '^mgrt: ' >> $(CONF)/save-translated.txt
	python3 tests/conformance/compare.py $(CONF)/save-reference.txt $(CONF)/save-translated.txt

# Audio (sizes, durations, argument checks, states, buffer queues, MediaQueue) against
# MonoGame 3.8.1 DesktopGL on .NET: MonoGame 3.5's audio needs OpenTK, which is not available.
# MGRT_NOAUDIO: the translated run must give the same answers without sound hardware.
conformance-audio:
	$(DOTNET) build tests/conformance/AudioTest -c Release -nologo -v q -p:Reference=MonoGame -o $(CONF)/audio-reference
	cd $(CONF)/audio-reference && $(DOTNET) AudioTest.dll 2>/dev/null > ../audio-reference.txt
	$(MAKE) game GAME=audiotest
	./$(BUILD)/$(TEST_PLATFORM)/audiotest/audiotest 2>/dev/null | grep -v '^mgrt: ' > $(CONF)/audio-translated.txt
	python3 tests/conformance/compare.py $(CONF)/audio-reference.txt $(CONF)/audio-translated.txt
	MGRT_NOAUDIO=1 ./$(BUILD)/$(TEST_PLATFORM)/audiotest/audiotest 2>/dev/null | grep -v '^mgrt: ' > $(CONF)/audio-silent.txt
	python3 tests/conformance/compare.py $(CONF)/audio-reference.txt $(CONF)/audio-silent.txt

# Mouse (scripted, in a window twice the back buffer's size: positions come back in back buffer
# pixels), SetPosition, pad capabilities and SetVibration without a pad.
input:
	$(MAKE) game GAME=input
	MGRT_FRAMES=60 MGRT_WINDOW=800x600 MGRT_MOUSE="5-9:10,20,0;10-12:10,20,1;13-14:399,299,4,240;40-59:-3,350,2" \
		./$(BUILD)/$(TEST_PLATFORM)/input/input 2>/dev/null | grep -v '^mgrt: ' > $(BUILD)/$(TEST_PLATFORM)/input/output.txt
	diff tests/smoke/InputGame/expected.txt $(BUILD)/$(TEST_PLATFORM)/input/output.txt && echo "input: ok"

# XACT with the Spacewar sample's project (xnapipe reads the .xap): cue states at fixed frames.
xact:
	$(MAKE) game GAME=xact
	MGRT_DATA=$(BUILD)/$(TEST_PLATFORM)/xact/data MGRT_FRAMES=150 ./$(BUILD)/$(TEST_PLATFORM)/xact/xact 2>/dev/null | grep '^xact:' > $(BUILD)/$(TEST_PLATFORM)/xact/output.txt
	diff tests/smoke/XactGame/expected.txt $(BUILD)/$(TEST_PLATFORM)/xact/output.txt && echo "xact: ok"
	MGRT_NOAUDIO=1 MGRT_DATA=$(BUILD)/$(TEST_PLATFORM)/xact/data MGRT_FRAMES=150 ./$(BUILD)/$(TEST_PLATFORM)/xact/xact 2>/dev/null | grep '^xact:' > $(BUILD)/$(TEST_PLATFORM)/xact/silent.txt
	diff tests/smoke/XactGame/expected.txt $(BUILD)/$(TEST_PLATFORM)/xact/silent.txt && echo "xact (no sound hardware): ok"

# The target games, unchanged (and the 640x480 variant), against real MonoGame.
games-test:
	TEST_PLATFORM=$(TEST_PLATFORM) sh tests/games_test.sh spaceinvaders:60 spaceinvaders:300 spaceinvaders640:60 spaceinvaders640:300 \
		platformer:10 platformer:300 \
		"platformer2d:150:20-22:4096;60-250:8;100-110:4096" \
		spacepatrol:60 spacepatrol:240

# The same tests on the web build, in headless Firefox (after `make test`, whose conformance
# references they compare with).
web-test:
	sh tests/web_test.sh $(WEB_TESTS)

test: poc smoke conformance conformance-save conformance-audio input xact sprites scene3d effects3d envmap3d skinned3d skinnedmodel level targets games-test scan

clean:
	rm -rf $(BUILD) poc/build
