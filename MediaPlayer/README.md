# 둔내 미디어 플레이어

Windows 11용 데스크톱 동영상/오디오 플레이어입니다. C# / .NET 8 / WPF로 만들었고, MVVM(CommunityToolkit.Mvvm)과 LibVLCSharp.WPF를 사용합니다.

## 빌드하기

1. [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (Windows x64)를 설치합니다.
2. 이 폴더의 `build_exe.bat`을 더블클릭합니다.
3. 빌드가 끝나면 `publish\DunnaeMediaPlayer.exe`가 만들어집니다.

명령 프롬프트에서 직접 빌드할 수도 있습니다.

```bat
cd MediaPlayer
dotnet publish MediaPlayer.csproj -c Release -o publish
```

## 실행하기

`publish\DunnaeMediaPlayer.exe`를 더블클릭합니다. 실행 파일 하나에 .NET 런타임과 LibVLC가 모두 들어 있으므로 .NET이나 VLC를 따로 설치할 필요가 없습니다.

- 처음 실행할 때 내장된 LibVLC 파일(`libvlc.dll`, `libvlccore.dll`, `plugins`)을 `%LOCALAPPDATA%\DunnaeMediaPlayer\libvlc\`에 풀어 놓습니다. 다음 실행부터는 이 폴더를 재사용합니다.
- 파일이나 폴더를 실행 파일 위로 끌어다 놓거나 인자로 넘기면 바로 재생합니다.

```bat
DunnaeMediaPlayer.exe "C:\Videos\clip.mp4"
```

## 기능

- 재생/일시정지, 정지, 이전/다음 파일, 5초·10초 앞뒤 이동
- 타임라인 클릭·드래그로 즉시 이동, 현재 시간 / 전체 시간 표시
- 음량 슬라이더, 음소거, 영상 영역과 음량 컨트롤에서 마우스 휠로 음량 조절
- 재생 속도 0.5x, 0.75x, 1.0x, 1.25x, 1.5x, 2.0x
- 파일 열기, 폴더 열기, 창으로 드래그 앤 드롭
- 오른쪽 재생목록: 클릭 재생, 항목 삭제, 비우기, 셔플, 반복(끔 / 한 곡 / 전체)
- 전체 화면, 항상 위, 화면 비율(기본 / 16:9 / 4:3 / 채우기)
- SRT, ASS, SMI 자막, 같은 파일명의 자막 자동 연결, 자막 켜기/끄기
- MP3 등 오디오 파일은 앨범 아트와 제목 카드로 표시
- 마지막 재생 위치, 음량, 재생목록 등 자동 저장

MP4, MKV, AVI, MOV, MP3, FLAC, WAV, AAC 등 LibVLC가 지원하는 대부분의 형식을 재생합니다.

## 단축키

| 키 | 동작 |
| --- | --- |
| Space | 재생/일시정지 |
| M | 음소거 |
| F, F11, Enter | 전체 화면 전환 |
| Esc | 전체 화면 종료 |
| ← / → | 5초 뒤로 / 앞으로 |
| Shift + ← / → | 10초 뒤로 / 앞으로 |
| ↑ / ↓ | 음량 올리기 / 내리기 |
| Ctrl + O | 파일 열기 |
| Delete | 재생목록에서 현재 항목 삭제 |
| 영상 더블클릭 | 전체 화면 전환 |
| 마우스 휠 | 음량 조절 |

- 파일 열기 버튼을 우클릭하면 폴더 열기, 자막 버튼을 우클릭하면 자막 파일 열기가 실행됩니다.
- 전체 화면에서는 마우스가 2초 동안 움직이지 않으면 하단 컨트롤 바가 숨겨집니다.
- 재생 중에 파일을 끌어다 놓으면 재생목록 끝에 추가되고, 재생 중이 아니면 바로 재생합니다. 자막 파일을 끌어다 놓으면 현재 영상에 적용됩니다.
- CP949(EUC-KR)로 저장된 자막은 자동으로 UTF-8로 변환해 표시합니다.

## config.json

설정은 `%LOCALAPPDATA%\DunnaeMediaPlayer\config.json`에 저장됩니다. 재생 중 3초마다, 그리고 앱을 닫을 때 자동으로 기록됩니다.

저장 항목: 음량, 음소거, 재생 속도, 반복, 셔플, 항상 위, 화면 비율, 재생목록 표시, 자막 켜짐, 재생목록, 마지막 파일과 재생 위치, 창 크기와 위치.

다시 실행하면 마지막 파일을 저장된 위치에서 일시정지 상태로 불러옵니다. 파일이 손상되었으면 기본값으로 시작합니다.

## 프로젝트 구조

| 경로 | 역할 |
| --- | --- |
| `MediaPlayer.csproj` | WPF 프로젝트와 단일 EXE 게시 설정, LibVLC 내장 |
| `build_exe.bat` | 더블클릭용 빌드 스크립트 |
| `App.xaml(.cs)` | 앱 시작, 전역 예외 처리, 엔진 생성 |
| `MainWindow.xaml(.cs)` | 메인 화면, 입력 처리, 전체 화면 |
| `ViewModels/MainViewModel.cs` | 재생과 화면 상태 |
| `Models/` | 설정, 재생목록 항목, 옵션 |
| `Services/` | LibVLC 엔진, 재생목록, 설정 저장, 자막, 파일 검사 |
| `Controls/` | 타임라인 컨트롤과 변환기 |
| `Themes/FluentDark.xaml` | 다크 테마와 아이콘 |
| `Tests/` | 단위 테스트 |

## 테스트

```bat
dotnet test Tests\MediaPlayer.Tests.csproj
```

## 문제 해결

- **미디어 엔진을 초기화하지 못했습니다**: `%LOCALAPPDATA%\DunnaeMediaPlayer\libvlc` 폴더를 지우고 다시 실행하세요.
- **특정 파일이 재생되지 않음**: 하단 상태 표시에 이유가 나옵니다. 파일이 손상되었거나 지원하지 않는 형식일 수 있습니다.
