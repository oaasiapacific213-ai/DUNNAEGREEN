# 둔내 미디어 플레이어

Windows 11용 데스크톱 동영상/오디오 플레이어입니다. Python 3, PyQt6, 시스템 VLC(libvlc)로 동작합니다.

저장소의 `index.html`은 기존 웹 페이지이며 그대로 두었습니다. 플레이어는 저장소 루트의 Python 앱입니다.

## 기능

- 재생/일시정지, 정지, 이전/다음 파일
- 5초·10초 탐색, 타임라인 클릭·드래그 탐색, 현재/전체 시간 표시
- 음량 슬라이더, 음소거, 영상/음량 영역에서 마우스 휠로 음량 조절
- 재생 속도 0.5x, 0.75x, 1.0x, 1.25x, 1.5x, 2.0x
- 파일 열기, 폴더 열기, 드래그 앤 드롭
- 오른쪽 재생목록: 클릭 재생, 삭제, 비우기, 셔플, 반복(끔/한 곡/전체)
- 전체 화면, 항상 위, 화면 비율(기본/16:9/4:3/채우기)
- SRT, ASS, SMI 자막 불러오기, 같은 파일명의 자막 자동 연결, 자막 켜기/끄기
- MP3 등 오디오 파일은 앨범 아트/타이틀 카드로 표시
- 마지막 재생 위치, 음량, 재생목록 등 `config.json`에 자동 저장

## 필요 환경

- Windows 11 (개발·스모크 테스트는 Linux에서도 가능)
- Python 3.10 이상. **64비트 Python**을 권장합니다.
- **VLC media player**. `python-vlc`는 pip 패키지가 아니라 **시스템에 설치된 libvlc**를 사용합니다.

### Windows에서 VLC 설치

1. [https://www.videolan.org/vlc/](https://www.videolan.org/vlc/) 에서 VLC를 설치합니다.
2. Python 비트와 VLC 비트를 맞춥니다. 64비트 Python이면 **64비트 VLC**, 32비트 Python이면 32비트 VLC가 필요합니다.
3. 기본 설치 경로는 보통 `C:\Program Files\VideoLAN\VLC` 입니다. 앱이 이 경로의 `libvlc.dll`을 자동으로 찾습니다.
4. VLC가 없거나 비트가 다르면 앱이 충돌하지 않고 설치 안내 대화상자를 띄웁니다.

Linux 예:

```bash
sudo apt install vlc libvlc-dev
```

## Python 설정과 실행

```bash
python -m pip install -r requirements.txt
python main.py
```

Windows에서는 다음도 사용할 수 있습니다.

```bat
py -3 -m pip install -r requirements.txt
py -3 main.py
```

파일을 인자로 넘기면 바로 재생목록에 넣고 재생합니다.

```bash
python main.py "C:\Videos\clip.mp4"
```

## 단축키

| 키 | 동작 |
| --- | --- |
| Space | 재생/일시정지 |
| M | 음소거 |
| F, F11, Enter | 전체 화면 전환 |
| Esc | 전체 화면 종료 |
| Left / Right | 5초 뒤로 / 앞으로 |
| Shift+Left / Shift+Right | 10초 뒤로 / 앞으로 |
| Up / Down | 음량 올리기 / 내리기 |
| Delete | 재생목록에서 선택 항목 삭제 |
| 더블클릭 | 영상 영역에서 전체 화면 |

전체 화면에서는 마우스가 2초 동안 멈추면 하단 컨트롤 바가 숨겨지고, 마우스를 움직이면 다시 나타납니다.

## config.json

앱을 종료하거나 재생 중일 때 같은 폴더의 `config.json`에 설정이 저장됩니다. 이 파일은 사용자 설정이므로 git에 올리지 않습니다.

저장되는 항목:

- 음량, 음소거
- 재생 속도, 반복 모드, 셔플
- 항상 위, 화면 비율, 재생목록 표시 여부, 자막 켜짐 여부
- 재생목록, 현재 항목, 마지막 파일, 마지막 재생 위치
- 창 크기와 위치

앱을 다시 실행하면 이전 재생목록과 위치를 복원합니다. 시작 시에는 자동으로 소리를 내지 않고 해당 위치에서 일시정지 상태로 대기합니다.

손상된 `config.json`은 무시하고 기본값을 사용합니다.

## 프로젝트 구성

| 파일 | 역할 |
| --- | --- |
| `main.py` | 앱 시작, 예외 처리 |
| `player_ui.py` | 메인 창, 단축키, 재생 제어 |
| `playlist.py` | 재생목록, 셔플, 반복 |
| `vlc_engine.py` | libvlc 로드와 재생 래퍼 |
| `widgets.py` | 탐색 슬라이더, 오디오 카드 |
| `media_utils.py` | 확장자, 폴더 검색, 자막 매칭, 태그 |
| `config_store.py` | `config.json` 읽기/쓰기 |
| `styles.py` | 다크 모드 스타일 |
| `requirements.txt` | Python 의존성 |

## 문제 해결

- **VLC를 찾을 수 없습니다**: VLC를 설치한 뒤 앱을 다시 실행하세요. Python과 VLC의 비트(32/64)가 같아야 합니다.
- **특정 파일이 재생되지 않음**: 상태 표시줄 또는 대화상자에 오류가 표시됩니다. VLC가 지원하는 형식인지 확인하세요.
- **자막이 안 보임**: 자막 버튼이 켜져 있는지, 자막 파일 인코딩과 형식을 확인하세요. 같은 폴더에 `영상이름.srt`처럼 두면 자동으로 연결됩니다.
