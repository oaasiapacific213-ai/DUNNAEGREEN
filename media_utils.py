"""Media file helpers: extensions, folder scans, subtitles, and tags."""

from __future__ import annotations

import os
from typing import Iterable, Optional

VIDEO_EXTENSIONS = {
    ".mp4",
    ".mkv",
    ".avi",
    ".mov",
    ".wmv",
    ".webm",
    ".flv",
    ".m4v",
    ".mpg",
    ".mpeg",
    ".3gp",
    ".ts",
    ".m2ts",
    ".vob",
    ".ogv",
    ".divx",
    ".asf",
}

AUDIO_EXTENSIONS = {
    ".mp3",
    ".flac",
    ".wav",
    ".aac",
    ".ogg",
    ".opus",
    ".wma",
    ".m4a",
    ".aiff",
    ".aif",
    ".ape",
    ".wv",
    ".mka",
    ".oga",
    ".ac3",
    ".dts",
    ".mid",
    ".midi",
}

MEDIA_EXTENSIONS = VIDEO_EXTENSIONS | AUDIO_EXTENSIONS

SUBTITLE_EXTENSIONS = (".srt", ".ass", ".ssa", ".smi", ".sami", ".vtt")

PLAYLIST_FILTER = (
    "미디어 파일 (*.mp4 *.mkv *.avi *.mov *.wmv *.webm *.flv *.m4v *.mpg *.mpeg "
    "*.3gp *.ts *.mp3 *.flac *.wav *.aac *.ogg *.opus *.wma *.m4a *.aiff *.ape);;"
    "동영상 (*.mp4 *.mkv *.avi *.mov *.wmv *.webm *.flv *.m4v *.mpg *.mpeg *.ts);;"
    "오디오 (*.mp3 *.flac *.wav *.aac *.ogg *.opus *.wma *.m4a *.aiff *.ape);;"
    "모든 파일 (*.*)"
)

SUBTITLE_FILTER = "자막 파일 (*.srt *.ass *.ssa *.smi *.sami *.vtt);;모든 파일 (*.*)"


def normalize_path(path: str) -> str:
    return os.path.abspath(os.path.expanduser(path))


def extension_of(path: str) -> str:
    return os.path.splitext(path)[1].lower()


def is_media_file(path: str) -> bool:
    return extension_of(path) in MEDIA_EXTENSIONS


def is_audio_file(path: str) -> bool:
    return extension_of(path) in AUDIO_EXTENSIONS


def is_video_file(path: str) -> bool:
    return extension_of(path) in VIDEO_EXTENSIONS


def is_subtitle_file(path: str) -> bool:
    return extension_of(path) in SUBTITLE_EXTENSIONS


def format_time(ms: int) -> str:
    """Format milliseconds as H:MM:SS or M:SS."""
    if ms is None or ms < 0:
        ms = 0
    total_seconds = int(ms // 1000)
    hours, remainder = divmod(total_seconds, 3600)
    minutes, seconds = divmod(remainder, 60)
    if hours:
        return f"{hours}:{minutes:02d}:{seconds:02d}"
    return f"{minutes}:{seconds:02d}"


def scan_folder(folder: str, recursive: bool = True) -> list[str]:
    """Return sorted media paths found in a folder."""
    folder = normalize_path(folder)
    found: list[str] = []
    if not os.path.isdir(folder):
        return found

    if recursive:
        for root, _dirs, files in os.walk(folder):
            for name in files:
                path = os.path.join(root, name)
                if is_media_file(path):
                    found.append(normalize_path(path))
    else:
        try:
            names = os.listdir(folder)
        except OSError:
            return found
        for name in names:
            path = os.path.join(folder, name)
            if os.path.isfile(path) and is_media_file(path):
                found.append(normalize_path(path))

    found.sort(key=lambda p: p.lower())
    return found


def collect_media_paths(paths: Iterable[str]) -> list[str]:
    """Expand dropped/opened paths into a unique list of media files."""
    collected: list[str] = []
    seen: set[str] = set()
    for raw in paths:
        if not raw:
            continue
        path = normalize_path(raw)
        candidates: list[str] = []
        if os.path.isdir(path):
            candidates = scan_folder(path, recursive=True)
        elif os.path.isfile(path) and is_media_file(path):
            candidates = [path]
        for item in candidates:
            key = os.path.normcase(item)
            if key not in seen:
                seen.add(key)
                collected.append(item)
    return collected


def find_sidecar_subtitle(media_path: str) -> Optional[str]:
    """Find a subtitle file that shares the media basename."""
    if not media_path:
        return None
    directory = os.path.dirname(media_path)
    stem = os.path.splitext(os.path.basename(media_path))[0]
    if not directory or not os.path.isdir(directory):
        return None

    # Exact basename first, then common language suffixes such as movie.ko.srt.
    exact: list[str] = []
    prefixed: list[str] = []
    try:
        names = os.listdir(directory)
    except OSError:
        return None

    stem_lower = stem.lower()
    for name in names:
        lower = name.lower()
        base, ext = os.path.splitext(lower)
        if ext not in SUBTITLE_EXTENSIONS:
            continue
        full = os.path.join(directory, name)
        if not os.path.isfile(full):
            continue
        if base == stem_lower:
            exact.append(full)
        elif base.startswith(stem_lower + ".") or base.startswith(stem_lower + "_"):
            prefixed.append(full)

    # Prefer SRT, then ASS, then SMI, then others.
    def rank(path: str) -> tuple[int, str]:
        ext = extension_of(path)
        order = {".srt": 0, ".ass": 1, ".ssa": 2, ".smi": 3, ".sami": 4, ".vtt": 5}
        return (order.get(ext, 9), path.lower())

    if exact:
        exact.sort(key=rank)
        return exact[0]
    if prefixed:
        prefixed.sort(key=rank)
        return prefixed[0]
    return None


def read_audio_metadata(path: str) -> dict:
    """Best-effort title/artist/album/cover. Never raises to the UI."""
    info = {
        "title": os.path.splitext(os.path.basename(path))[0],
        "artist": "",
        "album": "",
        "cover": None,
    }
    try:
        from mutagen import File as MutagenFile
    except Exception:
        return info

    try:
        audio = MutagenFile(path)
    except Exception:
        return info
    if audio is None:
        return info

    tags = getattr(audio, "tags", None)
    try:
        if tags:
            info["title"] = _first_tag(tags, ("TIT2", "TITLE", "\xa9nam", "title")) or info["title"]
            info["artist"] = _first_tag(tags, ("TPE1", "ARTIST", "\xa9ART", "artist")) or ""
            info["album"] = _first_tag(tags, ("TALB", "ALBUM", "\xa9alb", "album")) or ""
    except Exception:
        pass

    cover = _extract_cover(audio)
    if cover:
        info["cover"] = cover
    return info


def _first_tag(tags, keys: tuple[str, ...]) -> Optional[str]:
    for key in keys:
        try:
            value = tags.get(key)
        except Exception:
            value = None
        if value is None:
            continue
        if isinstance(value, (list, tuple)):
            value = value[0] if value else None
        text = getattr(value, "text", value)
        if isinstance(text, (list, tuple)):
            text = text[0] if text else None
        if text:
            return str(text)
    return None


def _extract_cover(audio) -> Optional[bytes]:
    try:
        pictures = getattr(audio, "pictures", None)
        if pictures:
            data = getattr(pictures[0], "data", None)
            if data:
                return bytes(data)
    except Exception:
        pass

    tags = getattr(audio, "tags", None)
    if not tags:
        return None

    try:
        getall = getattr(tags, "getall", None)
        if callable(getall):
            apics = getall("APIC")
            if apics:
                data = getattr(apics[0], "data", None)
                if data:
                    return bytes(data)
    except Exception:
        pass

    for key in ("covr", "APIC:", "metadata_block_picture"):
        try:
            value = tags.get(key) if hasattr(tags, "get") else None
        except Exception:
            value = None
        if not value:
            continue
        if isinstance(value, (list, tuple)):
            value = value[0]
        data = getattr(value, "data", value)
        if isinstance(data, (bytes, bytearray)):
            return bytes(data)
    return None
