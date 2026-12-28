import unittest

from wait_validation_code import BUILD_JOB, select_bundle


class TestValidationCodeSelection(unittest.TestCase):
    def setUp(self):
        self.commit = "a" * 40
        self.run_id = "123"

    def job(self, status="completed", conclusion="success", commit=None):
        return {"name": BUILD_JOB, "status": status, "conclusion": conclusion,
                "head_sha": commit or self.commit}

    def artifact(self, attempt, expired=False, run_id=None, commit=None):
        return {"name": f"validation-code-{run_id or self.run_id}-{attempt}",
                "expired": expired, "workflow_run": {
                    "id": int(run_id or self.run_id), "head_sha": commit or self.commit}}

    def select(self, jobs, artifacts, attempt=1):
        return select_bundle(jobs, artifacts, self.run_id, attempt, self.commit)

    def test_wait_for_current_build_even_if_old_artifact_exists(self):
        self.assertIsNone(self.select([self.job("in_progress", None)], [self.artifact(1)], 2))
        self.assertIsNone(self.select([self.job()], [self.artifact(1)], 2))
        self.assertEqual(self.select([self.job()], [self.artifact(1), self.artifact(2)], 2),
                         "validation-code-123-2")

    def test_github_copied_successful_job_uses_previous_artifact(self):
        copied = self.job() | {"run_attempt": 2, "created_at": "2026-12-28T04:01:16Z",
                               "started_at": "2026-12-28T03:55:34Z", "completed_at": "2026-12-28T03:58:18Z"}
        self.assertEqual(self.select([copied], [self.artifact(1)], 2), "validation-code-123-1")
        self.assertEqual(self.select([copied], [self.artifact(1), self.artifact(2)], 2), "validation-code-123-2")
        self.assertIsNone(self.select([copied], [self.artifact(1, True)], 2))
        self.assertIsNone(self.select([copied], [self.artifact(1, commit="b" * 40)], 2))
        fresh = copied | {"started_at": "2026-12-28T04:01:18Z", "completed_at": "2026-12-28T04:03:18Z"}
        self.assertIsNone(self.select([fresh], [self.artifact(1)], 2))
        invalid = copied | {"completed_at": "invalid"}
        self.assertIsNone(self.select([invalid], [self.artifact(1)], 2))

    def test_failed_cancelled_and_wrong_commit_compile_is_rejected(self):
        for conclusion in ("failure", "cancelled", "skipped"):
            with self.subTest(conclusion=conclusion), self.assertRaisesRegex(ValueError, "did not succeed"):
                self.select([self.job(conclusion=conclusion)], [self.artifact(1)])
        with self.assertRaisesRegex(ValueError, "another commit"):
            self.select([self.job(commit="b" * 40)], [self.artifact(1)])
        with self.assertRaisesRegex(ValueError, "multiple"):
            self.select([self.job(), self.job()], [self.artifact(1)])

    def test_retry_chooses_latest_unexpired_previous_attempt(self):
        self.assertEqual(self.select([], [self.artifact(1), self.artifact(2), self.artifact(3, True)], 4),
                         "validation-code-123-2")
        self.assertIsNone(self.select([], [self.artifact(1, True)], 2))
        self.assertIsNone(self.select([], [self.artifact(1)]))

    def test_unrelated_artifacts_never_match(self):
        unrelated = [
            {"name": "validation-results-1", "expired": False},
            self.artifact(1, run_id="321"),
            self.artifact(1, commit="b" * 40),
            self.artifact(1, expired=True),
            self.artifact(2),
        ]
        self.assertIsNone(self.select([self.job()], unrelated))


if __name__ == "__main__":
    unittest.main()
