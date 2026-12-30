Novasnap - Windows용 스크린샷 도구


■ 실행 환경
  Windows 10 (버전 2004) 이상 / Windows 11
  64비트 (x64)

  이름에 -lite가 붙은 zip은 .NET 8 Desktop Runtime (x64)도 필요합니다.
  https://dotnet.microsoft.com/download/dotnet/8.0


■ 시작하기
  1. zip 오른쪽 클릭 → "속성"
     "차단 해제"가 있으면 체크하고 확인
  2. "압축 풀기"
  3. Novasnap.exe 실행

  설정 창이 열리고 알림 영역에 상주합니다.

  "Windows의 PC 보호"가 표시되면
  "추가 정보" → "실행"을 누르세요.


■ 기본 조작
  PrtSc         영역을 선택해 저장하고 복사
  Shift+PrtSc   전체 화면을 바로 저장
  Ctrl+PrtSc    선택 영역을 화면에 붙이기 (저장 안 함)
  알림 영역     왼쪽 클릭: 설정, 오른쪽 클릭: 메뉴
  이미지 오른쪽 클릭 → "Novasnap"  편집 / 참고 표시

  단축키는 "설정" → "일반"에서 바꿀 수 있습니다.
  기본 저장 위치는 "사진\Novasnap"입니다.


■ 이 앱이 PC에서 하는 일
  ・단축키를 위해 키보드 후크를 사용합니다 (입력은 기록하지 않음)
  ・업데이트를 확인하고 내려받을 때만 GitHub에 접속합니다
    (앱 이름과 버전만 보냄. 시작할 때 확인은 설정에서 끌 수 있음)
  ・이미지의 오른쪽 클릭 메뉴를 등록합니다 (현재 사용자만, 기본 켜짐)
  ・자동 시작은 설정에서 켠 경우에만 등록합니다
  ・캡처 중에는 겹치는 Windows 알림을 잠시 화면 밖으로 옮깁니다
  ・설정과 오류 기록은 %AppData%\Novasnap에 저장합니다


■ 업데이트
  "설정" → "일반"에서 확인하고 업데이트합니다.


■ 제거
  1. "설정" → "일반"에서 자동 시작과 오른쪽 클릭 메뉴를 끕니다
  2. 알림 영역 아이콘 오른쪽 클릭 → "종료"
  3. 다음 폴더를 삭제합니다
     ・Novasnap 폴더
     ・%AppData%\Novasnap
     ・%TEMP%\Novasnap
     ・%TEMP%\.net\Novasnap (있는 경우)

  캡처한 이미지는 남습니다.


■ 라이선스
  MIT License (LICENSE.txt)
  함께 들어 있는 구성 요소는 THIRD-PARTY-NOTICES.txt를 보세요.
  보증은 없습니다. 사용에 따른 책임은 사용자에게 있습니다.
