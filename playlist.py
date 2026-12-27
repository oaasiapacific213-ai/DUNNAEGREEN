"""Playlist state: items, shuffle, and repeat modes."""

from __future__ import annotations

import os
import random
from typing import Optional

from media_utils import collect_media_paths, normalize_path


REPEAT_OFF = "off"
REPEAT_ONE = "one"
REPEAT_ALL = "all"
REPEAT_CYCLE = (REPEAT_OFF, REPEAT_ONE, REPEAT_ALL)


class PlaylistManager:
    def __init__(self) -> None:
        self.items: list[str] = []
        self.current_index: int = -1
        self.shuffle: bool = False
        self.repeat: str = REPEAT_OFF
        self._shuffle_order: list[int] = []

    def set_items(self, paths: list[str], current_index: int = -1) -> None:
        self.items = [normalize_path(p) for p in paths if p]
        if 0 <= current_index < len(self.items):
            self.current_index = current_index
        else:
            self.current_index = 0 if self.items else -1
        self._rebuild_shuffle()

    def add_paths(self, paths: list[str]) -> list[str]:
        """Add unique media paths. Returns the paths that were actually added."""
        added: list[str] = []
        existing = {os.path.normcase(p) for p in self.items}
        for path in collect_media_paths(paths):
            key = os.path.normcase(path)
            if key in existing:
                continue
            self.items.append(path)
            existing.add(key)
            added.append(path)
        if self.current_index < 0 and self.items:
            self.current_index = 0
        if added:
            self._rebuild_shuffle()
        return added

    def clear(self) -> None:
        self.items.clear()
        self.current_index = -1
        self._shuffle_order.clear()

    def remove_at(self, index: int) -> Optional[str]:
        if not (0 <= index < len(self.items)):
            return None
        removed = self.items.pop(index)
        if not self.items:
            self.current_index = -1
        elif index < self.current_index:
            self.current_index -= 1
        elif index == self.current_index:
            self.current_index = min(index, len(self.items) - 1)
        self._rebuild_shuffle()
        return removed

    def current(self) -> Optional[str]:
        if 0 <= self.current_index < len(self.items):
            return self.items[self.current_index]
        return None

    def set_current(self, index: int) -> Optional[str]:
        if 0 <= index < len(self.items):
            self.current_index = index
            return self.items[index]
        return None

    def index_of(self, path: str) -> int:
        target = os.path.normcase(normalize_path(path))
        for i, item in enumerate(self.items):
            if os.path.normcase(item) == target:
                return i
        return -1

    def set_shuffle(self, enabled: bool) -> None:
        self.shuffle = bool(enabled)
        self._rebuild_shuffle()

    def cycle_repeat(self) -> str:
        try:
            pos = REPEAT_CYCLE.index(self.repeat)
        except ValueError:
            pos = 0
        self.repeat = REPEAT_CYCLE[(pos + 1) % len(REPEAT_CYCLE)]
        return self.repeat

    def set_repeat(self, mode: str) -> None:
        self.repeat = mode if mode in REPEAT_CYCLE else REPEAT_OFF

    def next_index(self, from_end: bool = False) -> Optional[int]:
        """Return the next index, or None when playback should stop."""
        if not self.items:
            return None
        if from_end and self.repeat == REPEAT_ONE:
            return self.current_index if self.current_index >= 0 else 0
        if self.shuffle:
            return self._next_shuffle(from_end)
        nxt = self.current_index + 1
        if nxt < len(self.items):
            return nxt
        if self.repeat == REPEAT_ALL or (from_end and self.repeat == REPEAT_ALL):
            return 0
        if not from_end:
            return None
        return None if self.repeat != REPEAT_ALL else 0

    def previous_index(self) -> Optional[int]:
        if not self.items:
            return None
        if self.shuffle:
            return self._prev_shuffle()
        if self.current_index > 0:
            return self.current_index - 1
        if self.repeat == REPEAT_ALL:
            return len(self.items) - 1
        return 0

    def _rebuild_shuffle(self) -> None:
        self._shuffle_order = list(range(len(self.items)))
        random.shuffle(self._shuffle_order)
        if self.current_index in self._shuffle_order:
            self._shuffle_order.remove(self.current_index)
            self._shuffle_order.insert(0, self.current_index)

    def _next_shuffle(self, from_end: bool) -> Optional[int]:
        if not self._shuffle_order:
            self._rebuild_shuffle()
        if self.current_index not in self._shuffle_order:
            self._rebuild_shuffle()
        pos = self._shuffle_order.index(self.current_index) if self.current_index in self._shuffle_order else -1
        nxt_pos = pos + 1
        if nxt_pos < len(self._shuffle_order):
            return self._shuffle_order[nxt_pos]
        if self.repeat in (REPEAT_ALL, REPEAT_ONE) or not from_end:
            if self.repeat == REPEAT_OFF and from_end:
                return None
            if self.repeat == REPEAT_OFF and not from_end:
                return None
            self._rebuild_shuffle()
            if self._shuffle_order:
                # Avoid replaying the same track immediately when others exist.
                if len(self._shuffle_order) > 1 and self._shuffle_order[0] == self.current_index:
                    return self._shuffle_order[1]
                return self._shuffle_order[0]
        return None

    def _prev_shuffle(self) -> Optional[int]:
        if not self._shuffle_order:
            self._rebuild_shuffle()
        if self.current_index not in self._shuffle_order:
            return self.current_index if self.current_index >= 0 else 0
        pos = self._shuffle_order.index(self.current_index)
        if pos > 0:
            return self._shuffle_order[pos - 1]
        if self.repeat == REPEAT_ALL:
            return self._shuffle_order[-1]
        return self.current_index
