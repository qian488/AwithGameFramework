# AwithGameFrame.Simulation（Layer 4A）

面向中大型重度玩法与双端权威同步的**纯 C# 确定性 ECS / 固定步长模拟套件**（`.NET Standard 2.1` / `noEngineReferences=true`），依据 [ADR 0005](../../docs/architecture/decisions/0005-layer4-commercial-suites.md) 作为独立可选的 Layer 4 套件孵化。

## 定位与边界

- **仅依赖 `AwithGameFrame.Core`**：零引擎引用、零网络 IO，客户端（Unity / Godot / Headless）与权威战斗服可直接共用同一份领域系统与组件代码。
- **不替代客户端基础框架**：UI、场景、资源租约、存档、输入与音频全部继续由 Layer 1 + Layer 2 管理；本包通过 `FixedStepSimulationModule` 挂入 `GameHost`。

## 核心能力

- `EntityId`：代际句柄（`Index` + `Version`），回收复用时自动失效旧引用。
- `SparseSet<T>`：面向值类型组件的 O(1) 紧凑连续存储与 swap-remove 回收，支持 `ref` 原地修改、零装箱迭代。
- `SimulationWorld`：阶段化有序系统管线（`Input` → `Logic` → `Physics` → `Cleanup`）与阶段末自动刷新的延迟命令缓冲 `SimulationCommandBuffer`。
- `DeterministicRng`：纯整数 XorShift64*/SplitMix64 确定性随机源，消除跨平台 `System.Random` 差异。
- 快照、恢复与分歧校验：`RegisterComponentCodec<T>`、`ComputeStateHash()`、`CaptureSnapshot()` / `RestoreSnapshot()` 与 `VerifyDigest(...)`（直接输出 `AwithGameFrame.Core.Replay.ReplayDivergence`）。
- `FixedStepSimulationModule`：接入 `GameHost` 的固定步长累加与防死亡螺旋上限（`MaxSubStepsPerTick`）模块。
