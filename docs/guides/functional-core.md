# 规则与应用编排

有明确输入/输出的领域规则使用纯函数，应用服务负责流程、状态提交和外部效果。当前设置与视图布局已经采用这个边界；新增功能可以复用同样的分工。

```mermaid
flowchart LR
    Runtime[设备 / 存储 / 当前服务状态] -->|采集事实| Service[应用服务]
    Service -->|输入与事实快照| Rules[纯规则]
    Rules -->|独立结果或异常| Service
    Service -->|提交状态后执行| Effects[原生后端 / 事件 / 保存]
```

## 纯规则的边界

规则只接收普通数据，不接收宿主、服务、设备接口或查询委托，不读取隐藏运行时状态，不产生外部副作用。函数内部可以使用循环与临时可变集合。规则不修改调用方输入，返回结果须与输入保持独立所有权；序列化 DTO 可以可变，不要求全部类型深度不可变。

调用方应保证执行期间不并发修改输入。需要语言目录、已注册 bus/action 等事实时，服务先在正确线程采集快照，再调用规则。BCL 文化数据库等平台数据仍属于可重复性边界，测试应明确所依赖的语义。

## 将行为表示为数据

去函数化是把一组有限的函数行为表示为带标签的数据，再由明确的解释器执行。它适合作为边界设计手段，不是框架的默认实现方式，也不单独构成性能优化。

当命令或流程需要持久化、跨进程传递、回放、检查或审核时，可以将意图及参数定义为有版本的数据契约，由所属模块解释执行。纯规则可据此计算状态变化和效果描述，应用层仍负责提交状态并执行效果。只有行为集合确实有限且需要稳定演进时，才定义标签和分派；保持解释器靠近行为所有者，不要把各模块的回调集中到一个全局枚举和巨型分派函数中。

运行时扩展点通常继续使用委托或接口。比如 [EventBus](../../src/AwithGameFrame.Core/Runtime/Events/EventBus.cs) 的事件消息是数据，订阅处理器仍是 `Action<T>`；[RealtimeClient](../../src/AwithGameFrame.Networking/Runtime/Realtime/RealtimeClient.cs) 的推送处理器负责具体应用行为。只有游戏需要持久化或重放推送时，才应在游戏应用层把推送映射为版本化命令，并明确状态提交、游标推进和外部效果的幂等边界。[SaveMigration](../../src/AwithGameFrame.Gameplay/Runtime/GameSave/VersionedSaveModels.cs) 以委托执行迁移也仍然合适；若工具需要识别或审查迁移，可额外增加稳定元数据，不应尝试序列化委托。

结构化命令能让 AI 生成的操作更容易校验、记录和回放，但它本身不提供安全保证，也不意味着框架需要承担模型接入或 Agent 调度。将数据化限制在有明确需求的游戏应用或开发工具中；闭包替换、标签分派和纯规则提取的性能收益都应以实际测量为准。

## 用户设置

[UserSettingsRules](../../src/AwithGameFrame.Gameplay/Runtime/Settings/UserSettingsRules.cs) 提供以下计算，API 示例和完整默认策略见[设置模块](../../src/AwithGameFrame.Gameplay/Runtime/Settings/README.md)。

| 计算 | 责任 |
| --- | --- |
| `CreateDefaults`、`Restore` | 补齐构造默认项、合并旧存档 |
| `Normalize` | 完整校验、语言规范化、音量和绑定约束 |
| `BuildInputBindings` | 保留动态动作、覆盖/交换绑定并检查冲突 |
| `AreEquivalent`、`HaveSameBindings` | 比较内容，避免无意义的运行时应用 |

构造、恢复和编辑是不同策略：构造补默认项，恢复允许旧档缺项，编辑要求完整；旧存档中的未知 bus/action 需要显式 schema 迁移。支持父语言可接受对应区域语言，默认回退并不代表任意语言代码都有效。

`UserSettingsService` 在异步加载完成后回到宿主线程采集当前事实，完整校验后提交用户偏好与 revision，再应用输入、音频、语言和事件。后端或监听器失败时，已提交偏好仍 dirty，可 `Reapply`；仅改音量不重置持键。保存成功只确认实际写入的 revision，保存期间的新修改仍 dirty，停止保存失败可以重试。

纯规则可用于预览与工具，无需创建宿主或设备。预览结果经服务 `Update` 才提交，持久化仍显式执行 `SaveAsync`。

## 视图布局

`ViewLayoutRules.Calculate(IReadOnlyList<ViewLayoutItem>)` 接收只读的请求与实例编号事实，返回从低到高排列的只读布局结果。按 layer、实例编号排序，最高 modal 遮挡下层并限制焦点候选，最高可聚焦窗口获得焦点。规则不读取原生控件、不修改输入，不接受重复实例编号。

`ViewService` 采集当前事实，计算后提交顺序与焦点，再调用原生 `ApplyState` 并汇总错误。Open/Close/Stop 的取消、重入保护、失败回滚和“隐藏视图 → 释放原生实例 → 归还资源”继续由服务管理。应用句柄通过服务关闭，不能绕过服务释放借出的 scope。

## 实现与验证

新增功能可以从[portable-feature 模板](../../templates/portable-feature/README.md)开始：Domain 放纯规则，Application 放显式命令与效果；是否拆独立项目由实际分发和依赖需求决定。先写输入/输出、非法输入、输入/输出隔离和边界条件测试；应用服务继续验证线程、应用顺序、取消、并发与失败恢复，适配层保留真实引擎集成验证。

资源租约、生命周期和设备后端以状态与所有权为中心，按具体规则评估提取范围，不要求统一改成不可变 reducer。快照与独立结果会增加分配，规则提取本身不证明性能改善；高频路径应另行测量。历史试点测试和引擎结果保留在[2026-10 验证记录](../validation/history/2026-10.md)，当前验证命令见[验证参考](../reference/verification.md)。
