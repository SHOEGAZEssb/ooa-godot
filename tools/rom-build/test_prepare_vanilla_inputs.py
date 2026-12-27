"""Tests for the pinned vanilla input-copy batching, using synthetic files."""
import importlib.util
import tempfile
import unittest
from pathlib import Path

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
