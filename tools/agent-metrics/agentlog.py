#!/usr/bin/env python3
"""Agent run metrics for TradeJournal.

Records every planner / developer / QA run, plus human interventions, feature
requests and merges, to an append-only JSONL log in the repo
(metrics/agent-runs.jsonl). When Langfuse keys are present in the environment,
each record is also sent to Langfuse: traces through its OpenTelemetry endpoint
(/api/public/otel/v1/traces) and scores through /api/public/scores.

Agent runs are read from the subagent transcripts Claude Code keeps under
~/.claude/projects/<project>/<session>/subagents/. That works for agents run in
the foreground and in the background alike: a background agent's tool call
returns at launch, so its result only exists once the agent hands back.

Standard library only, so it runs anywhere Python 3.9+ runs.

Usage:
  agentlog.py hook                       # called by Claude Code hooks (stdin = hook JSON)
  agentlog.py sync [--session <id>] [--resend]   # record finished agent runs not yet in the log
  agentlog.py event --type request --feature <slug> [--reason "..."]
  agentlog.py event --type intervention --feature <slug> --reason "approved plan"
  agentlog.py void --ts <record ts> --reason "..."   # retire a wrong record (append-only)
  agentlog.py resend-events [--feature <slug>]       # send requests, interventions, merges again
  agentlog.py merged --feature <slug> --merged-at <iso> [--pr N] [--no-write]
  agentlog.py report [--feature <slug>]
  agentlog.py check-langfuse             # checks the keys and sends one small test trace

Keys (LANGFUSE_PUBLIC_KEY, LANGFUSE_SECRET_KEY, LANGFUSE_BASE_URL) are read from the
environment first, then from the env block of the gitignored .claude/settings.local.json, so
the script works the same inside Claude Code and from a plain terminal. Never put them in a
committed file.
"""
from __future__ import annotations

import argparse
import base64
import datetime as dt
import hashlib
import json
import os
import re
import subprocess
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path

AGENTS = {"planner", "developer", "qa"}
MAX_INPUT = 8000
MAX_OUTPUT = 16000
DEFAULT_BASE_URL = "https://cloud.langfuse.com"
HANDBACK_TOOLS = {"SubagentHandback"}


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


def state_dir() -> Path:
    return repo_root() / ".claude" / "state"


def log_error(message: str) -> None:
    try:
        path = state_dir() / "agentlog-errors.log"
        path.parent.mkdir(parents=True, exist_ok=True)
        with path.open("a", encoding="utf-8") as fh:
            fh.write(f"{now_iso()} {message}\n")
    except OSError:
        pass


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


def detect_feature(*texts: str, branch: str = "") -> str:
    for text in texts:
        if text:
            m = FEATURE_RE.search(text)
            if m:
                return slugify(m.group(1))
    branch = branch or current_branch()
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


def effective_records(records: list[dict]) -> list[dict]:
    """The log without void markers and without the records they retire."""
    voided = {r.get("voids") for r in records if r.get("type") == "void"}
    return [r for r in records if r.get("type") != "void" and r.get("ts") not in voided]


def append_log(record: dict) -> None:
    path = log_path()
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("a", encoding="utf-8") as fh:
        fh.write(json.dumps(record, separators=(",", ":"), ensure_ascii=False) + "\n")


class FileLock:
    """Keeps two hooks that fire together from recording the same run twice."""

    def __init__(self, path: Path, wait_s: float = 15, stale_s: float = 120):
        self.path, self.wait_s, self.stale_s, self.fd = path, wait_s, stale_s, None

    def __enter__(self):
        self.path.parent.mkdir(parents=True, exist_ok=True)
        deadline = time.time() + self.wait_s
        while True:
            try:
                self.fd = os.open(self.path, os.O_CREAT | os.O_EXCL | os.O_WRONLY)
                return self
            except FileExistsError:
                try:
                    if time.time() - self.path.stat().st_mtime > self.stale_s:
                        self.path.unlink(missing_ok=True)
                        continue
                except OSError:
                    pass
                if time.time() > deadline:
                    raise TimeoutError(f"lock busy: {self.path}")
                time.sleep(0.2)

    def __exit__(self, *exc):
        if self.fd is not None:
            os.close(self.fd)
        try:
            self.path.unlink()
        except OSError:
            pass


SUMMARY_KEYS = ("agent", "feature", "result", "build", "tests_passed", "tests_failed", "plan", "report", "questions")


def parse_run_summary(text: str) -> dict:
    """Read the '## Run summary' block every agent ends with."""
    idx = text.lower().rfind("run summary")
    if idx < 0:
        return {}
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


# ---------------------------------------------------------------- subagent transcripts

def claude_home() -> Path:
    return Path(os.environ.get("CLAUDE_CONFIG_DIR") or (Path.home() / ".claude"))


def project_dir() -> Path | None:
    """~/.claude/projects/<repo path with every non-alphanumeric character turned into '-'>."""
    key = re.sub(r"[^A-Za-z0-9]", "-", str(repo_root().resolve()))
    base = claude_home() / "projects"
    if (base / key).is_dir():
        return base / key
    if base.is_dir():
        for child in base.iterdir():
            if child.is_dir() and child.name.lower() == key.lower():
                return child
    return None


def subagent_dirs(session: str | None, transcript_path: str | None = None) -> list[Path]:
    dirs = []
    if transcript_path and session:
        p = Path(transcript_path).parent / session / "subagents"
        if p.is_dir():
            dirs.append(p)
    proj = project_dir()
    if proj:
        if session:
            p = proj / session / "subagents"
            if p.is_dir() and p not in dirs:
                dirs.append(p)
        else:
            dirs.extend(sorted(proj.glob("*/subagents")))
    return dirs


def _text_blocks(content) -> str:
    if isinstance(content, str):
        return content
    if isinstance(content, list):
        return "\n".join(c.get("text", "") for c in content if isinstance(c, dict) and c.get("type") == "text")
    return ""


def runs_from_transcript(meta_path: Path) -> list[dict]:
    """One run per hand-back (an agent resumed with SendMessage hands back again), or one per finished agent."""
    meta = json.loads(meta_path.read_text(encoding="utf-8"))
    agent = (meta.get("agentType") or "").strip()
    if agent not in AGENTS:
        return []
    jsonl = meta_path.with_name(meta_path.name.replace(".meta.json", ".jsonl"))
    if not jsonl.exists():
        return []
    rows = []
    for line in jsonl.read_text(encoding="utf-8").splitlines():
        try:
            rows.append(json.loads(line))
        except json.JSONDecodeError:
            continue

    agent_id = jsonl.stem.removeprefix("agent-")
    runs: list[dict] = []
    seg: dict = {}

    def new_seg():
        return {"start": None, "end": None, "prompt": "", "usage": {}, "tools": 0, "last_text": "",
                "branch": "", "session": "", "cwd": ""}

    seg = new_seg()
    for r in rows:
        ts = r.get("timestamp")
        if ts:
            seg["start"] = seg["start"] or ts
            seg["end"] = ts
        seg["branch"] = r.get("gitBranch") or seg["branch"]
        seg["session"] = r.get("sessionId") or seg["session"]
        msg = r.get("message") if isinstance(r.get("message"), dict) else {}
        if r.get("type") == "user" and not seg["prompt"] and not r.get("isMeta") \
                and isinstance(msg.get("content"), str):
            seg["prompt"] = msg["content"]
        if r.get("type") != "assistant":
            continue
        if msg.get("id") and isinstance(msg.get("usage"), dict):
            seg["usage"][msg["id"]] = msg["usage"]
        text = _text_blocks(msg.get("content"))
        if text.strip():
            seg["last_text"] = text
        for c in msg.get("content") or []:
            if not isinstance(c, dict) or c.get("type") != "tool_use":
                continue
            if c.get("name") in HANDBACK_TOOLS:
                inp = c.get("input") or {}
                out = inp.get("message") or inp.get("report") or json.dumps(inp)
                runs.append(_run_record(agent, agent_id, f"{agent_id}:{c.get('id')}", seg, out, meta))
                seg = new_seg()
                seg["start"] = ts
            else:
                seg["tools"] += 1
    if meta.get("finished") and seg["last_text"] and not runs:
        runs.append(_run_record(agent, agent_id, f"{agent_id}:final", seg, seg["last_text"], meta))
    return runs


def _run_record(agent: str, agent_id: str, run_key: str, seg: dict, output: str, meta: dict) -> dict:
    tokens = {"input": 0, "output": 0, "cache_read": 0, "cache_write": 0}
    for u in seg["usage"].values():
        tokens["input"] += int(u.get("input_tokens") or 0)
        tokens["output"] += int(u.get("output_tokens") or 0)
        tokens["cache_read"] += int(u.get("cache_read_input_tokens") or 0)
        tokens["cache_write"] += int(u.get("cache_creation_input_tokens") or 0)
    tokens["total"] = sum(tokens.values())
    summary = parse_run_summary(output)
    start, end = seg["start"] or now_iso(), seg["end"] or seg["start"] or now_iso()
    duration = round((parse_iso(end) - parse_iso(start)).total_seconds(), 1) if parse_iso(start) and parse_iso(end) \
        else None
    feature = slugify(summary["feature"]) if summary.get("feature") \
        else detect_feature(seg["prompt"], output, branch=seg["branch"])
    rec = {
        "type": "agent_run", "ts": end, "feature": feature, "agent": agent, "agent_id": agent_id,
        "run_key": run_key, "started_at": start, "ended_at": end, "duration_s": duration,
        "result": summary.get("result") or "UNKNOWN", "build": summary.get("build"),
        "tests_passed": summary.get("tests_passed"), "tests_failed": summary.get("tests_failed"),
        "tokens": tokens if tokens["total"] else None, "tool_uses": seg["tools"],
        "model": meta.get("model") or meta.get("pickedEffortModel"), "branch": seg["branch"] or None,
        "session_id": seg["session"] or None, "description": meta.get("description"),
    }
    rec = {k: v for k, v in rec.items() if v is not None}
    rec["_prompt"], rec["_output"] = seg["prompt"], output
    return rec


def sync(session: str | None = None, transcript_path: str | None = None, quiet: bool = True,
         resend: bool = False) -> list[dict]:
    """Append every finished agent run that isn't in the log yet, send it to Langfuse, return what was added.

    With resend, runs already in the log are sent to Langfuse again too (same ids, so they are updated)."""
    added: list[dict] = []
    with FileLock(state_dir() / "agentlog.lock"):
        records = read_log()
        known = {r.get("run_key") for r in records if r.get("run_key")}
        found: list[dict] = []
        again: list[dict] = []
        for d in subagent_dirs(session, transcript_path):
            for meta_path in sorted(d.glob("agent-*.meta.json")):
                try:
                    for r in runs_from_transcript(meta_path):
                        (again if r["run_key"] in known else found).append(r)
                except (OSError, json.JSONDecodeError, ValueError) as exc:
                    log_error(f"sync {meta_path.name}: {exc!r}")
        found.sort(key=lambda r: r["started_at"])
        if resend:
            logged = {r.get("run_key"): r for r in effective_records(records) if r.get("run_key")}
            for r in sorted(again, key=lambda r: r["started_at"]):
                if r["run_key"] in logged:
                    status = langfuse_agent_run(logged[r["run_key"]], r["_prompt"], r["_output"])
                    if not quiet:
                        print(f"Resent {r['agent']} run {r['run_key']}: {status}")
        all_runs = [r for r in effective_records(records) if r.get("type") == "agent_run"] + found
        for rec in found:
            prompt, output = rec.pop("_prompt", ""), rec.pop("_output", "")
            append_log(rec)
            rec["_langfuse"] = langfuse_agent_run(rec, prompt, output)
            added.append(rec)
            if rec["result"] in ("BLOCKED", "NEEDS_INPUT"):
                _auto_intervention(rec, all_runs, records)
    if not quiet:
        for r in added:
            print(f"Recorded {r['agent']} run for {r['feature']}: {r['result']}, {r.get('duration_s')} s, "
                  f"{(r.get('tokens') or {}).get('total', 0)} tokens. Langfuse: {r['_langfuse']}")
        if not added:
            print("No new finished agent runs.")
    return added


def _auto_intervention(run: dict, all_runs: list[dict], records: list[dict]) -> None:
    """A blocked agent, or one asking questions, means a person had to step in, unless one was logged already."""
    end = run["ended_at"]
    later = [r["started_at"] for r in all_runs
             if r.get("feature") == run["feature"] and r.get("started_at", "") > end]
    until = min(later) if later else "9999"
    if any(r.get("type") == "intervention" and r.get("feature") == run["feature"] and end <= r.get("ts", "") < until
           for r in records):
        return
    reason = f"{run['agent']} asked questions" if run["result"] == "NEEDS_INPUT" else f"{run['agent']} blocked"
    record_event("intervention", run["feature"], reason, auto=True, ts=end)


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


def _post(path: str, payload: dict) -> tuple[int, str]:
    pk, sk, base = langfuse_config()  # type: ignore[misc]
    token = base64.b64encode(f"{pk}:{sk}".encode()).decode()
    req = urllib.request.Request(f"{base}{path}", data=json.dumps(payload).encode("utf-8"), method="POST",
                                 headers={"Content-Type": "application/json", "Authorization": f"Basic {token}"})
    try:
        with urllib.request.urlopen(req, timeout=10) as resp:
            return resp.status, resp.read().decode("utf-8", "replace")[:500]
    except urllib.error.HTTPError as exc:
        return exc.code, exc.read().decode("utf-8", "replace")[:500]
    except (urllib.error.URLError, OSError) as exc:
        return 0, exc.__class__.__name__


def ids_for(key: str) -> tuple[str, str, str]:
    """Stable OTel ids from a record key, so sending a record again updates it instead of duplicating it."""
    h = hashlib.sha256(key.encode("utf-8")).hexdigest()
    return h[:32], h[32:48], h[48:64]


def _nanos(iso: str) -> str:
    t = parse_iso(iso) or dt.datetime.now(dt.timezone.utc)
    return str(int(t.timestamp() * 1000) * 1_000_000)


def _attr(key: str, value) -> dict:
    if isinstance(value, bool):
        v = {"boolValue": value}
    elif isinstance(value, int):
        v = {"intValue": str(value)}
    elif isinstance(value, float):
        v = {"doubleValue": value}
    elif isinstance(value, (list, tuple)):
        v = {"arrayValue": {"values": [{"stringValue": str(x)} for x in value]}}
    else:
        v = {"stringValue": value if isinstance(value, str) else json.dumps(value)}
    return {"key": key, "value": v}


def _span(trace_id: str, span_id: str, name: str, start: str, end: str, attrs: dict,
          parent: str | None = None) -> dict:
    s = {"traceId": trace_id, "spanId": span_id, "name": name, "kind": 1,
         "startTimeUnixNano": _nanos(start), "endTimeUnixNano": _nanos(end),
         "attributes": [_attr(k, v) for k, v in attrs.items() if v is not None and v != ""],
         "status": {"code": 1}}
    if parent:
        s["parentSpanId"] = parent
    return s


def send_trace(spans: list[dict], scores: list[dict]) -> str:
    if not langfuse_config():
        return "skipped (no keys)"
    body = {"resourceSpans": [{"resource": {"attributes": [_attr("service.name", "tradejournal-pipeline")]},
                               "scopeSpans": [{"scope": {"name": "agentlog"}, "spans": spans}]}]}
    status, text = _post("/api/public/otel/v1/traces", body)
    if status != 200:
        log_error(f"otel HTTP {status}: {text}")
        return f"failed (traces HTTP {status})"
    bad = 0
    for s in scores:
        st, text = _post("/api/public/scores", s)
        if st not in (200, 201):
            bad += 1
            log_error(f"score {s.get('name')} HTTP {st}: {text}")
    return "sent" if not bad else f"sent, {bad} score(s) failed"


def _score(key: str, trace_id: str, name: str, value, comment: str = "") -> dict:
    s = {"id": hashlib.sha256(f"{key}:{name}".encode()).hexdigest()[:32], "traceId": trace_id, "name": name,
         "value": value, "dataType": "NUMERIC"}
    if comment:
        s["comment"] = comment
    return s


def record_key(rec: dict) -> str:
    return rec.get("run_key") or f"{rec.get('type')}:{rec.get('feature')}:{rec.get('ts')}"


def langfuse_agent_run(rec: dict, prompt: str = "", output: str = "") -> str:
    key = record_key(rec)
    trace_id, root_id, gen_id = ids_for(key)
    tags = [f"agent:{rec['agent']}", f"feature:{rec['feature']}", "tradejournal-pipeline"]
    if rec.get("result"):
        tags.append(f"result:{rec['result'].lower()}")
    meta = {k: rec.get(k) for k in ("agent", "feature", "result", "build", "tests_passed", "tests_failed",
                                    "duration_s", "tool_uses", "branch", "session_id", "agent_id", "description")}
    root = {"langfuse.trace.name": f"{rec['agent']} run", "langfuse.session.id": f"feature:{rec['feature']}",
            "langfuse.trace.tags": tags, "langfuse.trace.input": prompt[:MAX_INPUT],
            "langfuse.trace.output": output[-MAX_OUTPUT:], "langfuse.observation.type": "agent",
            "langfuse.observation.input": prompt[:MAX_INPUT], "langfuse.observation.output": output[-MAX_OUTPUT:]}
    root.update({f"langfuse.trace.metadata.{k}": v for k, v in meta.items() if v is not None})
    tokens = rec.get("tokens") or {}
    gen = {"langfuse.session.id": f"feature:{rec['feature']}",
           "langfuse.observation.type": "generation", "langfuse.observation.model.name": rec.get("model"),
           "gen_ai.request.model": rec.get("model")}
    if tokens:
        gen["langfuse.observation.usage_details"] = json.dumps({
            "input": tokens.get("input", 0), "output": tokens.get("output", 0),
            "input_cache_read": tokens.get("cache_read", 0), "input_cache_creation": tokens.get("cache_write", 0)})
    spans = [_span(trace_id, root_id, f"{rec['agent']} run", rec["started_at"], rec["ended_at"], root),
             _span(trace_id, gen_id, rec["agent"], rec["started_at"], rec["ended_at"], gen, parent=root_id)]
    scores = [_score(key, trace_id, "duration_s", rec.get("duration_s") or 0)]
    if rec["agent"] == "qa" and rec.get("result") in ("PASS", "FAIL"):
        scores.append(_score(key, trace_id, "qa_pass", 1 if rec["result"] == "PASS" else 0))
    if rec.get("build") in ("ok", "failed"):
        scores.append(_score(key, trace_id, "build_ok", 1 if rec["build"] == "ok" else 0))
    if isinstance(rec.get("tests_failed"), int):
        scores.append(_score(key, trace_id, "tests_failed", rec["tests_failed"]))
    return send_trace(spans, scores)


def langfuse_event(rec: dict) -> str:
    key = record_key(rec)
    trace_id, span_id, _ = ids_for(key)
    kind = rec["type"]
    name = {"intervention": "human intervention", "request": "feature requested", "merged": "feature merged"}.get(kind, kind)
    tags = [f"feature:{rec['feature']}", "tradejournal-pipeline"]
    if kind == "intervention":
        tags.append("human-intervention")
    attrs = {"langfuse.trace.name": name, "langfuse.session.id": f"feature:{rec['feature']}",
             "langfuse.trace.tags": tags, "langfuse.trace.input": rec.get("reason") or "",
             "langfuse.observation.input": rec.get("reason") or ""}
    attrs.update({f"langfuse.trace.metadata.{k}": v for k, v in rec.items() if v is not None and not k.startswith("_")})
    spans = [_span(trace_id, span_id, name, rec["ts"], rec["ts"], attrs)]
    scores = []
    if kind == "intervention":
        scores.append(_score(key, trace_id, "human_intervention", 1, rec.get("reason", "")))
    if kind == "merged" and rec.get("lead_time_h") is not None:
        scores.append(_score(key, trace_id, "lead_time_h", rec["lead_time_h"]))
    return send_trace(spans, scores)


# ---------------------------------------------------------------- hook

def handle_hook(payload: dict) -> None:
    """Every hook does the same thing: record agent runs of this session that have finished since last time."""
    event = payload.get("hook_event_name", "")
    if event == "PostToolUse" and payload.get("tool_name") not in ("Task", "Agent"):
        return
    sync(payload.get("session_id"), payload.get("transcript_path"))


# ---------------------------------------------------------------- events, merge, report

def record_event(kind: str, feature: str, reason: str = "", auto: bool = False, write: bool = True,
                 extra: dict | None = None, ts: str | None = None) -> dict:
    rec = {"type": kind, "ts": ts or now_iso(), "feature": slugify(feature)}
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
    records = effective_records(read_log())
    features: dict[str, list[dict]] = {}
    for r in records:
        features.setdefault(r.get("feature", "unassigned"), []).append(r)
    if feature_filter:
        features = {k: v for k, v in features.items() if k == slugify(feature_filter)}
    if not features:
        return "No agent runs recorded yet."

    lines = []
    for feature, recs in sorted(features.items()):
        runs = sorted((r for r in recs if r.get("type") == "agent_run"), key=lambda r: r.get("started_at", ""))
        lines.append(f"Feature: {feature}")
        for agent in ("planner", "developer", "qa"):
            a = [r for r in runs if r["agent"] == agent]
            if not a:
                continue
            total = sum(r.get("duration_s") or 0 for r in a)
            tokens = sum((r.get("tokens") or {}).get("total", 0) for r in a)
            lines.append(f"  {agent:<9} runs={len(a):<2} time={fmt_dur(total):<8} tokens={tokens:<11,} "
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
            auth = f"keys accepted (HTTP {resp.status})"
    except urllib.error.HTTPError as exc:
        return "\n".join(lines) + (f"\nLangfuse at {base} answered HTTP {exc.code}; check the keys and that "
                                   "LANGFUSE_BASE_URL is your region.")
    except (urllib.error.URLError, OSError) as exc:
        return "\n".join(lines) + f"\nCould not reach {base}: {exc}"
    ts = now_iso()
    trace_id, span_id, _ = ids_for(f"check:{ts}")
    status = send_trace([_span(trace_id, span_id, "agentlog check", ts, ts,
                               {"langfuse.trace.name": "agentlog check", "langfuse.session.id": "agentlog-check",
                                "langfuse.trace.tags": ["agentlog-check"]})], [])
    if status != "sent":
        return "\n".join(lines) + (f"\nLangfuse at {base}: {auth}, but sending a test trace {status}. "
                                   "See .claude/state/agentlog-errors.log.")
    return "\n".join(lines) + f"\nLangfuse at {base}: {auth}; test trace sent (session 'agentlog-check')."


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="cmd", required=True)
    sub.add_parser("hook")
    p_s = sub.add_parser("sync")
    p_s.add_argument("--session", default=None, help="one Claude Code session id; default: every session of this repo")
    p_s.add_argument("--resend", action="store_true", help="also send runs already in the log to Langfuse again")
    p_ev = sub.add_parser("event")
    p_ev.add_argument("--type", required=True, choices=["request", "intervention"])
    p_ev.add_argument("--feature", required=True)
    p_ev.add_argument("--reason", default="")
    p_v = sub.add_parser("void")
    p_v.add_argument("--ts", required=True, help="the ts of the record to retire")
    p_v.add_argument("--reason", required=True)
    p_re = sub.add_parser("resend-events")
    p_re.add_argument("--feature", default=None)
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
            log_error(f"hook: {exc!r}")
        return 0
    if args.cmd == "sync":
        sync(args.session, quiet=False, resend=args.resend)
        return 0
    if args.cmd == "event":
        rec = record_event(args.type, args.feature, args.reason)
        print(f"Logged {args.type} for {rec['feature']}. Langfuse: {rec['_langfuse']}")
        return 0
    if args.cmd == "void":
        target = [r for r in read_log() if r.get("ts") == args.ts and r.get("type") != "void"]
        if not target:
            print(f"No record with ts {args.ts}.")
            return 1
        append_log({"type": "void", "ts": now_iso(), "feature": target[0].get("feature", "unassigned"),
                    "voids": args.ts, "reason": args.reason})
        print(f"Retired the {target[0].get('type')} record at {args.ts}.")
        return 0
    if args.cmd == "resend-events":
        n = 0
        for rec in effective_records(read_log()):
            if rec.get("type") in ("request", "intervention", "merged") and \
                    (not args.feature or rec.get("feature") == slugify(args.feature)):
                print(f"{rec['type']:<12} {rec['ts']}  {rec.get('reason', '')[:60]:<60}  {langfuse_event(rec)}")
                n += 1
        print(f"{n} event(s) sent.")
        return 0
    if args.cmd == "merged":
        merged_at = args.merged_at or now_iso()
        lt = lead_time_hours(slugify(args.feature), merged_at, effective_records(read_log()))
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
