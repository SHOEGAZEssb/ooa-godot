"""Generate ordinary combat artwork for a clean play-asset directory."""

import argparse
from pathlib import Path
import subprocess
import sys


SHARED_VERIFIERS = (
    "verify_ground_octoroks",
    "verify_wooden_shield",
    "verify_blade_traps",
    "verify_spiked_beetles",
    "verify_pols_voice",
)


def capture(game: str, rom: Path, assets: Path) -> None:
    tools = Path(__file__).resolve().parent
    assets.mkdir(parents=True, exist_ok=True)

    def run(script: str, *args: str | Path) -> None:
        subprocess.run([sys.executable, str(tools / f"{script}.py"), *map(str, args)], check=True)

    for verifier in SHARED_VERIFIERS:
        run(verifier, game, rom, "--art-directory", assets)
    run("capture_sword_moblins", game, rom, assets)

    if game == "ages":
        run("capture_sword_moblins", game, rom, assets, "--red")
        run("capture_tektites", rom, assets)
        run("capture_moldorm", rom, "--art", assets)
    else:
        run("capture_temple_enemy", rom, assets)
        run("verify_random_stalfos", rom, "--art", assets / "seasons-stalfos.orsa")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=("ages", "seasons"))
    parser.add_argument("rom", type=Path)
    parser.add_argument("assets", type=Path)
    args = parser.parse_args()
    capture(args.game, args.rom, args.assets)
