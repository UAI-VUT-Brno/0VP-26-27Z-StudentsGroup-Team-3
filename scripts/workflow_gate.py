#!/usr/bin/env python3
"""Fail-closed evidence and publication gate for the existing issue-to-PR pack.

Python 3.10+ standard library only. Never invoke on untrusted workflow code.
"""

import argparse
import hashlib
import json
import os
import re
import subprocess
import sys
import uuid
import xml.etree.ElementTree as ET
from collections import Counter
from pathlib import Path, PurePosixPath

ROOT = Path(__file__).resolve().parents[1]
REPO = "UAI-VUT-Brno/0VP-26-27Z-StudentsGroup-Team-3"
ISSUE_FIELDS = "number,title,body,labels,state,url"
PR_FIELDS = "number,url,state,baseRefName,headRefName,headRefOid,isCrossRepository,headRepository,headRepositoryOwner"
AUDIT = [
    "-p:NuGetAudit=true",
    "-p:NuGetAuditMode=all",
    "-p:NuGetAuditLevel=low",
    "-warnaserror:NU1900,NU1901,NU1902,NU1903,NU1904,NU1905",
]


class Blocked(RuntimeError):
    pass


def require(condition, message):
    if not condition:
        raise Blocked(message)


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read(path):
    require(
        path.is_file() and not path.is_symlink(),
        f"Missing or unsafe artifact: {path.name}",
    )
    return json.loads(path.read_text(encoding="utf-8-sig"))


def write(path, data, exclusive=True):
    with path.open("x" if exclusive else "w", encoding="utf-8") as file:
        json.dump(data, file, indent=2, ensure_ascii=False)
        file.write("\n")


def command(*args, check=True, timeout=120):
    env = os.environ.copy()
    if args[0] == "dotnet":
        # Diagnostic parsing must not depend on the operator's display language.
        env.update(DOTNET_CLI_UI_LANGUAGE="en-US", VSLANG="1033")
    result = subprocess.run(
        args,
        cwd=ROOT,
        stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,
        text=True,
        encoding="utf-8",
        errors="replace",
        timeout=timeout,
        env=env,
        check=False,
    )
    if check:
        require(
            result.returncode == 0,
            f"Command failed: {args[0]} {args[1]} (exit {result.returncode})",
        )
    return result


def output(*args):
    return command(*args).stdout.strip()


def git(*args):
    return output("git", *args)


def gh(*args):
    return json.loads(output("gh", *args, "--repo", REPO))


def normalized_remote(url):
    match = re.fullmatch(
        r"(?:https://github\.com/|git@github\.com:|ssh://git@github\.com/)([\w.-]+/[\w.-]+?)(?:\.git)?/?",
        url.strip(),
        re.IGNORECASE,
    )
    return match.group(1).casefold() if match else None


def trusted_repo():
    for args in [
        ("remote", "get-url", "--all", "origin"),
        ("remote", "get-url", "--push", "--all", "origin"),
    ]:
        urls = git(*args).splitlines()
        require(
            len(urls) == 1 and normalized_remote(urls[0]) == REPO.casefold(),
            "Untrusted or ambiguous fetch/push repository",
        )
    require(
        json.loads(output("gh", "repo", "view", REPO, "--json", "nameWithOwner"))[
            "nameWithOwner"
        ].casefold()
        == REPO.casefold(),
        "Wrong GitHub repository",
    )


def remote_sha(branch):
    ref = f"refs/heads/{branch}"
    lines = git("ls-remote", "--heads", "origin", ref).splitlines()
    if not lines:
        return None
    require(len(lines) == 1 and lines[0].split()[1] == ref, "Ambiguous remote ref")
    return lines[0].split()[0]


def clean_head(branch):
    require(git("branch", "--show-current") == branch, "Wrong or detached branch")
    require(
        not git("status", "--porcelain", "--untracked-files=all"),
        "Candidate is not clean",
    )
    return git("rev-parse", "HEAD")


def allowed_path(path, stage):
    """Ordinary agent tasks may not modify workflow rules or historical evidence."""
    parts = PurePosixPath(path).parts
    if (
        not parts
        or path != PurePosixPath(path).as_posix()
        or any(part.startswith(".") for part in parts)
        or "\\" in path
        or ":" in path
    ):
        return False
    app = len(parts) > 1 and parts[0] in ("src", "tests")
    docs = path in ("README.md", "README.cs.md") or (
        len(parts) > 1
        and parts[0] == "docs"
        and not path.casefold().startswith(
            ("docs/benchmark/", "docs/issue-to-pr/evidence/")
        )
    )
    return (stage in ("candidate", "implement", "repair") and app) or (
        stage in ("candidate", "document") and docs
    )


def validate_raw_diff(raw, stage):
    # --raw -z --no-renames emits one metadata field and one path per change.
    fields = raw.split("\0")
    require(
        fields.pop() == "" and len(fields) % 2 == 0, "Malformed changed-path evidence"
    )
    for meta, path in zip(fields[::2], fields[1::2]):
        match = re.fullmatch(r":(\d{6}) (\d{6}) [0-9a-f]+ [0-9a-f]+ [ADMT]", meta)
        require(match is not None, "Unsupported changed-path evidence")
        require(allowed_path(path, stage), f"Out-of-scope {stage} change: {path}")
        require(
            all(mode in ("000000", "100644", "100755") for mode in match.groups()),
            f"Non-regular file change is not allowed: {path}",
        )


def validate_diff(stage, *refs):
    raw = command(
        "git", "diff", "--raw", "--no-renames", "--no-ext-diff", "-z", *refs, "--"
    ).stdout
    validate_raw_diff(raw, stage)


def check_candidate_scope(base, head):
    git("merge-base", "--is-ancestor", base, head)
    validate_diff("candidate", base, head)


def check_stage_scope(run, stage, start):
    """Check net committed, staged and unstaged changes since a stage checkpoint.

    This is a workflow acceptance check, not an operating-system sandbox.
    The orchestrator must capture start before invoking the agent.
    """
    m = manifest(run)
    require(
        re.fullmatch(r"[0-9a-f]{40}", start),
        "Stage checkpoint must be a full commit SHA",
    )
    require(git("branch", "--show-current") == m["branch"], "Wrong stage branch")
    head = git("rev-parse", "HEAD")
    if stage in ("plan", "review"):
        require(head == start, f"Read-only {stage} stage changed HEAD")
    git("merge-base", "--is-ancestor", m["base_sha"], start)
    git("merge-base", "--is-ancestor", start, head)
    validate_diff(stage, start, head)
    validate_diff(stage, "HEAD")
    validate_diff(stage, "--cached", "HEAD")
    raw = command("git", "ls-files", "--others", "--exclude-standard", "-z").stdout
    for path in filter(None, raw.split("\0")):
        require(
            allowed_path(path, stage), f"Out-of-scope untracked {stage} file: {path}"
        )
        require(
            (ROOT / path).is_file() and not (ROOT / path).is_symlink(),
            f"Non-regular untracked file: {path}",
        )
    print(f"Scope passed: {stage}")


def rules_digest():
    files = [ROOT / "SOUL.md", Path(__file__).resolve()]
    files += sorted((ROOT / ".claude").rglob("*.md"))
    files += sorted((ROOT / ".github/workflows").glob("*.yml"))
    files += [ROOT / "scripts/test_workflow_gate.py"]
    return hashlib.sha256(
        json.dumps(
            [(p.relative_to(ROOT).as_posix(), digest(p)) for p in files]
        ).encode()
    ).hexdigest()


def criteria(issue):
    # Conservative: each checkbox in the original issue is an obligation, not the planner's paraphrase.
    items = re.findall(
        r"^\s*[-*+]\s+\[[ xX]\]\s+(.+?)\s*$", issue["body"], re.MULTILINE
    )
    require(
        bool(items),
        "No explicit acceptance checklist; human must clarify the original issue before publication",
    )
    return {f"AC{i}": text for i, text in enumerate(items, 1)}


def issue_identity(issue):
    return {k: issue[k] for k in ("number", "title", "body", "state", "url")}


def fresh_issue(number):
    issue = gh("issue", "view", str(number), "--json", ISSUE_FIELDS)
    require(
        issue["number"] == number
        and issue["state"] == "OPEN"
        and issue["url"].casefold()
        == f"https://github.com/{REPO}/issues/{number}".casefold(),
        "Wrong or closed issue",
    )
    return issue


def run_path(value):
    path = Path(value).resolve()
    require(
        path.parent.parent == ROOT / ".issue-to-pr"
        and path.parent.name.isdecimal()
        and re.fullmatch(r"[0-9a-f]{32}", path.name),
        "Invalid or non-isolated run path",
    )
    require(path.is_dir(), "Run directory missing")
    return path


def new_run(number):
    trusted_repo()
    issue = fresh_issue(number)
    criteria(issue)
    path = ROOT / ".issue-to-pr" / str(number) / uuid.uuid4().hex
    path.mkdir(parents=True, exist_ok=False)
    write(path / "issue.json", issue)
    print(path.relative_to(ROOT).as_posix())


def init(run, base, branch):
    trusted_repo()
    require(
        branch != base
        and branch != "main"
        and re.fullmatch(r"(?:feat|fix|test|docs)/t3-\d+-[a-z0-9-]+", branch),
        "Invalid candidate branch",
    )
    git("check-ref-format", "--branch", base)
    git("check-ref-format", "--branch", branch)
    head = clean_head(branch)
    require(
        remote_sha(base) == head and remote_sha(branch) is None,
        "Base not current or candidate branch already exists",
    )
    issue = read(run / "issue.json")
    require(
        issue_identity(issue) == issue_identity(fresh_issue(int(run.parent.name))),
        "Original issue changed",
    )
    write(
        run / "manifest.json",
        {
            "run_id": run.name,
            "repo": REPO,
            "base": base,
            "branch": branch,
            "base_sha": head,
            "rules_sha": rules_digest(),
            "issue_sha": digest(run / "issue.json"),
            "criteria": criteria(issue),
        },
    )


def manifest(run):
    m = read(run / "manifest.json")
    require(
        m["run_id"] == run.name and m["repo"] == REPO,
        "Run/repository identity mismatch",
    )
    require(
        m["issue_sha"] == digest(run / "issue.json")
        and m["criteria"] == criteria(read(run / "issue.json")),
        "Original issue artifact changed",
    )
    require(
        m["rules_sha"] == rules_digest(),
        "Rules changed; maintenance requires human authorization and a new workflow baseline",
    )
    return m


def warning_counts(text):
    # Preserve diagnostic multiplicity, ignore only line/column shifts and checkout prefix.
    result = Counter()
    for line in text.splitlines():
        match = re.match(
            r"^(.*?)\bwarning\s+([A-Z]+\d+)\s*:\s*(.+)$", line.strip(), re.IGNORECASE
        )
        if match:
            location = re.sub(r"\(\d+(?:,\d+)*\)(?=\s*:|$)", "", match[1]).replace(
                "\\", "/"
            )
            message = match[3].replace("\\", "/")
            root = str(ROOT).replace("\\", "/")
            result[
                (location + match[2].upper() + ": " + message).replace(root, "<root>")
            ] += 1
    return result


def trx_totals(files, require_contract=True):
    total = passed = 0
    found_contract = False
    require(bool(files), "No TRX results")
    for path in files:
        root = ET.parse(path).getroot()
        ns = {"t": root.tag.split("}")[0][1:]} if root.tag.startswith("{") else {}
        prefix = "t:" if ns else ""
        summary = root.find(f"{prefix}ResultSummary", ns)
        require(
            summary is not None
            and summary.attrib.get("outcome") in ("Completed", "Passed"),
            "Incomplete/failed TRX summary",
        )
        counters = summary.find(f"{prefix}Counters", ns)
        require(counters is not None, "Missing TRX counters")
        c = counters.attrib
        n = int(c["total"])
        require(
            n > 0
            and n == int(c["executed"]) == int(c["passed"])
            and int(c["failed"]) == 0
            and int(c["notExecuted"]) == 0,
            "Failed, skipped or incomplete tests",
        )
        results = root.findall(f".//{prefix}UnitTestResult", ns)
        require(
            len(results) == n
            and all(x.attrib.get("outcome") == "Passed" for x in results),
            "TRX results do not match counters",
        )
        found_contract |= any(
            x.attrib.get("testName", "").split(".")[-1]
            == "GeneratedOpenApi_MatchesCommittedSpecification"
            for x in results
        )
        total += n
        passed += int(c["passed"])
    require(
        not require_contract or found_contract,
        "Runtime OpenAPI contract test did not execute",
    )
    return {"total": total, "passed": passed, "failed": 0, "skipped": 0}


def evidence_hashes(folder):
    files = [
        folder / x
        for x in ("sdk.log", "restore.log", "build.log", "test.log", "exit-codes.json")
    ]
    files += sorted((folder / "trx").glob("*.trx"))
    require(
        all(p.is_file() and not p.is_symlink() for p in files), "Missing execution logs"
    )
    return {p.relative_to(folder).as_posix(): digest(p) for p in files}


def check_execution(folder, report, identity, baseline_warnings=None):
    require(
        report.get("identity") == identity and report.get("status") == "passed",
        "Verification identity or status mismatch",
    )
    require(
        report.get("exit_codes") == {"sdk": 0, "restore": 0, "build": 0, "test": 0},
        "Missing/failed SDK, restore, build or test execution",
    )
    require(
        read(folder / "exit-codes.json") == report["exit_codes"],
        "Exit code evidence mismatch",
    )
    require(
        report.get("hashes") == evidence_hashes(folder),
        "Missing or modified execution artifact",
    )
    totals = trx_totals(sorted((folder / "trx").glob("*.trx")))
    require(report.get("tests") == totals, "Test result counts mismatch")
    warnings = warning_counts(
        (folder / "restore.log").read_text(encoding="utf-8")
        + "\n"
        + (folder / "build.log").read_text(encoding="utf-8")
    )
    require(report.get("warnings") == dict(warnings), "Warning evidence mismatch")
    if baseline_warnings is not None:
        require(
            not (warnings - baseline_warnings),
            "New warning relative to verified baseline",
        )
    return warnings


def execute_verification(folder, identity, baseline_warnings=None):
    (folder / "trx").mkdir()
    exits = {}
    for name, args in [
        ("sdk", ["dotnet", "--info"]),
        ("restore", ["dotnet", "restore", "UAI.ZeroVP.sln", "-tl:off", *AUDIT]),
        (
            "build",
            [
                "dotnet",
                "build",
                "UAI.ZeroVP.sln",
                "--no-restore",
                "-c",
                "Release",
                "-t:Rebuild",
                "-tl:off",
            ],
        ),
        (
            "test",
            [
                "dotnet",
                "test",
                "UAI.ZeroVP.sln",
                "--no-build",
                "-c",
                "Release",
                "--logger",
                "trx",
                "--results-directory",
                str(folder / "trx"),
            ],
        ),
    ]:
        result = command(*args, check=False, timeout=1800)
        (folder / f"{name}.log").write_text(result.stdout, encoding="utf-8")
        exits[name] = result.returncode
        write(folder / "exit-codes.json", exits, exclusive=False)
        require(
            result.returncode == 0, f"{name} failed; see {folder / (name + '.log')}"
        )
    warnings = warning_counts(
        (folder / "restore.log").read_text(encoding="utf-8")
        + "\n"
        + (folder / "build.log").read_text(encoding="utf-8")
    )
    require(
        baseline_warnings is None or not (warnings - baseline_warnings),
        "New warnings (including unchanged files)",
    )
    report = {
        "identity": identity,
        "status": "passed",
        "exit_codes": exits,
        "tests": trx_totals(sorted((folder / "trx").glob("*.trx"))),
        "warnings": dict(warnings),
        "hashes": evidence_hashes(folder),
    }
    return report


def baseline(run):
    m = manifest(run)
    require(
        clean_head(m["branch"]) == m["base_sha"],
        "Baseline is not the exact base commit",
    )
    folder = run / "baseline"
    folder.mkdir(exist_ok=False)
    identity = {
        "run_id": m["run_id"],
        "base_sha": m["base_sha"],
        "rules_sha": m["rules_sha"],
        "issue_sha": m["issue_sha"],
    }
    report = execute_verification(folder, identity)
    require(
        clean_head(m["branch"]) == m["base_sha"] and manifest(run) == m,
        "Baseline or rules changed during verification",
    )
    write(folder / "verification.json", report)


def baseline_warnings(run, m):
    identity = {k: m[k] for k in ("run_id", "base_sha", "rules_sha", "issue_sha")}
    folder = run / "baseline"
    return check_execution(folder, read(folder / "verification.json"), identity)


def check_test_floor(run, report):
    baseline = read(run / "baseline/verification.json")
    require(
        report["tests"]["total"] >= baseline["tests"]["total"],
        "Candidate executes fewer tests than the verified baseline",
    )


def candidate_identity(run, m, attempt, head):
    docs = run / "docs.md"
    require(
        docs.is_file()
        and re.search(
            r"^Status: done\s*$", docs.read_text(encoding="utf-8-sig"), re.MULTILINE
        ),
        "Documentation stage missing or failed",
    )
    require(
        re.search(
            r"^Candidate: " + re.escape(head) + r"\s*$",
            docs.read_text(encoding="utf-8-sig"),
            re.MULTILINE,
        ),
        "Documentation not bound to exact candidate",
    )
    return {
        "run_id": m["run_id"],
        "attempt": attempt,
        "base_sha": m["base_sha"],
        "candidate_sha": head,
        "rules_sha": m["rules_sha"],
        "issue_sha": m["issue_sha"],
        "docs_sha": digest(docs),
        "openapi_sha": digest(ROOT / "docs/openapi.json"),
    }


def verify(run):
    m = manifest(run)
    head = clean_head(m["branch"])
    require(head != m["base_sha"], "No candidate change")
    check_candidate_scope(m["base_sha"], head)
    git("diff", "--check", f"{m['base_sha']}...{head}")
    attempts = sorted(p for p in run.glob("attempt-*") if p.is_dir())
    require(len(attempts) < 4, "Four-attempt ceiling reached")
    attempt = f"attempt-{len(attempts) + 1}"
    folder = run / attempt
    folder.mkdir(exist_ok=False)
    identity = candidate_identity(run, m, attempt, head)
    # Invalidates every old PASS before launching a new verification.
    write(run / "candidate.json", identity, exclusive=False)
    report = execute_verification(folder, identity, baseline_warnings(run, m))
    check_test_floor(run, report)
    require(
        clean_head(m["branch"]) == head
        and candidate_identity(run, manifest(run), attempt, head) == identity,
        "Candidate changed during QA",
    )
    write(folder / "verification.json", report)
    print(json.dumps(identity))


def validate_coverage(report, identity, expected, review=False):
    require(report.get("identity") == identity, "Stale acceptance/review evidence")
    require(
        report.get("status") == ("done" if review else "passed"),
        "Acceptance/review status failed",
    )
    rows = report.get("criteria")
    require(
        isinstance(rows, list) and len(rows) == len(expected),
        "Incomplete original acceptance checklist",
    )
    seen = set()
    for row in rows:
        key = row.get("id")
        require(
            key in expected
            and key not in seen
            and row.get("text") == expected[key]
            and row.get("status") == "covered",
            "Omitted, altered or unresolved original criterion",
        )
        require(
            isinstance(row.get("evidence"), list)
            and bool(row["evidence"])
            and all(isinstance(x, str) and x.strip() for x in row["evidence"]),
            "Criterion has no evidence",
        )
        seen.add(key)
    require(seen == set(expected), "Original criteria mismatch")
    if review:
        require(
            report.get("blocking_findings") == []
            and report.get("verification_sha")
            and report.get("coverage_sha"),
            "Blocking or missing independent review",
        )


def gate(run):
    m = manifest(run)
    identity = read(run / "candidate.json")
    head = clean_head(m["branch"])
    attempt = identity.get("attempt", "")
    require(
        re.fullmatch(r"attempt-[1-4]", attempt)
        and identity == candidate_identity(run, m, attempt, head),
        "Candidate or documentation changed after verification",
    )
    check_candidate_scope(m["base_sha"], head)
    folder = run / attempt
    require(
        folder == max(run.glob("attempt-*"), key=lambda p: p.name),
        "Stale attempt pointer",
    )
    report = read(folder / "verification.json")
    check_execution(folder, report, identity, baseline_warnings(run, m))
    check_test_floor(run, report)
    validate_coverage(read(folder / "coverage.json"), identity, m["criteria"])
    review = read(folder / "review.json")
    validate_coverage(review, identity, m["criteria"], review=True)
    require(
        review["verification_sha"] == digest(folder / "verification.json")
        and review["coverage_sha"] == digest(folder / "coverage.json"),
        "Review predates current evidence",
    )
    git("diff", "--check", f"{m['base_sha']}...{head}")
    return m, identity


def validate_pr(pr, m, head):
    require(
        pr.get("state") == "OPEN"
        and pr.get("isCrossRepository") is False
        and pr.get("baseRefName") == m["base"]
        and pr.get("headRefName") == m["branch"]
        and pr.get("headRefOid") == head
        and (pr.get("headRepositoryOwner") or {}).get("login", "").casefold()
        == REPO.split("/")[0].casefold()
        and (pr.get("headRepository") or {}).get("name", "").casefold()
        == REPO.split("/")[1].casefold()
        and re.fullmatch(
            rf"https://github\.com/{re.escape(REPO)}/pull/\d+",
            pr.get("url", ""),
            re.IGNORECASE,
        ),
        "Wrong, forked, changed or closed PR",
    )


def pr_list(branch):
    return gh(
        "pr",
        "list",
        "--head",
        branch,
        "--state",
        "all",
        "--limit",
        "100",
        "--json",
        PR_FIELDS,
    )


def remote_context(run, m, identity):
    trusted_repo()
    require(
        remote_sha(m["base"]) == m["base_sha"],
        "Remote base changed; new verification required",
    )
    original = read(run / "issue.json")
    require(
        issue_identity(fresh_issue(original["number"])) == issue_identity(original),
        "Issue changed since ingestion",
    )
    require(
        clean_head(m["branch"]) == identity["candidate_sha"],
        "Candidate changed before publication",
    )


def recovery_state(run, m, identity):
    head = identity["candidate_sha"]
    remote = remote_sha(m["branch"])
    prs = pr_list(m["branch"])
    if remote is None and not prs:
        return {"publication": "not pushed"}
    require(remote == head, "Remote branch absent or differs from candidate")
    if not prs:
        return {"publication": "branch pushed, pull request not created", "head": head}
    require(len(prs) == 1, "Ambiguous PR recovery")
    validate_pr(prs[0], m, head)
    return {
        "publication": "pull request created",
        "head": head,
        "url": prs[0]["url"],
        "number": prs[0]["number"],
    }


def publish(run):
    m, identity = gate(run)
    remote_context(run, m, identity)
    require(
        remote_sha(m["branch"]) is None and not pr_list(m["branch"]),
        "Existing remote branch or PR: stop; use read-only recovery",
    )
    # Never publish a mutable branch reference. Only this verified immutable SHA is pushed.
    head = identity["candidate_sha"]
    issue = read(run / "issue.json")
    attempt = run / identity["attempt"]
    totals = read(attempt / "verification.json")["tests"]
    body = run / "pr-body.md"
    require(
        body.is_file()
        and f"Closes #{issue['number']}" in body.read_text(encoding="utf-8-sig"),
        "Missing original issue reference in PR body",
    )
    # Re-check all evidence immediately before the exact-SHA push. No commit/edit here.
    require(gate(run) == (m, identity), "Gate changed before push")
    try:
        result = command(
            "git", "push", "origin", f"{head}:refs/heads/{m['branch']}", check=False
        )
        (run / "push.log").write_text(result.stdout, encoding="utf-8")
        if result.returncode == 0:
            require(remote_sha(m["branch"]) == head, "Pushed ref differs")
            remote_context(run, m, identity)
            result = command(
                "gh",
                "pr",
                "create",
                "--repo",
                REPO,
                "--base",
                m["base"],
                "--head",
                m["branch"],
                "--title",
                issue["title"],
                "--body-file",
                str(body),
                check=False,
            )
            (run / "pr-create.log").write_text(result.stdout, encoding="utf-8")
        remote_context(run, m, identity)
        state = recovery_state(run, m, identity)
    except Exception as error:  # noqa: BLE001
        state = {"publication": "unverified", "reason": str(error)}
    state.update({"identity": identity, "tests": totals})
    write(run / "publication.json", state, exclusive=False)
    require(
        state["publication"] == "pull request created",
        f"Publication not complete: {state['publication']}",
    )
    print(json.dumps(state))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="action", required=True)
    new = sub.add_parser("new-run")
    new.add_argument("--issue", type=int, required=True)
    for action in ("init", "baseline", "verify", "gate", "publish", "recover", "scope"):
        p = sub.add_parser(action)
        p.add_argument("--run", required=True)
        if action == "init":
            p.add_argument("--base", required=True)
            p.add_argument("--branch", required=True)
        if action == "scope":
            p.add_argument(
                "--stage",
                choices=("plan", "implement", "repair", "document", "review"),
                required=True,
            )
            p.add_argument("--from-sha", required=True)
    args = parser.parse_args()
    if args.action == "new-run":
        require(args.issue > 0, "Invalid issue number")
        new_run(args.issue)
        return
    run = run_path(args.run)
    if args.action == "init":
        init(run, args.base, args.branch)
    elif args.action == "scope":
        check_stage_scope(run, args.stage, args.from_sha)
    elif args.action == "baseline":
        baseline(run)
    elif args.action == "verify":
        verify(run)
    elif args.action == "gate":
        gate(run)
        print("Gate passed")
    elif args.action == "publish":
        publish(run)
    else:
        m, identity = gate(run)
        remote_context(run, m, identity)
        print(json.dumps(recovery_state(run, m, identity)))


if __name__ == "__main__":
    try:
        main()
    except Exception as exc:  # noqa: BLE001
        print(f"BLOCKED: {exc}", file=sys.stderr)
        sys.exit(1)
