# AwithGameFrame Unity Verification (`com.awithgameframe.unity.verification`)

可脱离 `AwithGameFrame` 运行时**独立安装**到任意 Unity 2022.3+ 工程的编辑器自动验收与 AI 事务自动化 UPM 包。仅依赖 `com.unity.ugui` 与 `com.unity.nuget.newtonsoft-json`，不引入任何游戏运行时程序集。

## 包含能力

| 模块 | 入口 | 说明 |
| --- | --- | --- |
| 编辑器事务自动化 | `Editor/Automation/EditorAutomation.cs` | 批处理/实时场景层级查询、Prefab 放置、字段预览与事务回滚、项目白名单、检查点恢复与诊断快照。 [操作参考](../../docs/reference/unity-editor-automation.md) |
| 画面与布局自动验收 | `Editor/UnityVisualVerification.cs` | 后台离屏渲染 uGUI/场景，检测出屏、重叠、裁切、洋红异常与基准图像素差异。 [画面验收](../../docs/reference/unity-visual-verification.md) |
| 资源与图集审计 | `Editor/UnityResourceAudit.cs`、`Editor/Content/UnitySpriteAtlasAudit.cs` | 核对配置资源键、类型、回退键与 SpriteAtlas 绑定成员。 [审计格式](../../docs/reference/unity-resource-audit.md) |
| 纹理导入规则 | `Editor/Content/UnityArtImportProfile.cs` | 统一检查并幂等应用各平台纹理压缩/尺寸规范。 [纹理导入配置](../../docs/reference/unity-art-import-profiles.md) |
| 已有工程迁移预检 | `Editor/UnityMigrationAudit.cs` | 扫描场景与 Prefab 的 Missing Script / 断开的 Image 与组件引用。 [迁移预检](../../docs/reference/unity-migration-audit.md) |

## 独立安装

在游戏仓库根目录运行。以下示例假设框架源码在相邻目录，Unity 工程已创建。

```powershell
dotnet run --project ../AwithGameFramework/tools/AwithCli/AwithGameFrame.Cli.csproj -- upm link --manifest client/Unity/Packages/manifest.json --framework ../AwithGameFramework --verification-only
```

有已发布的 Git 标签时，可在 Unity 的 `Packages/manifest.json` 中使用该标签。

```json
{
  "dependencies": {
    "com.awithgameframe.unity.verification": "https://github.com/qian488/AwithGameFramework.git?path=/adapters/unity-verification#<已发布标签>"
  }
}
```

使用 CLI 检查远端标签的步骤见 [外部接入与发行指南](../../docs/getting-started/external-adoption.md#发布与-ci-期固定-git-tag)。

## 独立验证

运行以下命令可在**不安装任何 AwithGameFrame 运行时包**的独立 Unity 工程中验证编辑器事务自动化：

```powershell
powershell -File tools/verify-unity-editor-automation.ps1 -EditorPath '<Unity.exe>'
```
