import importlib.util
import json
from pathlib import Path
import tempfile
import unittest

spec = importlib.util.spec_from_file_location("importer_cache", Path(__file__).with_name("importer-code-cache.py"))
cache = importlib.util.module_from_spec(spec)
spec.loader.exec_module(cache)


class ImporterCodeCacheTest(unittest.TestCase):
    def test_exact_evaluated_linked_inputs_and_build_environment(self):
        with tempfile.TemporaryDirectory() as work:
            root = Path(work)
            tracked = [str(cache.PROJECT), "tools/OracleImporter/Importer.cs", "linked/Format.cs",
                       "src/Unrelated.cs", "Directory.Build.targets", "tools/import_oracles.ps1"]
            for name in tracked:
                path = root / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text(name)
            items = {"Compile": [{"FullPath": str(root / name)} for name in tracked[1:3]], "EmbeddedResource": []}
            config = {"sdk": "10.0.405", "image": "a", "analyzer": "abc"}
            key = cache.fingerprint(root, items, tracked, config)
            (root / "src/Unrelated.cs").write_text("changed unrelated gameplay")
            self.assertEqual(cache.fingerprint(root, items, tracked, config), key)
            (root / "linked/Format.cs").write_text("changed evaluated linked source")
            self.assertNotEqual(cache.fingerprint(root, items, tracked, config), key)
            (root / "linked/Format.cs").write_text("linked/Format.cs")
            self.assertNotEqual(cache.fingerprint(root, items, tracked, config | {"sdk": "10.0.406"}), key)
            self.assertNotEqual(cache.fingerprint(root, items, tracked, config | {"analyzer": "def"}), key)
            (root / "Directory.Build.targets").write_text("changed metadata")
            self.assertNotEqual(cache.fingerprint(root, items, tracked, config), key)
            with self.assertRaisesRegex(ValueError, "untracked"):
                cache.fingerprint(root, items | {"Compile": [{"FullPath": str(root / "new.cs")}]}, tracked, config)
            with self.assertRaisesRegex(ValueError, "unsupported"):
                cache.fingerprint(root, items | {"ProjectReference": [{}]}, tracked, config)

    def test_verified_bundle_only_installs_allowlisted_files(self):
        with tempfile.TemporaryDirectory() as work:
            root = Path(work)
            source, target, entry = root / "source", root / "target", root / "entry"
            (source / cache.OUTPUT).mkdir(parents=True)
            for name in cache.FILES:
                (source / cache.OUTPUT / name).write_bytes(name.encode())
            (source / cache.OUTPUT / "excluded.bin").write_bytes(b"not a compiled output")
            key, commit = "1" * 64, "2" * 40
            cache.store(source, entry, key, commit)
            self.assertEqual(sorted(p.name for p in entry.iterdir()), sorted((*cache.FILES, "manifest.json")))
            self.assertEqual(cache.restore(target, entry, key), commit)
            for name in cache.FILES:
                self.assertEqual((target / cache.OUTPUT / name).read_bytes(), name.encode())
            with self.assertRaisesRegex(ValueError, "identity"):
                cache.restore(root / "wrong", entry, "3" * 64)
            self.assertFalse((root / "wrong").exists())
            (entry / cache.FILES[-1]).write_bytes(b"changed")
            with self.assertRaisesRegex(ValueError, "corruption"):
                cache.restore(root / "wrong", entry, key)
            self.assertFalse((root / "wrong").exists())
