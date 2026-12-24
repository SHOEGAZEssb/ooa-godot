import gzip
import json
import tempfile
import unittest
from pathlib import Path

from verify_media import verify_media


class MediaVerificationTest(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        base = Path(self.temp.name)
        self.strict, self.media = base / "strict", base / "media"
        self.strict.mkdir()
        self.media.mkdir()
        rows = [dict(frame=0, held=0, pressed=0, update_count=2),
                dict(frame=1, held=0, pressed=0, update_count=3)]
        (self.media / "clone.jsonl").write_text("".join(json.dumps(row) + "\n" for row in rows))
        self.rows = [dict(update=i, held=0, pressed=0,
                          state=dict(rng=i, object_slots={"enemy": [i]})) for i in range(4)]
        self.write(self.strict, self.rows)

    def tearDown(self):
        self.temp.cleanup()

    @staticmethod
    def write(directory, rows):
        with gzip.open(directory / "clone-updates.jsonl.gz", "wt") as output:
            for row in rows:
                output.write(json.dumps(row) + "\n")

    def clip(self):
        rows = json.loads(json.dumps(self.rows[:3]))
        rows[0]["state"]["object_slots"] = None
        return rows

    def test_exact_visible_window(self):
        self.write(self.media, self.clip())
        self.assertEqual(verify_media(self.strict, self.media, 1), 3)

    def test_prefix_rng_mismatch(self):
        rows = self.clip()
        rows[0]["state"]["rng"] = 9
        self.write(self.media, rows)
        with self.assertRaisesRegex(ValueError, "prefix state differs"):
            verify_media(self.strict, self.media, 1)

    def test_visible_slots_cannot_be_omitted(self):
        rows = self.clip()
        rows[1]["state"]["object_slots"] = None
        self.write(self.media, rows)
        with self.assertRaisesRegex(ValueError, "full media state differs"):
            verify_media(self.strict, self.media, 1)
        with self.assertRaisesRegex(ValueError, "first displayed update"):
            verify_media(self.strict, self.media, 2)

    def test_truncated_trace(self):
        self.write(self.media, self.clip()[:2])
        with self.assertRaisesRegex(ValueError, "last displayed"):
            verify_media(self.strict, self.media, 1)

if __name__ == "__main__":
    unittest.main()
