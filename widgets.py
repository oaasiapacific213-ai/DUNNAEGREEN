"""Custom widgets: seek slider, volume handling, and the audio title card."""

from __future__ import annotations

from typing import Optional

from PyQt6.QtCore import QRectF, Qt, QTimer, pyqtSignal
from PyQt6.QtGui import QColor, QFont, QLinearGradient, QPainter, QPainterPath, QPixmap
from PyQt6.QtWidgets import QLabel, QSlider, QVBoxLayout, QWidget


class SeekSlider(QSlider):
    """Horizontal slider that seeks immediately on click and drag."""

    seeked = pyqtSignal(int)
    seeking_changed = pyqtSignal(bool)

    def __init__(self, parent=None) -> None:
        super().__init__(Qt.Orientation.Horizontal, parent)
        self.setObjectName("seekSlider")
        self._dragging = False
        self.setRange(0, 0)
        self.setSingleStep(1000)
        self.setPageStep(5000)
        self.setMouseTracking(True)

    def mousePressEvent(self, event) -> None:
        if event.button() == Qt.MouseButton.LeftButton:
            self._dragging = True
            self.seeking_changed.emit(True)
            self._apply_mouse(event)
            event.accept()
            return
        super().mousePressEvent(event)

    def mouseMoveEvent(self, event) -> None:
        if self._dragging:
            self._apply_mouse(event)
            event.accept()
            return
        super().mouseMoveEvent(event)

    def mouseReleaseEvent(self, event) -> None:
        if self._dragging and event.button() == Qt.MouseButton.LeftButton:
            self._apply_mouse(event)
            self._dragging = False
            self.seeking_changed.emit(False)
            event.accept()
            return
        super().mouseReleaseEvent(event)

    def _apply_mouse(self, event) -> None:
        width = max(self.width(), 1)
        x = event.position().x()
        ratio = min(max(x / width, 0.0), 1.0)
        value = int(self.minimum() + ratio * (self.maximum() - self.minimum()))
        self.setValue(value)
        self.seeked.emit(value)


class WaveformWidget(QWidget):
    """Simple decorative waveform used when no album art is available."""

    def __init__(self, parent=None) -> None:
        super().__init__(parent)
        self._phase = 0
        self._timer = QTimer(self)
        self._timer.timeout.connect(self._tick)
        self.setMinimumHeight(72)

    def start(self) -> None:
        if not self._timer.isActive():
            self._timer.start(50)

    def stop(self) -> None:
        self._timer.stop()
        self.update()

    def _tick(self) -> None:
        self._phase = (self._phase + 1) % 360
        self.update()

    def paintEvent(self, _event) -> None:
        painter = QPainter(self)
        painter.setRenderHint(QPainter.RenderHint.Antialiasing)
        width = self.width()
        height = self.height()
        bars = 36
        gap = 4
        bar_w = max((width - gap * (bars + 1)) / bars, 2)
        mid = height / 2
        painter.setPen(Qt.PenStyle.NoPen)
        for i in range(bars):
            wave = abs(((self._phase + i * 11) % 60) - 30) / 30.0
            bar_h = 10 + wave * (height * 0.7)
            x = gap + i * (bar_w + gap)
            color = QColor(96, 205, 255, 180)
            painter.setBrush(color)
            painter.drawRoundedRect(QRectF(x, mid - bar_h / 2, bar_w, bar_h), 2, 2)


class AudioCard(QWidget):
    """Clean album-art / title card for audio-only playback."""

    def __init__(self, parent=None) -> None:
        super().__init__(parent)
        self.setObjectName("audioCard")
        self._cover = QLabel(self)
        self._cover.setAlignment(Qt.AlignmentFlag.AlignCenter)
        self._cover.setMinimumSize(180, 180)
        self._title = QLabel("오디오 재생", self)
        self._title.setObjectName("nowPlayingTitle")
        self._title.setAlignment(Qt.AlignmentFlag.AlignCenter)
        self._title.setWordWrap(True)
        title_font = QFont(self.font())
        title_font.setPointSize(18)
        title_font.setBold(True)
        self._title.setFont(title_font)
        self._meta = QLabel("", self)
        self._meta.setObjectName("audioMeta")
        self._meta.setAlignment(Qt.AlignmentFlag.AlignCenter)
        self._meta.setWordWrap(True)
        self._wave = WaveformWidget(self)

        layout = QVBoxLayout(self)
        layout.setContentsMargins(32, 32, 32, 32)
        layout.addStretch(1)
        layout.addWidget(self._cover, 0, Qt.AlignmentFlag.AlignCenter)
        layout.addSpacing(16)
        layout.addWidget(self._title)
        layout.addWidget(self._meta)
        layout.addSpacing(12)
        layout.addWidget(self._wave)
        layout.addStretch(1)

    def set_playing(self, playing: bool) -> None:
        if playing:
            self._wave.start()
        else:
            self._wave.stop()

    def show_track(self, title: str, artist: str = "", album: str = "", cover: Optional[bytes] = None) -> None:
        self._title.setText(title or "오디오 재생")
        bits = [part for part in (artist, album) if part]
        self._meta.setText(" · ".join(bits))
        pixmap = QPixmap()
        if cover:
            pixmap.loadFromData(cover)
        if pixmap.isNull():
            self._cover.setPixmap(self._placeholder_art())
        else:
            scaled = pixmap.scaled(
                240,
                240,
                Qt.AspectRatioMode.KeepAspectRatio,
                Qt.TransformationMode.SmoothTransformation,
            )
            self._cover.setPixmap(self._rounded(scaled))

    def _placeholder_art(self) -> QPixmap:
        size = 240
        pixmap = QPixmap(size, size)
        pixmap.fill(Qt.GlobalColor.transparent)
        painter = QPainter(pixmap)
        painter.setRenderHint(QPainter.RenderHint.Antialiasing)
        gradient = QLinearGradient(0, 0, size, size)
        gradient.setColorAt(0.0, QColor("#1f3b4d"))
        gradient.setColorAt(1.0, QColor("#163028"))
        path = QPainterPath()
        path.addRoundedRect(0, 0, size, size, 18, 18)
        painter.fillPath(path, gradient)
        painter.setPen(QColor("#d7f3ff"))
        font = QFont(self.font())
        font.setPointSize(42)
        painter.setFont(font)
        painter.drawText(pixmap.rect(), Qt.AlignmentFlag.AlignCenter, "♪")
        painter.end()
        return pixmap

    def _rounded(self, pixmap: QPixmap) -> QPixmap:
        rounded = QPixmap(pixmap.size())
        rounded.fill(Qt.GlobalColor.transparent)
        painter = QPainter(rounded)
        painter.setRenderHint(QPainter.RenderHint.Antialiasing)
        path = QPainterPath()
        path.addRoundedRect(0, 0, pixmap.width(), pixmap.height(), 16, 16)
        painter.setClipPath(path)
        painter.drawPixmap(0, 0, pixmap)
        painter.end()
        return rounded

    def paintEvent(self, event) -> None:
        painter = QPainter(self)
        gradient = QLinearGradient(0, 0, 0, self.height())
        gradient.setColorAt(0.0, QColor("#141414"))
        gradient.setColorAt(1.0, QColor("#1b2428"))
        painter.fillRect(self.rect(), gradient)
        super().paintEvent(event)
