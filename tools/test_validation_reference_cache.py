import importlib.util
import tempfile
import unittest
from pathlib import Path

spec = importlib.util.spec_from_file_location('reference_cache', Path(__file__).with_name('validation-reference-cache.py'))
cache = importlib.util.module_from_spec(spec)
spec.loader.exec_module(cache)


class ReferenceCacheTest(unittest.TestCase):
    def tree(self, change=None):
        files = {**cache.CONTRACT, b'src/Engine.cs': b'a'*40, b'validation/Test.cs': b'a'*40,
                 b'src/.editorconfig': b'a'*40, b'validation/Config.props': b'a'*40,
                 b'tools/tas_replay/compare.py': b'a'*40, b'project.godot': b'a'*40}
        if change:
            files[change] = b'b'*40
        return b''.join(b'100644 blob '+sha+b'\t'+path+b'\0' for path,sha in sorted(files.items()))

    def test_only_game_implementation_and_standalone_tas_excluded(self):
        expected = cache.source_tree(self.tree())[0]
        for path in (b'src/Engine.cs', b'tools/tas_replay/compare.py'):
            self.assertEqual(expected, cache.source_tree(self.tree(path))[0])
        for path in (b'validation/Test.cs', b'src/.editorconfig', b'validation/Config.props', b'project.godot'):
            self.assertNotEqual(expected, cache.source_tree(self.tree(path))[0])
        for path in cache.CONTRACT:
            with self.assertRaisesRegex(ValueError,'contract changed'):
                cache.source_tree(self.tree(path))

    def test_new_build_imports_make_cache_unavailable(self):
        for path in (b'Directory.Build.props', b'validation/Directory.Build.targets', b'validation/Nested/Directory.Packages.props'):
            with self.assertRaisesRegex(ValueError, 'unreviewed validation build input'):
                cache.source_tree(self.tree() + b'100644 blob ' + b'1'*40 + b'\t' + path + b'\0')

    def test_cache_restore_proves_exact_reference_and_each_validation_output(self):
        with tempfile.TemporaryDirectory() as d:
            root = Path(d)/'root'; cache_dir = Path(d)/'cache'; restored = Path(d)/'restore'
            for path in (root, restored):
                (path/cache.REFERENCE).parent.mkdir(parents=True)
                (path/cache.REFERENCE).write_bytes(b'reference')
            (root/cache.OUTPUT).mkdir(parents=True)
            for name in cache.FILES:
                (root/cache.OUTPUT/name).write_bytes(name.encode())
            identity = ('1'*64,'2'*64,cache.digest(root/cache.REFERENCE)); commit='3'*40
            cache.store(root,cache_dir,identity,commit)
            self.assertEqual(cache.restore(restored,cache_dir,identity),commit)
            for name in cache.FILES:
                self.assertEqual((restored/cache.OUTPUT/name).read_bytes(),name.encode())
            with self.assertRaisesRegex(ValueError,'identity mismatch'):
                cache.restore(restored,cache_dir,('4'*64,*identity[1:]))
            (restored/cache.REFERENCE).write_bytes(b'changed reference')
            with self.assertRaisesRegex(ValueError,'current reference assembly changed'):
                cache.restore(restored,cache_dir,identity)
            (restored/cache.REFERENCE).write_bytes(b'reference')
            (cache_dir/cache.FILES[0]).write_bytes(b'corrupt')
            with self.assertRaisesRegex(ValueError,'cache corruption'):
                cache.restore(restored,cache_dir,identity)
            self.assertEqual((restored/cache.OUTPUT/cache.FILES[0]).read_bytes(),cache.FILES[0].encode())

if __name__ == '__main__':
    unittest.main()
