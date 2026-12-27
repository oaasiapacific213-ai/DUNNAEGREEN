"""Main player window: layout, controls, shortcuts, and playback orchestration."""

from __future__ import annotations

import os
import sys
from typing import Optional

from PyQt6.QtCore import QEvent, QObject, Qt, QTimer, pyqtSignal
from PyQt6.QtGui import QAction, QCloseEvent, QDragEnterEvent, QDropEvent, QKeySequence, QShortcut
from PyQt6.QtWidgets import (
    QComboBox,
    QFileDialog,
    QHBoxLayout,
    QLabel,
    QListWidget,
    QListWidgetItem,
    QMainWindow,
    QMessageBox,
    QPushButton,
    QSlider,
    QStackedWidget,
    QStatusBar,
    QToolButton,
    QVBoxLayout,
    QWidget,
)

from config_store import load_config, save_config
from media_utils import (
    PLAYLIST_FILTER,
    SUBTITLE_FILTER,
    collect_media_paths,
    find_sidecar_subtitle,
    format_time,
    is_audio_file,
    is_subtitle_file,
    is_video_file,
    normalize_path,
    read_audio_metadata,
)
from playlist import REPEAT_ALL, REPEAT_OFF, REPEAT_ONE, PlaylistManager
from styles import APP_STYLESHEET
from vlc_engine import VLC_INSTALL_HINT, VlcEngine, VlcLoadError
from widgets import AudioCard, SeekSlider

SPEEDS = (0.5, 0.75, 1.0, 1.25, 1.5, 2.0)
ASPECTS = (
    ("default", "기본"),
    ("16:9", "16:9"),
    ("4:3", "4:3"),
    ("fill", "채우기"),
)
REPEAT_LABELS = {
    REPEAT_OFF: "반복 끔",
    REPEAT_ONE: "한 곡 반복",
    REPEAT_ALL: "전체 반복",
}


class _VlcBridge(QObject):
    """Marshal libvlc callbacks onto the Qt GUI thread."""

    ended = pyqtSignal()
    error = pyqtSignal()


class VideoSurface(QWidget):
    double_clicked = pyqtSignal()

    def __init__(self, parent=None) -> None:
        super().__init__(parent)
        self.setObjectName("videoHost")
        self.setAttribute(Qt.WidgetAttribute.WA_NativeWindow, True)
        self.setAttribute(Qt.WidgetAttribute.WA_DontCreateNativeAncestors, True)
        self.setMouseTracking(True)
        self.setMinimumSize(320, 180)

    def mouseDoubleClickEvent(self, event) -> None:
        if event.button() == Qt.MouseButton.LeftButton:
            self.double_clicked.emit()
        super().mouseDoubleClickEvent(event)


class PlayerWindow(QMainWindow):
    def __init__(self, engine: Optional[VlcEngine] = None, vlc_error: str = "") -> None:
        super().__init__()
        self.setWindowTitle("둔내 미디어 플레이어")
        self.setAcceptDrops(True)
        self.setMouseTracking(True)
        self.resize(1180, 720)
        self.setMinimumSize(760, 480)

        self.config = load_config()
        self.playlist = PlaylistManager()
        self.engine = engine
        self.vlc_error = vlc_error
        self.current_path = ""
        self.current_subtitle = ""
        self._user_seeking = False
        self._pending_restore_ms = 0
        self._restore_path = ""
        self._play_generation = 0
        self._session_restored = False
        self._fullscreen = False
        self._controls_visible_before_fs = True
        self._playlist_visible_before_fs = True

        self._bridge = _VlcBridge()
        self._bridge.ended.connect(self._on_media_ended, Qt.ConnectionType.QueuedConnection)
        self._bridge.error.connect(self._on_media_error, Qt.ConnectionType.QueuedConnection)

        self._ui_timer = QTimer(self)
        self._ui_timer.setInterval(200)
        self._ui_timer.timeout.connect(self._refresh_timeline)

        self._save_timer = QTimer(self)
        self._save_timer.setInterval(2000)
        self._save_timer.timeout.connect(self._autosave)

        self._fs_hide_timer = QTimer(self)
        self._fs_hide_timer.setSingleShot(True)
        self._fs_hide_timer.setInterval(2000)
        self._fs_hide_timer.timeout.connect(self._hide_fullscreen_controls)

        self._build_ui()
        self._build_menu()
        self._bind_shortcuts()
        self.setStyleSheet(APP_STYLESHEET)
        self._restore_prefs()

        if self.engine:
            self.engine.set_callbacks(
                on_ended=self._bridge.ended.emit,
                on_error=self._bridge.error.emit,
            )
            self._apply_volume()
            self._apply_speed()
            self._ui_timer.start()
        else:
            self._set_controls_enabled(False)
            self.status.showMessage("VLC를 불러오지 못했습니다. 안내에 따라 설치하세요.")
            QTimer.singleShot(0, self._show_vlc_error)

        self._save_timer.start()
        self.installEventFilter(self)
        self.central.installEventFilter(self)

    # ------------------------------------------------------------------ UI
    def _build_ui(self) -> None:
        self.central = QWidget(self)
        self.central.setObjectName("centralRoot")
        self.central.setMouseTracking(True)
        self.setCentralWidget(self.central)

        root = QHBoxLayout(self.central)
        root.setContentsMargins(0, 0, 0, 0)
        root.setSpacing(0)

        left = QWidget(self.central)
        left.setMouseTracking(True)
        left_layout = QVBoxLayout(left)
        left_layout.setContentsMargins(0, 0, 0, 0)
        left_layout.setSpacing(0)

        self.stack = QStackedWidget(left)
        self.video = VideoSurface(self.stack)
        self.video.double_clicked.connect(self.toggle_fullscreen)
        self.audio_card = AudioCard(self.stack)
        self.stack.addWidget(self.video)
        self.stack.addWidget(self.audio_card)
        self.stack.setMouseTracking(True)

        self.control_bar = QWidget(left)
        self.control_bar.setObjectName("controlBar")
        self.control_bar.setMouseTracking(True)
        bar = QVBoxLayout(self.control_bar)
        bar.setContentsMargins(14, 10, 14, 10)
        bar.setSpacing(8)

        seek_row = QHBoxLayout()
        self.time_current = QLabel("0:00")
        self.time_current.setObjectName("timeLabel")
        self.time_total = QLabel("0:00")
        self.time_total.setObjectName("timeLabel")
        self.seek = SeekSlider(self.control_bar)
        self.seek.seeked.connect(self._on_seek)
        self.seek.seeking_changed.connect(self._on_seeking_changed)
        seek_row.addWidget(self.time_current)
        seek_row.addWidget(self.seek, 1)
        seek_row.addWidget(self.time_total)

        controls = QHBoxLayout()
        controls.setSpacing(6)
        self.btn_prev = self._icon_button("⏮", "이전 파일")
        self.btn_back10 = self._icon_button("«10", "10초 뒤로")
        self.btn_back5 = self._icon_button("«5", "5초 뒤로")
        self.btn_play = QToolButton(self.control_bar)
        self.btn_play.setObjectName("playButton")
        self.btn_play.setText("▶")
        self.btn_play.setToolTip("재생/일시정지 (Space)")
        self.btn_stop = self._icon_button("■", "정지")
        self.btn_fwd5 = self._icon_button("5»", "5초 앞으로")
        self.btn_fwd10 = self._icon_button("10»", "10초 앞으로")
        self.btn_next = self._icon_button("⏭", "다음 파일")

        self.btn_mute = self._icon_button("🔊", "음소거 (M)")
        self.btn_mute.setCheckable(True)
        self.volume = QSlider(Qt.Orientation.Horizontal, self.control_bar)
        self.volume.setObjectName("volumeSlider")
        self.volume.setRange(0, 100)
        self.volume.setFixedWidth(110)
        self.volume.setToolTip("음량")
        self.volume_label = QLabel("80")
        self.volume_label.setObjectName("timeLabel")
        self.volume_label.setFixedWidth(28)

        self.speed_box = QComboBox(self.control_bar)
        for speed in SPEEDS:
            self.speed_box.addItem(f"{speed:.2f}x".replace(".00", ".0"), speed)
        self.speed_box.setToolTip("재생 속도")
        self.speed_box.setFixedWidth(84)

        self.aspect_box = QComboBox(self.control_bar)
        for key, label in ASPECTS:
            self.aspect_box.addItem(label, key)
        self.aspect_box.setToolTip("화면 비율")
        self.aspect_box.setFixedWidth(84)

        self.btn_sub = self._icon_button("CC", "자막 켜기/끄기")
        self.btn_sub.setCheckable(True)
        self.btn_pin = self._icon_button("📌", "항상 위")
        self.btn_pin.setCheckable(True)
        self.btn_list = self._icon_button("☰", "재생목록")
        self.btn_list.setCheckable(True)
        self.btn_fs = self._icon_button("⛶", "전체 화면 (F / F11)")

        self.btn_prev.clicked.connect(self.play_previous)
        self.btn_back10.clicked.connect(lambda: self.seek_relative(-10_000))
        self.btn_back5.clicked.connect(lambda: self.seek_relative(-5_000))
        self.btn_play.clicked.connect(self.toggle_play)
        self.btn_stop.clicked.connect(self.stop)
        self.btn_fwd5.clicked.connect(lambda: self.seek_relative(5_000))
        self.btn_fwd10.clicked.connect(lambda: self.seek_relative(10_000))
        self.btn_next.clicked.connect(self.play_next)
        self.btn_mute.clicked.connect(self.toggle_mute)
        self.volume.valueChanged.connect(self._on_volume_changed)
        self.speed_box.currentIndexChanged.connect(self._on_speed_changed)
        self.aspect_box.currentIndexChanged.connect(self._on_aspect_changed)
        self.btn_sub.clicked.connect(self.toggle_subtitles)
        self.btn_pin.clicked.connect(self.toggle_always_on_top)
        self.btn_list.clicked.connect(self.toggle_playlist)
        self.btn_fs.clicked.connect(self.toggle_fullscreen)

        for widget in (
            self.btn_prev,
            self.btn_back10,
            self.btn_back5,
            self.btn_play,
            self.btn_stop,
            self.btn_fwd5,
            self.btn_fwd10,
            self.btn_next,
        ):
            controls.addWidget(widget)
        controls.addStretch(1)
        controls.addWidget(self.btn_mute)
        controls.addWidget(self.volume)
        controls.addWidget(self.volume_label)
        controls.addSpacing(8)
        controls.addWidget(self.speed_box)
        controls.addWidget(self.aspect_box)
        controls.addWidget(self.btn_sub)
        controls.addWidget(self.btn_pin)
        controls.addWidget(self.btn_list)
        controls.addWidget(self.btn_fs)

        bar.addLayout(seek_row)
        bar.addLayout(controls)

        left_layout.addWidget(self.stack, 1)
        left_layout.addWidget(self.control_bar, 0)

        self.playlist_panel = self._build_playlist_panel()

        root.addWidget(left, 1)
        root.addWidget(self.playlist_panel, 0)

        self.status = QStatusBar(self)
        self.setStatusBar(self.status)
        self.status.showMessage("파일을 열거나 끌어다 놓으세요.")

        for widget in (
            self.video,
            self.audio_card,
            self.stack,
            self.control_bar,
            self.volume,
            self.seek,
            left,
        ):
            widget.installEventFilter(self)
            widget.setMouseTracking(True)

    def _build_playlist_panel(self) -> QWidget:
        panel = QWidget(self.central)
        panel.setObjectName("playlistPanel")
        panel.setFixedWidth(280)
        layout = QVBoxLayout(panel)
        layout.setContentsMargins(12, 12, 12, 12)
        layout.setSpacing(8)

        title = QLabel("재생목록")
        title.setObjectName("playlistTitle")
        self.playlist_view = QListWidget(panel)
        self.playlist_view.setObjectName("playlistView")
        self.playlist_view.itemClicked.connect(self._on_playlist_clicked)
        self.playlist_view.itemActivated.connect(self._on_playlist_clicked)

        row1 = QHBoxLayout()
        self.btn_pl_delete = QPushButton("삭제", panel)
        self.btn_pl_clear = QPushButton("비우기", panel)
        self.btn_pl_delete.clicked.connect(self.delete_selected)
        self.btn_pl_clear.clicked.connect(self.clear_playlist)
        row1.addWidget(self.btn_pl_delete)
        row1.addWidget(self.btn_pl_clear)

        row2 = QHBoxLayout()
        self.btn_shuffle = QPushButton("셔플", panel)
        self.btn_shuffle.setCheckable(True)
        self.btn_repeat = QPushButton(REPEAT_LABELS[REPEAT_OFF], panel)
        self.btn_shuffle.clicked.connect(self.toggle_shuffle)
        self.btn_repeat.clicked.connect(self.cycle_repeat)
        row2.addWidget(self.btn_shuffle)
        row2.addWidget(self.btn_repeat)

        layout.addWidget(title)
        layout.addWidget(self.playlist_view, 1)
        layout.addLayout(row1)
        layout.addLayout(row2)
        return panel

    def _icon_button(self, text: str, tip: str) -> QToolButton:
        button = QToolButton(self)
        button.setObjectName("iconButton")
        button.setText(text)
        button.setToolTip(tip)
        button.setCursor(Qt.CursorShape.PointingHandCursor)
        return button

    def _build_menu(self) -> None:
        file_menu = self.menuBar().addMenu("파일")
        open_file = QAction("파일 열기...", self)
        open_file.setShortcut(QKeySequence.StandardKey.Open)
        open_file.triggered.connect(self.open_file)
        open_folder = QAction("폴더 열기...", self)
        open_folder.triggered.connect(self.open_folder)
        open_sub = QAction("자막 열기...", self)
        open_sub.triggered.connect(self.open_subtitle)
        quit_action = QAction("종료", self)
        quit_action.setShortcut(QKeySequence.StandardKey.Quit)
        quit_action.triggered.connect(self.close)
        file_menu.addAction(open_file)
        file_menu.addAction(open_folder)
        file_menu.addAction(open_sub)
        file_menu.addSeparator()
        file_menu.addAction(quit_action)

        play_menu = self.menuBar().addMenu("재생")
        play_menu.addAction("재생/일시정지", self.toggle_play)
        play_menu.addAction("정지", self.stop)
        play_menu.addAction("이전", self.play_previous)
        play_menu.addAction("다음", self.play_next)

        view_menu = self.menuBar().addMenu("보기")
        view_menu.addAction("재생목록", self.toggle_playlist)
        view_menu.addAction("전체 화면", self.toggle_fullscreen)
        view_menu.addAction("항상 위", self.toggle_always_on_top)

        sub_menu = self.menuBar().addMenu("자막")
        sub_menu.addAction("자막 파일 열기...", self.open_subtitle)
        sub_menu.addAction("자막 켜기/끄기", self.toggle_subtitles)

    def _bind_shortcuts(self) -> None:
        mapping = {
            "Space": self.toggle_play,
            "M": self.toggle_mute,
            "F": self.toggle_fullscreen,
            "F11": self.toggle_fullscreen,
            "Return": self.toggle_fullscreen,
            "Enter": self.toggle_fullscreen,
            "Left": lambda: self.seek_relative(-5_000),
            "Right": lambda: self.seek_relative(5_000),
            "Shift+Left": lambda: self.seek_relative(-10_000),
            "Shift+Right": lambda: self.seek_relative(10_000),
            "Up": lambda: self.adjust_volume(5),
            "Down": lambda: self.adjust_volume(-5),
            "Delete": self.delete_selected,
            "Esc": self._escape_fullscreen,
        }
        for key, handler in mapping.items():
            shortcut = QShortcut(QKeySequence(key), self)
            shortcut.setContext(Qt.ShortcutContext.WindowShortcut)
            shortcut.activated.connect(handler)

    def _restore_prefs(self) -> None:
        volume = int(self.config.get("volume", 80))
        self.volume.blockSignals(True)
        self.volume.setValue(max(0, min(volume, 100)))
        self.volume.blockSignals(False)
        self.volume_label.setText(str(self.volume.value()))
        muted = bool(self.config.get("muted", False))
        self.btn_mute.setChecked(muted)
        self.btn_mute.setText("🔇" if muted else "🔊")

        speed = float(self.config.get("speed", 1.0))
        idx = min(range(len(SPEEDS)), key=lambda i: abs(SPEEDS[i] - speed))
        self.speed_box.blockSignals(True)
        self.speed_box.setCurrentIndex(idx)
        self.speed_box.blockSignals(False)

        aspect = self.config.get("aspect", "default")
        for i, (key, _label) in enumerate(ASPECTS):
            if key == aspect:
                self.aspect_box.blockSignals(True)
                self.aspect_box.setCurrentIndex(i)
                self.aspect_box.blockSignals(False)
                break

        self.playlist.set_repeat(self.config.get("repeat", REPEAT_OFF))
        self.btn_repeat.setText(REPEAT_LABELS.get(self.playlist.repeat, REPEAT_LABELS[REPEAT_OFF]))
        shuffle = bool(self.config.get("shuffle", False))
        self.playlist.set_shuffle(shuffle)
        self.btn_shuffle.setChecked(shuffle)

        visible = bool(self.config.get("playlist_visible", True))
        self.playlist_panel.setVisible(visible)
        self.btn_list.setChecked(visible)

        self.btn_sub.setChecked(bool(self.config.get("subtitles_enabled", True)))
        pin = bool(self.config.get("always_on_top", False))
        self.btn_pin.setChecked(pin)
        if pin:
            self.setWindowFlag(Qt.WindowType.WindowStaysOnTopHint, True)

        geometry = self.config.get("window") or {}
        width = int(geometry.get("w") or 1180)
        height = int(geometry.get("h") or 720)
        self.resize(max(width, 760), max(height, 480))
        x, y = geometry.get("x"), geometry.get("y")
        if isinstance(x, int) and isinstance(y, int):
            self.move(x, y)
        if geometry.get("maximized"):
            self.showMaximized()

        saved_list = [p for p in self.config.get("playlist", []) if isinstance(p, str)]
        existing = [p for p in saved_list if os.path.isfile(p)]
        current_index = int(self.config.get("current_index", -1))
        last_file = self.config.get("last_file") or ""
        if existing:
            if last_file in existing:
                current_index = existing.index(last_file)
            elif not (0 <= current_index < len(existing)):
                current_index = 0
            self.playlist.set_items(existing, current_index)
            self._refresh_playlist_view()
            self._pending_restore_ms = int(self.config.get("position_ms") or 0)
            self._restore_path = self.playlist.current() or ""

    def _show_vlc_error(self) -> None:
        QMessageBox.critical(self, "VLC를 찾을 수 없습니다", self.vlc_error or VLC_INSTALL_HINT)

    def _set_controls_enabled(self, enabled: bool) -> None:
        for widget in (
            self.btn_play,
            self.btn_stop,
            self.btn_prev,
            self.btn_next,
            self.seek,
            self.volume,
            self.btn_mute,
        ):
            widget.setEnabled(enabled)

    # ------------------------------------------------------------------ files
    def open_file(self) -> None:
        path, _ = QFileDialog.getOpenFileName(self, "파일 열기", "", PLAYLIST_FILTER)
        if path:
            self.add_and_play([path])

    def open_folder(self) -> None:
        folder = QFileDialog.getExistingDirectory(self, "폴더 열기")
        if not folder:
            return
        media = collect_media_paths([folder])
        if not media:
            self.status.showMessage("폴더에서 재생할 미디어 파일을 찾지 못했습니다.")
            QMessageBox.information(self, "폴더 열기", "이 폴더에 지원하는 미디어 파일이 없습니다.")
            return
        self.playlist.clear()
        self.playlist_view.clear()
        self.add_and_play(media)

    def open_subtitle(self) -> None:
        path, _ = QFileDialog.getOpenFileName(self, "자막 열기", "", SUBTITLE_FILTER)
        if path:
            self._apply_subtitle(path, announce=True)

    def add_and_play(self, paths: list[str]) -> None:
        media = collect_media_paths(paths)
        if not media:
            self.status.showMessage("추가할 수 있는 미디어 파일이 없습니다.")
            return
        added = self.playlist.add_paths(media)
        self._refresh_playlist_view()
        target = media[0]
        index = self.playlist.index_of(target)
        if index >= 0:
            self.playlist.set_current(index)
        self.play_path(target, autoplay=True)
        if added:
            self.status.showMessage(f"{len(added)}개 파일을 재생목록에 추가했습니다.")

    def dragEnterEvent(self, event: QDragEnterEvent) -> None:
        if event.mimeData().hasUrls():
            event.acceptProposedAction()
        else:
            event.ignore()

    def dropEvent(self, event: QDropEvent) -> None:
        paths = []
        for url in event.mimeData().urls():
            local = url.toLocalFile()
            if local:
                paths.append(local)
        if paths:
            self.add_and_play(paths)
            event.acceptProposedAction()
        else:
            event.ignore()

    # ------------------------------------------------------------------ playback
    def play_path(self, path: str, autoplay: bool = True, restore_ms: int = 0) -> None:
        if not self.engine:
            self._show_vlc_error()
            return
        path = normalize_path(path)
        self._play_generation += 1
        generation = self._play_generation
        if not os.path.isfile(path):
            self.status.showMessage(f"파일을 찾을 수 없습니다: {path}")
            self._skip_missing(path)
            return
        try:
            self.engine.stop()
            self.engine.load(path)
            if is_video_file(path):
                self.engine.bind_video_widget(self.video)
            self._apply_volume()
            self._apply_speed()
            result = self.engine.play()
            if result == -1:
                raise RuntimeError("이 파일을 재생할 수 없습니다.")
        except Exception as exc:
            self.status.showMessage(f"재생 실패: {os.path.basename(path)} — {exc}")
            return

        self.current_path = path
        index = self.playlist.index_of(path)
        if index >= 0:
            self.playlist.set_current(index)
        self._refresh_playlist_view()
        self._update_now_playing_ui(path)
        self._auto_load_subtitle(path)
        self._apply_aspect()
        self.setWindowTitle(f"{os.path.basename(path)} — 둔내 미디어 플레이어")

        if restore_ms > 0:
            self._pending_restore_ms = restore_ms
            QTimer.singleShot(180, lambda g=generation: self._try_restore_position(g))
        else:
            self._pending_restore_ms = 0
        QTimer.singleShot(450, lambda p=path, g=generation: self._check_playback_started(p, g))

        if not autoplay:
            QTimer.singleShot(120, lambda g=generation, p=path: self._pause_after_restore(g, p))
        self._sync_play_button()
        self.status.showMessage(os.path.basename(path))

    def _pause_after_restore(self, generation: int, path: str) -> None:
        if generation != self._play_generation or path != self.current_path or not self.engine:
            return
        self.engine.set_pause(True)
        self.audio_card.set_playing(False)
        self._sync_play_button()

    def _try_restore_position(self, generation: int, attempts: int = 12) -> None:
        if generation != self._play_generation or not self.engine or self._pending_restore_ms <= 0:
            return
        length = self.engine.get_length()
        if length > 0:
            target = min(self._pending_restore_ms, max(length - 500, 0))
            self.engine.set_time(target)
            self._pending_restore_ms = 0
            return
        if attempts > 0:
            QTimer.singleShot(150, lambda: self._try_restore_position(generation, attempts - 1))

    def _skip_missing(self, path: str) -> None:
        index = self.playlist.index_of(path)
        if index >= 0:
            self.playlist.remove_at(index)
            self._refresh_playlist_view()

    def toggle_play(self) -> None:
        if not self.engine:
            self._show_vlc_error()
            return
        if not self.current_path:
            current = self.playlist.current()
            if current:
                self.play_path(current, autoplay=True)
            else:
                self.open_file()
            return
        try:
            if self.engine.is_playing():
                self.engine.set_pause(True)
                self.audio_card.set_playing(False)
            else:
                state = self.engine.get_state()
                ended = False
                try:
                    ended = state == self.engine.vlc.State.Ended
                except Exception:
                    ended = False
                if ended:
                    self.engine.stop()
                    self.engine.play()
                    self._apply_speed()
                    self._apply_volume()
                else:
                    self.engine.set_pause(False)
                    if not self.engine.is_playing():
                        self.engine.play()
                self.audio_card.set_playing(self.stack.currentWidget() is self.audio_card)
        except Exception as exc:
            self.status.showMessage(f"재생 제어 실패: {exc}")
        self._sync_play_button()

    def stop(self) -> None:
        if not self.engine:
            return
        try:
            self.engine.stop()
        except Exception:
            pass
        self.seek.setValue(0)
        self.time_current.setText("0:00")
        self.audio_card.set_playing(False)
        self._sync_play_button()
        self.status.showMessage("정지됨")

    def play_next(self) -> None:
        index = self.playlist.next_index(from_end=False)
        if index is None:
            self.status.showMessage("다음 파일이 없습니다.")
            return
        path = self.playlist.set_current(index)
        if path:
            self.play_path(path, autoplay=True)

    def play_previous(self) -> None:
        if self.engine and self.engine.get_time() > 3000:
            self.engine.set_time(0)
            return
        index = self.playlist.previous_index()
        if index is None:
            return
        path = self.playlist.set_current(index)
        if path:
            self.play_path(path, autoplay=True)

    def seek_relative(self, delta_ms: int) -> None:
        if not self.engine or not self.current_path:
            return
        length = self.engine.get_length()
        target = self.engine.get_time() + delta_ms
        if length > 0:
            target = max(0, min(target, length))
        else:
            target = max(0, target)
        self.engine.set_time(target)
        self.seek.setValue(target)
        self.time_current.setText(format_time(target))

    def _on_seek(self, value: int) -> None:
        if self.engine:
            self.engine.set_time(value)
        self.time_current.setText(format_time(value))

    def _on_seeking_changed(self, seeking: bool) -> None:
        self._user_seeking = seeking

    def _on_media_ended(self) -> None:
        if self.playlist.repeat == REPEAT_ONE and self.current_path:
            self.play_path(self.current_path, autoplay=True)
            return
        index = self.playlist.next_index(from_end=True)
        if index is None:
            self.stop()
            self.status.showMessage("재생이 끝났습니다.")
            return
        path = self.playlist.set_current(index)
        if path:
            self.play_path(path, autoplay=True)

    def _on_media_error(self) -> None:
        name = os.path.basename(self.current_path) if self.current_path else "파일"
        self.status.showMessage(f"재생 오류: {name} (지원하지 않거나 손상된 파일일 수 있습니다)")

    def _refresh_timeline(self) -> None:
        if not self.engine:
            return
        try:
            length = self.engine.get_length()
            current = self.engine.get_time()
        except Exception:
            return
        if length > 0 and self.seek.maximum() != length:
            self.seek.setRange(0, length)
            self.time_total.setText(format_time(length))
        if not self._user_seeking:
            self.seek.blockSignals(True)
            self.seek.setValue(current if length <= 0 else min(current, length))
            self.seek.blockSignals(False)
            self.time_current.setText(format_time(current))
        self._sync_play_button()
        if self.config.get("aspect") == "fill" and self.stack.currentWidget() is self.video:
            self.engine.apply_fill_to_widget(self.video)

    def _check_playback_started(self, path: str, generation: int = -1) -> None:
        if generation >= 0 and generation != self._play_generation:
            return
        if path != self.current_path or not self.engine:
            return
        try:
            state = self.engine.get_state()
            if state == self.engine.vlc.State.Error:
                self.status.showMessage(
                    f"재생 오류: {os.path.basename(path)} (지원하지 않거나 손상된 파일일 수 있습니다)"
                )
        except Exception:
            pass

    def _maybe_switch_audio_card(self, path: str) -> None:
        if path != self.current_path or not self.engine:
            return
        has_video = self.engine.has_video_track()
        if has_video is False:
            meta = read_audio_metadata(path)
            self.audio_card.show_track(meta["title"], meta["artist"], meta["album"], meta["cover"])
            self.stack.setCurrentWidget(self.audio_card)

    def _sync_play_button(self) -> None:
        playing = bool(self.engine and self.engine.is_playing())
        self.btn_play.setText("❚❚" if playing else "▶")
        if self.stack.currentWidget() is self.audio_card:
            self.audio_card.set_playing(playing)

    def _update_now_playing_ui(self, path: str) -> None:
        audio_mode = is_audio_file(path)
        if audio_mode:
            meta = read_audio_metadata(path)
            self.audio_card.show_track(meta["title"], meta["artist"], meta["album"], meta["cover"])
            self.stack.setCurrentWidget(self.audio_card)
        else:
            self.stack.setCurrentWidget(self.video)
            if self.engine:
                self.engine.bind_video_widget(self.video)
                QTimer.singleShot(250, lambda p=path: self._maybe_switch_audio_card(p))

    # ------------------------------------------------------------------ volume / speed / display
    def _on_volume_changed(self, value: int) -> None:
        self.volume_label.setText(str(value))
        if self.btn_mute.isChecked() and value > 0:
            self.btn_mute.setChecked(False)
            self.btn_mute.setText("🔊")
        self._apply_volume()

    def adjust_volume(self, delta: int) -> None:
        self.volume.setValue(max(0, min(100, self.volume.value() + delta)))

    def toggle_mute(self) -> None:
        muted = not self.btn_mute.isChecked() if self.sender() is not self.btn_mute else self.btn_mute.isChecked()
        # Shortcut path: sender is QShortcut, so flip from current engine/UI state.
        if not isinstance(self.sender(), QToolButton):
            muted = not self.btn_mute.isChecked()
            self.btn_mute.setChecked(muted)
        self.btn_mute.setText("🔇" if self.btn_mute.isChecked() else "🔊")
        self._apply_volume()

    def _apply_volume(self) -> None:
        if not self.engine:
            return
        self.engine.set_volume(self.volume.value())
        self.engine.set_mute(self.btn_mute.isChecked())

    def _on_speed_changed(self) -> None:
        self._apply_speed()

    def _apply_speed(self) -> None:
        if not self.engine:
            return
        rate = float(self.speed_box.currentData() or 1.0)
        self.engine.set_rate(rate)

    def _on_aspect_changed(self) -> None:
        self._apply_aspect()

    def _apply_aspect(self) -> None:
        if not self.engine:
            return
        aspect = self.aspect_box.currentData() or "default"
        if aspect == "fill":
            self.engine.apply_fill_to_widget(self.video)
        else:
            self.engine.set_aspect_ratio(aspect)

    def toggle_always_on_top(self) -> None:
        if not isinstance(self.sender(), QToolButton):
            self.btn_pin.setChecked(not self.btn_pin.isChecked())
        pinned = self.btn_pin.isChecked()
        self.setWindowFlag(Qt.WindowType.WindowStaysOnTopHint, pinned)
        self.show()
        if self.engine:
            self.engine.bind_video_widget(self.video)
        self.status.showMessage("항상 위: 켜짐" if pinned else "항상 위: 꺼짐")

    def toggle_playlist(self) -> None:
        if not isinstance(self.sender(), QToolButton):
            visible = not self.playlist_panel.isVisible()
            self.btn_list.setChecked(visible)
        else:
            visible = self.btn_list.isChecked()
        self.playlist_panel.setVisible(visible)

    def toggle_fullscreen(self) -> None:
        if self._fullscreen:
            self._leave_fullscreen()
        else:
            self._enter_fullscreen()

    def _enter_fullscreen(self) -> None:
        self._fullscreen = True
        self._controls_visible_before_fs = True
        self._playlist_visible_before_fs = self.playlist_panel.isVisible()
        self.menuBar().hide()
        self.status.hide()
        self.playlist_panel.hide()
        self.showFullScreen()
        self.control_bar.show()
        self._fs_hide_timer.start()
        if self.engine:
            self.engine.bind_video_widget(self.video)

    def _leave_fullscreen(self) -> None:
        self._fullscreen = False
        self._fs_hide_timer.stop()
        self.showNormal()
        self.menuBar().show()
        self.status.show()
        self.control_bar.show()
        self.playlist_panel.setVisible(self._playlist_visible_before_fs)
        self.btn_list.setChecked(self._playlist_visible_before_fs)
        if self.engine:
            self.engine.bind_video_widget(self.video)

    def _escape_fullscreen(self) -> None:
        if self._fullscreen:
            self._leave_fullscreen()

    def _hide_fullscreen_controls(self) -> None:
        if self._fullscreen:
            self.control_bar.hide()

    def _note_mouse_activity(self) -> None:
        if not self._fullscreen:
            return
        self.control_bar.show()
        self._fs_hide_timer.start()

    # ------------------------------------------------------------------ subtitles
    def _auto_load_subtitle(self, media_path: str) -> None:
        # Attaching a subtitle renderer to audio-only media can stall the VLC clock.
        if is_audio_file(media_path) or not is_video_file(media_path):
            self.current_subtitle = ""
            return
        sidecar = find_sidecar_subtitle(media_path)
        if sidecar:
            self._apply_subtitle(sidecar, announce=True)
        else:
            self.current_subtitle = ""
            if self.engine:
                self.engine.set_subtitles_visible(self.btn_sub.isChecked())

    def _apply_subtitle(self, path: str, announce: bool = False) -> None:
        if self.current_path and is_audio_file(self.current_path):
            self.status.showMessage("오디오 파일에는 자막을 표시하지 않습니다.")
            return
        if not is_subtitle_file(path) or not os.path.isfile(path):
            self.status.showMessage("자막 파일을 열 수 없습니다.")
            return
        self.current_subtitle = path
        ok = False
        if self.engine:
            ok = self.engine.set_subtitle_file(path)
            self.engine.set_subtitles_visible(self.btn_sub.isChecked())
        if announce:
            name = os.path.basename(path)
            self.status.showMessage(f"자막 적용: {name}" if ok or self.engine is None else f"자막을 불러오지 못했습니다: {name}")

    def toggle_subtitles(self) -> None:
        if not isinstance(self.sender(), QToolButton):
            self.btn_sub.setChecked(not self.btn_sub.isChecked())
        enabled = self.btn_sub.isChecked()
        if self.engine:
            if enabled and self.current_subtitle:
                self.engine.set_subtitle_file(self.current_subtitle)
            self.engine.set_subtitles_visible(enabled)
        self.status.showMessage("자막 켜짐" if enabled else "자막 꺼짐")

    # ------------------------------------------------------------------ playlist UI
    def _refresh_playlist_view(self) -> None:
        self.playlist_view.clear()
        for i, path in enumerate(self.playlist.items):
            item = QListWidgetItem(os.path.basename(path))
            item.setToolTip(path)
            item.setData(Qt.ItemDataRole.UserRole, path)
            self.playlist_view.addItem(item)
            if i == self.playlist.current_index:
                item.setSelected(True)
                self.playlist_view.setCurrentItem(item)

    def _on_playlist_clicked(self, item: QListWidgetItem) -> None:
        path = item.data(Qt.ItemDataRole.UserRole)
        if path:
            index = self.playlist.index_of(path)
            if index >= 0:
                self.playlist.set_current(index)
            self.play_path(path, autoplay=True)

    def delete_selected(self) -> None:
        row = self.playlist_view.currentRow()
        if row < 0:
            return
        removing_current = row == self.playlist.current_index
        self.playlist.remove_at(row)
        self._refresh_playlist_view()
        if removing_current:
            current = self.playlist.current()
            if current:
                self.play_path(current, autoplay=True)
            else:
                self.stop()
                self.current_path = ""
                self.setWindowTitle("둔내 미디어 플레이어")

    def clear_playlist(self) -> None:
        self.playlist.clear()
        self._refresh_playlist_view()
        self.stop()
        self.current_path = ""
        self.setWindowTitle("둔내 미디어 플레이어")
        self.status.showMessage("재생목록을 비웠습니다.")

    def toggle_shuffle(self) -> None:
        enabled = self.btn_shuffle.isChecked()
        self.playlist.set_shuffle(enabled)
        self.status.showMessage("셔플 켜짐" if enabled else "셔플 꺼짐")

    def cycle_repeat(self) -> None:
        mode = self.playlist.cycle_repeat()
        self.btn_repeat.setText(REPEAT_LABELS[mode])
        self.status.showMessage(REPEAT_LABELS[mode])

    # ------------------------------------------------------------------ events / persist
    def eventFilter(self, watched, event) -> bool:
        etype = event.type()
        if etype == QEvent.Type.Wheel:
            if watched in (self.video, self.audio_card, self.stack, self.control_bar, self.volume, self.seek):
                delta = event.angleDelta().y()
                if delta:
                    self.adjust_volume(5 if delta > 0 else -5)
                    return True
        if etype in (QEvent.Type.MouseMove, QEvent.Type.HoverMove):
            self._note_mouse_activity()
        return super().eventFilter(watched, event)

    def mouseMoveEvent(self, event) -> None:
        self._note_mouse_activity()
        super().mouseMoveEvent(event)

    def resizeEvent(self, event) -> None:
        super().resizeEvent(event)
        if self.engine and self.aspect_box.currentData() == "fill":
            self.engine.apply_fill_to_widget(self.video)

    def showEvent(self, event) -> None:
        super().showEvent(event)
        if self.engine:
            self.engine.bind_video_widget(self.video)
            self._apply_win11_corners()
        if not self._session_restored:
            self._session_restored = True
            QTimer.singleShot(0, self._restore_last_session)

    def _restore_last_session(self) -> None:
        path = self._restore_path
        if not path or not self.engine or self.current_path:
            return
        # Restore paused so launch does not startle the user with sudden audio.
        self.play_path(path, autoplay=False, restore_ms=self._pending_restore_ms)
        self.status.showMessage("이전 재생 위치와 설정을 복원했습니다.")

    def closeEvent(self, event: QCloseEvent) -> None:
        self._autosave()
        self._ui_timer.stop()
        self._save_timer.stop()
        if self.engine:
            try:
                self.engine.release()
            except Exception:
                pass
        super().closeEvent(event)

    def _autosave(self) -> None:
        position = 0
        if self.engine and self.current_path:
            position = self.engine.get_time()
        geometry = {
            "x": int(self.x()),
            "y": int(self.y()),
            "w": int(self.width()),
            "h": int(self.height()),
            "maximized": bool(self.isMaximized()),
        }
        self.config.update(
            {
                "volume": int(self.volume.value()),
                "muted": bool(self.btn_mute.isChecked()),
                "speed": float(self.speed_box.currentData() or 1.0),
                "repeat": self.playlist.repeat,
                "shuffle": bool(self.playlist.shuffle),
                "always_on_top": bool(self.btn_pin.isChecked()),
                "aspect": self.aspect_box.currentData() or "default",
                "playlist_visible": bool(self.playlist_panel.isVisible() or self._fullscreen),
                "subtitles_enabled": bool(self.btn_sub.isChecked()),
                "playlist": list(self.playlist.items),
                "current_index": int(self.playlist.current_index),
                "position_ms": int(position),
                "last_file": self.current_path,
                "window": geometry,
            }
        )
        if self._fullscreen:
            self.config["playlist_visible"] = self._playlist_visible_before_fs
        save_config(self.config)

    def _apply_win11_corners(self) -> None:
        if sys.platform != "win32":
            return
        try:
            import ctypes

            hwnd = int(self.winId())
            preference = ctypes.c_int(2)  # DWMWCP_ROUND
            ctypes.windll.dwmapi.DwmSetWindowAttribute(hwnd, 33, ctypes.byref(preference), ctypes.sizeof(preference))
        except Exception:
            pass


def create_engine_or_error() -> tuple[Optional[VlcEngine], str]:
    try:
        return VlcEngine(), ""
    except VlcLoadError as exc:
        return None, str(exc)
    except Exception as exc:
        return None, f"{VLC_INSTALL_HINT}\n\n세부 정보: {exc}"
