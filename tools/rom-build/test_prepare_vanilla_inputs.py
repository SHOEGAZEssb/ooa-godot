"""Tests for the pinned vanilla input-copy batching, using synthetic files."""
import importlib.util
import tempfile
import hashlib
import subprocess
import sys
import unittest
from pathlib import Path
from unittest.mock import patch

spec = importlib.util.spec_from_file_location(
    "prepare", Path(__file__).with_name("prepare-vanilla-inputs.py")
)
prepare = importlib.util.module_from_spec(spec)
spec.loader.exec_module(prepare)


class PrepareVanillaInputsTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.root = Path(self.temporary.name)

    def put(self, relative, data=b"fixture"):
        path = self.root / "precompressed" / relative
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)

    def fixture(self):
        self.put("gfx_compressible/common/nested/shared.cmp", b"common")
        for game in ("ages", "seasons"):
            self.put(f"gfx_compressible/{game}/{game}.cmp", game.encode())
            self.put(f"rooms/{game}/room00.cmp", b"room")
            self.put(f"rooms/{game}/generated.cmp", b"excluded")
            self.put(f"tileset_layouts/{game}/tiles.cmp", b"tiles")
            self.put(f"tileset_layouts/{game}/dictionary.bin", b"dictionary")
            self.put(f"text/{game}/textData.s", b"data")
            self.put(f"text/{game}/textDefines.s", b"defines")

    def test_exact_game_inputs(self):
        self.fixture()
        for game in ("ages", "seasons"):
            with self.subTest(game=game):
                prepare.prepare(self.root, game)
                output = self.root / f"build_{game}_v"
                expected = {
                    "gfx/shared.cmp": b"common",
                    f"gfx/{game}.cmp": game.encode(),
                    "rooms/room00.cmp": b"room",
                    "tileset_layouts/tiles.cmp": b"tiles",
                    "tileset_layouts/dictionary.bin": b"dictionary",
                    "textData.s": b"data",
                    "textDefines.s": b"defines",
                }
                actual = {
                    path.relative_to(output).as_posix(): path.read_bytes()
                    for path in output.rglob("*")
                    if path.is_file()
                }
                self.assertEqual(expected, actual)
                with self.assertRaisesRegex(ValueError, "fresh vanilla build"):
                    prepare.prepare(self.root, game)

    def test_batch_runs_exact_upstream_small_room_cli(self):
        # Exercise the batch's CLI isolation using independently generated
        # fixture code. Actual upstream compatibility is gated by the pinned
        # contract and the full ROM checksum in build.sh.
        sources = {
            "Makefile": "# fixture\n",
            "tools/common.py": "def compress(data): return data[::-1]\n",
            "tools/build/compressRoomLayout.py": (
                "import os, sys\n"
                "sys.path.append(os.path.dirname(__file__) + '/..')\n"
                "from common import compress\n"
                "assert 'layoutFile' not in globals()\n"
                "layoutFile = open(sys.argv[1], 'rb')\n"
                "outFile = open(sys.argv[2], 'wb')\n"
                "outFile.write(b'X' + compress(layoutFile.read()))\n"
                "outFile.close()\n"
            ),
        }
        contract = {}
        for relative, content in sources.items():
            target = self.root / relative
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_text(content)
            contract[relative] = hashlib.sha256(target.read_bytes()).hexdigest()
        patcher = patch.object(prepare, "SMALL_ROOM_CONTRACT", contract)
        patcher.start()
        self.addCleanup(patcher.stop)
        for game in ("ages", "seasons"):
            inputs = self.root / "rooms" / game / "small"
            inputs.mkdir(parents=True)
            dest = self.root / f"build_{game}_v" / "rooms"
            dest.mkdir(parents=True)
            cases = [bytes(80), bytes(range(80)), bytes([3, 5, 3, 7] * 20)]
            for index, data in enumerate(cases):
                (inputs / f"room{index:04x}.bin").write_bytes(data)
            # A staged precompressed input overrides the generic small-room
            # rule and must not be overwritten by the batch.
            (dest / "room0000.cmp").write_bytes(b"precompressed")
            saved_argv, saved_path = sys.argv, sys.path[:]
            prepare.prepare_small_room_layouts(self.root, game)
            self.assertIs(sys.argv, saved_argv)
            self.assertEqual(sys.path, saved_path)
            self.assertEqual((dest / "room0000.cmp").read_bytes(), b"precompressed")
            for index in (1, 2):
                filename = f"room{index:04x}"
                expected = self.root / f"expected-{game}-{filename}.cmp"
                subprocess.run([sys.executable, str(self.root / "tools/build/compressRoomLayout.py"),
                                str(inputs / f"{filename}.bin"), str(expected)], check=True)
                self.assertEqual((dest / f"{filename}.cmp").read_bytes(), expected.read_bytes())
        (self.root / "tools/common.py").write_text("# changed")
        with self.assertRaisesRegex(ValueError, "unsupported pinned small-room compressor"):
            prepare.prepare_small_room_layouts(self.root, "ages")

    def test_reject_duplicate_flattened_graphics(self):
        self.fixture()
        self.put("gfx_compressible/ages/shared.cmp")
        with self.assertRaisesRegex(ValueError, "ambiguous"):
            prepare.prepare(self.root, "ages")
        self.assertFalse((self.root / "build_ages_v").exists())

    def test_reject_missing_required_input_before_writing(self):
        self.fixture()
        (self.root / "precompressed/text/ages/textData.s").unlink()
        with self.assertRaisesRegex(ValueError, "missing vanilla input"):
            prepare.prepare(self.root, "ages")
        self.assertFalse((self.root / "build_ages_v").exists())


if __name__ == "__main__":
    unittest.main()
