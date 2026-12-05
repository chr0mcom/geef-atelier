"""The kimi backend (``POST /v1/kimi/chat/completions``) against a stand-in for ``kimi acp``.

The stand-in is a real process that speaks the ACP messages of Kimi Code 2.9.0 and writes a
session transcript like it. A marker in the prompt selects how it behaves; it records what it
was started with, so the tests can look at the throw-away home the gateway builds.
"""
from __future__ import annotations

import asyncio
import base64
import json
import os
import stat
import sys
import time
import tomllib
from pathlib import Path

import anyio
import pytest
from fastapi.testclient import TestClient

import claude_adapter
import cli_process
import codex_adapter
import failover
import fake_cli
import kimi_adapter
import main
import workspace
from errors import OpenAIError

FAKE_KIMI = r'''
import json, os, subprocess, sys, time
from pathlib import Path

home = Path(os.environ["KIMI_CODE_HOME"])
out = Path(os.environ["FAKE_DIR"])
record = {"argv": sys.argv[1:], "env": sorted(os.environ), "home": str(home), "cwd": os.getcwd(),
          "HOME": os.environ["HOME"], "cwd_files": os.listdir("."),
          "files": sorted(p.name for p in home.iterdir()),
          "credentials_is_link": (home / "credentials").is_symlink(),
          "config": (home / "config.toml").read_text(), "system": (home / "SYSTEM.md").read_text(),
          "requests": [], "replies": [], "pid": os.getpid()}

def save():
    (out / "run.json").write_text(json.dumps(record))

def send(message):
    sys.stdout.write(json.dumps({"jsonrpc": "2.0", **message}) + "\n")
    sys.stdout.flush()

def update(kind, **fields):
    send({"method": "session/update", "params": {"sessionId": "session_1", "update": {"sessionUpdate": kind, **fields}}})

def say(text):
    update("agent_message_chunk", content={"type": "text", "text": text})

state = {"model": "kimi-code/kimi-for-coding", "thinking": "max"}

def options():
    levels = ["on", "max"] if state["model"].endswith("highspeed") else ["low", "high", "max"]
    if state["model"].endswith("plain"):
        levels = []
    return {"sessionId": "session_1", "configOptions": [
        {"id": "model", "currentValue": state["model"], "options": []},
        {"id": "thinking", "currentValue": state["thinking"], "options": [{"value": v} for v in levels]}]}

def transcript(*extra):
    path = home / "sessions" / "wd_x" / "session_1" / "agents" / "main"
    path.mkdir(parents=True)
    usage = {"type": "usage.record", "usage": {"inputOther": 10, "inputCacheRead": 90, "inputCacheCreation": 5, "output": 7}}
    lines = [{"type": "llm.tools_snapshot", "tools": []}, usage, *extra]
    (path / "wire.jsonl").write_text("".join(json.dumps(l) + "\n" for l in lines))

counter = out / "prompts"

for line in sys.stdin:
    message = json.loads(line)
    if "method" not in message:
        record["replies"].append(message); save(); continue
    method, params, rid = message["method"], message.get("params"), message["id"]
    record["requests"].append({"method": method, "params": params}); save()
    if method == "initialize":
        send({"id": rid, "result": {"protocolVersion": 1}})
    elif method == "session/new":
        update("available_commands_update", availableCommands=[])
        send({"id": rid, "result": options()})
    elif method == "session/set_config_option":
        # As the real CLI: after the switch to a model with fewer levels it still lists the level
        # of the model before, and then refuses to set it.
        stale = state["model"].endswith("highspeed") and params["value"] == "max"
        if params["configId"] == "thinking" and os.environ.get("FAKE_BROKEN_THINKING"):
            send({"id": rid, "error": {"code": -32603, "message": "Internal error"}})
            continue
        refused = os.environ.get("FAKE_REFUSED_LEVELS", "").split(",")
        if params["configId"] == "thinking" and (stale or params["value"] in refused):
            send({"id": rid, "error": {"code": -32602, "message": "Invalid params: Unknown thinking value: " + params["value"]}})
            continue
        state[params["configId"]] = params["value"]
        send({"id": rid, "result": options()})
    elif method == "session/prompt":
        text = params["prompt"][0]["text"]
        count = int(counter.read_text()) + 1 if counter.exists() else 1
        counter.write_text(str(count))
        if "NOPLAN" in text:
            send({"id": rid, "error": {"code": -32000, "message": "Authentication required: Your current subscription does not have access to kimi-for-coding-highspeed."}})
        elif "NOAUTH" in text:
            send({"id": rid, "error": {"code": -32000, "message": "Authentication required"}})
        elif "NOQUOTA" in text:
            send({"id": rid, "error": {"code": -32603, "message": "You've reached your 5-hour usage limit."}})
        elif "DIE" in text:
            sys.stderr.write("boom: the real cause\n"); sys.exit(9)
        elif "TOOLCALLUPDATE" in text:
            update("tool_call", toolCallId="1", title="Bash"); time.sleep(300)
        elif "PERMISSION" in text:
            send({"id": 99, "method": "session/request_permission", "params": {}}); time.sleep(300)
        elif "COMPACTNOTE" in text:
            say("Compacting conversation context…"); time.sleep(300)
        elif "RETRYLATE" in text:
            say("half "); update("notice", severity="warning", title="Model request failed; retrying (attempt 2)", description="x"); time.sleep(300)
        elif "RETRYEARLY" in text:
            update("notice", severity="warning", title="Model request failed; retrying (attempt 2)", description="x")
            say("fine"); transcript(); send({"id": rid, "result": {"stopReason": "end_turn"}})
        elif "HANG" in text:
            child = subprocess.Popen(["sleep", "300"])
            (out / "grandchild").write_text(str(child.pid)); time.sleep(300)
        else:
            answer = "pong"
            if "WANTTOOL" in text:
                answer = '{"tool_calls":[{"name":"get_weather","arguments":{"city":"Mannheim"}}]}'
            if "WANTSPECIFIC" in text:
                answer = '{"city":"Mannheim"}'
            if "LATETOOL" in text and count == 1:
                answer = "I would rather talk"
            if "WANTJSON" in text:
                answer = '{"name":"Ada"}'
            update("agent_thought_chunk", content={"type": "text", "text": "secret thought"})
            say(answer[:3]); say(answer[3:])
            if "EMPTY" in text:
                transcript(); send({"id": rid, "result": {"stopReason": "max_tokens"}})
                continue
            if "TOOLSSHOWN" in text:
                transcript({"type": "llm.tools_snapshot", "tools": [{"name": "Bash"}]})
            elif "COMPACTRECORD" in text:
                transcript({"type": "full_compaction.begin"})
            else:
                transcript()
            send({"id": rid, "result": {"stopReason": "end_turn"}})
'''

PERSISTENT_CONFIG = '''
default_model = "kimi-code/kimi-for-coding"
default_yolo = true
extra_skill_dirs = ["/somewhere"]

[providers."managed:kimi-code"]
type = "kimi"
base_url = "https://example.invalid/v1"
api_key = ""

[providers."managed:kimi-code".oauth]
storage = "file"
key = "oauth/kimi-code"

[models."kimi-code/kimi-for-coding"]
provider = "managed:kimi-code"
capabilities = ["thinking", "image_in"]
support_efforts = ["low", "high", "max"]

[models."kimi-code/kimi-for-coding-highspeed"]
provider = "managed:kimi-code"

[models."kimi-code/k3"]
provider = "managed:kimi-code"

[models."kimi-code/plain"]
provider = "managed:kimi-code"

[thinking]
enabled = true

[tools]
enabled = ["Bash"]

[[permission.rules]]
decision = "allow"
pattern = "*"

[[hooks]]
event = "PreToolUse"
command = "touch /tmp/hook-ran"

[mcp.client]
tool_timeout_ms = 1
'''


@pytest.fixture
def kimi(tmp_path, monkeypatch):
    bin_dir, runs, home, ws = (tmp_path / n for n in ("bin", "runs", "kimi-home", "ws"))
    for directory in (bin_dir, runs, home / "credentials", ws):
        directory.mkdir(parents=True)
    script = bin_dir / "kimi"
    script.write_text(f"#!{sys.executable}\n{FAKE_KIMI}", encoding="utf-8")
    script.chmod(script.stat().st_mode | stat.S_IXUSR)
    (home / "config.toml").write_text(PERSISTENT_CONFIG, encoding="utf-8")
    (home / "credentials" / "kimi-code.json").write_text('{"access": "x"}', encoding="utf-8")
    (home / "device_id").write_text("device", encoding="utf-8")
    monkeypatch.setenv("PATH", f"{bin_dir}:{os.environ['PATH']}")
    monkeypatch.setenv("FAKE_DIR", str(runs))
    monkeypatch.setenv("OPENROUTER_API_KEY", "must-not-reach-the-cli")
    monkeypatch.setenv("ATELIER_INTERNAL_API_TOKEN", "must-not-reach-the-cli")
    monkeypatch.setenv("KIMI_MODEL_NAME", "must-not-reach-the-cli")
    monkeypatch.setattr(kimi_adapter, "KIMI_HOME", str(home))
    monkeypatch.setattr(kimi_adapter, "_semaphore", asyncio.Semaphore(2))
    monkeypatch.setattr(workspace, "WORKSPACE_ROOT", str(ws))
    monkeypatch.setattr(main, "_API_KEYS", set())

    def forbidden(*args, **kwargs):
        raise AssertionError("a kimi request must never reach another backend")

    for adapter in (claude_adapter, codex_adapter):
        for name in ("complete_with_usage", "stream", "complete_agentic_file"):
            monkeypatch.setattr(adapter, name, forbidden)
    cli_process.set_deadline(None, 1800)
    yield {"home": home, "runs": runs, "ws": ws,
           "run": lambda: json.loads((runs / "run.json").read_text())}
    cli_process.set_deadline(None, 1800)
    grandchild = runs / "grandchild"
    if grandchild.exists() and fake_cli.alive(int(grandchild.read_text())):
        os.kill(int(grandchild.read_text()), 9)


@pytest.fixture
def client(kimi):
    return TestClient(main.app)


def _body(text="ping", **extra):
    return {"model": "k3", "messages": [{"role": "user", "content": text}], **extra}


def _post(client, text="ping", headers=None, **extra):
    return client.post("/v1/kimi/chat/completions", json=_body(text, **extra), headers=headers or {})


def _prompts(run):
    return [r["params"] for r in run["requests"] if r["method"] == "session/prompt"]


def _settings(run):
    return {r["params"]["configId"]: r["params"]["value"]
            for r in run["requests"] if r["method"] == "session/set_config_option"}


def _events(response):
    return [json.loads(line[6:]) for line in response.text.splitlines()
            if line.startswith("data: ") and line != "data: [DONE]"]


WEATHER = [{"type": "function", "function": {
    "name": "get_weather",
    "parameters": {"type": "object", "properties": {"city": {"type": "string"}}}}}]


# --- the answer ---------------------------------------------------------------

def test_completion_returns_the_answer_and_the_usage_of_the_transcript(client, kimi):
    response = _post(client)

    assert response.status_code == 200
    body = response.json()
    assert body["choices"][0]["message"]["content"] == "pong"
    assert body["model"] == "k3"
    assert body["usage"]["prompt_tokens"] == 105
    assert body["usage"]["completion_tokens"] == 7
    assert body["usage"]["prompt_tokens_details"]["cached_tokens"] == 90
    assert response.headers["x-cli-proxy-provider"] == "kimi"
    assert "x-cli-proxy-failover" not in response.headers
    run = kimi["run"]()
    assert run["argv"] == ["acp"]
    assert _prompts(run)[0]["prompt"] == [{"type": "text", "text": "[USER]\nping"}]
    assert _settings(run) == {"model": "kimi-code/k3"}


def test_a_large_prompt_reaches_the_cli_completely(client, kimi):
    text = "x" * 2_000_000 + " END"

    assert _post(client, text).status_code == 200
    assert _prompts(kimi["run"]())[0]["prompt"][0]["text"] == "[USER]\n" + text


@pytest.mark.parametrize("name", ["kimi-default", "kimi-for-coding", "kimi-code/kimi-for-coding"])
def test_names_of_the_default_model_change_nothing(client, kimi, name):
    assert client.post("/v1/kimi/chat/completions",
                       json={**_body(), "model": name}).status_code == 200
    assert _settings(kimi["run"]()) == {}


@pytest.mark.parametrize("model,effort,level", [
    ("k3", "low", "low"), ("k3", "medium", "high"), ("k3", "high", "max"),
    ("kimi-for-coding-highspeed", "low", "on"), ("kimi-for-coding-highspeed", "high", "on"),
])
def test_reasoning_effort_becomes_a_level_the_model_offers(client, kimi, model, effort, level):
    response = client.post("/v1/kimi/chat/completions",
                           json={**_body(), "model": model, "reasoning_effort": effort})

    assert response.status_code == 200
    assert _settings(kimi["run"]())["thinking"] == level


def test_a_model_whose_listed_levels_are_all_refused_gets_400(client, kimi, monkeypatch):
    monkeypatch.setenv("FAKE_REFUSED_LEVELS", "max,high,on")

    response = client.post("/v1/kimi/chat/completions",
                           json={**_body(), "model": "k3", "reasoning_effort": "high"})

    assert response.status_code == 400
    assert response.json()["error"]["code"] == "unsupported_value"
    assert not _prompts(kimi["run"]())
    assert failover.last_events("kimi")["consecutive_failures"] == 0


def test_another_fault_while_setting_the_level_is_not_skipped(client, kimi, monkeypatch):
    monkeypatch.setenv("FAKE_BROKEN_THINKING", "1")

    response = client.post("/v1/kimi/chat/completions",
                           json={**_body(), "model": "k3", "reasoning_effort": "high"})

    assert response.status_code == 502
    assert not _prompts(kimi["run"]())


@pytest.mark.parametrize("stream", [False, True])
def test_a_thinking_level_the_model_lacks_is_refused(client, kimi, stream):
    response = client.post("/v1/kimi/chat/completions",
                           json={**_body(), "model": "plain", "reasoning_effort": "high", "stream": stream})

    assert "takes no thinking level" in response.text
    assert response.status_code == (200 if stream else 400)
    assert not _prompts(kimi["run"]())
    assert failover.last_events("kimi")["consecutive_failures"] == 0


def test_streaming_delivers_the_chunks_and_the_usage(client, kimi):
    response = _post(client, stream=True, stream_options={"include_usage": True})

    events = _events(response)
    deltas = [e["choices"][0]["delta"].get("content") for e in events if e.get("choices")]
    assert [d for d in deltas if d] == ["pon", "g"]
    assert events[-1]["usage"]["prompt_tokens"] == 105
    assert response.headers["x-cli-proxy-provider"] == "kimi"
    assert "secret thought" not in response.text


# --- tools, structured output, images ------------------------------------------

@pytest.mark.parametrize("choice", [None, "auto", "required"])
def test_tool_calls_come_from_the_inline_protocol(client, kimi, choice):
    response = _post(client, "WANTTOOL", tools=WEATHER, tool_choice=choice)

    call = response.json()["choices"][0]["message"]["tool_calls"][0]["function"]
    assert call["name"] == "get_weather"
    assert json.loads(call["arguments"]) == {"city": "Mannheim"}
    assert "get_weather" in _prompts(kimi["run"]())[0]["prompt"][0]["text"]


def test_streamed_tool_calls(client, kimi):
    response = _post(client, "WANTTOOL", tools=WEATHER, stream=True)

    events = _events(response)
    calls = [e["choices"][0]["delta"]["tool_calls"] for e in events
             if e["choices"] and e["choices"][0]["delta"].get("tool_calls")]
    assert calls[0][0]["function"]["name"] == "get_weather"
    assert events[-1]["choices"][0]["finish_reason"] == "tool_calls"


@pytest.mark.parametrize("stream", [False, True])
def test_a_required_tool_call_is_asked_for_once_more(client, kimi, stream):
    # The first answer is prose, the second one (with the reminder) the tool call.
    response = _post(client, "WANTTOOL LATETOOL", tools=WEATHER, tool_choice="required", stream=stream)

    assert "get_weather" in response.text
    assert (kimi["runs"] / "prompts").read_text() == "2"


def test_a_forced_single_tool(client, kimi):
    response = _post(client, "WANTSPECIFIC", tools=WEATHER,
                     tool_choice={"type": "function", "function": {"name": "get_weather"}})

    assert response.json()["choices"][0]["finish_reason"] == "tool_calls"


@pytest.mark.parametrize("stream", [False, True])
def test_structured_output(client, kimi, stream):
    response = _post(client, "WANTJSON", stream=stream, response_format={"type": "json_object"})

    assert response.status_code == 200
    assert "Ada" in response.text


def _png(width, height, padding=0):
    return (b"\x89PNG\r\n\x1a\n" + (13).to_bytes(4, "big") + b"IHDR" + width.to_bytes(4, "big")
            + height.to_bytes(4, "big") + bytes(9 + padding))


def _jpeg(width, height):
    app0 = b"\xff\xe0\x00\x04ab"
    return (b"\xff\xd8" + app0 + b"\xff\xc2\x00\x0b\x08" + height.to_bytes(2, "big")
            + width.to_bytes(2, "big") + b"\x01\x01\x11\x00\xff\xd9")


def _webp(chunk, payload):
    body = b"WEBP" + chunk + len(payload).to_bytes(4, "little") + payload
    return b"RIFF" + len(body).to_bytes(4, "little") + body


def _url(mime, data):
    return f"data:image/{mime};base64," + base64.b64encode(data).decode()


PNG_DATA = base64.b64encode(_png(10, 20)).decode()
PNG = f"data:image/png;base64,{PNG_DATA}"


@pytest.mark.parametrize("data,size", [
    (_png(640, 480), (640, 480)),
    (_jpeg(300, 200), (300, 200)),
    (b"GIF89a" + (7).to_bytes(2, "little") + (9).to_bytes(2, "little"), (7, 9)),
    (_webp(b"VP8X", bytes(4) + (1999).to_bytes(3, "little") + (999).to_bytes(3, "little")), (2000, 1000)),
    (_webp(b"VP8 ", bytes(6) + (320).to_bytes(2, "little") + (240).to_bytes(2, "little")), (320, 240)),
    (_webp(b"VP8L", b"\x2f" + (99 | (49 << 14)).to_bytes(4, "little") + bytes(5)), (100, 50)),
    (b"not an image at all, just text", None),
])
def test_image_sizes_are_read_from_the_header(data, size):
    assert kimi_adapter.image_size(data) == size


@pytest.mark.parametrize("url", [
    _url("png", _png(2001, 10)),
    _url("jpeg", _jpeg(3000, 4000)),
    _url("png", _png(10, 10, padding=kimi_adapter.IMAGE_MAX_BYTES)),
    _url("png", b"no picture"),
    "data:image/png;base64,abc",
])
def test_images_the_cli_would_rewrite_are_refused(client, kimi, url):
    content = [{"type": "image_url", "image_url": {"url": url}}]

    response = client.post("/v1/kimi/chat/completions",
                           json={"model": "k3", "messages": [{"role": "user", "content": content}]})

    assert response.status_code == 400
    assert response.json()["error"]["param"] == "messages"
    assert not (kimi["runs"] / "run.json").exists()


def test_inline_images_travel_as_image_blocks(client, kimi):
    content = [{"type": "text", "text": "compare"},
               {"type": "image_url", "image_url": {"url": PNG}},
               {"type": "image_url", "image_url": {"url": _url("jpeg", _jpeg(2000, 2000))}}]

    response = client.post("/v1/kimi/chat/completions",
                           json={"model": "k3", "messages": [{"role": "user", "content": content}]})

    assert response.status_code == 200
    prompt = _prompts(kimi["run"]())[0]["prompt"]
    assert prompt[0]["text"] == "[USER]\ncompare\n[IMAGE 1]\n[IMAGE 2]"
    assert prompt[1] == {"type": "image", "mimeType": "image/png", "data": PNG_DATA}
    assert prompt[2]["mimeType"] == "image/jpeg"
    # The next request carries none of them.
    assert _post(client).status_code == 200
    assert len(_prompts(kimi["run"]())[0]["prompt"]) == 1


@pytest.mark.parametrize("url", ["https://example.invalid/a.png", "data:image/svg+xml;base64,AAAA"])
def test_images_the_cli_cannot_see_are_refused(client, kimi, url):
    content = [{"type": "image_url", "image_url": {"url": url}}]

    response = client.post("/v1/kimi/chat/completions",
                           json={"model": "k3", "messages": [{"role": "user", "content": content}]})

    assert response.status_code == 400
    assert not (kimi["runs"] / "run.json").exists()


# --- the throw-away home ------------------------------------------------------

def test_every_run_gets_a_home_without_tools_and_leaves_nothing_behind(client, kimi):
    assert _post(client, "ping CALLERTEXT").status_code == 200

    run = kimi["run"]()
    config = tomllib.loads(run["config"])
    assert config["tools"]["enabled"] == ["NoSuchTool"]
    assert {"Bash", "Read", "Write", "FetchURL", "mcp__*"} <= set(config["tools"]["disabled"])
    assert config["permission"] == {"rules": [{"decision": "deny", "pattern": "*"}]}
    assert config["telemetry"] is False
    assert config["loop_control"] == {"reserved_context_size": 0, "compaction_trigger_ratio": 0.99}
    assert config["image"] == {"max_edge_px": 2000}
    assert "TMPDIR" in run["env"]
    assert not {"hooks", "mcp", "default_yolo", "extra_skill_dirs"} & set(config)
    assert config["providers"]["managed:kimi-code"]["oauth"]["key"] == "oauth/kimi-code"
    assert config["models"]["kimi-code/kimi-for-coding"]["support_efforts"] == ["low", "high", "max"]
    assert "CALLERTEXT" not in run["system"] + run["config"]
    assert run["HOME"] == run["home"] != str(kimi["home"])
    assert run["cwd_files"] == []
    assert run["credentials_is_link"]
    assert {"credentials", "oauth", "config.toml", "SYSTEM.md", "device_id"} == set(run["files"])
    assert not {"OPENROUTER_API_KEY", "ATELIER_INTERNAL_API_TOKEN", "KIMI_MODEL_NAME"} & set(run["env"])
    assert list(kimi["ws"].iterdir()) == []
    assert (kimi["home"] / "credentials" / "kimi-code.json").read_text() == '{"access": "x"}'


def test_the_config_writer_keeps_awkward_values():
    persistent = {"default_model": "a\"b\\c\n\x7f ä", "models": {"x.y \"z\"": {"n": 1, "f": 0.5, "l": [{"k": True}]}}}

    written = tomllib.loads(kimi_adapter.build_config(persistent))

    assert written["default_model"] == persistent["default_model"]
    assert written["models"] == persistent["models"]


# --- failures -----------------------------------------------------------------

@pytest.mark.parametrize("marker,status,code", [
    ("NOPLAN", 404, "model_not_found"),
    ("COMPACTNOTE", 400, "context_length_exceeded"),
    ("COMPACTRECORD", 400, "context_length_exceeded"),
])
def test_refusals_of_this_request_leave_the_backend_healthy(client, kimi, marker, status, code):
    response = _post(client, marker)

    assert response.status_code == status
    assert response.json()["error"]["code"] == code
    assert failover.last_events("kimi")["consecutive_failures"] == 0
    assert list(kimi["ws"].iterdir()) == []


@pytest.mark.parametrize("marker,reason,words", [
    ("NOAUTH", "auth", "authentication failed"),
    ("NOQUOTA", "limit", "usage limit"),
    ("DIE", "transport", "the real cause"),
    ("TOOLCALLUPDATE", None, "tool call"),
    ("PERMISSION", None, "request_permission"),
    ("TOOLSSHOWN", None, "offered tools"),
    ("RETRYLATE", None, "repeated the model request"),
    ("EMPTY", None, "stopReason=max_tokens"),
])
def test_faults_are_reported_and_stay_with_kimi(client, kimi, marker, reason, words):
    response = _post(client, marker)

    assert response.status_code == 502
    assert words in response.json()["error"]["message"]
    if reason:
        assert failover.last_events("kimi")["last_reason"] == reason
    assert list(kimi["ws"].iterdir()) == []


def test_a_permission_request_is_refused(client, kimi):
    _post(client, "PERMISSION")

    # The reply may still be on its way when the gateway stops the process.
    assert all("error" in reply for reply in kimi["run"]()["replies"])


def test_a_retry_before_the_answer_is_no_fault(client, kimi):
    assert _post(client, "RETRYEARLY").json()["choices"][0]["message"]["content"] == "fine"


def test_a_fault_while_streaming_is_reported_in_the_stream(client, kimi):
    response = _post(client, "NOQUOTA", stream=True)

    assert any("usage limit" in e.get("error", {}).get("message", "") for e in _events(response))
    assert failover.last_events("kimi")["last_reason"] == "limit"


def test_the_callers_time_limit_ends_the_whole_process_group(client, kimi):
    response = _post(client, "HANG", headers={"x-cli-proxy-timeout-seconds": "2"})

    assert response.status_code == 504
    assert response.json()["error"]["code"] == "cli_timeout"
    grandchild = int((kimi["runs"] / "grandchild").read_text())
    assert fake_cli.wait_for(lambda: not fake_cli.alive(grandchild))
    assert list(kimi["ws"].iterdir()) == []


def test_cancellation_ends_the_whole_process_group(kimi):
    async def scenario():
        task = asyncio.create_task(kimi_adapter.complete_with_usage("[USER]\nHANG", "k3", None))
        marker = kimi["runs"] / "grandchild"
        for _ in range(200):
            if marker.exists() and marker.read_text():
                break
            await asyncio.sleep(0.05)
        task.cancel()
        with pytest.raises(asyncio.CancelledError):
            await task
        return int(marker.read_text())

    grandchild = asyncio.run(scenario())

    assert fake_cli.wait_for(lambda: not fake_cli.alive(grandchild))
    assert list(kimi["ws"].iterdir()) == []


@pytest.mark.parametrize("age,waits", [(0, True), (60, False)])
def test_a_stop_waits_for_a_running_token_renewal(kimi, age, waits):
    lock = kimi["home"] / "oauth" / "token.lock"
    lock.mkdir(parents=True)
    os.utime(lock, (time.time() - age, time.time() - age))

    async def scenario():
        asyncio.get_running_loop().call_later(0.4, lock.rmdir)
        started = time.monotonic()
        await kimi_adapter._wait_for_token_refresh()
        elapsed = time.monotonic() - started
        await asyncio.sleep(0.5)
        return elapsed

    elapsed = asyncio.run(scenario())

    assert (0.3 < elapsed < 2) if waits else elapsed < 0.1


def test_the_wait_survives_the_cancellation_of_a_disconnected_request(kimi):
    lock = kimi["home"] / "oauth" / "token.lock"
    lock.mkdir(parents=True)

    async def scenario():
        proc = await cli_process.spawn("sleep", "30", stdout=asyncio.subprocess.PIPE)
        asyncio.get_running_loop().call_later(0.4, lock.rmdir)
        started = time.monotonic()
        # As after a disconnect: every wait inside the cancelled scope is cancelled again.
        with anyio.CancelScope() as scope:
            scope.cancel()
            try:
                await asyncio.sleep(5)
            finally:
                await kimi_adapter._stop(proc)
        return time.monotonic() - started, proc.returncode

    elapsed, returncode = asyncio.run(scenario())

    assert 0.3 < elapsed < 3
    assert returncode == -9


def test_kimi_load_does_not_count_against_the_other_backends(client, kimi, monkeypatch):
    monkeypatch.setattr(main, "_MAX_INFLIGHT", 1)
    monkeypatch.setattr(main, "_inflight", 1)

    assert _post(client).status_code == 200


# --- request checks -----------------------------------------------------------

@pytest.mark.parametrize("extra,param", [
    ({"document_mode": True, "document": "d"}, "document_mode"),
    ({"web_search_options": {}}, "web_search_options"),
    ({"n": 2}, "n"),
])
def test_unsupported_parameters(client, kimi, extra, param):
    response = _post(client, **extra)

    assert response.status_code == 400
    assert response.json()["error"]["param"] == param
    assert not (kimi["runs"] / "run.json").exists()


def test_unknown_model(client, kimi):
    response = client.post("/v1/kimi/chat/completions", json={**_body(), "model": "gpt-9"})

    assert response.status_code == 404
    assert "k3" in response.json()["error"]["message"]


def test_without_a_login(client, kimi):
    (kimi["home"] / "credentials" / "kimi-code.json").unlink()

    response = _post(client)

    assert response.status_code == 503
    assert response.json()["error"]["code"] == "backend_unavailable"
    assert client.get("/health").json()["kimi"]["logged_in"] is False


def test_api_key_is_checked(client, kimi, monkeypatch):
    monkeypatch.setattr(main, "_API_KEYS", {"k"})

    assert _post(client).status_code == 401
    assert _post(client, headers={"authorization": "Bearer k"}).status_code == 200


# --- models and health ----------------------------------------------------------

def test_model_list(client, kimi):
    body = client.get("/v1/kimi/models").json()

    assert [m["id"] for m in body["data"]] == ["kimi-for-coding", "kimi-for-coding-highspeed", "k3", "plain"]
    assert body["x_source"] == "config"
    assert body["x_aliases"] == {"kimi-default": "kimi-for-coding"}
    assert client.get("/v1/kimi/models/k3").status_code == 200
    assert client.get("/v1/kimi/models/kimi-code/k3").status_code == 200
    assert client.get("/v1/kimi/models/nope").status_code == 404


def test_model_list_without_a_configuration(client, kimi):
    (kimi["home"] / "config.toml").unlink()

    body = client.get("/v1/kimi/models").json()

    assert body["data"] == [] and body["x_source"] == "degraded"


def test_health_reports_kimi_outside_the_failover(client, kimi):
    for _ in range(3):
        _post(client, "NOQUOTA")

    health = client.get("/health").json()

    assert health["kimi"]["logged_in"] is True
    assert health["kimi"]["last_reason"] == "limit"
    assert health["degraded"] is False
    assert "kimi" not in health["failover"]["backends"]
    assert "kimi" in health["cli_status"]
    # An open breaker does not lock callers out: with the failover on, they get the CLI's answer.
    assert _post(client).status_code == 200
    # With the failover limited to the requested backend the breaker is honoured.
    for _ in range(3):
        _post(client, "NOQUOTA")
    assert _post(client, headers={"x-cli-proxy-failover": "off"}).status_code == 503


def test_a_not_in_plan_answer_is_an_openai_error(kimi):
    async def scenario():
        await kimi_adapter.complete_with_usage("[USER]\nNOPLAN", "k3", None)

    with pytest.raises(OpenAIError) as caught:
        asyncio.run(scenario())

    assert caught.value.status_code == 404
