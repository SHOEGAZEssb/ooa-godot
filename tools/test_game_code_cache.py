"""Exact game-only cache identity and file allowlist tests."""
import importlib.util
import tempfile
import unittest
from pathlib import Path

spec = importlib.util.spec_from_file_location("game_code_cache", Path(__file__).with_name("game-code-cache.py"))
cache = importlib.util.module_from_spec(spec)
spec.loader.exec_module(cache)


class GameCompilerCacheTest(unittest.TestCase):
    def tree(self, change=None, extra=()):
        paths = {**cache.CONTRACT, b"src/Game.cs": b"a" * 40,
                 b"validation/Test.cs": b"a" * 40, b"validation/Nested/Other.cs": b"a" * 40,
                 b"tools/tas_replay/compare.py": b"a" * 40,
                 b"tools/OracleImporter/Definitions/CommandVocabulary.tsv": b"a" * 40,
                 b"validation/Test.cs.uid": b"a" * 40, b".editorconfig": b"a" * 40,
                 b".github/workflows/validation.yml": b"a" * 40}
        paths.update(extra)
        if change:
            paths[change] = b"b" * 40
        return b"".join(b"100644 blob " + sha + b"\t" + path + b"\0" for path, sha in sorted(paths.items()))

    def test_only_audited_exclusions(self):
        config = {"sdk": "10.0.405", "runner": "one"}
        initial = cache.fingerprint(self.tree(), config)
        for path in (b"validation/Test.cs", b"validation/Nested/Other.cs", b"tools/tas_replay/compare.py"):
            self.assertEqual(cache.fingerprint(self.tree(path), config), initial)
        self.assertEqual(cache.fingerprint(self.tree(extra=((b"validation/New.cs", b"b" * 40),)), config), initial)
        for path in (b"src/Game.cs", b"validation/Test.cs.uid",
                     b"tools/OracleImporter/Definitions/CommandVocabulary.tsv", b".editorconfig", b".github/workflows/validation.yml"):
            self.assertNotEqual(cache.fingerprint(self.tree(path), config), initial)
        self.assertNotEqual(cache.fingerprint(self.tree(), config | {"sdk": "10.0.406"}), initial)
        for path in cache.CONTRACT:
            with self.assertRaisesRegex(ValueError, "contract changed"):
                cache.source_tree(self.tree(path))
        for path in cache.ROOT_BUILD_INPUTS:
            with self.assertRaisesRegex(ValueError, "unreviewed game build input"):
                cache.source_tree(self.tree(extra=((path, b"x" * 40),)))

    def test_only_verified_game_outputs_are_restored(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory) / "source"
            (root / cache.OUTPUT).mkdir(parents=True)
            for name in cache.FILES:
                target = cache.output_path(root, name)
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(name.encode())
            (root / cache.OUTPUT / "excluded.gbc").write_bytes(b"synthetic excluded")
            destination = Path(directory) / "cache"
            key, commit = "1" * 64, "2" * 40
            cache.store(root, destination, key, commit)
            self.assertEqual({p.name for p in destination.iterdir()}, set(cache.FILES) | {"manifest.json"})
            restored = Path(directory) / "restored"
            self.assertEqual(cache.restore(restored, destination, key), commit)
            for name in cache.FILES:
                self.assertEqual(cache.output_path(restored, name).read_bytes(), name.encode())
            self.assertEqual(cache.verify_installed(restored, destination, key), commit)
            (restored / cache.OUTPUT / "oracles.pdb").write_bytes(b"changed by validation build")
            with self.assertRaisesRegex(ValueError, "changed during validation build"):
                cache.verify_installed(restored, destination, key)
            (restored / cache.OUTPUT / "oracles.pdb").write_bytes(b"oracles.pdb")
            untrusted = Path(directory) / "untrusted"
            with self.assertRaisesRegex(ValueError, "identity"):
                cache.restore(untrusted, destination, "3" * 64)
            self.assertFalse(untrusted.exists())
            (destination / "oracles.dll").write_bytes(b"tampered")
            with self.assertRaisesRegex(ValueError, "corruption"):
                cache.restore(untrusted, destination, key)
            self.assertFalse(untrusted.exists())


if __name__ == "__main__":
    unittest.main()
