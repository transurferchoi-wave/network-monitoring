# NetworkMonitor

**실시간 TCP 네트워크 디바이스 모니터링 & 패킷 분석 대시보드**

ASP.NET Core 8 + Blazor Server + SignalR로 구현한 실시간 네트워크 모니터링 시스템.
커스텀 바이너리 프로토콜 위에서 동작하는 멀티 디바이스 통신 엔진을 포함합니다.

---

## 실행 방법

### 요구사항

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### 실행

```bash
cd NetworkMonitor
dotnet run
```

브라우저에서 `http://localhost:5000` 열기

---

## 주요 기능

### 📊 실시간 대시보드

- 활성 디바이스 수, 패킷 속도, 데이터 레이트, 에러율 통계 카드
- Chart.js 기반 실시간 라인 차트 (트래픽 KB/s, 패킷/s)
- 실시간 패킷 스트림 테이블 (일시정지 / 재개 가능)

### 🖥️ 디바이스 매니저

- 연결된 TCP 디바이스 카드형 뷰 (Sensor, Controller, Gateway, EdgeNode)
- 디바이스별 전송 바이트, 패킷 수, 데이터 레이트, 에러 수 모니터링
- 대시보드에서 디바이스 강제 연결 해제
- 디바이스별 패킷 히스토리 인라인 조회

### 🔬 패킷 분석기

- 커스텀 필터링 (디바이스 ID, 패킷 타입, 유효성, 최소 사이즈)
- 선택한 패킷의 프로토콜 헤더 파싱 결과 상세 표시
- 16진수 Hex Dump 뷰어
- JSON 페이로드 Pretty-Print 뷰어

---

## 기술 아키텍처

```
┌─────────────────────────────────────────┐
│           Browser (Blazor Server)        │
│  Dashboard │ DeviceManager │ Analyzer    │
└────────────┬────────────────────────────┘
             │ SignalR WebSocket
┌────────────▼────────────────────────────┐
│         ASP.NET Core 8 App              │
│                                         │
│  NetworkHub (SignalR)                   │
│  NetworkDataService (in-memory store)   │
│                                         │
│  TcpServerService (BackgroundService)   │
│    └─ 비동기 멀티클라이언트 TCP 서버      │
│    └─ 커스텀 바이너리 프로토콜 파서       │
│    └─ ACK 응답 자동 전송                 │
│                                         │
│  DeviceSimulatorService (BackgroundService) │
│    └─ 5개 가상 디바이스 (각자 독립 Task) │
│    └─ 커스텀 프로토콜로 TCP 서버 연결    │
│    └─ 랜덤 Telemetry / Command 전송     │
└─────────────────────────────────────────┘
         ↑ TCP:9001
┌────────┴────────────────────────────────┐
│    Simulated Devices (내부 루프)         │
│  DEV001 Temperature Sensor              │
│  DEV002 Pressure Sensor                 │
│  DEV003 Edge Controller                 │
│  DEV004 Gateway Node                    │
│  DEV005 Edge Node                       │
└─────────────────────────────────────────┘
```

---

## 커스텀 바이너리 프로토콜

```
┌──────┬──────┬────────┬─────┬─────┬──────────────┬──────────┐
│MAGIC │MAGIC │  TYPE  │DEV  │ SEQ │   LENGTH     │ PAYLOAD  │ CHECKSUM │
│0x4E  │0x4D  │  1byte │2byte│2byte│   2byte      │ N bytes  │  1byte   │
└──────┴──────┴────────┴─────┴─────┴──────────────┴──────────┘
 Total Header = 10 bytes
```

**패킷 타입:**
| 코드 | 타입 | 설명 |
|--------|-----------------|-------------------------|
| `0x01` | Data | 일반 데이터 전송 |
| `0x02` | Command | 디바이스 제어 명령 |
| `0x03` | Heartbeat | 연결 유지 신호 |
| `0x04` | Acknowledgment | 수신 확인 응답 |
| `0x05` | Error | 에러 보고 |
| `0x06` | Telemetry | 센서 측정값 (온도/압력 등) |

**체크섬:** 페이로드 전체 바이트 XOR

---

## 프로젝트 구조

```
NetworkMonitor/
├── Models/
│   ├── Device.cs           # 디바이스 모델 (상태, 타입, 통계)
│   ├── NetworkPacket.cs    # 패킷 모델 + ProtocolFrame 직렬화/역직렬화
│   └── NetworkStats.cs     # 통계, 시계열 데이터 모델
├── Services/
│   ├── NetworkDataService.cs      # Thread-safe 인메모리 데이터 스토어
│   ├── TcpServerService.cs        # 비동기 멀티클라이언트 TCP 서버
│   └── DeviceSimulatorService.cs  # 가상 디바이스 시뮬레이터
├── Hubs/
│   └── NetworkHub.cs       # SignalR 허브 (양방향 실시간 통신)
├── Pages/
│   ├── Dashboard.razor     # 메인 대시보드
│   ├── DeviceManager.razor # 디바이스 관리
│   └── PacketAnalyzer.razor# 패킷 분석기
├── Shared/
│   ├── MainLayout.razor    # 앱 레이아웃 + 사이드바
│   └── NavMenu.razor       # 네비게이션
└── wwwroot/
    ├── css/app.css         # 다크 테마 커스텀 CSS
    └── js/charts.js        # Chart.js 실시간 차트 헬퍼
```

---

## 구현 포인트

1. **비동기 멀티클라이언트 TCP 서버** — `async/await` + `Task.WhenAll` 패턴으로 클라이언트마다 독립 Task 생성. 블로킹 없이 수백 개 연결 처리 가능.

2. **커스텀 바이너리 프로토콜** — Magic bytes, Type, DeviceId, Sequence number, Length, Payload, XOR Checksum 으로 구성된 고정 헤더 + 가변 페이로드 프레임.

3. **Thread-safe 데이터 스토어** — `ConcurrentDictionary`, `ConcurrentQueue`, `Interlocked` 연산으로 락 최소화. 다수 백그라운드 스레드에서 동시 접근 안전.

4. **SignalR 실시간 Push** — TCP에서 패킷 수신 즉시 `IHubContext<NetworkHub>`로 모든 브라우저 클라이언트에 브로드캐스트.

5. **BackgroundService 패턴** — .NET의 호스팅 수명주기에 맞춰 TCP 서버와 디바이스 시뮬레이터를 `BackgroundService`로 등록. `CancellationToken` 으로 Graceful shutdown 지원.

6. **프로토콜 ACK 메커니즘** — Data/Telemetry 패킷 수신 시 자동으로 ACK 프레임 반환.
