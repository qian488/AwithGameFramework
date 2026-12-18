using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace AwithGameFrame.Unity.HybridUpdate
{
    /// <summary>
    /// Configuration for the thin AOT bootstrap shell that verifies a remote manifest, loads hot-update assemblies
    /// in dependency order, and hands off control to the hot-update GameHost entry point.
    /// </summary>
    public sealed class HybridClrBootstrapOptions
    {
        /// <summary>Gets the current player build identifier expected to match the hot-update manifest.</summary>
        public string PlayerBuild { get; }

        /// <summary>Gets the target platform identifier expected to match the hot-update manifest.</summary>
        public string Target { get; }

        /// <summary>Gets the hot-update assembly simple name that contains the startup entry type.</summary>
        public string EntryAssemblyName { get; }

        /// <summary>Gets the full type name (including namespace) of the hot-update startup entry point.</summary>
        public string EntryTypeName { get; }

        /// <summary>Gets the public static method name invoked on <see cref="EntryTypeName"/> to start the hot-update host.</summary>
        public string EntryMethodName { get; }

        /// <summary>
        /// Gets an optional ordered list of assembly names that must appear in the same relative dependency order
        /// inside the manifest (for example: Table, Protocol, Domain, Application, ClientHotUpdate).
        /// </summary>
        public IReadOnlyList<string> ExpectedLoadOrder { get; }

        /// <summary>Initializes a new <see cref="HybridClrBootstrapOptions"/>.</summary>
        public HybridClrBootstrapOptions(
            string playerBuild,
            string target,
            string entryAssemblyName,
            string entryTypeName,
            string entryMethodName = "Start",
            IReadOnlyList<string> expectedLoadOrder = null)
        {
            if (string.IsNullOrWhiteSpace(playerBuild))
            {
                throw new ArgumentException("PlayerBuild is required.", nameof(playerBuild));
            }

            if (string.IsNullOrWhiteSpace(target))
            {
                throw new ArgumentException("Target is required.", nameof(target));
            }

            if (string.IsNullOrWhiteSpace(entryAssemblyName))
            {
                throw new ArgumentException("EntryAssemblyName is required.", nameof(entryAssemblyName));
            }

            if (string.IsNullOrWhiteSpace(entryTypeName))
            {
                throw new ArgumentException("EntryTypeName is required.", nameof(entryTypeName));
            }

            if (string.IsNullOrWhiteSpace(entryMethodName))
            {
                throw new ArgumentException("EntryMethodName is required.", nameof(entryMethodName));
            }

            PlayerBuild = playerBuild;
            Target = target;
            EntryAssemblyName = entryAssemblyName;
            EntryTypeName = entryTypeName;
            EntryMethodName = entryMethodName;
            ExpectedLoadOrder = expectedLoadOrder ?? Array.Empty<string>();
        }
    }

    /// <summary>Outcome produced by <see cref="HybridClrBootstrap.RunAsync"/>.</summary>
    public sealed class HybridClrBootstrapResult
    {
        /// <summary>Gets the verified hot-update manifest that was loaded.</summary>
        public HotUpdateManifest Manifest { get; }

        /// <summary>Gets the assemblies loaded in manifest order.</summary>
        public IReadOnlyList<Assembly> LoadedAssemblies { get; }

        /// <summary>Gets the hot-update entry assembly that received startup handoff.</summary>
        public Assembly EntryAssembly { get; }

        /// <summary>Gets the return value from the invoked entry method, if any.</summary>
        public object EntryReturnValue { get; }

        /// <summary>Initializes a new <see cref="HybridClrBootstrapResult"/>.</summary>
        public HybridClrBootstrapResult(
            HotUpdateManifest manifest,
            IReadOnlyList<Assembly> loadedAssemblies,
            Assembly entryAssembly,
            object entryReturnValue)
        {
            Manifest = manifest;
            LoadedAssemblies = loadedAssemblies;
            EntryAssembly = entryAssembly;
            EntryReturnValue = entryReturnValue;
        }
    }

    /// <summary>
    /// End-to-end AOT shell orchestrator: acquires and validates a remote hot-update manifest, enforces topological
    /// assembly load order, executes SHA-256-verified HybridCLR loading, invokes rollback on failure, and hands off
    /// execution to the hot-update GameHost bootstrap entry method.
    /// </summary>
    public static class HybridClrBootstrap
    {
        /// <summary>
        /// Validates that every assembly listed in <paramref name="expectedLoadOrder"/> exists in <paramref name="manifest"/>
        /// and appears in the exact required dependency order.
        /// </summary>
        public static void ValidateLoadOrder(HotUpdateManifest manifest, IReadOnlyList<string> expectedLoadOrder)
        {
            if (manifest == null)
            {
                throw new ArgumentNullException(nameof(manifest));
            }

            if (manifest.assemblies == null || manifest.assemblies.Length == 0)
            {
                throw new InvalidDataException("Hot-update manifest contains no assemblies.");
            }

            if (expectedLoadOrder == null || expectedLoadOrder.Count == 0)
            {
                return;
            }

            var indexByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < manifest.assemblies.Length; i++)
            {
                HotUpdateFile file = manifest.assemblies[i];
                if (file == null || string.IsNullOrWhiteSpace(file.assembly))
                {
                    throw new InvalidDataException("Hot-update manifest contains a null or unnamed assembly entry.");
                }

                if (indexByName.ContainsKey(file.assembly))
                {
                    throw new InvalidDataException("Duplicate hot-update assembly entry: " + file.assembly);
                }

                indexByName.Add(file.assembly, i);
            }

            int lastIndex = -1;
            string previousAssembly = null;
            for (int i = 0; i < expectedLoadOrder.Count; i++)
            {
                string required = expectedLoadOrder[i];
                if (string.IsNullOrWhiteSpace(required))
                {
                    continue;
                }

                if (!indexByName.TryGetValue(required, out int actualIndex))
                {
                    throw new InvalidDataException($"Required hot-update assembly '{required}' is missing from manifest.");
                }

                if (actualIndex <= lastIndex)
                {
                    throw new InvalidDataException(
                        $"Hot-update assembly load order violation: '{required}' must appear after '{previousAssembly}'.");
                }

                lastIndex = actualIndex;
                previousAssembly = required;
            }
        }

        /// <summary>
        /// Executes the full AOT-to-hot-update startup sequence:
        /// 1) acquire manifest (e.g. from signed ContentUpdateService / Addressables catalog),
        /// 2) validate dependency load order,
        /// 3) load AOT metadata and hot-update assemblies via <see cref="HybridClrUpdate.Load"/>,
        /// 4) invoke the hot-update startup entry method via reflection.
        /// Calls <paramref name="rollbackAsync"/> if acquisition, validation, or loading fails before handoff.
        /// </summary>
        public static async Task<HybridClrBootstrapResult> RunAsync(
            HybridClrBootstrapOptions options,
            Func<CancellationToken, Task<HotUpdateManifest>> acquireManifestAsync,
            Func<string, byte[]> readFile,
            Func<Exception, CancellationToken, Task> rollbackAsync = null,
            object[] entryArguments = null,
            CancellationToken cancellationToken = default)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (acquireManifestAsync == null)
            {
                throw new ArgumentNullException(nameof(acquireManifestAsync));
            }

            if (readFile == null)
            {
                throw new ArgumentNullException(nameof(readFile));
            }

            HotUpdateManifest manifest;
            IReadOnlyList<Assembly> loadedAssemblies;
            Assembly entryAssembly;
            MethodInfo entryMethod;

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                manifest = await acquireManifestAsync(cancellationToken);
                if (manifest == null)
                {
                    throw new InvalidDataException("Manifest acquisition returned null.");
                }

                ValidateLoadOrder(manifest, options.ExpectedLoadOrder);
                cancellationToken.ThrowIfCancellationRequested();
                loadedAssemblies = HybridClrUpdate.Load(manifest, options.PlayerBuild, options.Target, readFile);
                entryAssembly = FindAssembly(loadedAssemblies, options.EntryAssemblyName);
                entryMethod = ResolveEntryMethod(entryAssembly, options.EntryTypeName, options.EntryMethodName);
            }
            catch (Exception failure)
            {
                if (rollbackAsync != null)
                {
                    try
                    {
                        await rollbackAsync(failure, CancellationToken.None);
                    }
                    catch (Exception rollbackError)
                    {
                        throw new AggregateException("Hot-update bootstrap failed and rollback reported an error.", failure, rollbackError);
                    }
                }

                throw;
            }

            object returnValue = InvokeEntryMethod(entryMethod, entryArguments);
            if (returnValue is Task asyncEntry)
            {
                await asyncEntry;
            }

            return new HybridClrBootstrapResult(manifest, loadedAssemblies, entryAssembly, returnValue);
        }

        private static Assembly FindAssembly(IReadOnlyList<Assembly> loadedAssemblies, string entryAssemblyName)
        {
            for (int i = 0; i < loadedAssemblies.Count; i++)
            {
                if (string.Equals(loadedAssemblies[i].GetName().Name, entryAssemblyName, StringComparison.OrdinalIgnoreCase))
                {
                    return loadedAssemblies[i];
                }
            }

            throw new InvalidOperationException($"Hot-update entry assembly '{entryAssemblyName}' was not loaded.");
        }

        private static MethodInfo ResolveEntryMethod(Assembly entryAssembly, string typeName, string methodName)
        {
            Type entryType = entryAssembly.GetType(typeName, throwOnError: false);
            if (entryType == null)
            {
                throw new InvalidOperationException($"Hot-update entry type '{typeName}' was not found in assembly '{entryAssembly.GetName().Name}'.");
            }

            MethodInfo method = entryType.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static);
            if (method == null)
            {
                throw new InvalidOperationException($"Public static entry method '{typeName}.{methodName}' was not found.");
            }

            return method;
        }

        private static object InvokeEntryMethod(MethodInfo entryMethod, object[] entryArguments)
        {
            try
            {
                return entryMethod.Invoke(null, entryArguments);
            }
            catch (TargetInvocationException ex) when (ex.InnerException != null)
            {
                throw ex.InnerException;
            }
        }
    }
}
