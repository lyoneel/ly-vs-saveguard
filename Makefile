# ly-saveguard: build, deploy and local-instance test targets
MOD_ID := lysaveguard
# Read from the mod's own metadata, so the release name the help text promises
# cannot drift behind the version the mod actually ships.
VERSION := $(shell sed -n 's/.*"version": *"\([^"]*\)".*/\1/p' $(MOD_ID)/modinfo.json)
# Pass the server under test. Example:
#   make link MODS_DIR=/path/to/dataPath/Mods DATA_PATH=/path/to/dataPath
MODS_DIR ?=
DATA_PATH ?=
SERVER := $(VINTAGE_STORY)/VintagestoryServer

.PHONY: help build clean test link unlink test-server

help:
	@echo "build       Run CakeBuild, output lands in Releases/$(MOD_ID) and Releases/$(MOD_ID)_$(VERSION).zip"
	@echo "clean       Remove bin, obj and Releases"
	@echo "test        Run the save policy checks (no game, no network)"
	@echo "link        Symlink Releases/$(MOD_ID) into MODS_DIR (pass MODS_DIR and DATA_PATH)"
	@echo "unlink      Remove that symlink"
	@echo "test-server Build, link, then boot the server at DATA_PATH from MODS_DIR, see docs/testing.md"

build:
	./build.sh

clean:
	rm -rf bin obj Releases $(MOD_ID)/bin $(MOD_ID)/obj tests/*/bin tests/*/obj

test:
	@test -n "$(VINTAGE_STORY)" || { echo "VINTAGE_STORY is not set"; exit 1; }
	dotnet run --project tests/SavePolicyTest

link:
	@test -n "$(MODS_DIR)" || { echo "MODS_DIR is not set"; exit 1; }
	@test -d Releases/$(MOD_ID) || { echo "no release yet, run make build first"; exit 1; }
	@mkdir -p "$(MODS_DIR)"
	ln -sfn "$(CURDIR)/Releases/$(MOD_ID)" "$(MODS_DIR)/$(MOD_ID)"

unlink:
	@test -n "$(MODS_DIR)" || { echo "MODS_DIR is not set"; exit 1; }
	rm -f "$(MODS_DIR)/$(MOD_ID)"

# The mod load path is MODS_DIR, never Releases: Releases holds both the mod folder and
# the versioned zip, and a load path that sees both warns that several mods share the mod
# id and then loads the zip, so the boot would test a stale copy instead of this build.
test-server: build link
	@test -n "$(VINTAGE_STORY)" || { echo "VINTAGE_STORY is not set"; exit 1; }
	@test -n "$(DATA_PATH)" || { echo "DATA_PATH is not set"; exit 1; }
	"$(SERVER)" --dataPath "$(DATA_PATH)" --addModPath "$(MODS_DIR)" --append
