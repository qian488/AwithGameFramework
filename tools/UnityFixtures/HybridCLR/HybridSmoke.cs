using System;
using System.IO;
using System.Threading.Tasks;
using AwithGameFrame.Unity.HybridUpdate;
using UnityEngine;
public sealed class HybridSmoke : MonoBehaviour
{
    private async void Start()
    {
        try
        {
            var update = Path.Combine(Application.streamingAssetsPath, "update");
            var manifest = JsonUtility.FromJson<HotUpdateManifest>(File.ReadAllText(Path.Combine(update, "hot-update.json")));
            try
            {
                HybridClrUpdate.Load(manifest, "wrong-player", "StandaloneWindows64", _ => throw new Exception("Unexpected read"));
                throw new Exception("Wrong player accepted");
            }
            catch (InvalidDataException) { }
            try
            {
                HybridClrUpdate.Load(manifest, "fixture-player", "StandaloneWindows64",
                    path => path.StartsWith("hot/", StringComparison.Ordinal) ? new byte[] { 1 } : File.ReadAllBytes(Path.Combine(update, path)));
                throw new Exception("Changed hot-update data was accepted");
            }
            catch (InvalidDataException error) when (error.Message.Contains("hash mismatch")) { }

            // Verify HybridClrBootstrap order validation, failure rollback, and end-to-end startup handoff.
            bool rolledBack = false;
            try
            {
                var badOrderOptions = new HybridClrBootstrapOptions(
                    "fixture-player",
                    "StandaloneWindows64",
                    manifest.assemblies[0].assembly,
                    "AwithHybridFixture.HotLogic",
                    "Check",
                    new[] { "MissingRequiredAssembly", manifest.assemblies[0].assembly });
                await HybridClrBootstrap.RunAsync(
                    badOrderOptions,
                    _ => Task.FromResult(manifest),
                    path => File.ReadAllBytes(Path.Combine(update, path)),
                    rollbackAsync: (_, _) => { rolledBack = true; return Task.CompletedTask; });
                throw new Exception("Missing required load-order assembly was accepted");
            }
            catch (InvalidDataException) { }
            if (!rolledBack) throw new Exception("HybridClrBootstrap did not invoke rollback on load-order failure");

            var bootstrapOptions = new HybridClrBootstrapOptions(
                "fixture-player",
                "StandaloneWindows64",
                manifest.assemblies[0].assembly,
                "AwithHybridFixture.HotLogic",
                "Check",
                new[] { manifest.assemblies[0].assembly });
            var bootstrapResult = await HybridClrBootstrap.RunAsync(
                bootstrapOptions,
                _ => Task.FromResult(manifest),
                path => File.ReadAllBytes(Path.Combine(update, path)));
            if (!Equals(bootstrapResult.EntryReturnValue, 42)) throw new Exception("Wrong hot code result");
            Debug.Log("AWITH_HYBRIDCLR_PLAYER_PASSED");
            Application.Quit(0);
        }
        catch (Exception error) { Debug.LogException(error); Application.Quit(1); }
    }
}
