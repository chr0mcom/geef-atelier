"""Adapter for the Kimi Code CLI, driven over ACP (``kimi acp``, JSON-RPC 2.0 on stdio).

``kimi -p`` is not usable for a gateway: it takes the prompt only as a command line argument
(limited to 128 KB) and runs its tools without approval. ACP takes a prompt of any size,
streams the answer, accepts inline images and lets model and thinking level be chosen per
session.

Every request runs in a fresh, throw-away Kimi home (``KIMI_CODE_HOME`` and ``HOME``):

* the login (``credentials/`` and ``oauth/``) is linked from the persistent home ``KIMI_HOME``,
  so the CLI can renew its short-lived access token in place;
* ``config.toml`` is rebuilt from the persistent one: only the account and model settings are
  taken over, every tool is switched off and a deny rule covers the rest; hooks, MCP servers,
  plugins and skills of the persistent home are not carried over;
* ``SYSTEM.md`` replaces the CLI's agent prompt with a fixed sentence. The CLI expands template
  variables in that file, so nothing of the caller ever goes into it;
* after the run the whole directory, and with it the session transcript, is deleted.

The CLI is an agent and would summarise a conversation that gets long, then answer from the
summary and write progress notes into the answer. A gateway must not rewrite the caller's
request, so that threshold is pushed to the end of the context window, and a run in which the
CLI summarised anyway fails with 400 ``context_length_exceeded``.

The CLI would also shrink a large image and add its own instructions about the original to the
prompt. Images beyond its limits are therefore refused before the run.

The gateway therefore behaves like a plain completion API. Tool calling uses the same inline
JSON protocol as the other print-mode paths (see main.py); the CLI itself never gets a tool.
"""
from __future__ import annotations

import asyncio
import base64
import binascii
import json
import logging
import os
import re
import shutil
import time
import tomllib
from collections.abc import AsyncIterator
from contextlib import aclosing
from contextvars import ContextVar
from pathlib import Path
from typing import Any

import anyio

import cli_process
from cli_errors import clip_redacted
from errors import OpenAIError
from openai_format import ChatCompletionRequest
from usage import UsageParts
from workspace import ephemeral_dir

log = logging.getLogger(__name__)

MAX_CONCURRENT = int(os.getenv("KIMI_MAX_CONCURRENT", "2"))
_semaphore = asyncio.Semaphore(MAX_CONCURRENT)

#: Persistent Kimi home with the login of the gateway (``kimi login`` with ``KIMI_CODE_HOME`` set to it).
KIMI_HOME = os.getenv("KIMI_HOME", "/auth/kimi")

CLI_TIMEOUT_SECONDS = int(os.getenv("CLI_TIMEOUT_SECONDS", "1800"))

#: Model names that stand for the default model of the Kimi account.
DEFAULT_MODEL_NAMES = frozenset({"", "kimi-default"})
_MODEL_PREFIX = "kimi-code/"

#: reasoning_effort of the request -> thinking levels of the CLI, in order of preference. Which
#: levels exist depends on the model; if none of them is offered, the request is refused.
_THINKING_PREFERENCE: dict[str, tuple[str, ...]] = {
    "low": ("low", "on"),
    "medium": ("high", "on"),
    "high": ("max", "high", "on"),
}

_SYSTEM_PROMPT = (
    "You are a plain text completion API. Answer exactly what the request asks, "
    "without preamble. You have no tools.\n"
)

#: Top-level settings taken over from the persistent config.toml; everything else is dropped.
_KEPT_SETTINGS = ("default_model", "default_provider", "default_thinking", "providers", "models", "thinking")

#: ``enabled`` is an allow list: naming a tool that does not exist leaves none. The deny list and
#: the permission rule are further layers in case a CLI release changes how the allow list works.
_DISABLED_TOOLS = (
    "select_tools", "Read", "Write", "Edit", "Grep", "Glob", "ReadMediaFile", "Bash", "WebSearch",
    "FetchURL", "ExitPlanMode", "TodoList", "Agent", "AgentSwarm", "AskUserQuestion", "NotifyUser",
    "Skill", "TaskList", "TaskOutput", "TaskStop", "WaitFor", "CronCreate", "CronList",
    "CronDelete", "CreateGoal", "GetGoal", "SetGoalBudget", "UpdateGoal", "TowerInit", "TowerPlan",
    "TowerSpawn", "TowerMerge", "TowerRebase", "TowerTeardown", "TowerSend", "TowerInbox",
    "TowerFinding", "TowerReview", "TowerMission", "TowerStatus", "mcp__*",
)

#: As late as the CLI allows; it must not summarise a request that still fits the window.
_LOOP_CONTROL = {"reserved_context_size": 0, "compaction_trigger_ratio": 0.99}

#: Message chunk the CLI writes itself, before the model's answer, when it starts to summarise.
_COMPACTION_NOTE = "Compacting conversation context\u2026"
#: Transcript records of a summarised conversation.
_COMPACTION_RECORDS = ("full_compaction.", "context.apply_compaction")

#: Title of the CLI's notice that it repeats a failed model request.
_RETRY_NOTICE = "Model request failed"

#: Environment variables of the gateway that the CLI does not get: keys of the gateway and of
#: other providers, and anything that would override the configuration built here.
_DROPPED_ENV = re.compile(r"KEY|TOKEN|SECRET|PASSWORD|^KIMI_|^MOONSHOT_|^ANTHROPIC_|^OPENAI_")

_IMAGE_DATA_URL = re.compile(r"data:(image/(?:png|jpeg|gif|webp));base64,([A-Za-z0-9+/=\s]+)")

#: Wording of the CLI when the account's plan lacks the requested model. It arrives as an
#: "Authentication required" error, but it is no fault of the login.
_NOT_IN_PLAN = "does not have access to"

#: Wording of the CLI when a model does not take the thinking level it is given.
_UNKNOWN_LEVEL = "Unknown thinking value"

#: A larger png, jpeg or still webp image the CLI would re-encode. One limit for all formats.
IMAGE_MAX_EDGE = 2000
IMAGE_MAX_BYTES = 3_932_160

#: The CLI renews its access token under a lock directory beside the token (proper-lockfile,
#: stale after 5 s). Stopping it between the answer of the token endpoint and the save of the new
#: refresh token would invalidate the login, so a stop waits this long for a held lock.
_REFRESH_LOCK_STALE_SECONDS = 5.0

#: Longest single line of the ACP stream the gateway accepts.
_LINE_LIMIT = 32 * 1024 * 1024

#: How long the CLI may take to exit once its input is closed, before it is stopped.
_EXIT_GRACE_SECONDS = 15

_images: ContextVar[tuple[dict[str, str], ...]] = ContextVar("kimi_images", default=())


class KimiConfigError(RuntimeError):
    """The persistent Kimi home cannot be turned into a safe per-request home."""


# ---------------------------------------------------------------------------
# Account, models and request preparation
# ---------------------------------------------------------------------------

def logged_in() -> bool:
    """True once the persistent home holds a configuration and a stored login."""
    home = Path(KIMI_HOME)
    return (home / "config.toml").is_file() and any((home / "credentials").glob("*.json"))


def _load_config() -> dict[str, Any]:
    try:
        with open(Path(KIMI_HOME) / "config.toml", "rb") as handle:
            return tomllib.load(handle)
    except (OSError, tomllib.TOMLDecodeError) as exc:
        raise KimiConfigError(f"kimi CLI configuration is not usable: {type(exc).__name__}") from exc


def _short(model_id: str) -> str:
    return model_id.removeprefix(_MODEL_PREFIX)


def list_models() -> list[str]:
    """Models of the logged-in account, as its configuration lists them (written by
    ``kimi login``), the default model first. Empty without a usable configuration."""
    try:
        config = _load_config()
    except KimiConfigError:
        return []
    models = [_short(m) for m in config.get("models", {})]
    default = _short(str(config.get("default_model", "")))
    return sorted(models, key=lambda m: m != default)


def resolve_model(model: str | None) -> str | None:
    """The CLI's id for `model`, or None for the account's default. Accepts the short name
    (``k3``) and the CLI's own id (``kimi-code/k3``). Raises 404 `model_not_found` otherwise."""
    name = (model or "").strip()
    if name in DEFAULT_MODEL_NAMES:
        return None
    known = _load_config().get("models", {})
    for candidate in (name, _MODEL_PREFIX + name):
        if candidate in known:
            return candidate
    raise _model_not_found(
        f"The model {name!r} is not offered by the Kimi account of this gateway. "
        f"Available: {', '.join(list_models()) or 'none'}.")


def _model_not_found(message: str) -> OpenAIError:
    return OpenAIError(message, status_code=404, type="invalid_request_error",
                       code="model_not_found", param="model", headers={"x-cli-proxy-provider": "kimi"})


def _context_too_long() -> OpenAIError:
    return OpenAIError(
        "The request does not fit the context window of this Kimi model: the CLI would have "
        "answered from a summary of it. Shorten the request or choose a model with a larger window.",
        status_code=400, type="invalid_request_error", code="context_length_exceeded",
        param="messages", headers={"x-cli-proxy-provider": "kimi"})


def image_size(data: bytes) -> tuple[int, int] | None:
    """Width and height from the header of a PNG, GIF, JPEG or WebP image, else None."""
    def number(start: int, length: int, order: str = "little") -> int:
        return int.from_bytes(data[start:start + length], order)

    if data[:8] == b"\x89PNG\r\n\x1a\n" and len(data) >= 24:
        return number(16, 4, "big"), number(20, 4, "big")
    if data[:6] in (b"GIF87a", b"GIF89a") and len(data) >= 10:
        return number(6, 2), number(8, 2)
    if data[:4] == b"RIFF" and data[8:12] == b"WEBP" and len(data) >= 30:
        if data[12:16] == b"VP8X":
            return number(24, 3) + 1, number(27, 3) + 1
        if data[12:16] == b"VP8 ":
            return number(26, 2) & 0x3FFF, number(28, 2) & 0x3FFF
        if data[12:16] == b"VP8L":
            bits = number(21, 4)
            return (bits & 0x3FFF) + 1, ((bits >> 14) & 0x3FFF) + 1
        return None
    if data[:2] == b"\xff\xd8":
        position = 2
        while position + 9 <= len(data) and data[position] == 0xFF:
            marker = data[position + 1]
            if marker == 0xFF:
                position += 1
            elif marker == 0x01 or 0xD0 <= marker <= 0xD9:
                position += 2
            elif 0xC0 <= marker <= 0xCF and marker not in (0xC4, 0xC8, 0xCC):
                return number(position + 7, 2, "big"), number(position + 5, 2, "big")
            else:
                position += 2 + number(position + 2, 2, "big")
    return None


def _refused_image(message: str) -> OpenAIError:
    return OpenAIError(message, status_code=400, code="unsupported_value", param="messages")


def _check_image(encoded: str) -> None:
    try:
        data = base64.b64decode(encoded, validate=True)
    except (binascii.Error, ValueError):
        raise _refused_image("An image of the request is not valid base64.") from None
    if len(data) > IMAGE_MAX_BYTES:
        raise _refused_image(
            f"The kimi backend takes images up to {IMAGE_MAX_BYTES} bytes; scale the image down.")
    size = image_size(data)
    if size is None or min(size) <= 0:
        raise _refused_image("The size of an image could not be read; send png, jpeg, gif or webp.")
    if max(size) > IMAGE_MAX_EDGE:
        raise _refused_image(
            f"The kimi backend takes images up to {IMAGE_MAX_EDGE} pixels on the longer side, "
            f"this one has {size[0]}x{size[1]}; scale it down.")


def prepare_request(req: ChatCompletionRequest) -> ChatCompletionRequest:
    """Take the inline images out of the messages and remember them for this request.

    The text keeps a marker ``[IMAGE n]`` where each image stood; the images travel to the CLI
    as image blocks in the same order. Only ``data:`` URLs are accepted: without tools the CLI
    cannot fetch anything, and silently dropping an image would let the model answer blind."""
    blocks: list[dict[str, str]] = []
    messages = []
    for message in req.messages:
        if not isinstance(message.content, list):
            messages.append(message)
            continue
        content: list[Any] = []
        for part in message.content:
            if not (isinstance(part, dict) and part.get("type") == "image_url"):
                content.append(part)
                continue
            image = part.get("image_url")
            url = str(image.get("url", "")) if isinstance(image, dict) else ""
            match = _IMAGE_DATA_URL.fullmatch(url)
            if match is None:
                raise OpenAIError(
                    "The kimi backend accepts images only as base64 data: URLs "
                    "(png, jpeg, gif or webp).",
                    status_code=400, code="unsupported_value", param="messages")
            data = "".join(match[2].split())
            _check_image(data)
            blocks.append({"type": "image", "mimeType": match[1], "data": data})
            content.append({"type": "text", "text": f"[IMAGE {len(blocks)}]"})
        messages.append(message.model_copy(update={"content": content}))
    _images.set(tuple(blocks))
    return req.model_copy(update={"messages": messages}) if blocks else req


# ---------------------------------------------------------------------------
# Per-request home
# ---------------------------------------------------------------------------

def _toml_value(value: Any) -> str:
    if isinstance(value, bool):
        return "true" if value else "false"
    if isinstance(value, (int, float)):
        return repr(value)
    if isinstance(value, str):
        # A JSON string is a valid TOML basic string, except for DEL, which TOML wants escaped.
        return json.dumps(value, ensure_ascii=False).replace("\x7f", "\\u007f")
    if isinstance(value, list):
        return "[" + ", ".join(_toml_value(v) for v in value) + "]"
    if isinstance(value, dict):
        return "{ " + ", ".join(f"{json.dumps(k)} = {_toml_value(v)}" for k, v in value.items()) + " }"
    raise KimiConfigError(f"kimi CLI configuration holds a value of unsupported type {type(value).__name__}")


def _toml_table(table: dict[str, Any], path: tuple[str, ...]) -> list[str]:
    lines = [f"[{'.'.join(json.dumps(p) for p in path)}]"] if path else []
    nested = []
    for key, value in table.items():
        if isinstance(value, dict):
            nested.append((key, value))
        else:
            lines.append(f"{json.dumps(key)} = {_toml_value(value)}")
    for key, value in nested:
        lines += ["", *_toml_table(value, (*path, key))]
    return lines


def build_config(persistent: dict[str, Any]) -> str:
    """The config.toml of a per-request home: account and model settings of `persistent`, no
    telemetry, no tool, and a rule that denies every permission."""
    config: dict[str, Any] = {k: persistent[k] for k in _KEPT_SETTINGS if k in persistent}
    config["telemetry"] = False
    config["loop_control"] = dict(_LOOP_CONTROL)
    config["image"] = {"max_edge_px": IMAGE_MAX_EDGE}
    config["tools"] = {"enabled": ["NoSuchTool"], "disabled": list(_DISABLED_TOOLS)}
    config["permission"] = {"rules": [{"decision": "deny", "pattern": "*"}]}
    text = "\n".join(_toml_table(config, ())) + "\n"
    try:
        written = tomllib.loads(text)
    except tomllib.TOMLDecodeError as exc:
        raise KimiConfigError("the per-request kimi configuration could not be written") from exc
    if written != config:
        raise KimiConfigError("the per-request kimi configuration differs from what was meant to be written")
    return text


def _prepare_home(root: Path) -> tuple[Path, Path]:
    """Create the throw-away home and the empty working directory below `root`."""
    persistent = Path(KIMI_HOME)
    config = build_config(_load_config())
    home, work = root / "home", root / "work"
    home.mkdir(mode=0o700)
    work.mkdir()
    (root / "tmp").mkdir(mode=0o700)
    for name in ("credentials", "oauth"):
        target = persistent / name
        target.mkdir(mode=0o700, exist_ok=True)
        (home / name).symlink_to(target.resolve(), target_is_directory=True)
    for name in ("device_id", "region"):
        if (persistent / name).is_file():
            shutil.copyfile(persistent / name, home / name)
    (home / "config.toml").write_text(config, encoding="utf-8")
    (home / "SYSTEM.md").write_text(_SYSTEM_PROMPT, encoding="utf-8")
    return home, work


def _environment(home: Path) -> dict[str, str]:
    env = {k: v for k, v in os.environ.items() if not _DROPPED_ENV.search(k)}
    env.update({
        "HOME": str(home),
        "KIMI_CODE_HOME": str(home),
        # Anything the CLI puts aside goes the same way as its home.
        "TMPDIR": str(home.parent / "tmp"),
        "KIMI_DISABLE_TELEMETRY": "1",
        "KIMI_DISABLE_CRON": "1",
        "KIMI_CODE_NO_AUTO_UPDATE": "1",
        "KIMI_CODE_BUILTIN_PRODUCT_SKILLS": "0",
    })
    return env


# ---------------------------------------------------------------------------
# ACP session
# ---------------------------------------------------------------------------

class _Connection:
    """The JSON-RPC side of one ``kimi acp`` process."""

    def __init__(self, proc: asyncio.subprocess.Process, stderr: cli_process.StderrDrain) -> None:
        self._proc = proc
        self._stderr = stderr
        self._last_id = 0

    def _write(self, message: dict[str, Any]) -> None:
        # Not drained on purpose: the loop that follows reads stdout while the transport sends,
        # so a large prompt cannot end in both sides waiting for each other.
        self._proc.stdin.write((json.dumps({"jsonrpc": "2.0", **message}) + "\n").encode("utf-8"))

    def send(self, method: str, params: dict[str, Any]) -> int:
        self._last_id += 1
        self._write({"id": self._last_id, "method": method, "params": params})
        return self._last_id

    async def receive(self) -> dict[str, Any]:
        """The next message of the CLI. A request of the CLI (it asks for a permission or a
        client function) is refused and ends the run: without tools it has nothing to ask."""
        while True:
            try:
                line = await self._proc.stdout.readline()
            except ValueError as exc:
                raise RuntimeError("kimi CLI sent a line longer than the gateway accepts") from exc
            if not line:
                await self._proc.wait()
                err = (await self._stderr.tail()).decode(errors="replace").strip()
                raise RuntimeError(
                    f"kimi CLI exited with code {self._proc.returncode}: {clip_redacted(err, 300)}")
            try:
                message = json.loads(line)
            except (json.JSONDecodeError, ValueError):
                continue
            if not isinstance(message, dict):
                continue
            if "method" in message and "id" in message:
                self._write({"id": message["id"], "error": {"code": -32601, "message": "denied"}})
                raise RuntimeError(
                    f"kimi CLI asked the gateway for {clip_redacted(str(message['method']), 60)} "
                    "although every tool is switched off; the run was stopped")
            return message

    async def call(self, method: str, params: dict[str, Any]) -> dict[str, Any]:
        request_id = self.send(method, params)
        while True:
            message = await self.receive()
            if message.get("id") == request_id:
                return _result(message)


def _result(message: dict[str, Any]) -> dict[str, Any]:
    error = message.get("error")
    if error is None:
        return message.get("result") or {}
    data = error.get("data")
    details = data.get("details") if isinstance(data, dict) else None
    text = " ".join(str(t) for t in (error.get("message"), details) if t)
    if _NOT_IN_PLAN in text.lower():
        raise _model_not_found(
            "The requested model is not available on the Kimi subscription of this gateway: "
            f"{clip_redacted(text, 300)}")
    if error.get("code") == -32000:
        raise RuntimeError(f"kimi CLI authentication failed: {clip_redacted(text, 300)}")
    raise RuntimeError(f"kimi CLI error {error.get('code')}: {clip_redacted(text, 300)}")


def _option(result: dict[str, Any], config_id: str) -> dict[str, Any]:
    for option in result.get("configOptions") or []:
        if isinstance(option, dict) and option.get("id") == config_id:
            return option
    return {}


async def _configure(
    connection: _Connection, session: dict[str, Any], model: str | None, reasoning_effort: str | None
) -> None:
    session_id = session["sessionId"]
    state = session
    if model and model != _option(state, "model").get("currentValue"):
        state = await connection.call(
            "session/set_config_option", {"sessionId": session_id, "configId": "model", "value": model})
    if not reasoning_effort:
        return
    offered = [o.get("value") for o in _option(state, "thinking").get("options") or []]
    for level in _THINKING_PREFERENCE.get(reasoning_effort, ()):
        if level not in offered:
            continue
        try:
            await connection.call(
                "session/set_config_option", {"sessionId": session_id, "configId": "thinking", "value": level})
            return
        except RuntimeError as exc:
            # After a model switch the CLI can still list the level of the model before.
            if _UNKNOWN_LEVEL not in str(exc):
                raise
    # Nothing has been sent to the model yet. Running at its default would claim a level that was
    # never applied.
    raise OpenAIError(
        f"The Kimi model {_short(model or str(_option(state, 'model').get('currentValue')))} takes "
        f"no thinking level for reasoning_effort={reasoning_effort} "
        f"(listed: {', '.join(map(str, offered)) or 'none'}); leave the parameter out.",
        status_code=400, code="unsupported_value", param="reasoning_effort",
        headers={"x-cli-proxy-provider": "kimi"})


def _count(usage: dict[str, Any], key: str) -> int:
    value = usage.get(key)
    return value if isinstance(value, int) else 0


def read_transcript(home: Path, session_id: str) -> UsageParts:
    """Token usage of the session from its transcript. Also the last line of defence: a
    transcript that shows tools offered to the model, or a summarised request, fails the run."""
    transcripts = list(home.glob(f"sessions/*/{session_id}/agents/main/wire.jsonl"))
    if not transcripts:
        log.warning("kimi: no session transcript found; usage is reported as zero")
        return UsageParts()
    uncached = cached = output = 0
    with open(transcripts[0], encoding="utf-8", errors="replace") as handle:
        for line in handle:
            try:
                record = json.loads(line)
            except (json.JSONDecodeError, ValueError):
                continue
            if not isinstance(record, dict):
                continue
            if record.get("type") == "llm.tools_snapshot" and record.get("tools"):
                raise RuntimeError(
                    "kimi CLI offered tools to the model although every tool is switched off; "
                    "the answer is discarded")
            if str(record.get("type", "")).startswith(_COMPACTION_RECORDS):
                raise _context_too_long()
            if record.get("type") == "usage.record" and isinstance(record.get("usage"), dict):
                usage = record["usage"]
                uncached += _count(usage, "inputOther") + _count(usage, "inputCacheCreation")
                cached += _count(usage, "inputCacheRead")
                output += _count(usage, "output")
    return UsageParts(input_tokens=uncached + cached, output_tokens=output, cached_tokens=cached)


def _token_refresh_running() -> bool:
    now = time.time()
    for lock in (Path(KIMI_HOME) / "oauth").glob("*.lock"):
        try:
            if now - lock.stat().st_mtime < _REFRESH_LOCK_STALE_SECONDS:
                return True
        except OSError:
            continue
    return False


async def _wait_for_token_refresh() -> None:
    deadline = time.monotonic() + _REFRESH_LOCK_STALE_SECONDS
    while _token_refresh_running() and time.monotonic() < deadline:
        await asyncio.sleep(0.1)


async def _stop(proc: asyncio.subprocess.Process) -> None:
    """cli_process.stop, but not in the middle of a token renewal of a CLI that still runs.

    Shielded: after a disconnect the request is cancelled again at every further wait. The wait
    is bounded by the lock's own lifetime."""
    with anyio.CancelScope(shield=True):
        try:
            if proc.returncode is None:
                await _wait_for_token_refresh()
        finally:
            await cli_process.stop(proc)


async def _session(
    root: Path, prompt: str, model: str | None, reasoning_effort: str | None
) -> AsyncIterator[tuple[str, Any]]:
    home, work = _prepare_home(root)
    proc = await cli_process.spawn(
        "kimi", "acp",
        label="kimi",
        stdin=asyncio.subprocess.PIPE,
        stdout=asyncio.subprocess.PIPE,
        stderr=asyncio.subprocess.PIPE,
        cwd=str(work),
        env=_environment(home),
        limit=_LINE_LIMIT,
    )
    stderr = cli_process.StderrDrain(proc.stderr)
    connection = _Connection(proc, stderr)
    try:
        async with asyncio.timeout(cli_process.timeout(CLI_TIMEOUT_SECONDS)):
            await connection.call("initialize", {
                "protocolVersion": 1,
                # With session notices the CLI reports its retries beside the answer, not inside it.
                "clientCapabilities": {"fs": {"readTextFile": False, "writeTextFile": False},
                                       "terminal": False, "session": {"notices": {}}},
            })
            session = await connection.call("session/new", {"cwd": str(work), "mcpServers": []})
            session_id = str(session.get("sessionId") or "")
            if not re.fullmatch(r"[A-Za-z0-9_\-]+", session_id):
                raise RuntimeError("kimi CLI opened no session")
            await _configure(connection, session, model, reasoning_effort)

            request_id = connection.send("session/prompt", {
                "sessionId": session_id,
                "prompt": [{"type": "text", "text": prompt}, *_images.get()],
            })
            answered = False
            while True:
                message = await connection.receive()
                if message.get("id") == request_id:
                    stop_reason = _result(message).get("stopReason")
                    break
                if message.get("method") != "session/update":
                    continue
                update = (message.get("params") or {}).get("update") or {}
                kind = str(update.get("sessionUpdate", ""))
                if kind.startswith("tool_call"):
                    raise RuntimeError(
                        "kimi CLI started a tool call although every tool is switched off; "
                        "the run was stopped")
                if kind == "notice":
                    note = clip_redacted(f"{update.get('title')}: {update.get('description')}", 300)
                    log.warning("kimi CLI notice: %s", note)
                    if answered and str(update.get("title", "")).startswith(_RETRY_NOTICE):
                        raise RuntimeError(
                            "kimi CLI repeated the model request after part of the answer was "
                            f"already delivered: {note}")
                if kind == "agent_message_chunk":
                    text = (update.get("content") or {}).get("text")
                    if text == _COMPACTION_NOTE and not answered:
                        raise _context_too_long()
                    if text:
                        answered = True
                        yield ("delta", text)
            if stop_reason != "end_turn" or not answered:
                raise RuntimeError(
                    f"kimi CLI finished without a complete answer (stopReason={stop_reason})")

            # The transcript is complete once the CLI has exited.
            proc.stdin.close()
            try:
                async with asyncio.timeout(_EXIT_GRACE_SECONDS):
                    await proc.wait()
            except TimeoutError:
                log.warning("kimi CLI did not exit after its input was closed; stopping it")
                await _stop(proc)
        yield ("usage", read_transcript(home, session_id))
    except TimeoutError:
        if cli_process.caller_limited():
            raise cli_process.caller_timeout("kimi CLI") from None
        raise RuntimeError(f"kimi CLI timed out after {CLI_TIMEOUT_SECONDS} seconds") from None
    finally:
        # Also after a clean exit: stop() then only reaches helpers that still hold the output.
        try:
            await _stop(proc)
        finally:
            await stderr.close()


async def stream(
    prompt: str, model: str | None, max_tokens: int | None, *, reasoning_effort: str | None = None
) -> AsyncIterator[tuple[str, Any]]:
    """Stream one answer as ("delta", text) events followed by ("usage", UsageParts).

    `max_tokens` is accepted for the common adapter signature; the CLI has no such limit.
    """
    model_id = resolve_model(model)
    async with cli_process.slot(_semaphore, "kimi CLI"):
        async with ephemeral_dir() as root:
            async with aclosing(_session(root, prompt, model_id, reasoning_effort)) as events:
                async for event in events:
                    yield event


async def complete_with_usage(
    prompt: str, model: str | None, max_tokens: int | None, *, reasoning_effort: str | None = None
) -> tuple[str, UsageParts]:
    """One complete answer with its token usage."""
    chunks: list[str] = []
    usage = UsageParts()
    async with aclosing(stream(prompt, model, max_tokens, reasoning_effort=reasoning_effort)) as events:
        async for kind, payload in events:
            if kind == "delta":
                chunks.append(payload)
            else:
                usage = payload
    return "".join(chunks), usage
