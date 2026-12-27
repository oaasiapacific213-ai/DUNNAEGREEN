"""libvlc bootstrap and a thin, exception-safe playback wrapper."""

from __future__ import annotations

import os
import sys
from typing import Any, Optional

from media_utils import is_audio_file

VLC_INSTALL_HINT = (
    "VLC media player를 설치해야 이 앱이 재생할 수 있습니다.\n\n"
    "Windows 안내:\n"
    "1. https://www.videolan.org/vlc/ 에서 VLC를 설치합니다.\n"
    "2. Python이 64비트이면 64비트 VLC를 설치하세요. (python-vlc는 시스템 libvlc를 사용합니다)\n"
    "3. 설치 후 앱을 다시 실행하세요.\n\n"
    "Linux: sudo apt install vlc libvlc-dev\n"
    "macOS: https://www.videolan.org/vlc/ 에서 VLC를 설치하세요."
)


class VlcLoadError(RuntimeError):
    """Raised when python-vlc or the system libvlc library cannot be loaded."""


def prepare_libvlc_path() -> Optional[str]:
    """On Windows, point PATH / DLL search at a typical VLC install before import."""
    if sys.platform != "win32":
        return None

    program_files = os.environ.get("ProgramFiles", r"C:\Program Files")
    program_files_x86 = os.environ.get("ProgramFiles(x86)", r"C:\Program Files (x86)")
    candidates = [
        os.path.join(program_files, "VideoLAN", "VLC"),
        os.path.join(program_files_x86, "VideoLAN", "VLC"),
    ]
    extra = os.environ.get("VLC_HOME") or os.environ.get("PYTHON_VLC_MODULE_PATH")
    if extra:
        candidates.insert(0, extra)

    for folder in candidates:
        dll = os.path.join(folder, "libvlc.dll")
        if not os.path.isfile(dll):
            continue
        os.environ["PATH"] = folder + os.pathsep + os.environ.get("PATH", "")
        add_dll = getattr(os, "add_dll_directory", None)
        if callable(add_dll):
            try:
                add_dll(folder)
            except OSError:
                pass
        plugins = os.path.join(folder, "plugins")
        if os.path.isdir(plugins):
            os.environ.setdefault("VLC_PLUGIN_PATH", plugins)
        return folder
    return None


def import_vlc():
    """Import the vlc module after preparing library search paths."""
    prepare_libvlc_path()
    try:
        import vlc  # type: ignore
    except Exception as exc:  # ImportError, OSError, FileNotFoundError
        raise VlcLoadError(f"{VLC_INSTALL_HINT}\n\n세부 정보: {exc}") from exc
    return vlc


class VlcEngine:
    """Owns a libvlc instance and media player."""

    def __init__(self) -> None:
        self.vlc = import_vlc()
        try:
            self.instance = self.vlc.Instance(
                "--no-video-title-show",
                "--quiet",
                "--no-snapshot-preview",
                "--intf=dummy",
            )
        except Exception as exc:
            raise VlcLoadError(f"{VLC_INSTALL_HINT}\n\n세부 정보: {exc}") from exc
        if self.instance is None:
            raise VlcLoadError(VLC_INSTALL_HINT)
        try:
            self.player = self.instance.media_player_new()
        except Exception as exc:
            raise VlcLoadError(f"{VLC_INSTALL_HINT}\n\n세부 정보: {exc}") from exc
        if self.player is None:
            raise VlcLoadError("VLC 미디어 플레이어를 만들 수 없습니다.")

        self._video_widget = None
        self._ended_callback = None
        self._error_callback = None
        self._attach_events()

    def _attach_events(self) -> None:
        try:
            manager = self.player.event_manager()
            manager.event_attach(self.vlc.EventType.MediaPlayerEndReached, self._on_end)
            manager.event_attach(self.vlc.EventType.MediaPlayerEncounteredError, self._on_error)
        except Exception:
            pass

    def set_callbacks(self, on_ended=None, on_error=None) -> None:
        self._ended_callback = on_ended
        self._error_callback = on_error

    def _on_end(self, _event) -> None:
        if self._ended_callback:
            try:
                self._ended_callback()
            except Exception:
                pass

    def _on_error(self, _event) -> None:
        if self._error_callback:
            try:
                self._error_callback()
            except Exception:
                pass

    def bind_video_widget(self, widget) -> None:
        self._video_widget = widget
        if widget is None:
            return
        try:
            wid = int(widget.winId())
        except Exception:
            return
        try:
            if sys.platform.startswith("linux"):
                self.player.set_xwindow(wid)
            elif sys.platform == "win32":
                self.player.set_hwnd(wid)
            elif sys.platform == "darwin":
                self.player.set_nsobject(wid)
        except Exception:
            pass

    def load(self, path: str) -> None:
        if not path or not os.path.isfile(path):
            raise FileNotFoundError(f"파일을 찾을 수 없습니다: {path}")
        media = self.instance.media_new(path)
        if media is None:
            raise RuntimeError("미디어를 열 수 없습니다.")
        if is_audio_file(path):
            try:
                media.add_option(":no-video")
            except Exception:
                pass
        self.player.set_media(media)
        if self._video_widget is not None:
            self.bind_video_widget(self._video_widget)

    def play(self) -> int:
        try:
            return int(self.player.play())
        except Exception as exc:
            raise RuntimeError(f"재생을 시작할 수 없습니다: {exc}") from exc

    def pause(self) -> None:
        try:
            self.player.pause()
        except Exception:
            pass

    def set_pause(self, paused: bool) -> None:
        try:
            self.player.set_pause(1 if paused else 0)
        except Exception:
            self.pause()

    def stop(self) -> None:
        try:
            self.player.stop()
        except Exception:
            pass

    def is_playing(self) -> bool:
        try:
            return bool(self.player.is_playing())
        except Exception:
            return False

    def get_state(self) -> Any:
        try:
            return self.player.get_state()
        except Exception:
            return None

    def get_time(self) -> int:
        try:
            value = int(self.player.get_time())
            return max(value, 0)
        except Exception:
            return 0

    def set_time(self, ms: int) -> None:
        try:
            self.player.set_time(max(int(ms), 0))
        except Exception:
            pass

    def get_length(self) -> int:
        try:
            value = int(self.player.get_length())
            return max(value, 0)
        except Exception:
            return 0

    def set_volume(self, volume: int) -> None:
        try:
            self.player.audio_set_volume(max(0, min(int(volume), 100)))
        except Exception:
            pass

    def get_volume(self) -> int:
        try:
            value = int(self.player.audio_get_volume())
            return value if value >= 0 else 0
        except Exception:
            return 0

    def set_mute(self, muted: bool) -> None:
        try:
            self.player.audio_set_mute(bool(muted))
        except Exception:
            pass

    def set_rate(self, rate: float) -> None:
        try:
            self.player.set_rate(float(rate))
        except Exception:
            pass

    def set_aspect_ratio(self, aspect: str) -> None:
        try:
            if aspect in ("default", "", None):
                self.player.video_set_aspect_ratio(None)
                self.player.video_set_scale(0)
            elif aspect == "fill":
                self.player.video_set_aspect_ratio(None)
                self.player.video_set_scale(0)
                # Fill is approximated by stretching to the widget via 0 scale + crop reset.
                self.player.video_set_crop_geometry(None)
            else:
                self.player.video_set_aspect_ratio(aspect)
                self.player.video_set_scale(0)
        except Exception:
            pass

    def apply_fill_to_widget(self, widget) -> None:
        """Stretch video to the current widget size (fill mode)."""
        if widget is None:
            return
        try:
            width = max(int(widget.width()), 1)
            height = max(int(widget.height()), 1)
            self.player.video_set_aspect_ratio(f"{width}:{height}")
        except Exception:
            pass

    def set_subtitle_file(self, path: Optional[str]) -> bool:
        if not path:
            return False
        try:
            result = self.player.video_set_subtitle_file(path)
            return bool(result)
        except Exception:
            return False

    def set_subtitles_visible(self, visible: bool, fallback_index: int = 0) -> None:
        try:
            if not visible:
                self.player.video_set_spu(-1)
                return
            current = self.player.video_get_spu()
            if current is None or int(current) < 0:
                count = 0
                try:
                    count = int(self.player.video_get_spu_count() or 0)
                except Exception:
                    count = 0
                if count > 0:
                    # Index 0 is often "Disable"; pick the first real track when possible.
                    descriptions = None
                    try:
                        descriptions = self.player.video_get_spu_description()
                    except Exception:
                        descriptions = None
                    chosen = fallback_index
                    if descriptions:
                        for item in descriptions:
                            try:
                                idx = int(item[0])
                            except Exception:
                                continue
                            if idx >= 0:
                                chosen = idx
                                break
                    self.player.video_set_spu(chosen)
        except Exception:
            pass

    def has_video_track(self) -> Optional[bool]:
        """Return True/False when VLC already knows, otherwise None.

        Avoid media.parse() here: a zero timeout can block the UI thread.
        """
        try:
            count = self.player.video_get_track_count()
            if count is None:
                return None
            count = int(count)
            if count < 0:
                return None
            return count > 0
        except Exception:
            return None

    def release(self) -> None:
        try:
            self.player.stop()
        except Exception:
            pass
        try:
            self.player.release()
        except Exception:
            pass
        try:
            self.instance.release()
        except Exception:
            pass
