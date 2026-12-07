#!/usr/bin/env python3
"""
Builds and verifies the dual Streamer.bot export packages for sbot_stringreplace:
  - import.sb : Full Initial Setup (Core Action, Examples, Settings - Config, Settings - Language, Update Commands)
  - update.sb : Safe Core-Update (ONLY Core Action with identical GUIDs; preserves user Settings & Triggers)

Usage:
  python3 scripts/build_exports.py           # Generate import.sb and update.sb
  python3 scripts/build_exports.py --verify  # Verify import.sb, update.sb, main.cs, and README.md sync & integrity
"""

import argparse
import base64
import gzip
import json
import os
import re
import sys
import uuid

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
MAIN_CS_PATH = os.path.join(REPO_ROOT, "main.cs")
IMPORT_SB_PATH = os.path.join(REPO_ROOT, "import.sb")
UPDATE_SB_PATH = os.path.join(REPO_ROOT, "update.sb")
README_PATH = os.path.join(REPO_ROOT, "README.md")

# Deterministic namespace for new sbot_stringreplace GUIDs
UUID_NAMESPACE = uuid.UUID("c469b752-975a-4f38-8d2e-94c8e7c5a102")

# Preserved GUIDs from the original v1.0.0 Streamer.bot export (prevents duplicates on re-import!)
CORE_ACTION_ID = "cd2693b4-bd25-43d5-9f5a-7b2fb8669c8e"
CORE_CSHARP_SUBACTION_ID = "24986cfe-87ef-4979-b25f-a6691a103e37"
EXAMPLE_SINGLE_ACTION_ID = "775f5e29-fa0e-498a-a25e-411bcf7f92b5"
EXAMPLE_DICT_ACTION_ID = "cabf5459-92d0-4e12-a9ab-21892b106e18"
EXAMPLE_MULTI_ACTION_ID = "44412db8-984e-42cf-863e-717e5b601d83"

PORTABLE_REFERENCES = [
    r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\mscorlib.dll",
    r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.dll",
    r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Core.dll",
    r".\Newtonsoft.Json.dll",
    r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\PresentationFramework.dll",
    r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\PresentationCore.dll",
    r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll",
    r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Xaml.dll",
]

FORBIDDEN_SECRET_PATTERNS = [
    r"C:\\Users\\",
    r"D:\\",
    r"eyJhbGci",
    r"ghp_",
    r"github_pat_",
    r"oauth:",
    r"Bearer ",
]


def stable_guid(name: str) -> str:
    return str(uuid.uuid5(UUID_NAMESPACE, name))


def extract_script_version(main_cs_text: str) -> str:
    m = re.search(r'private\s+const\s+string\s+ScriptVersion\s*=\s*"([^"]+)"\s*;', main_cs_text)
    if not m:
        raise ValueError("Could not find ScriptVersion constant in main.cs")
    return m.group(1)


def make_comment(value: str, color: str, guid: str, index: int, parent_id=None):
    return {
        "value": value,
        "color": color,
        "id": guid,
        "weight": 0.0,
        "type": 1009,
        "parentId": parent_id,
        "enabled": True,
        "index": index,
    }


def make_set_arg(var_name: str, value, guid: str, index: int, parent_id=None, enabled: bool = True):
    return {
        "variableName": var_name,
        "value": value,
        "autoType": True,
        "id": guid,
        "weight": 0.0,
        "type": 123,
        "parentId": parent_id,
        "enabled": enabled,
        "index": index,
    }


def make_group(name: str, color: str, guid: str, index: int, sub_actions: list, parent_id=None):
    return {
        "name": name,
        "color": color,
        "random": False,
        "subActions": sub_actions,
        "id": guid,
        "weight": 0.0,
        "type": 99900,
        "parentId": parent_id,
        "enabled": True,
        "index": index,
    }


def make_run_action(action_id: str, guid: str, index: int, parent_id=None):
    return {
        "actionId": action_id,
        "runImmedately": True,  # Exact Streamer.bot JSON key (typo is native to Streamer.bot!)
        "id": guid,
        "weight": 0.0,
        "type": 4,
        "parentId": parent_id,
        "enabled": True,
        "index": index,
    }


def make_exec_method(method: str, guid: str, index: int, parent_id=None):
    return {
        "executeCodeId": CORE_CSHARP_SUBACTION_ID,
        "method": method,
        "runOnUiThread": False,
        "saveResultToVariable": False,
        "saveToVariable": None,
        "id": guid,
        "weight": 0.0,
        "type": 99998,
        "parentId": parent_id,
        "enabled": True,
        "index": index,
    }


def make_action(action_id: str, name: str, sub_actions: list, triggers: list = None, group: str = "[sbot_stringreplace] String Replace"):
    return {
        "id": action_id,
        "queue": "00000000-0000-0000-0000-000000000000",
        "enabled": True,
        "excludeFromHistory": False,
        "excludeFromPending": False,
        "name": name,
        "group": group,
        "alwaysRun": False,
        "randomAction": False,
        "concurrent": False,
        "triggers": triggers if triggers is not None else [],
        "subActions": sub_actions,
        "collapsedGroups": [],
    }


def make_command(cmd_id: str, command_text: str, group: str = "[sbot_stringreplace] String Replace"):
    return {
        "id": cmd_id,
        "name": command_text,
        "enabled": True,
        "include": False,
        "mode": 0,
        "command": command_text,
        "regexExplicitCapture": False,
        "location": 0,
        "ignoreBotAccount": True,
        "ignoreInternal": True,
        "sources": 3,
        "persistCounter": False,
        "persistUserCounter": False,
        "caseSensitive": False,
        "globalCooldown": 0,
        "userCooldown": 0,
        "group": group,
        "grantType": 0,
        "permittedUsers": [],
        "permittedGroups": [],
        "_uiIwwMNAAL8h4D3YWTFGiJcGDYdb": command_text,
    }


def make_command_trigger(cmd_id: str, trig_id: str):
    return {
        "commandId": cmd_id,
        "id": trig_id,
        "type": 401,
        "enabled": True,
        "exclusions": [],
    }


def build_core_action(bytecode_b64: str):
    return make_action(
        action_id=CORE_ACTION_ID,
        name="[String Replace] - Core - Main Engine",
        group="[sbot_stringreplace] String Replace - Core",
        sub_actions=[
            {
                "name": "[HELPERS] String Replace",
                "description": None,
                "references": list(PORTABLE_REFERENCES),
                "byteCode": bytecode_b64,
                "precompile": True,
                "delayStart": False,
                "saveResultToVariable": False,
                "saveToVariable": None,
                "id": CORE_CSHARP_SUBACTION_ID,
                "weight": 0.0,
                "type": 99999,
                "parentId": None,
                "enabled": True,
                "index": 0,
            }
        ],
    )


def build_export_objects(main_cs_bytes: bytes, version: str):
    bytecode_b64 = base64.b64encode(main_cs_bytes).decode("ascii")
    core_action = build_core_action(bytecode_b64)

    # New deterministic IDs for Settings, Update Actions & Commands
    settings_config_action_id = stable_guid("action:settings-config")
    settings_lang_action_id = stable_guid("action:settings-language")
    update_check_action_id = stable_guid("action:update-check")
    get_update_action_id = stable_guid("action:get-update")
    startup_update_action_id = stable_guid("action:startup-update-check")

    cmd_update_id = stable_guid("command:!strReplaceUpdate")
    cmd_get_update_id = stable_guid("command:!strReplaceGetUpdate")

    # 1. Settings - Config
    settings_config_action = make_action(
        action_id=settings_config_action_id,
        name="[String Replace] - Settings GUI - Legacy Config",
        group="[sbot_stringreplace] String Replace - Settings GUI",
        sub_actions=[
            make_comment(
                "String Replace Settings: Configure Update-Checker and default replacements.txt path.",
                "#80FF00",
                stable_guid("sa:cfg-comment"),
                0,
            ),
            make_set_arg("strReplaceCheckForUpdates", True, stable_guid("sa:cfg-check-updates"), 1),
            make_set_arg("strReplaceUpdateNotifyChat", True, stable_guid("sa:cfg-notify-chat"), 2),
            make_set_arg(
                "strReplaceDefaultFilePath",
                r"plugins\sbot_stringreplace\data\replacements.txt",
                stable_guid("sa:cfg-default-path"),
                3,
            ),
        ],
    )

    # 2. Settings - Language (8 built-in languages + custom with thematic subgroup)
    custom_group_id = stable_guid("sa:lang-custom-group")
    update_subgroup_id = stable_guid("sa:lang-subgroup-update")

    custom_update_messages = [
        (
            "strReplaceMsgUpdateAvailable",
            "🔔 String Replace-Update verfügbar! Aktuell: v%currentVersion% → Neu: v%latestVersion% | %url%",
        ),
        (
            "strReplaceMsgUpdateUpToDate",
            "✅ String Replace ist auf dem neuesten Stand (v%currentVersion%).",
        ),
        (
            "strReplaceMsgUpdateCheckFailed",
            "⚠️ Update-Prüfung fehlgeschlagen (aktuell: v%currentVersion%). Details im Streamer.bot-Log.",
        ),
        (
            "strReplaceMsgUpdateDenied",
            "❌ %user%, nur der Broadcaster darf den Update-Check ausführen!",
        ),
        (
            "strReplaceMsgUpdateDownloadSuccess",
            "📦 Update v%latestVersion% gespeichert (%filePath%) & in die Zwischenablage kopiert! In Streamer.bot: Import → Strg+V → Import.",
        ),
        (
            "strReplaceMsgUpdateDownloadFileOnly",
            "📦 Update v%latestVersion% gespeichert unter: %filePath% (Inhalt kopieren → Streamer.bot → Import).",
        ),
        (
            "strReplaceMsgUpdateDownloadFailed",
            "❌ Download von Update v%latestVersion% fehlgeschlagen. Details im Streamer.bot-Log.",
        ),
        (
            "strReplaceMsgUpdateDownloadDenied",
            "❌ %user%, nur der Broadcaster darf das Update herunterladen!",
        ),
    ]

    update_msg_subactions = [
        make_set_arg(key, default_text, stable_guid(f"sa:lang-msg:{key}"), idx, parent_id=update_subgroup_id)
        for idx, (key, default_text) in enumerate(custom_update_messages)
    ]

    settings_lang_action = make_action(
        action_id=settings_lang_action_id,
        name="[String Replace] - Settings GUI - Legacy Language",
        group="[sbot_stringreplace] String Replace - Settings GUI",
        sub_actions=[
            make_comment(
                "Available Built-in Languages: custom, de (German), en (English), es (Spanish), fr (French), pt-br (Portuguese), tr (Turkish), nl (Dutch), pl (Polish)",
                "#80FF00",
                stable_guid("sa:lang-comment"),
                0,
            ),
            make_set_arg("strReplaceLanguage", "de", stable_guid("sa:lang-value"), 1),
            make_group(
                name="Custom Language: Only applies when %strReplaceLanguage% is set to 'custom'",
                color="#00FFFF",
                guid=custom_group_id,
                index=2,
                sub_actions=[
                    make_group(
                        name="1. Update System",
                        color="#FFD700",
                        guid=update_subgroup_id,
                        index=0,
                        sub_actions=update_msg_subactions,
                        parent_id=custom_group_id,
                    )
                ],
            ),
        ],
    )

    # 3. Update Check Action (!strReplaceUpdate - Broadcaster only)
    update_check_action = make_action(
        action_id=update_check_action_id,
        name="[String Replace] - Core - Update Check (!strReplaceUpdate)",
        group="[sbot_stringreplace] String Replace - Core",
        triggers=[make_command_trigger(cmd_update_id, stable_guid("trig:cmd-update"))],
        sub_actions=[
            make_run_action(settings_config_action_id, stable_guid("sa:upd-run-cfg"), 0),
            make_run_action(settings_lang_action_id, stable_guid("sa:upd-run-lang"), 1),
            make_exec_method("CheckUpdateManual", stable_guid("sa:upd-exec-check"), 2),
        ],
    )

    # 4. Get Update Action (!strReplaceGetUpdate [force] [full] - Broadcaster only)
    get_update_action = make_action(
        action_id=get_update_action_id,
        name="[String Replace] - Core - Update Download (!strReplaceGetUpdate)",
        group="[sbot_stringreplace] String Replace - Core",
        triggers=[make_command_trigger(cmd_get_update_id, stable_guid("trig:cmd-get-update"))],
        sub_actions=[
            make_run_action(settings_config_action_id, stable_guid("sa:getupd-run-cfg"), 0),
            make_run_action(settings_lang_action_id, stable_guid("sa:getupd-run-lang"), 1),
            make_exec_method("DownloadUpdate", stable_guid("sa:getupd-exec-dl"), 2),
        ],
    )

    # 5. Startup Update Check Action (optional Streamer.bot Started trigger)
    startup_update_action = make_action(
        action_id=startup_update_action_id,
        name="[String Replace] - Core - Startup Update Check",
        group="[sbot_stringreplace] String Replace - Core",
        triggers=[],
        sub_actions=[
            make_comment(
                "Optional: Add Trigger 'Core -> System -> Streamer.bot Started' to check for updates automatically on startup.",
                "#80FF00",
                stable_guid("sa:startup-comment"),
                0,
            ),
            make_run_action(settings_config_action_id, stable_guid("sa:startup-run-cfg"), 1),
            make_run_action(settings_lang_action_id, stable_guid("sa:startup-run-lang"), 2),
            make_exec_method("CheckForUpdate", stable_guid("sa:startup-exec-check"), 3),
        ],
    )

    # 6. Preserved Example Actions (exact original GUIDs)
    example_single_action = make_action(
        action_id=EXAMPLE_SINGLE_ACTION_ID,
        name="[String Replace] - Filter Sub-Action (single)",
        group="[sbot_stringreplace] String Replace - Examples",
        triggers=[
            {
                "variables": {},
                "id": "1119f638-54f9-4056-a002-0e914e832628",
                "type": 702,
                "enabled": True,
                "exclusions": [],
            }
        ],
        sub_actions=[
            make_set_arg(
                "inputText",
                "Der Timer verlängert sich mit jedem Sub, Gift, Cheer, Raid & Follow. Halte das Abenteuer am Laufen! \\n1 Bits = 1s\\n1 Follow = 30s\\n1 Raid = Anzahl Mitraider * 60s\\n1 Sub = Prime/Tier * 180s",
                "3e59a65a-d1a3-4603-8435-a50d22c82cd7",
                0,
            ),
            make_set_arg("findText", "\\n", "b61e6d56-8d6f-41d0-ad7e-9d40a2823c14", 1),
            make_set_arg("replaceText", "", "b75c24ac-5805-4d7b-88da-b2686a05fb6f", 2),
            make_exec_method("Execute", "93e3b72a-66c6-4c80-8e00-e021ef38a133", 3),
            make_comment(
                "The Variable %cleanedText% is now available",
                "#008000",
                "d4483162-f72a-4568-9925-eb6320998c04",
                4,
            ),
        ],
    )

    example_dict_action = make_action(
        action_id=EXAMPLE_DICT_ACTION_ID,
        name="[String Replace] - Dictionary",
        group="[sbot_stringreplace] String Replace - Examples",
        triggers=[],
        sub_actions=[
            make_comment(
                "Enter a relative (to Streamer.bot) or absolute Filepath. If the file does not exist, it will create a new file with examples.",
                "#FF8080",
                "f54dd74f-435c-4a69-9eb4-19a7a6fde553",
                0,
            ),
            make_set_arg("filePath", r"plugins\sbot_stringreplace\data\replacements.txt", "3e9aecc9-b332-474d-b353-a6bc28e4a990", 1),
            make_comment(
                "Only needs to be true to force a cache reload",
                "#FF8080",
                "a1aed5da-848f-4faa-87a6-df7129b741ca",
                2,
            ),
            make_set_arg("reloadCache", True, "200eeeda-8c2e-4289-9065-026b67b8478a", 3, enabled=False),
            make_exec_method("Execute", "2644a6a9-37ed-4914-9df1-11f683f789ff", 4),
            make_comment(
                "The Variable %cleanedText% is now available",
                "#008000",
                "18664abc-46f7-469a-bebc-84aad6eeffea",
                5,
            ),
        ],
    )

    example_multi_action = make_action(
        action_id=EXAMPLE_MULTI_ACTION_ID,
        name="[String Replace] - Filter Sub-Action (multi)",
        group="[sbot_stringreplace] String Replace - Examples",
        triggers=[],
        sub_actions=[
            make_set_arg(
                "inputText",
                "Der Timer verlängert sich mit jedem Sub, Gift, Cheer, Raid & Follow. Halte das Abenteuer am Laufen! \\n1 Bits = 1s\\n1 Follow = 30s\\n1 Raid = Anzahl Mitraider * 60s\\n1 Sub = Prime/Tier * 180s",
                "33034aeb-08bf-4a06-a84b-9bfd855515ee",
                0,
            ),
            make_set_arg("filterRules", "\\n ; badword=***", "cc3512ab-510f-4700-86ab-d20446ae50bc", 1),
            make_exec_method("Execute", "cede0812-5f58-4def-984c-e95e3092c241", 2),
            make_comment(
                "The Variable %cleanedText% is now available",
                "#008000",
                "3b1e27ef-315e-46cb-96a7-f5c786b1552a",
                3,
            ),
        ],
    )

    settings_open_gui_action = make_action(
        action_id="a9f4c2d1-7e83-4b5a-9c61-3d2e8f4a1b90",
        name="[String Replace] - Settings GUI - Open GUI",
        group="[sbot_stringreplace] String Replace - Settings GUI",
        triggers=[
            {
                "variables": {},
                "id": "b8e3d1c0-6f72-4a49-8b50-2c1d7e3f0a89",
                "type": 702,
                "enabled": True,
                "exclusions": [],
            }
        ],
        sub_actions=[
            make_exec_method("OpenSettingsGui", "c7d2e0b9-5a61-4938-7a4f-1b0c6d2e9f78", 0),
        ],
    )

    commands = [
        make_command(cmd_update_id, "!strReplaceUpdate"),
        make_command(cmd_get_update_id, "!strReplaceGetUpdate"),
    ]

    full_import_obj = {
        "meta": {
            "name": "[Helpers] [String Replace]",
            "author": "NEoShadow02",
            "version": version,
            "description": "Ein Helper um Strings zu filtern und zu ersetzen (Datei, Multi- oder Einzelersetzung) inkl. 8-Sprachen-System & GitHub-Update-Checker.",
            "autoRunAction": None,
            "minimumVersion": None,
        },
        "data": {
            "actions": [
                core_action,
                settings_open_gui_action,
                settings_config_action,
                settings_lang_action,
                update_check_action,
                get_update_action,
                startup_update_action,
                example_single_action,
                example_dict_action,
                example_multi_action,
            ],
            "queues": [],
            "commands": commands,
            "websocketServers": [],
            "websocketClients": [],
            "timers": [],
        },
        "version": 24,
        "exportedFrom": "1.0.7",
        "minimumVersion": "1.0.0-alpha.1",
    }

    safe_update_obj = {
        "meta": {
            "name": "[Helpers] [String Replace] (Safe Core-Update)",
            "author": "NEoShadow02",
            "version": version,
            "description": "Safe Core-Update für sbot_stringreplace – aktualisiert nur die C#-Core-Action und erhält alle Benutzer-Einstellungen und Trigger.",
            "autoRunAction": None,
            "minimumVersion": None,
        },
        "data": {
            "actions": [core_action],
            "queues": [],
            "commands": [],
            "websocketServers": [],
            "websocketClients": [],
            "timers": [],
        },
        "version": 24,
        "exportedFrom": "1.0.7",
        "minimumVersion": "1.0.0-alpha.1",
    }

    return full_import_obj, safe_update_obj


def encode_sb(obj: dict) -> str:
    json_bytes = json.dumps(obj, separators=(",", ":"), ensure_ascii=False).encode("utf-8")
    payload = b"SBAE" + gzip.compress(json_bytes, compresslevel=9, mtime=0)
    sb_string = base64.b64encode(payload).decode("ascii")
    if not sb_string.startswith("U0JBRR+LCAAAAAAA"):
        raise RuntimeError("Generated .sb string does not start with expected SBAE+GZip header")
    return sb_string


def decode_sb(sb_string: str) -> dict:
    sb_string = sb_string.strip()
    if not sb_string.startswith("U0JBRR+LCAAAAAAA"):
        raise ValueError("Missing deterministic U0JBRR+LCAAAAAAA header (check mtime=0)")
    raw = base64.b64decode(sb_string)
    if raw[:4] != b"SBAE":
        raise ValueError("Missing SBAE binary magic")
    json_text = gzip.decompress(raw[4:]).decode("utf-8")
    return json.loads(json_text)


def collect_subactions_recursive(sub_actions: list):
    for sa in sub_actions:
        yield sa
        if sa.get("type") == 99900 and isinstance(sa.get("subActions"), list):
            yield from collect_subactions_recursive(sa["subActions"])


def verify_package(label: str, path: str, main_cs_bytes: bytes, expected_version: str, is_update_only: bool):
    if not os.path.exists(path):
        raise AssertionError(f"{label}: file not found at {path}")

    sb_string = open(path, "r", encoding="ascii").read().strip()
    obj = decode_sb(sb_string)

    # 1. Root schema checks (Streamer.bot v1.0.7+)
    assert obj.get("version") == 24, f"{label}: version must be 24, got {obj.get('version')}"
    assert obj.get("exportedFrom") == "1.0.7", f"{label}: exportedFrom must be '1.0.7'"
    assert obj.get("minimumVersion") == "1.0.0-alpha.1", f"{label}: minimumVersion must be '1.0.0-alpha.1'"
    assert isinstance(obj.get("meta"), dict), f"{label}: missing meta object"
    assert obj["meta"].get("version") == expected_version, (
        f"{label}: meta.version '{obj['meta'].get('version')}' != ScriptVersion '{expected_version}'"
    )
    assert isinstance(obj.get("data"), dict), f"{label}: missing data object"

    data = obj["data"]
    actions = data.get("actions", [])
    commands = data.get("commands", [])
    timers = data.get("timers", [])
    queues = data.get("queues", [])

    if is_update_only:
        assert len(actions) == 1, f"{label}: update.sb must contain exactly 1 Core action, found {len(actions)}"
        assert len(commands) == 0, f"{label}: update.sb must have 0 commands"
        assert len(timers) == 0, f"{label}: update.sb must have 0 timers"
        assert len(queues) == 0, f"{label}: update.sb must have 0 queues"
    else:
        assert len(actions) >= 5, f"{label}: import.sb should include Core, Settings, Update, and Example actions"
        cmd_names = [c.get("command") for c in commands]
        assert "!strReplaceUpdate" in cmd_names, f"{label}: missing !strReplaceUpdate command"
        assert "!strReplaceGetUpdate" in cmd_names, f"{label}: missing !strReplaceGetUpdate command"
        for c in commands:
            assert c.get("caseSensitive") is False, f"{label}: command {c.get('command')} must be caseSensitive=False"
            assert c.get("_uiIwwMNAAL8h4D3YWTFGiJcGDYdb") == c.get("command"), (
                f"{label}: command {c.get('command')} missing matching internal field"
            )

    # 2. Referential integrity & Core GUID checks
    action_ids = {a["id"] for a in actions}
    command_ids = {c["id"] for c in commands}
    timer_ids = {t["id"] for t in timers}
    queue_ids = {q["id"] for q in queues} | {"00000000-0000-0000-0000-000000000000"}
    csharp_ids = set()

    core_found = False
    for a in actions:
        assert a.get("queue") in queue_ids, f"{label}: unresolved queue {a.get('queue')} in action {a.get('name')}"
        for trig in a.get("triggers", []):
            if trig.get("type") == 401:
                assert trig.get("commandId") in command_ids, f"{label}: unresolved commandId {trig.get('commandId')}"
            elif trig.get("type") == 701:
                assert trig.get("timerId") in timer_ids, f"{label}: unresolved timerId {trig.get('timerId')}"
        for sa in collect_subactions_recursive(a.get("subActions", [])):
            if sa.get("type") == 99999:
                csharp_ids.add(sa["id"])
                if a["id"] == CORE_ACTION_ID and sa["id"] == CORE_CSHARP_SUBACTION_ID:
                    core_found = True
                    decoded_code = base64.b64decode(sa["byteCode"])
                    assert decoded_code == main_cs_bytes, (
                        f"{label}: byteCode in Core C# SubAction does not match main.cs byte-for-byte!"
                    )
                    assert sa.get("references") == PORTABLE_REFERENCES, (
                        f"{label}: unexpected references {sa.get('references')}"
                    )

    assert core_found, f"{label}: Core action ({CORE_ACTION_ID}) / C# subAction ({CORE_CSHARP_SUBACTION_ID}) not found!"

    for a in actions:
        for sa in collect_subactions_recursive(a.get("subActions", [])):
            if sa.get("type") == 4:
                assert "runImmedately" in sa, f"{label}: type 4 subAction must use key 'runImmedately'"
                assert sa.get("actionId") in action_ids, f"{label}: unresolved actionId {sa.get('actionId')}"
            elif sa.get("type") == 99998:
                assert sa.get("executeCodeId") in csharp_ids, f"{label}: unresolved executeCodeId {sa.get('executeCodeId')}"

    # 3. Secret / PII scan on decompressed JSON (metadata/actions) and main.cs
    def strip_bytecode_for_scan(node):
        if isinstance(node, dict):
            return {k: ("<BYTECODE>" if k == "byteCode" else strip_bytecode_for_scan(v)) for k, v in node.items()}
        if isinstance(node, list):
            return [strip_bytecode_for_scan(item) for item in node]
        return node

    raw_json = json.dumps(strip_bytecode_for_scan(obj), ensure_ascii=False)
    main_cs_text = main_cs_bytes.decode("utf-8")
    for pattern in FORBIDDEN_SECRET_PATTERNS:
        if re.search(pattern, raw_json):
            raise AssertionError(f"{label}: forbidden secret/PII pattern '{pattern}' found in decompressed JSON!")
        code_pattern = r"Bearer [A-Za-z0-9._-]{10,}" if pattern == r"Bearer " else pattern
        if re.search(code_pattern, main_cs_text):
            raise AssertionError(f"{label}: forbidden secret/PII pattern '{code_pattern}' found in main.cs!")

    print(f"[PASS] {label} verified ({len(sb_string)} chars, {len(actions)} actions, {len(commands)} commands)")
    return sb_string


def verify_readme_sync(import_sb_string: str):
    readme = open(README_PATH, "r", encoding="utf-8").read()
    m = re.search(r"<details>.*?```text\s*(U0JBRR[^\s`]+)\s*```.*?</details>", readme, flags=re.DOTALL)
    if not m:
        raise AssertionError("README.md is missing a <details> block containing the ```text U0JBRR... ``` import string!")
    readme_import = m.group(1).strip()
    assert readme_import == import_sb_string, "README.md import string does not match import.sb byte-for-byte!"
    print("[PASS] README.md <details> import string matches import.sb byte-for-byte")


def sync_readme_import(import_sb_string: str):
    readme = open(README_PATH, "r", encoding="utf-8").read()
    pattern = r"(<details>.*?```text\r?\n)(.*?)(\r?\n```.*?</details>)"
    if not re.search(pattern, readme, flags=re.DOTALL):
        raise RuntimeError("Could not find <details> ... ```text ... ``` ... </details> block in README.md")
    updated = re.sub(pattern, lambda m: m.group(1) + import_sb_string + m.group(3), readme, count=1, flags=re.DOTALL)
    with open(README_PATH, "w", encoding="utf-8", newline="\n") as f:
        f.write(updated)


def main():
    parser = argparse.ArgumentParser(description="Build or verify Streamer.bot import.sb & update.sb packages")
    parser.add_argument("--verify", action="store_true", help="Verify existing import.sb, update.sb, main.cs, and README.md")
    args = parser.parse_args()

    main_cs_bytes = open(MAIN_CS_PATH, "rb").read().replace(b"\r\n", b"\n")
    version = extract_script_version(main_cs_bytes.decode("utf-8"))

    if args.verify:
        import_sb = verify_package("import.sb", IMPORT_SB_PATH, main_cs_bytes, version, is_update_only=False)
        verify_package("update.sb", UPDATE_SB_PATH, main_cs_bytes, version, is_update_only=True)
        verify_readme_sync(import_sb)
        print(f"ALL EXPORT CHECKS PASSED (v{version})!")
        return 0

    full_obj, update_obj = build_export_objects(main_cs_bytes, version)
    import_sb = encode_sb(full_obj)
    update_sb = encode_sb(update_obj)

    with open(IMPORT_SB_PATH, "w", encoding="ascii", newline="\n") as f:
        f.write(import_sb + "\n")
    with open(UPDATE_SB_PATH, "w", encoding="ascii", newline="\n") as f:
        f.write(update_sb + "\n")

    sync_readme_import(import_sb)
    print(f"Generated import.sb ({len(import_sb)} chars), update.sb ({len(update_sb)} chars) and synced README.md for v{version}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
