import importlib.util
from pathlib import Path
import unittest

spec = importlib.util.spec_from_file_location("validation_code_inputs", Path(__file__).with_name("validation-code-inputs.py"))
inputs = importlib.util.module_from_spec(spec)
spec.loader.exec_module(inputs)


class ValidationCodeInputsTest(unittest.TestCase):
    def test_only_standalone_tas_python_changes_are_excluded(self):
        paths = [b"src/Game.cs", b"validation/Test.cs", b"oracles.csproj", b"Directory.Build.targets",
                 b".editorconfig", b"project.godot", b"tools/OracleImporter/Definitions/CommandVocabulary.tsv",
                 b".github/workflows/validation.yml", b"external/oracles-disasm", b"tools/other.py",
                 b"tools/tas_replay/compare.py", b"tools/tas_replay/test_compare.py",
                 b"tools/tas_replay/new_build_input.cs"]
        config = {"runner_image": "one", "sdk": "10.0.405", "godot_archive": "abc"}
        def tree(change=None):
            return b"".join(b"100644 blob " + (b"b" if p == change else b"a") * 40 + b"\t" + p + b"\0" for p in paths)
        initial = inputs.fingerprint(tree(), config)
        for path in paths:
            with self.subTest(path=path):
                result = inputs.fingerprint(tree(path), config)
                self.assertEqual(result == initial, path in paths[10:12])
        self.assertNotEqual(inputs.fingerprint(tree(), config | {"sdk": "10.0.406"}), initial)
        self.assertNotEqual(inputs.fingerprint(tree(), config | {"runner_image": "two"}), initial)
        self.assertNotEqual(inputs.fingerprint(tree(), config | {"godot_archive": "def"}), initial)
        self.assertNotEqual(inputs.fingerprint(tree() + b"100644 blob " + b"a" * 40 + b"\tnew.cs\0", config), initial)
