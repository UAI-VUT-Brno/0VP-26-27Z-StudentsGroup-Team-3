"""Offline synthetic gate fixtures: no Git, GitHub, .NET or network execution."""

import tempfile
import unittest
from collections import Counter
from pathlib import Path
from unittest.mock import patch

import workflow_gate as g


class GateFixtures(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.run = self.root / "run"
        self.run.mkdir()
        (self.root / "docs").mkdir()
        (self.root / "docs/openapi.json").write_text("{}")
        self.head = "b" * 40
        self.m = {
            "run_id": "fresh",
            "base_sha": "a" * 40,
            "rules_sha": "rules",
            "issue_sha": "issue",
            "branch": "fix/t3-34-test",
            "base": "main",
            "criteria": {"AC1": "Original requirement", "AC2": "OpenAPI updated"},
        }
        (self.run / "docs.md").write_text(f"Status: done\nCandidate: {self.head}\n")
        (self.run / "baseline").mkdir()
        g.write(self.run / "baseline/verification.json", {"tests": {"total": 1}})
        self.folder = self.run / "attempt-1"
        self.folder.mkdir()
        (self.folder / "trx").mkdir()
        self.patch = patch.object(g, "ROOT", self.root)
        self.patch.start()
        self.addCleanup(self.patch.stop)
        self.identity = g.candidate_identity(self.run, self.m, "attempt-1", self.head)
        g.write(self.run / "candidate.json", self.identity)
        for name in ("sdk", "restore", "build", "test"):
            (self.folder / f"{name}.log").write_text("Synthetic fixture only\n")
        self.exits = {"sdk": 0, "restore": 0, "build": 0, "test": 0}
        g.write(self.folder / "exit-codes.json", self.exits)
        self.trx = self.folder / "trx/test.trx"
        self.trx.write_text(
            '<TestRun><Results><UnitTestResult testName="GeneratedOpenApi_MatchesCommittedSpecification" outcome="Passed"/></Results><ResultSummary outcome="Completed"><Counters total="1" executed="1" passed="1" failed="0" notExecuted="0"/></ResultSummary></TestRun>'
        )
        self.rows = [
            {"id": k, "text": v, "status": "covered", "evidence": ["Synthetic fixture"]}
            for k, v in self.m["criteria"].items()
        ]
        self.refresh()

    def refresh(self):
        report = {
            "identity": self.identity,
            "status": "passed",
            "exit_codes": self.exits,
            "tests": g.trx_totals([self.trx]),
            "warnings": dict(g.warning_counts((self.folder / "build.log").read_text())),
            "hashes": g.evidence_hashes(self.folder),
        }
        g.write(self.folder / "verification.json", report, False)
        g.write(
            self.folder / "coverage.json",
            {"identity": self.identity, "status": "passed", "criteria": self.rows},
            False,
        )
        g.write(
            self.folder / "review.json",
            {
                "identity": self.identity,
                "status": "done",
                "criteria": self.rows,
                "blocking_findings": [],
                "verification_sha": g.digest(self.folder / "verification.json"),
                "coverage_sha": g.digest(self.folder / "coverage.json"),
            },
            False,
        )

    def gate(self, head=None):
        with (
            patch.object(g, "manifest", return_value=self.m),
            patch.object(g, "clean_head", return_value=head or self.head),
            patch.object(g, "baseline_warnings", return_value=Counter()),
            patch.object(g, "git", return_value=""),
            patch.object(g, "check_candidate_scope"),
        ):
            return g.gate(self.run)

    def test_valid_fixture_passes(self):
        self.assertEqual(self.gate(), (self.m, self.identity))

    def test_original_criterion_omitted(self):
        self.rows.pop()
        self.refresh()
        with self.assertRaises(g.Blocked):
            self.gate()

    def test_changed_candidate(self):
        with self.assertRaises(g.Blocked):
            self.gate("c" * 40)

    def test_changed_openapi(self):
        (self.root / "docs/openapi.json").write_text('{"changed":true}')
        with self.assertRaises(g.Blocked):
            self.gate()

    def test_stale_attempt(self):
        (self.run / "attempt-2").mkdir()
        with self.assertRaises(g.Blocked):
            self.gate()

    def test_blocking_review(self):
        p = self.folder / "review.json"
        r = g.read(p)
        r["blocking_findings"] = ["Block"]
        g.write(p, r, False)
        with self.assertRaises(g.Blocked):
            self.gate()

    def test_missing_trx(self):
        self.trx.unlink()
        with self.assertRaises(g.Blocked):
            self.gate()

    def test_failed_or_skipped_trx(self):
        for outcome in ("Failed", "NotExecuted"):
            self.trx.write_text(
                f'<TestRun><Results><UnitTestResult outcome="{outcome}"/></Results><ResultSummary outcome="Completed"><Counters total="1" executed="1" passed="0" failed="1" notExecuted="0"/></ResultSummary></TestRun>'
            )
            with self.assertRaises(g.Blocked):
                g.trx_totals([self.trx])

    def test_new_warning_in_unchanged_file(self):
        (self.folder / "build.log").write_text(
            "Existing.cs(12,3): warning CS8602: Dereference of a possibly null reference.\n"
        )
        self.refresh()
        with self.assertRaises(g.Blocked):
            self.gate()

    def test_missing_exit_evidence(self):
        (self.folder / "exit-codes.json").unlink()
        with self.assertRaises(g.Blocked):
            self.gate()

    def test_review_predates_coverage(self):
        p = self.folder / "coverage.json"
        c = g.read(p)
        c["criteria"][0]["evidence"] = ["Edited evidence"]
        g.write(p, c, False)
        with self.assertRaises(g.Blocked):
            self.gate()

    def test_candidate_cannot_reduce_baseline_test_count(self):
        g.write(self.run / "baseline/verification.json", {"tests": {"total": 2}}, False)
        with self.assertRaises(g.Blocked):
            self.gate()

    def test_missing_contract_test(self):
        self.trx.write_text(
            self.trx.read_text().replace(
                "GeneratedOpenApi_MatchesCommittedSpecification", "SomeOtherTest"
            )
        )
        with self.assertRaises(g.Blocked):
            g.trx_totals([self.trx])

    def test_stage_path_policy(self):
        self.assertTrue(g.allowed_path("src/API/Controller.cs", "implement"))
        self.assertTrue(g.allowed_path("tests/Tests.cs", "repair"))
        self.assertTrue(g.allowed_path("docs/openapi.json", "document"))
        self.assertTrue(g.allowed_path("README.cs.md", "document"))
        for path, stage in [
            ("docs/openapi.json", "implement"),
            ("src/API/Controller.cs", "document"),
            ("tests/Tests.cs", "review"),
            ("README.md", "plan"),
            ("SOUL.md", "candidate"),
            (".github/workflows/ci.yml", "candidate"),
            (".claude/agents/csharp-reviewer.md", "candidate"),
            ("scripts/workflow_gate.py", "candidate"),
            ("docs/benchmark/evidence/run.log", "candidate"),
            ("docs/Benchmark/evidence/run.log", "candidate"),
            ("docs/issue-to-pr/evidence/demo.log", "candidate"),
            ("src/.gitignore", "candidate"),
            ("docs/../SOUL.md", "candidate"),
        ]:
            with self.subTest(path=path, stage=stage):
                self.assertFalse(g.allowed_path(path, stage))

    def test_raw_diff_blocks_protected_paths_and_symlinks(self):
        g.validate_raw_diff("", "candidate")
        g.validate_raw_diff(
            ":100644 100644 aaaaaaa bbbbbbb M\0src/File.cs\0", "implement"
        )
        for raw in [
            ":100644 100644 aaaaaaa bbbbbbb M\0SOUL.md\0",
            ":000000 120000 0000000 bbbbbbb A\0docs/link\0",
            ":000000 160000 0000000 bbbbbbb A\0src/submodule\0",
            ":100644 100644 aaaaaaa bbbbbbb U\0src/File.cs\0",
            "invalid diff",
        ]:
            with self.subTest(raw=raw), self.assertRaises(g.Blocked):
                g.validate_raw_diff(raw, "candidate")

    def test_gate_checks_candidate_scope(self):
        with (
            patch.object(g, "manifest", return_value=self.m),
            patch.object(g, "clean_head", return_value=self.head),
            patch.object(
                g, "check_candidate_scope", side_effect=g.Blocked("Protected path")
            ),
            self.assertRaises(g.Blocked),
        ):
            g.gate(self.run)

    def test_foreign_pr(self):
        pr = {
            "state": "OPEN",
            "isCrossRepository": False,
            "baseRefName": "main",
            "headRefName": self.m["branch"],
            "headRefOid": self.head,
            "headRepositoryOwner": {"login": g.REPO.split("/")[0]},
            "headRepository": {"name": g.REPO.split("/")[1]},
            "url": f"https://github.com/{g.REPO}/pull/1",
        }
        g.validate_pr(pr, self.m, self.head)
        for k, v in [
            ("isCrossRepository", True),
            ("state", "CLOSED"),
            ("baseRefName", "other"),
            ("headRefOid", "wrong"),
            ("headRepositoryOwner", {"login": "fork"}),
        ]:
            with self.assertRaises(g.Blocked):
                g.validate_pr({**pr, k: v}, self.m, self.head)

    def test_trusted_remote(self):
        self.assertEqual(
            g.normalized_remote(f"https://github.com/{g.REPO}.git"), g.REPO.casefold()
        )
        self.assertIsNone(g.normalized_remote(f"https://evil.example/{g.REPO}"))


if __name__ == "__main__":
    unittest.main()
