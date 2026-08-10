# BioRand for RE4R - Archipelago fork

A fork of [BioRand for Resident Evil 4 Remake](https://github.com/biorand/re4r)
by Ted John, adding an Archipelago multiworld mode.

## What this adds

BioRand randomizes the items in Resident Evil 4 Remake. This fork adds an
**ap-mode** that takes item placements from an Archipelago manifest instead of
BioRand's own item pool: the multiworld's items are placed by explicit id, and
other players' items are reskinned as the Archipelago logo. It also adds CLI
exporters (map sections and item positions) and per-mode purity gates used by
the RE4R Archipelago launcher.

It is a build tool for the Resident Evil 4 Remake Archipelago project; players
do not run it directly.

## Credit and license

The base randomizer, and all credit for it, belongs to the upstream project by
Ted John. See the [upstream repository](https://github.com/biorand/re4r).

MIT licensed, Copyright (c) 2024 Ted John. See [LICENSE](LICENSE).
