#!/usr/bin/env python3
"""Agent run metrics for TradeJournal.

Records every planner / developer / QA run, plus human interventions, feature
requests and merges, to an append-only JSONL log in the repo
(metrics/agent-runs.jsonl). When Langfuse keys are present in the environment,
each record is also sent to Langfuse through its public ingestion API.

Standard library only, so it runs anywhere Python 3.9+ runs.

Usage:
  agentlog.py hook                       # called by Claude Code hooks (stdin = hook JSON)
  agentlog.py event --type request --feature <slug> [--reason "..."]
  agentlog.py event --type intervention --feature <slug> --reason "approved plan"
  agentlog.py merged --feature <slug> --merged-at <iso> [--pr N] [--no-write]
  agentlog.py report [--feature <slug>]
  agentlog.py check-langfuse             # sends nothing; says whether keys are set and reachable

Keys (LANGFUSE_PUBLIC_KEY, LANGFUSE_SECRET_KEY, LANGFUSE_BASE_URL) are read from the
environment first, then from the env block of the gitignored .claude/settings.local.json, so
the script works the same inside Claude Code and from a plain terminal. Never put them in a
committed file.
"""
from __future__ import annotations

import argparse
import base64
import hashlib
import datetime as dt
import json
import os
import re
import subprocess
import sys
import urllib.error
import urllib.request
import uuid
from pathlib import Path

AGENTS = {"planner", "developer", "qa"}
AGENT_TOOLS = {"Task", "Agent"}
MAX_TEXT = 4000
DEFAULT_BASE_URL = "https://cloud.langfuse.com"


# ---------------------------------------------------------------- helpers

def now_iso() -> str:
    return dt.datetime.now(dt.timezone.utc).isoformat(timespec="milliseconds").replace("+00:00", "Z")


def parse_iso(value: str | None) -> dt.datetime | None:
    if not value:
        return None
    try:
        return dt.datetime.fromisoformat(value.replace("Z", "+00:00"))
    except ValueError:
        return None


def repo_root() -> Path:
    env = os.environ.get("CLAUDE_PROJECT_DIR")
    if env:
        return Path(env)
    try:
        out = subprocess.run(["git", "rev-parse", "--show-toplevel"], capture_output=True, text=True, timeout=5)
        if out.returncode == 0 and out.stdout.strip():
            return Path(out.stdout.strip())
    except (OSError, subprocess.SubprocessError):
        pass
    return Path(__file__).resolve().parents[2]


def log_path() -> Path:
    return repo_root() / "metrics" / "agent-runs.jsonl"


def state_path() -> Path:
    return repo_root() / ".claude" / "state" / "agent-runs-pending.json"


def current_branch() -> str:
    try:
        out = subprocess.run(["git", "symbolic-ref", "--short", "-q", "HEAD"], capture_output=True, text=True,
                             timeout=5, cwd=repo_root())
        return out.stdout.strip() if out.returncode == 0 else ""
    except (OSError, subprocess.SubprocessError):
        return ""


def slugify(value: str) -> str:
    value = re.sub(r"[^a-z0-9_-]+", "-", value.strip().lower())
    return value.strip("-") or "unassigned"


FEATURE_RE = re.compile(r"(?im)^\s*[*_`]*feature[*_`]*\s*:\s*[`*]*([A-Za-z0-9][A-Za-z0-9_-]*)")


def detect_feature(*texts: str) -> str:
    for text in texts:
        if text:
            m = FEATURE_RE.search(text)
            if m:
                return slugify(m.group(1))
    branch = current_branch()
    if branch.startswith("feature/"):
        return slugify(branch.split("/", 1)[1])
    return "unassigned"


def read_log() -> list[dict]:
    path = log_path()
    if not path.exists():
        return []
    records = []
    for line in path.read_text(encoding="utf-8").splitlines():
        line = line.strip()
        if line:
            try:
                records.append(json.loads(line))
            except json.JSONDecodeError:
                continue
    return records


def append_log(record: dict) -> None:
    path = log_path()
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("a", encoding="utf-8") as fh:
        fh.write(json.dumps(record, separators=(",", ":"), ensure_ascii=False) + "\n")


def load_state() -> dict:
    try:
        return json.loads(state_path().read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError):
        return {}


def save_state(state: dict) -> None:
    path = state_path()
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(state), encoding="utf-8")


def text_of(response) -> str:
    """Flatten a Task/Agent tool response into plain text."""
    if response is None:
        return ""
    if isinstance(response, str):
        return response
    if isinstance(response, list):
        return "\n".join(text_of(item) for item in response)
    if isinstance(response, dict):
        if "text" in response and isinstance(response["text"], str):
            return response["text"]
        if "content" in response:
            return text_of(response["content"])
        if "result" in response:
            return text_of(response["result"])
    return ""


SUMMARY_KEYS = ("agent", "feature", "result", "build", "tests_passed", "tests_failed", "plan", "report", "questions")


def parse_run_summary(text: str) -> dict:
    """Read the '## Run summary' block every agent ends with."""
    block = text
    idx = text.lower().rfind("run summary")
    if idx >= 0:
        block = text[idx:]
    out: dict = {}
    for key in SUMMARY_KEYS:
        m = re.search(rf"(?im)^\s*[-*]?\s*{key}\s*:\s*(.+?)\s*$", block)
        if m:
            out[key] = m.group(1).strip().strip("`")
    for key in ("tests_passed", "tests_failed", "questions"):
        if key in out:
            m = re.match(r"\d+", out[key])
            out[key] = int(m.group(0)) if m else None
    if "result" in out:
        out["result"] = out["result"].split()[0].upper().strip(".")
    if "build" in out:
        out["build"] = out["build"].split()[0].lower().strip(".")
    return out


def usage_of(response) -> dict:
    usage = {}
    if isinstance(response, dict):
        raw = response.get("usage") or {}
        if isinstance(raw, dict):
            for src, dst in (("input_tokens", "input"), ("output_tokens", "output"),
                             ("cache_read_input_tokens", "cache_read"),
                             ("cache_creation_input_tokens", "cache_write")):
                if isinstance(raw.get(src), (int, float)):
                    usage[dst] = int(raw[src])
        if isinstance(response.get("totalTokens"), (int, float)):
            usage["total"] = int(response["totalTokens"])
    if usage and "total" not in usage:
        usage["total"] = sum(v for k, v in usage.items() if k in ("input", "output", "cache_read", "cache_write"))
    return usage


def agent_model(agent: str) -> str:
    path = repo_root() / ".claude" / "agents" / f"{agent}.md"
    try:
        m = re.search(r"(?m)^model:\s*(\S+)", path.read_text(encoding="utf-8"))
        return m.group(1) if m else ""
    except OSError:
        return ""


# ---------------------------------------------------------------- Langfuse

LANGFUSE_KEYS = ("LANGFUSE_PUBLIC_KEY", "LANGFUSE_SECRET_KEY", "LANGFUSE_BASE_URL")


def local_settings_path() -> Path:
    return repo_root() / ".claude" / "settings.local.json"


def local_settings_env() -> tuple[dict, str | None]:
    """The env block of the gitignored .claude/settings.local.json, so the script also works
    from a plain terminal, where Claude Code has not put those values in the environment."""
    path = local_settings_path()
    if not path.exists():
        return {}, None
    try:
        data = json.loads(path.read_text(encoding="utf-8-sig"))
    except (OSError, json.JSONDecodeError) as exc:
        return {}, f"{path} could not be read as JSON ({exc.__class__.__name__}: {exc})"
    env = data.get("env") if isinstance(data, dict) else None
    if not isinstance(env, dict):
        return {}, f'{path} has no "env" block'
    return {k: str(v) for k, v in env.items() if k in LANGFUSE_KEYS and v}, None


def resolve_langfuse_values() -> tuple[dict, dict, str | None]:
    """Values for each Langfuse key and where each came from: the environment first,
    then .claude/settings.local.json."""
    file_env, file_error = local_settings_env()
    values, sources = {}, {}
    for key in LANGFUSE_KEYS:
        if os.environ.get(key, "").strip():
            values[key], sources[key] = os.environ[key].strip(), "environment"
        elif file_env.get(key, "").strip():
            values[key], sources[key] = file_env[key].strip(), ".claude/settings.local.json"
    return values, sources, file_error


def langfuse_config() -> tuple[str, str, str] | None:
    if os.environ.get("TJ_LANGFUSE", "").lower() in ("0", "false", "off"):
        return None
    values, _, _ = resolve_langfuse_values()
    pk = values.get("LANGFUSE_PUBLIC_KEY", "")
    sk = values.get("LANGFUSE_SECRET_KEY", "")
    if not pk or not sk or "..." in pk or "..." in sk:
        return None
    base = (values.get("LANGFUSE_BASE_URL") or os.environ.get("LANGFUSE_HOST") or DEFAULT_BASE_URL).rstrip("/")
    return pk, sk, base


def langfuse_send(batch: list[dict]) -> str:
    cfg = langfuse_config()
    if not cfg or not batch:
        return "skipped"
    pk, sk, base = cfg
    body = json.dumps({"batch": batch}).encode("utf-8")
    token = base64.b64encode(f"{pk}:{sk}".encode()).decode()
    req = urllib.request.Request(f"{base}/api/public/ingestion", data=body, method="POST",
                                 headers={"Content-Type": "application/json", "Authorization": f"Basic {token}"})
    try:
        with urllib.request.urlopen(req, timeout=8) as resp:
            return f"sent ({resp.status})"
    except urllib.error.HTTPError as exc:
        return f"failed (HTTP {exc.code})"
    except (urllib.error.URLError, OSError) as exc:
        return f"failed ({exc.__class__.__name__})"


def ev(kind: str, body: dict, ts: str | None = None) -> dict:
    return {"id": str(uuid.uuid4()), "type": kind, "timestamp": ts or now_iso(), "body": body}


def langfuse_agent_run(rec: dict, prompt: str, output: str) -> str:
    trace_id = str(uuid.uuid4())
    tags = [f"agent:{rec['agent']}", f"feature:{rec['feature']}", "tradejournal-pipeline"]
    if rec.get("result"):
        tags.append(f"result:{rec['result'].lower()}")
    meta = {k: rec.get(k) for k in ("agent", "feature", "result", "build", "tests_passed", "tests_failed",
                                    "duration_s", "tool_uses", "branch", "session_id")}
    batch = [
        ev("trace-create", {"id": trace_id, "name": f"{rec['agent']} run", "sessionId": f"feature:{rec['feature']}",
                            "tags": tags, "metadata": meta, "timestamp": rec["started_at"],
                            "input": prompt[:MAX_TEXT], "output": output[-MAX_TEXT:]}),
    ]
    gen = {"id": str(uuid.uuid4()), "traceId": trace_id, "name": f"{rec['agent']}",
           "startTime": rec["started_at"], "endTime": rec["ended_at"], "metadata": meta}
    if rec.get("model"):
        gen["model"] = rec["model"]
    usage = rec.get("tokens") or {}
    if usage:
        gen["usageDetails"] = {k: v for k, v in usage.items() if k in ("input", "output", "cache_read", "cache_write")} \
            or {"total": usage.get("total", 0)}
    batch.append(ev("generation-create", gen))

    def score(name, value):
        batch.append(ev("score-create", {"id": str(uuid.uuid4()), "traceId": trace_id, "name": name,
                                         "value": value}))

    score("duration_s", rec.get("duration_s") or 0)
    if rec["agent"] == "qa" and rec.get("result") in ("PASS", "FAIL"):
        score("qa_pass", 1 if rec["result"] == "PASS" else 0)
    if rec.get("build") in ("ok", "failed"):
        score("build_ok", 1 if rec["build"] == "ok" else 0)
    if isinstance(rec.get("tests_failed"), int):
        score("tests_failed", rec["tests_failed"])
    return langfuse_send(batch)


def langfuse_event(rec: dict) -> str:
    trace_id = str(uuid.uuid4())
    kind = rec["type"]
    name = {"intervention": "human intervention", "request": "feature requested", "merged": "feature merged"}.get(kind, kind)
    tags = [f"feature:{rec['feature']}", "tradejournal-pipeline"]
    if kind == "intervention":
        tags.append("human-intervention")
    batch = [ev("trace-create", {"id": trace_id, "name": name, "sessionId": f"feature:{rec['feature']}",
                                 "tags": tags, "metadata": rec, "timestamp": rec["ts"],
                                 "input": rec.get("reason") or ""})]
    if kind == "intervention":
        batch.append(ev("score-create", {"id": str(uuid.uuid4()), "traceId": trace_id,
                                         "name": "human_intervention", "value": 1, "comment": rec.get("reason", "")}))
    if kind == "merged" and rec.get("lead_time_h") is not None:
        batch.append(ev("score-create", {"id": str(uuid.uuid4()), "traceId": trace_id,
                                         "name": "lead_time_h", "value": rec["lead_time_h"]}))
    return langfuse_send(batch)


# ---------------------------------------------------------------- hook

def handle_hook(payload: dict) -> None:
    event = payload.get("hook_event_name", "")
    tool = payload.get("tool_name", "")
    if tool not in AGENT_TOOLS:
        return
    tool_input = payload.get("tool_input") or {}
    agent = (tool_input.get("subagent_type") or "").strip()
    if agent not in AGENTS:
        return
    prompt = tool_input.get("prompt") or ""
    key = payload.get("tool_use_id") or \
        f"{payload.get('session_id', '')}:{agent}:{hashlib.sha1(prompt.encode('utf-8')).hexdigest()}"
    state = load_state()

    if event == "PreToolUse":
        state[key] = {"started_at": now_iso(), "agent": agent}
        save_state(state)
        return

    if event != "PostToolUse":
        return

    started = state.pop(key, None)
    save_state(state)
    response = payload.get("tool_response")
    output = text_of(response)
    summary = parse_run_summary(output)
    ended_at = now_iso()
    started_at = (started or {}).get("started_at")
    duration = None
    if isinstance(response, dict) and isinstance(response.get("totalDurationMs"), (int, float)):
        duration = round(response["totalDurationMs"] / 1000, 1)
        if not started_at:
            started_at = (parse_iso(ended_at) - dt.timedelta(milliseconds=response["totalDurationMs"])) \
                .isoformat(timespec="milliseconds").replace("+00:00", "Z")
    if duration is None and started_at:
        duration = round((parse_iso(ended_at) - parse_iso(started_at)).total_seconds(), 1)
    started_at = started_at or ended_at

    feature = slugify(summary["feature"]) if summary.get("feature") else detect_feature(prompt)
    result = summary.get("result") or ("UNKNOWN" if output else "ERROR")
    rec = {
        "type": "agent_run", "ts": ended_at, "feature": feature, "agent": agent,
        "started_at": started_at, "ended_at": ended_at, "duration_s": duration,
        "result": result, "build": summary.get("build"),
        "tests_passed": summary.get("tests_passed"), "tests_failed": summary.get("tests_failed"),
        "tokens": usage_of(response) or None,
        "tool_uses": response.get("totalToolUseCount") if isinstance(response, dict) else None,
        "model": agent_model(agent) or None, "branch": current_branch() or None,
        "session_id": payload.get("session_id"),
    }
    rec = {k: v for k, v in rec.items() if v is not None}
    append_log(rec)
    langfuse_agent_run(rec, prompt, output)

    # The pipeline stops for a person whenever an agent asks questions or is blocked.
    reason = None
    if result == "NEEDS_INPUT":
        reason = f"{agent} asked questions"
    elif result == "BLOCKED":
        reason = f"{agent} blocked"
    if reason:
        record_event("intervention", feature, reason, auto=True)


# ---------------------------------------------------------------- events, merge, report

def record_event(kind: str, feature: str, reason: str = "", auto: bool = False, write: bool = True,
                 extra: dict | None = None) -> dict:
    rec = {"type": kind, "ts": now_iso(), "feature": slugify(feature)}
    if reason:
        rec["reason"] = reason
    if auto:
        rec["auto"] = True
    if extra:
        rec.update({k: v for k, v in extra.items() if v is not None})
    if write:
        append_log(rec)
    status = langfuse_event(rec)
    return {**rec, "_langfuse": status}


def lead_time_hours(feature: str, merged_at: str | None, records: list[dict]) -> float | None:
    requests = [parse_iso(r["ts"]) for r in records if r.get("type") == "request" and r.get("feature") == feature]
    requests = [t for t in requests if t]
    end = parse_iso(merged_at)
    if not requests or not end:
        return None
    return round((end - min(requests)).total_seconds() / 3600, 2)


def gh_merged_at(feature: str) -> tuple[str | None, int | None, int | None]:
    """Ask GitHub (via gh) when the feature's PR merged and how many reviews requested changes."""
    try:
        out = subprocess.run(["gh", "pr", "list", "--state", "merged", "--head", f"feature/{feature}",
                              "--json", "number,mergedAt,reviews", "--limit", "1"],
                             capture_output=True, text=True, timeout=15, cwd=repo_root())
        if out.returncode != 0 or not out.stdout.strip():
            return None, None, None
        prs = json.loads(out.stdout)
        if not prs:
            return None, None, None
        pr = prs[0]
        changes = sum(1 for r in pr.get("reviews") or [] if r.get("state") == "CHANGES_REQUESTED")
        return pr.get("mergedAt"), pr.get("number"), changes
    except (OSError, subprocess.SubprocessError, json.JSONDecodeError):
        return None, None, None


def fmt_dur(seconds: float | None) -> str:
    if not seconds:
        return "-"
    seconds = int(seconds)
    h, rem = divmod(seconds, 3600)
    m, s = divmod(rem, 60)
    return f"{h}h{m:02d}m" if h else f"{m}m{s:02d}s"


def report(feature_filter: str | None, use_gh: bool) -> str:
    records = read_log()
    features: dict[str, list[dict]] = {}
    for r in records:
        features.setdefault(r.get("feature", "unassigned"), []).append(r)
    if feature_filter:
        features = {k: v for k, v in features.items() if k == slugify(feature_filter)}
    if not features:
        return "No agent runs recorded yet."

    lines = []
    for feature, recs in sorted(features.items()):
        runs = [r for r in recs if r.get("type") == "agent_run"]
        lines.append(f"Feature: {feature}")
        for agent in ("planner", "developer", "qa"):
            a = [r for r in runs if r["agent"] == agent]
            if not a:
                continue
            total = sum(r.get("duration_s") or 0 for r in a)
            tokens = sum((r.get("tokens") or {}).get("total", 0) for r in a)
            lines.append(f"  {agent:<9} runs={len(a):<2} time={fmt_dur(total):<8} tokens={tokens:<9} "
                         f"results={','.join(r.get('result', '?') for r in a)}")
        qa = [r for r in runs if r["agent"] == "qa" and r.get("result") in ("PASS", "FAIL")]
        rework = sum(1 for r in qa if r["result"] == "FAIL")
        first_try = (qa[0]["result"] == "PASS") if qa else None
        build_fail = sum(1 for r in runs if r.get("build") == "failed")
        test_fail = sum(1 for r in runs if (r.get("tests_failed") or 0) > 0)
        interventions = [r for r in recs if r.get("type") == "intervention"]
        lines.append(f"  QA attempts={len(qa)} rework loops={rework} "
                     f"first-try pass={'-' if first_try is None else ('yes' if first_try else 'no')}")
        lines.append(f"  runs with build failures={build_fail} runs with test failures={test_fail}")
        lines.append(f"  human interventions={len(interventions)}"
                     + (": " + "; ".join(i.get('reason', '') for i in interventions) if interventions else ""))
        merged = [r for r in recs if r.get("type") == "merged"]
        merged_at = merged[-1].get("merged_at") if merged else None
        changes = None
        if not merged_at and use_gh:
            merged_at, _, changes = gh_merged_at(feature)
        if changes:
            lines.append(f"  PR reviews requesting changes={changes}")
        lt = lead_time_hours(feature, merged_at, recs)
        if lt is not None:
            lines.append(f"  lead time request -> merged = {lt} h")
        elif not merged_at and runs:
            last = runs[-1]
            lines.append(f"  not merged yet; last step: {last['agent']} {last.get('result', '?')} at {last['ts']}")
        lines.append("")
    return "\n".join(lines).rstrip()


def check_langfuse() -> str:
    values, sources, file_error = resolve_langfuse_values()
    lines = []
    for key in LANGFUSE_KEYS:
        if key in values:
            lines.append(f"  {key}: found in {sources[key]}")
        else:
            default = f" (using default {DEFAULT_BASE_URL})" if key == "LANGFUSE_BASE_URL" else ""
            lines.append(f"  {key}: not set{default}")
    if file_error:
        lines.append(f"  Note: {file_error}")
    elif not local_settings_path().exists():
        lines.append(f"  Note: {local_settings_path()} does not exist")
    cfg = langfuse_config()
    if not cfg:
        placeholder = any("..." in values.get(k, "") for k in LANGFUSE_KEYS[:2])
        why = "still holds the example placeholder" if placeholder else "is missing"
        return ("\n".join(lines) + f"\nLangfuse is off: a public or secret key {why}. Put both in the env block of "
                ".claude/settings.local.json (see docs/observability.md). Runs are still written to "
                "metrics/agent-runs.jsonl.")
    pk, sk, base = cfg
    token = base64.b64encode(f"{pk}:{sk}".encode()).decode()
    req = urllib.request.Request(f"{base}/api/public/projects", headers={"Authorization": f"Basic {token}"})
    try:
        with urllib.request.urlopen(req, timeout=8) as resp:
            result = f"Langfuse reachable at {base} (HTTP {resp.status}); keys accepted."
    except urllib.error.HTTPError as exc:
        result = f"Langfuse at {base} answered HTTP {exc.code}; check the keys and that LANGFUSE_BASE_URL is your region."
    except (urllib.error.URLError, OSError) as exc:
        result = f"Could not reach {base}: {exc}"
    return "\n".join(lines) + "\n" + result


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="cmd", required=True)
    sub.add_parser("hook")
    p_ev = sub.add_parser("event")
    p_ev.add_argument("--type", required=True, choices=["request", "intervention"])
    p_ev.add_argument("--feature", required=True)
    p_ev.add_argument("--reason", default="")
    p_m = sub.add_parser("merged")
    p_m.add_argument("--feature", required=True)
    p_m.add_argument("--merged-at", default=None)
    p_m.add_argument("--pr", type=int, default=None)
    p_m.add_argument("--no-write", action="store_true", help="send to Langfuse only; don't touch the log file")
    p_r = sub.add_parser("report")
    p_r.add_argument("--feature", default=None)
    p_r.add_argument("--no-gh", action="store_true")
    sub.add_parser("check-langfuse")
    args = parser.parse_args(argv)

    if args.cmd == "hook":
        # A hook must never break or slow down Claude Code: swallow every error.
        try:
            raw = sys.stdin.read()
            handle_hook(json.loads(raw) if raw.strip() else {})
        except Exception as exc:  # noqa: BLE001
            try:
                err = repo_root() / ".claude" / "state" / "agentlog-errors.log"
                err.parent.mkdir(parents=True, exist_ok=True)
                with err.open("a", encoding="utf-8") as fh:
                    fh.write(f"{now_iso()} {exc!r}\n")
            except OSError:
                pass
        return 0
    if args.cmd == "event":
        rec = record_event(args.type, args.feature, args.reason)
        print(f"Logged {args.type} for {rec['feature']}. Langfuse: {rec['_langfuse']}")
        return 0
    if args.cmd == "merged":
        merged_at = args.merged_at or now_iso()
        lt = lead_time_hours(slugify(args.feature), merged_at, read_log())
        rec = record_event("merged", args.feature, write=not args.no_write,
                           extra={"merged_at": merged_at, "pr": args.pr, "lead_time_h": lt})
        print(f"Merged {rec['feature']}: lead time {lt if lt is not None else 'unknown'} h. Langfuse: {rec['_langfuse']}")
        return 0
    if args.cmd == "report":
        print(report(args.feature, use_gh=not args.no_gh))
        return 0
    if args.cmd == "check-langfuse":
        print(check_langfuse())
        return 0
    return 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
