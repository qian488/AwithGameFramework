# 自动化试玩与手感遥测门禁（消除高频人工试玩卡点）

本指南说明如何在不依赖开发者高频手动试玩的前提下，用四层自动化闭环持续推进数值平衡、镜头手感、交互防死锁与视觉验收。

## 四层闭环分工

| 层级 | 组件位置 | 解决的痛点 | 触发频率 |
| --- | --- | --- | --- |
| **L1 · 无头画像机器人压测** | `AwithGameFrame.Gameplay.Diagnostics.PersonaPlaytestRunner` + `PlaytestBalanceGate` | 数值失衡、难度断层、经济死局、软锁；1 秒内跑完上百局全战役 | 每次改规则/数值/AI 时必跑 |
| **L2 · 可量化手感遥测断言** | `AwithGameFrame.Gameplay.Diagnostics.GameFeelTelemetryMonitor` + `AwithGameFrame.Unity.Diagnostics.UnityGameFeelProbe` | 输入延迟、敌人前摇预警时间窗、3D 镜头穿墙/抽搐、帧时 P95、音频并发爆音 | 每次改动作/镜头/音频/UI 时跑 |
| **L3 · 真实 Player 视觉与防死锁检查** | `com.awithgameframe.unity.verification` + Player 离屏截图与多模态评审 | 真实引擎 Raycast/物理死锁、洋红 Shader、文字重叠截断、跨场景资源泄漏 | 里程碑收口或 UI 改动时跑 |
| **L4 · 一分钟试玩摘要包** | [playtest.ps1](../../tools/playtest.ps1) 输出 `artifacts/PlaytestDigest/latest.md` | 把小时级人工试玩压缩为 1 分钟数据/截图速览，人类只在品味决策或红线告警时介入 | 自动聚合生成 |

## 核心 API

### 1. L1 画像机器人与平衡红线（纯 C#，零引擎依赖）

在任意 `*.Application.Tests` 中用 `PersonaPlaytestRunner.Run` 驱动 4 类标准玩家画像（`Novice`、`Standard`、`Optimal`、`Fuzzer`）：

```csharp
var report = PersonaPlaytestRunner.Run(
    scenarioId: "Campaign-Act1",
    persona: PlaytestPersonaKind.Standard,
    trialCount: 20,
    baseSeed: 2026,
    executeTrial: seed => RunSingleCampaignTrial(seed),
    gate: new PlaytestBalanceGate(
        minWinRate: 0.60,
        maxWinRate: 0.95,
        maxSoftLockRate: 0.0,
        minAverageSimulatedSeconds: 120.0));
```

当 `report.Passed` 为 `false` 时，`report.Violations` 会直接指出具体越界项，编码 Agent 可据此直接调参重跑，无需等待人工打完一整局。

### 2. L2 手感遥测探针（纯 C# + Unity 适配）

- 纯 C# 层 `GameFeelTelemetryMonitor` 记录：输入响应延迟（`RecordInputResponse`）、前摇预警提前量（`RecordTelegraphLead`）、镜头遮挡与单帧转角跳变（`RecordCameraSample`，支持 `isCut: true` 排除合理切镜）、帧时与活跃音频数（`RecordFrame`）。
- Unity 层 `UnityGameFeelProbe` 在 PlayMode 或 Player 冒烟中零分配采样 `SampleCamera(camera, subjectPosition)` 与 `SampleFrame(delta)`，统一按 `GameFeelThresholds` 断言通过。

## 一键运行

```powershell
# 1. 秒级运行 L1 全部画像机器人压测并生成 L4 摘要（artifacts/PlaytestDigest/latest.md）
powershell -File tools/playtest.ps1 -Name Test

# 2. 叠加真实 Unity 2022.3.16f1 L2/L3 手感遥测与音频零泄漏实测
powershell -File tools/playtest.ps1 -Name Test -WithUnity -EditorPath '<Unity.exe>'
```

## 人类何时介入

- 常规功能/数值/表现迭代：**零人工试玩阻塞**，由 L1–L3 自动化门禁与 Agent 自检闭环推进。
- 仅在以下两种情况通知人类开发者：
  1. 某条平衡或手感红线反复触发且涉及核心设计取舍；
  2. 完成大里程碑，开发者只需花 1 分钟浏览 `artifacts/PlaytestDigest/latest.md` 或按兴趣抽查 5 分钟体验品味。
