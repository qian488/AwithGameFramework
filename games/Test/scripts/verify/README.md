# Test 验证脚本索引

本目录集中维护 `games/Test` 的端到端验证与冒烟脚本；资源发布脚本位于上层 [publish-contracts.ps1](../publish-contracts.ps1)。

## 框架核心探针

| 脚本 | 覆盖能力 | 运行前提 |
| --- | --- | --- |
| `verify-online.mjs` | WebSocket 长连接、心跳、命令确认、断线补查与 HTTPS/WSS 探针（CI `test-integration` 自动运行） | Node 22+、`Test.Server.dll` |
| `verify-pvp.mjs` | Rain Pass 帧同步、BBads 状态同步、双玩法擂台与网络故障注入 | Node 22+、`Test.Server.dll`、Windows Player |
| `verify-contract-downloads.mjs` | HTTP 内容下载/续传/回滚、设置、成绩同步、榜单与委托回放 | Node 22+、`Test.Server.dll`、Windows Player |
| `verify-rain-pass.ps1` | Rain Pass 后台无图形 Player 冒烟 | Windows Player |
| `verify-rain-pass-ui.ps1` | Rain Pass Overlay UI WebGL 截图与布局校验 | Unity 2022.3、Chromium |
| `verify-showcase.mjs` | 多场景切换、焦点恢复与资源回收集成探针 | Node 22+、Windows Player |

## 历史玩法验收（冻结，按需手动回归）

| 脚本 | 对应玩法 |
| --- | --- |
| `verify-rain-pass-coop.mjs` | Rain Pass 双人同屏讨伐 |
| `verify-expedition.mjs`、`verify-expedition-webgl.mjs`、`verify-coop-expedition.mjs` | 雨夜远征（单人 / WebGL / 双人） |
| `verify-tournament-prototype.mjs`、`verify-tournament-ui.ps1` | 擂台赛大厅 Web 原型与 Unity uGUI 导入校验 |
| `verify-trunk-duel.mjs`、`verify-trunk-duel-webgl.mjs`、`verify-m098.mjs` | TrunkDuel (M001/M098) 对局、匹配、主线、幻境、活动与 WebGL 验收 |
