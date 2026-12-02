# Milestone 1 proof of concept: C# -> Roslyn -> IL2C -> C -> gcc (PC) / kos-cc (Dreamcast).
#
#   make -C poc                                 # PC build of the PoC, then run it
#   make -C poc APP=features                    # language feature checks
#   make -C poc PLATFORM=dreamcast [APP=...]    # Dreamcast ELF (needs KOS environment)

ROOT      := $(abspath ..)
PLATFORM  ?= pc
DOTNET    ?= $(shell command -v dotnet 2>/dev/null || echo $(HOME)/.dotnet/dotnet)

IL2C_DLL  := $(ROOT)/build/tools/il2c/il2c.dll
XRLINK    := $(ROOT)/build/tools/mgrtlink/mgrtlink.dll
BCL_DLL   := $(ROOT)/build/framework/bcl/Mgrt.Bcl.dll
IL2C_RT   := $(ROOT)/runtime/third_party/il2c
APP       ?= poc
ifeq ($(APP),features)
  SRC_DIR := features
  ASM     := Features
else
  SRC_DIR := .
  ASM     := Poc
endif
CSPROJ    := $(SRC_DIR)/cs/$(ASM).csproj
APP_DLL   := $(SRC_DIR)/cs/bin/Release/net8.0/$(ASM).dll
APP_MAIN  := $(SRC_DIR)/c/$(APP)_main.c
LINKED    := build/$(APP)/linked/$(ASM).dll
GEN       := build/$(APP)/gen
OUT       := build/$(APP)/$(PLATFORM)

RT_SRCS   := $(shell find $(IL2C_RT)/src -name '*.c' -not -path '*/Platform/efi/*')
CFLAGS    := -std=gnu99 -Werror=implicit-function-declaration -I$(IL2C_RT)/include -I$(IL2C_RT)/src -I$(GEN)/include -I$(GEN)/src

ifeq ($(PLATFORM),dreamcast)
  ifndef KOS_BASE
    $(error KOS environment missing: source /opt/toolchains/dc/kos/environ.sh)
  endif
  CC      := kos-cc
  CFLAGS  += -O2 -DIL2C_RETRO
  LIBS    := -lm
  TARGET  := $(OUT)/$(APP).elf
else
  CC      ?= gcc
  CFLAGS  += -O1 -g -w
  LIBS    := -lm -lpthread -ldl
  TARGET  := $(OUT)/$(APP)
endif

.PHONY: all clean il2c mgrtlink bcl reference

all: $(TARGET)
ifeq ($(PLATFORM),pc)
	@./$(TARGET)
endif

il2c: $(IL2C_DLL)
$(IL2C_DLL): $(shell find $(ROOT)/tools/translator/il2c -name '*.cs' -o -name '*.csproj')
	$(DOTNET) build $(ROOT)/tools/translator/il2c/IL2C.Build/IL2C.Build.csproj -c Release -o $(dir $@) -nologo -v q
	@touch $@   # dotnet leaves the file untouched when only a dependency changed

mgrtlink: $(XRLINK)
$(XRLINK): $(wildcard $(ROOT)/tools/translator/mgrtlink/*.cs $(ROOT)/tools/translator/mgrtlink/*.csproj)
	$(DOTNET) build $(ROOT)/tools/translator/mgrtlink/mgrtlink.csproj -c Release -o $(dir $@) -nologo -v q
	@touch $@   # dotnet leaves the file untouched when only a dependency changed

bcl: $(BCL_DLL)
$(BCL_DLL): $(shell find $(ROOT)/framework/bcl -name '*.cs' -o -name '*.csproj' | grep -v /obj/)
	$(DOTNET) build $(ROOT)/framework/bcl/Mgrt.Bcl.csproj -c Release -o $(dir $@) -nologo -v q
	@touch $@   # dotnet leaves the file untouched when only a dependency changed

# The same program under real .NET (checks print from managed code), as the reference.
reference:
	$(DOTNET) build $(CSPROJ) -c Debug -nologo -v q -p:DefineConstants=REFERENCE -o build/$(APP)/reference
	$(DOTNET) build/$(APP)/reference/$(ASM).dll

$(APP_DLL): $(SRC_DIR)/cs/Program.cs $(CSPROJ)
	$(DOTNET) build $(CSPROJ) -c Release -nologo -v q

# IL-to-IL passes before IL2C: link in the used parts of the mini BCL, monomorphize generics.
$(LINKED): $(APP_DLL) $(XRLINK) $(BCL_DLL)
	$(DOTNET) $(XRLINK) $(APP_DLL) $@ --bcl $(BCL_DLL)

$(GEN)/src/$(ASM)_bundle.c: $(LINKED) $(IL2C_DLL)
	rm -rf $(GEN)
	DOTNET_ROLL_FORWARD=Major $(DOTNET) $(IL2C_DLL) --mode=translation --debug=none --bundler=true $(GEN) $(LINKED)

$(TARGET): $(GEN)/src/$(ASM)_bundle.c $(APP_MAIN) $(RT_SRCS)
	@mkdir -p $(OUT)
	@echo "  CC      $@"
	@$(CC) $(CFLAGS) $(RT_SRCS) $(GEN)/src/$(ASM)_bundle.c $(APP_MAIN) -o $@ $(LIBS)

clean:
	rm -rf build cs/bin cs/obj features/build features/cs/bin features/cs/obj
