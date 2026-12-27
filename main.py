"""Application entry point for the Dunnae media player."""

from __future__ import annotations

import sys
import traceback

from PyQt6.QtWidgets import QApplication, QMessageBox

from player_ui import PlayerWindow, create_engine_or_error
from vlc_engine import prepare_libvlc_path


def _install_excepthook() -> None:
    def handle(exc_type, exc, tb) -> None:
        message = "".join(traceback.format_exception(exc_type, exc, tb))
        sys.stderr.write(message)
        try:
            QMessageBox.critical(
                None,
                "오류",
                "예기치 않은 오류가 발생했습니다. 앱은 계속 실행됩니다.\n\n" + str(exc),
            )
        except Exception:
            pass

    sys.excepthook = handle


def main(argv: list[str] | None = None) -> int:
    argv = list(sys.argv if argv is None else argv)
    prepare_libvlc_path()
    _install_excepthook()

    app = QApplication(argv)
    app.setApplicationName("Dunnae Media Player")
    app.setOrganizationName("DUNNAEGREEN")

    engine, error = create_engine_or_error()
    window = PlayerWindow(engine=engine, vlc_error=error)
    window.show()

    files = [arg for arg in argv[1:] if arg and not arg.startswith("-")]
    if files:
        window.add_and_play(files)

    return app.exec()


if __name__ == "__main__":
    sys.exit(main())
