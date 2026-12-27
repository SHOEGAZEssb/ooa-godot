import io
import unittest

from timeline import Timeline, write_capture_plan


class TimelineTests(unittest.TestCase):
    def test_independent_lcd_sample_intervals(self):
        updates = [
            {"update": 0, "samples": 1, "held": 8, "pressed": 8},
            {"update": 1, "samples": 23, "held": 0, "pressed": 0},
            {"update": 2, "samples": 28, "held": 1, "pressed": 1},
        ]
        lcd = [{"samples": 10, "update_count": 1}, {"samples": 20, "update_count": 1, "raw_held": 2, "raw_pressed": 2},
               {"samples": 30, "update_count": 3}]
        output = io.StringIO()
        write_capture_plan(lcd, Timeline(iter(updates)), output)
        self.assertEqual("8\t8\t1\t1\n2\t2\t0\t1\n0\t0\t1\t0\n1\t1\t1\t1\n", output.getvalue())

    def test_movie_tail_updates_without_inventing_a_picture(self):
        updates = [{"update": 0, "samples": 1, "held": 0, "pressed": 0},
                   {"update": 1, "samples": 21, "held": 8, "pressed": 8}]
        output = io.StringIO()
        write_capture_plan([{"samples": 10, "update_count": 1}], Timeline(iter(updates)), output)
        self.assertEqual("0\t0\t1\t1\n8\t8\t1\t0\n", output.getvalue())

    def test_cannot_consume_future_update(self):
        update = {"update": 0, "samples": 11}
        with self.assertRaisesRegex(ValueError, "follows"):
            list(Timeline(iter([update])).advance_to(1, 10))

    def test_cannot_consume_missing_update(self):
        with self.assertRaisesRegex(ValueError, "Missing"):
            list(Timeline(iter([])).advance_to(1, 10))


if __name__ == "__main__":
    unittest.main()
