# SpaceShooter C# 회귀 검증

저장소 루트에서 .NET SDK 8 이상으로 실행합니다. NuGet 외부 패키지는 필요하지 않습니다.

```sh
dotnet run --project tests/SpaceShooter.Regression/SpaceShooter.Regression.csproj
```

실제 `최종 스크립트들/*.cs` 9개를 직접 컴파일하고 호출합니다. 게임 로직을 테스트 파일에 복제하지 않습니다. `UnityStubs.cs`는 Unity API를 대신하는 테스트 전용 객체이며 테스트는 입력, 충돌 결과, 시간 경과, 생명주기 콜백을 명시적으로 제공합니다.

주요 검증은 사망/점수의 단일 처리, 재장전 중복/부분 재장전, 이벤트 해제, 두 재시작 경로, 사망 후 발사, 같은 프레임의 재장전 우선 처리, 벽 차단/자식 콜라이더 피격, 접지 점프, 슬라이딩 자세 복원, 시간 조작/쿨타임과 대상 복원, 폭발 대상 중복 제거 및 타이머 소유권, 몬스터 생성 상한입니다.

이 검증은 Unity 에디터 빌드 또는 PlayMode 테스트가 아닙니다. 실제 Rigidbody 충돌/NavMesh 계산, 프리팹 복제, 씬 로딩, Unity 직렬화 및 애니메이션 전이는 실행하지 않습니다. `InvokeRepeating`의 실제 스케줄링도 시뮬레이션하지 않으므로 스폰 테스트는 콜백을 직접 호출해 상한/가드를 검증합니다. 스텁의 비활성 NavMesh 접근 예외는 잘못된 접근을 탐지하기 위한 엄격한 테스트 조건으로, Unity의 오류 출력 방식과 같다고 가정하지 않습니다.

`tests` 폴더를 Unity 프로젝트의 `Assets`에 복사하지 마세요. 스텁 타입이 실제 Unity 타입과 충돌합니다. Unity 적용 절차와 PlayMode 확인 항목은 게임 폴더의 `REVIEW_AND_UPGRADE.md`에 있습니다.
