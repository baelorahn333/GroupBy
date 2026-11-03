# GroupBy

윈도우 작업표시줄의 아이콘 하나로 여는 그룹 패널입니다. 프로그램, 파일, 폴더, 사이트를 그룹으로 묶어 바로 실행합니다.

## 설치

1. `GroupBy.exe`를 원하는 폴더에 저장합니다.
2. 파일을 마우스 오른쪽 단추로 클릭한 다음 **작업 표시줄에 고정**을 선택합니다. 메뉴에 없으면 **추가 옵션 표시**를 먼저 선택합니다.
3. 작업표시줄의 아이콘을 클릭하면 패널이 열립니다.

컴퓨터를 켤 때 자동으로 실행되며, 설정 화면에서 끌 수 있습니다.

## 그룹 종류

| 종류 | 설명 |
| --- | --- |
| 목록 그룹 | 파일을 이동하지 않고 바로 가기만 모읍니다. 프로그램과 사이트도 등록할 수 있습니다. |
| 폴더 그룹 | 실제 폴더와 연결됩니다. 파일을 그 폴더로 이동하거나 복사하여 보관합니다. |

## 사용법

- **추가**: 파일, 폴더, 브라우저 북마크를 그룹 칸이나 그룹 화면으로 끌어다 놓습니다.
- **폴더 그룹 만들기**: 폴더를 그룹 칸 밖에 끌어다 놓습니다.
- **꺼내기**: 항목을 다른 폴더로 끌어다 놓으면 복사됩니다. 폴더 그룹에서는 Shift 키를 누르면 이동합니다.
- **내보내기**: 목록 그룹을 마우스 오른쪽 단추로 클릭하여 폴더 또는 zip으로 내보냅니다.
- **삭제**: 파일은 항상 휴지통으로 이동합니다.
- **비상 종료**: `Ctrl + Alt + Q`

## 저장 위치

설정은 `%AppData%\GroupBy` 폴더에만 저장합니다.

## 개발

```powershell
dotnet test
dotnet run --project src/GroupBy
dotnet publish src/GroupBy/GroupBy.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o out/GroupBy
```
