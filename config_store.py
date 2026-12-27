"""Persist player preferences to config.json next to the application."""

from __future__ import annotations

import json
import os
from copy import deepcopy
from typing import Any

APP_DIR = os.path.dirname(os.path.abspath(__file__))
CONFIG_PATH = os.path.join(APP_DIR, "config.json")

DEFAULTS: dict[str, Any] = {
    "volume": 80,
    "muted": False,
    "speed": 1.0,
    "repeat": "off",
    "shuffle": False,
    "always_on_top": False,
    "aspect": "default",
    "playlist_visible": True,
    "subtitles_enabled": True,
    "playlist": [],
    "current_index": -1,
    "position_ms": 0,
    "last_file": "",
    "window": {"x": None, "y": None, "w": 1180, "h": 720, "maximized": False},
}


def _merge(base: dict, incoming: dict) -> dict:
    merged = deepcopy(base)
    for key, value in incoming.items():
        if key in merged and isinstance(merged[key], dict) and isinstance(value, dict):
            merged[key] = _merge(merged[key], value)
        else:
            merged[key] = value
    return merged


def load_config(path: str = CONFIG_PATH) -> dict[str, Any]:
    if not os.path.isfile(path):
        return deepcopy(DEFAULTS)
    try:
        with open(path, "r", encoding="utf-8") as handle:
            data = json.load(handle)
        if not isinstance(data, dict):
            return deepcopy(DEFAULTS)
        return _merge(DEFAULTS, data)
    except (OSError, json.JSONDecodeError, TypeError, ValueError):
        return deepcopy(DEFAULTS)


def save_config(config: dict[str, Any], path: str = CONFIG_PATH) -> bool:
    payload = _merge(DEFAULTS, config)
    tmp_path = path + ".tmp"
    try:
        with open(tmp_path, "w", encoding="utf-8") as handle:
            json.dump(payload, handle, ensure_ascii=False, indent=2)
        os.replace(tmp_path, path)
        return True
    except OSError:
        try:
            if os.path.isfile(tmp_path):
                os.remove(tmp_path)
        except OSError:
            pass
        return False
