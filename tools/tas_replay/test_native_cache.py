from argparse import Namespace
import ast
import json
from pathlib import Path
import tempfile
import unittest

import native_cache as cache


class NativeReferenceCacheTest(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory()
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name)
        self.cache = self.root / "cache"
        self.tools = self.root / "tools"
        self.tools.mkdir()
        for name in cache.SOURCES:
            (self.tools / name).write_bytes(name.encode())
        self.args = Namespace(game="ages", frames=18000)
        for name in ("rom", "movie", "core", "bios"):
            path = self.root / name
            path.write_bytes(name.encode())
            setattr(self.args, name, path)
        self.reference = cache.identity(self.args, self.tools)
        self.original = self.root / "original"
        self.restored = self.root / "new"
        for name in cache.FILES:
            path = self.original / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(name.encode())

    def test_round_trip_preserves_every_byte_without_sharing_mutable_files(self):
        self.assertFalse(cache.restore(self.cache, self.reference, self.restored))
        cache.publish(self.cache, self.reference, self.original)
        self.assertTrue(cache.restore(self.cache, self.reference, self.restored))
        for name in cache.FILES:
            self.assertEqual((self.original / name).read_bytes(), (self.restored / name).read_bytes())
        (self.restored / cache.FILES[0]).write_bytes(b"changed")
        self.assertTrue(cache.restore(self.cache, self.reference, self.restored))
        self.assertEqual((self.original / cache.FILES[0]).read_bytes(), (self.restored / cache.FILES[0]).read_bytes())

    def test_changed_input_or_source_or_horizon_invalidates_reference(self):
        cache.publish(self.cache, self.reference, self.original)
        for name in ("rom", "movie", "core", "bios"):
            path = getattr(self.args, name)
            saved = path.read_bytes()
            path.write_bytes(saved + b"changed")
            self.assertFalse(cache.restore(self.cache, cache.identity(self.args, self.tools), self.restored))
            path.write_bytes(saved)
        for name in cache.SOURCES:
            path = self.tools / name
            saved = path.read_bytes()
            path.write_bytes(saved + b"changed")
            self.assertFalse(cache.restore(self.cache, cache.identity(self.args, self.tools), self.restored))
            path.write_bytes(saved)
        self.args.frames += 1
        self.assertFalse(cache.restore(self.cache, cache.identity(self.args, self.tools), self.restored))
        self.args.frames -= 1
        self.args.game = "seasons"
        self.assertFalse(cache.restore(self.cache, cache.identity(self.args, self.tools), self.restored))

    def test_comparison_only_source_changes_keep_exact_reference(self):
        cache.publish(self.cache, self.reference, self.original)
        for name in ("compare.py", "game_state.py", "slot_state.py", "ui_state.py"):
            (self.tools / name).write_bytes(b"first comparison implementation")
        self.assertEqual(cache.identity(self.args, self.tools), self.reference)
        for name in ("compare.py", "game_state.py", "slot_state.py", "ui_state.py"):
            (self.tools / name).write_bytes(b"changed comparison implementation")
            self.assertTrue(cache.restore(self.cache, cache.identity(self.args, self.tools), self.restored))

    def test_every_local_native_capture_import_is_in_the_reference_key(self):
        tools = Path(cache.__file__).resolve().parent
        pending, seen = ["native.py"], set()
        while pending:
            name = pending.pop()
            if name in seen:
                continue
            seen.add(name)
            self.assertIn(name, cache.SOURCES, f"Unhashed native capture input: {name}")
            for node in ast.walk(ast.parse((tools / name).read_text(encoding="utf-8"))):
                modules = ([node.module] if isinstance(node, ast.ImportFrom) else
                           [alias.name for alias in node.names] if isinstance(node, ast.Import) else [])
                for module in modules:
                    if module and (tools / (module + ".py")).is_file():
                        pending.append(module + ".py")
        self.assertTrue({"native_game_state.py", "native_ui_state.py", "native_slot_state.py", "timeline.py", "slot_transport.py"} <= seen)
        self.assertTrue(seen.isdisjoint({"compare.py", "game_state.py", "ui_state.py", "slot_state.py"}))

    def test_native_update_horizon_has_distinct_cache_identity(self):
        self.args.updates = self.args.frames
        logical = cache.identity(self.args, self.tools)
        self.assertNotEqual(logical, self.reference)
        self.args.frames = None
        self.assertEqual(logical, cache.identity(self.args, self.tools))
        self.args.updates += 1
        self.assertNotEqual(logical, cache.identity(self.args, self.tools))

    def test_corrupt_file_rejected(self):
        cache.publish(self.cache, self.reference, self.original)
        entry = cache.entry(self.cache, self.reference)
        (entry / cache.FILES[-1]).write_bytes(b"not the native plan")
        with self.assertRaisesRegex(ValueError, "SHA-256"):
            cache.restore(self.cache, self.reference, self.restored)

    def test_missing_manifest_entry_rejected(self):
        cache.publish(self.cache, self.reference, self.original)
        manifest = cache.entry(self.cache, self.reference) / "manifest.json"
        data = json.loads(manifest.read_text())
        data["files"].pop(cache.FILES[0])
        manifest.write_text(json.dumps(data))
        with self.assertRaisesRegex(ValueError, "identity or file set mismatch"):
            cache.restore(self.cache, self.reference, self.restored)

    def test_incomplete_capture_cannot_publish(self):
        (self.original / cache.FILES[-1]).unlink()
        with self.assertRaises(FileNotFoundError):
            cache.publish(self.cache, self.reference, self.original)
        self.assertFalse(cache.entry(self.cache, self.reference).exists())

if __name__ == "__main__":
    unittest.main()
