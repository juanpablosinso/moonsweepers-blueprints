# Build the plugin and copy it into the game.
# Usage: make run GAME_DIR="C:/Program Files (x86)/Steam/steamapps/common/Moon Sweepers"
GAME_DIR ?= C:/Program Files (x86)/Steam/steamapps/common/Moon Sweepers
PROJECT = src/MoonsweepersBlueprints/MoonsweepersBlueprints.csproj
OUTPUT = src/MoonsweepersBlueprints/bin/Release/net6.0/MoonsweepersBlueprints.dll
PLUGIN_DIR = $(GAME_DIR)/BepInEx/plugins/MoonsweepersBlueprints

run:
	dotnet build "$(PROJECT)" -c Release -p:GameDir="$(GAME_DIR)"
	mkdir -p "$(PLUGIN_DIR)"
	cp "$(OUTPUT)" "$(PLUGIN_DIR)/"
	@echo "Installed to $(PLUGIN_DIR). Start the game."

.PHONY: run
