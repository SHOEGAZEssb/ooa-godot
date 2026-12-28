import io
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

from cold_pipeline import PlanTee, start_cold_pipeline


@unittest.skipUnless(os.name == "posix", "POSIX pipe transport")
class ColdPipelineTests(unittest.TestCase):
    def test_pipe_closed_early_keeps_complete_disk_plan(self):
        reader, writer = os.pipe()
        os.close(reader)
        disk = io.StringIO()
        with PlanTee(disk, writer) as tee:
            tee.write("0\t0\t1\t1\n" * 5000)
            tee.write("8\t8\t1\t0\n")
        self.assertEqual("0\t0\t1\t1\n" * 5000 + "8\t8\t1\t0\n", disk.getvalue())
        with self.assertRaises(OSError):
            os.fstat(writer)

    def test_pipe_transfers_exact_plan_and_leaves_clone_exit_status(self):
        with tempfile.TemporaryDirectory() as d:
            root = Path(d)
            plan = "0\t0\t1\t1\n" * 9000 + "8\t8\t1\t0\n"
            producer = (
                "import sys; sys.path.insert(0,sys.argv[1]); from cold_pipeline import PlanTee;"
                "file=open(sys.argv[2],'w',encoding='ascii');"
                "tee=PlanTee(file,int(sys.argv[-1]));"
                "tee.write('0\\t0\\t1\\t1\\n'*9000);"
                "tee.write('8\\t8\\t1\\t0\\n');tee.flush();tee.close();file.close()"
            )
            consumer = "import sys;from pathlib import Path;Path(sys.argv[1]).write_bytes(sys.stdin.buffer.read());sys.exit(3)"
            module_dir = str(Path(__file__).resolve().parent)
            with (root/"clone.log").open("w") as log:
                with start_cold_pipeline([sys.executable,"-c",producer,module_dir,str(root/"plan")],
                                         [sys.executable,"-c",consumer,str(root/"received")],os.environ,log,10) as (clone, _):
                    self.assertEqual(clone.wait(timeout=5), 3)
            self.assertEqual(plan, (root/"plan").read_text())
            self.assertEqual(plan.encode(), (root/"received").read_bytes())

    def test_native_error_kills_clone(self):
        with tempfile.TemporaryDirectory() as d, (Path(d)/"clone.log").open("w") as log:
            with self.assertRaises(subprocess.CalledProcessError):
                with start_cold_pipeline([sys.executable,"-c","import sys;sys.exit(7)"],
                                         [sys.executable,"-c","import time;time.sleep(60)"],
                                         os.environ,log,5):
                    self.fail("failed native capture cannot reach comparison")

    def test_native_timeout_never_yields_clone(self):
        with tempfile.TemporaryDirectory() as d, (Path(d)/"clone.log").open("w") as log:
            with self.assertRaises(subprocess.TimeoutExpired):
                with start_cold_pipeline([sys.executable,"-c","import time;time.sleep(60)"],
                                         [sys.executable,"-c","import time;time.sleep(60)"],
                                         os.environ,log,0.2):
                    self.fail("timed out native capture cannot reach comparison")
