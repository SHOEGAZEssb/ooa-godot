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

    def uploaded_job(self):
        names = ["Set up job", "Verify the cached warnings-as-errors build",
                 "Build or verify validation assembly",
                 "Test code-only bundle integrity and independent setup",
                 "Stage code-only bundle", "Upload code-only build"]
        steps = [{"name": name, "number": i, "status": "completed", "conclusion": "success"}
                 for i, name in enumerate(names, 1)]
        steps[1]["conclusion"] = "skipped"
        steps.append({"name": "Save exact compiler outputs", "number": 7,
                      "status": "in_progress", "conclusion": None})
        return self.job("in_progress", None) | {"steps": steps}

    def test_current_verified_upload_releases_gameplay_before_cache_save(self):
        job = self.uploaded_job()
        self.assertEqual(self.select([job], [self.artifact(1)]), "validation-code-123-1")
        self.assertEqual(self.select([job], [self.artifact(1), self.artifact(2)], 2),
                         "validation-code-123-2")
        self.assertIsNone(self.select([job], [self.artifact(1)], 2))
        self.assertIsNone(self.select([job], [self.artifact(1, True)]))
        self.assertIsNone(self.select([job], [self.artifact(1, commit="b" * 40)]))
        self.assertIsNone(self.select([job], [{"name": "validation-code-123-1", "expired": False}]))
        with self.assertRaisesRegex(ValueError, "did not succeed"):
            self.select([job | {"status": "completed", "conclusion": "failure"}], [self.artifact(1)])

    def test_early_release_rejects_missing_incomplete_or_unsuccessful_steps(self):
        for index in (3, 4, 5):
            for conclusion in ("skipped", "failure", "cancelled", None):
                job = self.uploaded_job()
                job["steps"][index]["conclusion"] = conclusion
                self.assertIsNone(self.select([job], [self.artifact(1)]))
        for index in range(6):
            job = self.uploaded_job()
            job["steps"][index]["status"] = "in_progress"
            self.assertIsNone(self.select([job], [self.artifact(1)]))
            job = self.uploaded_job()
            del job["steps"][index]
            self.assertIsNone(self.select([job], [self.artifact(1)]))
        job = self.uploaded_job()
        job["steps"].append(job["steps"][5].copy())
        self.assertIsNone(self.select([job], [self.artifact(1)]))
        job = self.uploaded_job()
        job["steps"][2]["conclusion"] = "failure"
        self.assertIsNone(self.select([job], [self.artifact(1)]))
        job["steps"][2]["conclusion"] = "skipped"
        self.assertIsNone(self.select([job], [self.artifact(1)]))
        job["steps"][1]["conclusion"] = "success"
        self.assertEqual(self.select([job], [self.artifact(1)]), "validation-code-123-1")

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
