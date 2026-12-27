"""Dark Windows 11 Fluent-inspired stylesheet."""

APP_STYLESHEET = """
QMainWindow, QWidget#centralRoot {
    background-color: #1c1c1c;
    color: #f3f3f3;
    font-family: "Segoe UI", "Malgun Gothic", "Noto Sans KR", sans-serif;
    font-size: 13px;
}

QMenuBar {
    background-color: #202020;
    color: #f3f3f3;
    border-bottom: 1px solid #2b2b2b;
    padding: 2px 6px;
}
QMenuBar::item {
    background: transparent;
    padding: 6px 10px;
    border-radius: 6px;
}
QMenuBar::item:selected {
    background-color: #2d2d2d;
}
QMenu {
    background-color: #2b2b2b;
    color: #f3f3f3;
    border: 1px solid #3a3a3a;
    border-radius: 8px;
    padding: 6px;
}
QMenu::item {
    padding: 6px 18px;
    border-radius: 6px;
}
QMenu::item:selected {
    background-color: #3a3a3a;
}

QStatusBar {
    background-color: #202020;
    color: #c8c8c8;
    border-top: 1px solid #2b2b2b;
}

QWidget#videoHost, QWidget#audioCard {
    background-color: #101010;
}

QWidget#controlBar {
    background-color: rgba(36, 36, 36, 220);
    border-top: 1px solid rgba(255, 255, 255, 18);
}

QWidget#playlistPanel {
    background-color: #232323;
    border-left: 1px solid #2f2f2f;
}

QLabel#playlistTitle, QLabel#nowPlayingTitle {
    color: #f3f3f3;
    font-weight: 600;
}

QLabel#timeLabel, QLabel#mutedLabel, QLabel#audioMeta {
    color: #d0d0d0;
}

QListWidget#playlistView {
    background-color: #1c1c1c;
    border: 1px solid #333333;
    border-radius: 8px;
    padding: 4px;
    outline: none;
}
QListWidget#playlistView::item {
    padding: 8px 10px;
    border-radius: 6px;
    margin: 1px 0;
}
QListWidget#playlistView::item:selected {
    background-color: #3a3a3a;
    color: #ffffff;
}
QListWidget#playlistView::item:hover {
    background-color: #2c2c2c;
}

QComboBox, QPushButton, QToolButton {
    background-color: #2d2d2d;
    color: #f3f3f3;
    border: 1px solid #3d3d3d;
    border-radius: 8px;
    padding: 5px 10px;
}
QComboBox:hover, QPushButton:hover, QToolButton:hover {
    background-color: #383838;
}
QComboBox:pressed, QPushButton:pressed, QToolButton:pressed {
    background-color: #444444;
}
QComboBox::drop-down {
    border: none;
    width: 18px;
}
QComboBox QAbstractItemView {
    background-color: #2b2b2b;
    color: #f3f3f3;
    selection-background-color: #3a3a3a;
    border: 1px solid #3d3d3d;
}

QToolButton#iconButton, QPushButton#iconButton {
    background-color: transparent;
    border: none;
    border-radius: 8px;
    padding: 4px;
    min-width: 34px;
    min-height: 34px;
}
QToolButton#iconButton:hover, QPushButton#iconButton:hover {
    background-color: rgba(255, 255, 255, 22);
}
QToolButton#iconButton:checked, QPushButton#iconButton:checked {
    background-color: rgba(96, 205, 255, 40);
}

QToolButton#playButton {
    background-color: #60cdff;
    color: #003544;
    border: none;
    border-radius: 20px;
    min-width: 40px;
    min-height: 40px;
    font-size: 16px;
    font-weight: 700;
}
QToolButton#playButton:hover {
    background-color: #7ad8ff;
}

QSlider#seekSlider::groove:horizontal {
    height: 6px;
    background: #3a3a3a;
    border-radius: 3px;
}
QSlider#seekSlider::sub-page:horizontal {
    background: #60cdff;
    border-radius: 3px;
}
QSlider#seekSlider::handle:horizontal {
    width: 14px;
    height: 14px;
    margin: -5px 0;
    background: #ffffff;
    border-radius: 7px;
}

QSlider#volumeSlider::groove:horizontal {
    height: 4px;
    background: #3a3a3a;
    border-radius: 2px;
}
QSlider#volumeSlider::sub-page:horizontal {
    background: #c8c8c8;
    border-radius: 2px;
}
QSlider#volumeSlider::handle:horizontal {
    width: 12px;
    height: 12px;
    margin: -4px 0;
    background: #ffffff;
    border-radius: 6px;
}

QScrollBar:vertical {
    background: transparent;
    width: 10px;
    margin: 2px;
}
QScrollBar::handle:vertical {
    background: #4a4a4a;
    border-radius: 4px;
    min-height: 24px;
}
QScrollBar::add-line:vertical, QScrollBar::sub-line:vertical {
    height: 0;
}
"""
