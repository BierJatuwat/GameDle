#!/usr/bin/env bash
# Reads changed file paths on stdin and prints the nodes they belong to, one per line.
while IFS= read -r path; do
  case "$path" in
    src/IdleRpg.Contracts/*|src/IdleRpg.Data/*|src/Shared/*|tests/Shared/*|tests/IdleRpg.Contracts.Tests/*) echo contracts ;;
    src/IdleRpg.Core/*|data/definitions/engine/*|data/balance/engine/*|tests/IdleRpg.Engine.Tests/*|docs/engine/*) echo engine ;;
    src/IdleRpg.Character/*|data/definitions/character/*|data/balance/character/*|tests/IdleRpg.Character.Tests/*|docs/character/*) echo character ;;
    src/IdleRpg.Items/*|data/definitions/items/*|data/balance/items/*) echo item ;;
    src/IdleRpg.Stages/*|data/definitions/stages/*|data/balance/stages/*|data/content/stages/*|tests/IdleRpg.Stages.Tests/*|docs/stages/*) echo stage ;;
    src/IdleRpg.Sim/*|data/balance/*|tests/IdleRpg.Balance.Tests/*|docs/balance/*) echo balance ;;
    src/IdleRpg.Web/*|tests/IdleRpg.Ui.Tests/*|client/*) echo ui ;;
  esac
done | sort -u
