# 自动化试玩与手感遥测门禁（消除高频人工试玩卡点）

本指南说明如何在不依赖开发者高频手动试玩的前提下，用四层自动化闭环持续推进数值平衡、镜头手感、交互防死锁与视觉验收。

## 四层闭环分工

| 层级 | 组件位置 | 解决的痛点 | 触发频率 |
| --- | --- | --- | --- |
| **L1 · 无头画像机器人压测** | `AwithGameFrame.Gameplay.Diagnostics.PersonaPlaytestRunner` + `PlaytestBalanceGate` | 数值失衡、难度断层、经济死局、软锁；1 秒内跑完上百局全战役 | 每次改规则/数值/AI 时必跑 |
| **L2 · 可量化手感遥测断言** | `AwithGameFrame.Gameplay.Diagnostics.GameFeelTelemetryMonitor` + `AwithGameFrame.Unity.Diagnostics.UnityGameFeelProbe` | 输入延迟、敌人前摇预警时间窗、3D 镜头穿墙/抽搐、帧时 P95、音频并发爆音 | 每次改动作/镜头/音频/UI 时跑 |
| **L3 · 真实 Player 视觉与防死锁检查** | `com.awithgameframe.unity.verification` + Player 离屏截图与多模态评审 | 真实引擎 Raycast/物理死锁、洋红 Shader、文字重叠截断、跨场景资源泄漏 | 里程碑收口或 UI 改动时跑 |
| **L4 · 一分钟试玩摘要包** | [playtest.ps1](../../tools/playtest.ps1) 输出 `artifacts/PlaytestDigest/latest.md` | 汇总自动测试的关卡进度、手感测量与门禁结果 | 自动聚合生成 |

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

## 读报告与试玩验收

常规迭代用 L1–L3 回归。画像 `PASS` 代表满足该画像的门槛。Test 报告同时给出新手通过首章或首关的局数和通关进度分布，方便追查下一次卡点。

Test 的 `l1-persona-summary.json` 包含每局种子、已通过关卡数、停止原因与规则指标。对照同一批种子的结果可以复查停在哪个关卡，Rain Pass 的记录还区分庭院和首领战。

里程碑验收用真人试玩判断首局能否独立上手、实体设备手感和有效游玩时长。记录版本、停留关卡、玩家选择与重试结果，模拟秒数用于复跑对照。
