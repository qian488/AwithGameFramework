# 内容发布与更新

`ContentManifest` 描述版本、逻辑 key、相对路径、字节长度与 SHA-256；构造和解析时拒绝路径穿越、重复/冲突路径及非便携文件名。`tools/publish-content.ps1` 从独立源目录复制文件，生成 `content-manifest.json` 并核对输出：

```powershell
powershell -File tools/publish-content.ps1 -SourceDirectory 'content/source' -OutputDirectory 'artifacts/content/v1' -Version '1.0.0'
```

每次发布使用新输出目录。使用 `-SigningKeyPath '<private-key.pem>'` 时，发布工具为原始清单字节生成 `content-manifest.sig`。将文件、清单和签名放在同一个不可变的版本目录。应用选择版本目录和可信公钥，基础 URI 以 `/` 结尾。

```csharp
using AwithGameFrame.Core.Resources;
using AwithGameFrame.Networking.Content;

await using var updater = new ContentUpdateService(installationDirectory);
var snapshot = await updater.UpdateSignedAsync(new Uri("https://cdn.example/game/1.0.0/"),
    trustedPublicKey, expectedFingerprint: releaseFingerprint, cancellationToken: token);
await using var resources = new ResourceStore(new FileResourceLoader(snapshot.GetPath),
    cacheOptions: new ResourceCacheOptions(32 * 1024 * 1024));
await resources.PreloadAsync<byte[]>("config/levels.json", token);
await using var scope = new ResourceScope(resources);
var config = await scope.LoadAsync<byte[]>("config/levels.json", token);
```

`UpdateSignedAsync` 获取清单和独立签名，使用调用方提供的 RSA 公钥验证发布者，再校验可选的预期指纹。清单限 16 MiB，签名限 RSA 密钥字节长度，均受下载超时和取消控制。签名或预期指纹有误时停止更新，已有版本保持激活。将引擎 Catalog 与其他资源一同列入签名清单后，安装时也会验证 Catalog 的大小和哈希。使用预期指纹可以检出版本入口返回了另一份有效签名的清单。公钥由调用方持有并在操作期间保持可用。已有方式仍可通过 `ContentManifest.FromSignedJson` 验证应用自行获取的字节，再调用 `UpdateAsync`。

更新先复用当前版本中 hash/大小一致的已校验文件，其余文件流式下载到独立 staging。截断或取消后的 partial 可用 HTTP Range 续传；服务器忽略 Range 返回 200 时从头重写，206 必须严格匹配长度与范围。全部文件长度和 hash 校验通过才原子切换 active 指针；失败保持当前版本。默认每文件下载超时 60 秒，覆盖正文读取，可在构造时调整。取消、超时、HTTP 错误与校验失败均由调用方处理，不隐式重试整个更新。

`OpenCurrent()` 重新验证已安装版本；无版本返回 null，损坏明确报错。`RollbackAsync()` 验证并原子切回上一版。`ContentSnapshot` 固定版本，更新及回退不改变现存快照的文件；新会话用新快照创建资源 resolver/store，避免同一个 key 在旧会话中突然换内容。框架保留历史版本，不自动清理磁盘；产品应在确认不再持有旧快照后安排清理。同进程相同安装目录的写入串行化，跨进程协调由宿主负责。

`PruneVersionsAsync(pinnedFingerprints)` 显式清理不再需要的已安装版本。当前 `active` 和 `active.bak` 会自动保留，调用方传入仍被旧会话或资源快照使用的 `ContentSnapshot.Fingerprint`，避免清理这些版本。该方法不清理 staging、partials 或未知目录，也不会替调用方判断旧快照是否仍在使用。

`OpenInstalled(fingerprint)` 按指纹读取并校验本机保留版本，当前版本指针保持原值。版本目录缺失时返回 `null`，资源或清单损坏时抛出异常。使用期间由调用方持有快照并在安排清理时传入该指纹。

已安装版本保留规范化的清单。重新打开和回滚会检查清单指纹与本机文件哈希。Unity AssetBundle/Addressables、Godot PCK 的构建、依赖关系、装载与卸载由专用引擎后端处理。 [内容流水线](../../../../docs/guides/content-pipeline.md)
