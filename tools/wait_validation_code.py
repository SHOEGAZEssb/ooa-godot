#!/usr/bin/env python3
"""Wait for the code-only build while gameplay runners prepare their inputs."""
from datetime import datetime
import json
import os
import re
import subprocess
import time
from pathlib import Path


BUILD_JOB = "Build game and validation with zero warnings"


def select_bundle(jobs, artifacts, run_id, attempt, commit):
    """Select the current compile result, or the successful prior retry artifact."""
    builds = [job for job in jobs if job["name"] == BUILD_JOB]
    if len(builds) > 1:
        raise ValueError("Current workflow attempt has multiple compilation jobs")
    inherited = False
    if builds:
        build = builds[0]
        if build.get("head_sha") != commit:
            raise ValueError("Compilation job belongs to another commit")
        if build["status"] != "completed":
            return None
        if build["conclusion"] != "success":
            raise ValueError(f"Compilation did not succeed: {build['conclusion']}")
        # GitHub copies successful jobs into a failed-job retry with a new
        # id and run_attempt, but retains their original execution timestamps.
        # A completed job whose execution ended before this record was created
        # cannot have produced a new attempt's artifact. Missing or invalid
        # timestamps deliberately leave the current-attempt requirement intact.
        if attempt > 1:
            try:
                created, started, completed = (datetime.fromisoformat(build[key]) for key in
                    ("created_at", "started_at", "completed_at"))
                inherited = started <= completed < created
            except (KeyError, TypeError, ValueError):
                pass
    elif attempt == 1:
        return None

    # On a failed-job retry, a successful compile may not run again. The
    # workflow run and commit remain identical; a fresh compile must win when
    # present in this attempt. The downloaded manifest checks the commit again.
    pattern = re.compile(rf"validation-code-{re.escape(run_id)}-(\d+)")
    candidates = []
    for artifact in artifacts:
        match = pattern.fullmatch(artifact["name"])
        if not match or artifact.get("expired") is not False:
            continue
        version = int(match[1])
        if builds and not inherited:
            if version != attempt:
                continue
        elif not 1 <= version <= (attempt if inherited else attempt - 1):
            continue
        reference = artifact.get("workflow_run") or {}
        if str(reference.get("id", run_id)) != run_id or reference.get("head_sha", commit) != commit:
            continue
        candidates.append((version, artifact["name"]))
    return max(candidates)[1] if candidates else None


def api_items(path, key):
    # Pagination must not silently hide a successful build or an older artifact.
    result = subprocess.run(
        ["gh", "api", "--paginate", "--slurp", path],
        check=True, stdout=subprocess.PIPE, text=True, timeout=30
    )
    return [item for page in json.loads(result.stdout) for item in page[key]]


def main():
    repository = os.environ["GITHUB_REPOSITORY"]
    run_id = os.environ["GITHUB_RUN_ID"]
    attempt = int(os.environ["GITHUB_RUN_ATTEMPT"])
    commit = os.environ["GITHUB_SHA"]
    output = Path(os.environ["GITHUB_OUTPUT"])
    prefix = f"repos/{repository}/actions/runs/{run_id}"
    deadline = time.monotonic() + 420
    api_errors = 0
    while time.monotonic() < deadline:
        try:
            jobs = api_items(f"{prefix}/attempts/{attempt}/jobs?per_page=100", "jobs")
            # A failed compile must stop immediately. While it runs there is
            # no reason to poll artifact listings too.
            builds = [job for job in jobs if job["name"] == BUILD_JOB]
            if builds and builds[0]["status"] != "completed":
                artifacts = []
            else:
                artifacts = api_items(f"{prefix}/artifacts?per_page=100", "artifacts")
            name = select_bundle(jobs, artifacts, run_id, attempt, commit)
            api_errors = 0
            if name is not None:
                with output.open("a", encoding="utf-8") as file:
                    file.write(f"name={name}\n")
                print(f"Verified compilation artifact is available: {name}")
                return
        except (subprocess.CalledProcessError, subprocess.TimeoutExpired) as error:
            api_errors += 1
            if api_errors >= 3:
                raise RuntimeError("Unable to read workflow build status after three attempts") from error
            print(f"Workflow status temporarily unavailable: {type(error).__name__}", flush=True)
        time.sleep(5)
    raise TimeoutError("Code bundle unavailable after seven minutes; rerun the compile job if its artifact expired")


if __name__ == "__main__":
    main()
