using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Resources;
using AwithGameFrame.Extensions.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AwithGameFrame.Unity.Presentation
{
    /// <summary>
    /// Opt-in pooling options for <see cref="UnityViewFactory"/>.
    /// Pooled views keep their own factory-owned <see cref="ResourceScope"/> so closing a view can deactivate and recycle
    /// its GameObject without violating <see cref="ViewService"/>'s per-open scope ownership.
    /// </summary>
    public sealed class UnityViewPoolOptions
    {
        /// <summary>Gets the resource store used to retain prefab leases for pooled view instances.</summary>
        public ResourceStore PoolResourceStore { get; }

        /// <summary>Gets the maximum number of idle instances kept per (view key, modal) bucket. Zero disables pooling.</summary>
        public int MaxIdlePerKey { get; }

        /// <summary>Gets the optional hidden parent transform that holds inactive pooled view roots.</summary>
        public Transform PoolRoot { get; }

        /// <summary>Gets an optional predicate selecting which requests are eligible for pooling.</summary>
        public Func<ViewRequest, bool> ShouldPool { get; }

        /// <summary>Initializes pooling options for <see cref="UnityViewFactory"/>.</summary>
        public UnityViewPoolOptions(
            ResourceStore poolResourceStore,
            int maxIdlePerKey = 4,
            Transform poolRoot = null,
            Func<ViewRequest, bool> shouldPool = null)
        {
            if (maxIdlePerKey < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxIdlePerKey), "MaxIdlePerKey cannot be negative.");
            }

            if (maxIdlePerKey > 0 && poolResourceStore == null)
            {
                throw new ArgumentNullException(nameof(poolResourceStore), "A ResourceStore is required when view pooling is enabled.");
            }

            PoolResourceStore = poolResourceStore;
            MaxIdlePerKey = maxIdlePerKey;
            PoolRoot = poolRoot;
            ShouldPool = shouldPool;
        }
    }

    /// <summary>Instantiate Resources prefab keys through a ResourceScope under a dedicated uGUI view root, with optional controlled pooling.</summary>
    public sealed class UnityViewFactory : IViewFactory, IAsyncDisposable
    {
        private readonly struct PoolBucketKey : IEquatable<PoolBucketKey>
        {
            public PoolBucketKey(string key, bool modal)
            {
                Key = key;
                Modal = modal;
            }

            public string Key { get; }
            public bool Modal { get; }
            public bool Equals(PoolBucketKey other) => string.Equals(Key, other.Key, StringComparison.Ordinal) && Modal == other.Modal;
            public override bool Equals(object obj) => obj is PoolBucketKey other && Equals(other);
            public override int GetHashCode() => (StringComparer.Ordinal.GetHashCode(Key) * 397) ^ Modal.GetHashCode();
        }

        private sealed class PooledViewInstance
        {
            public PooledViewInstance(PoolBucketKey bucketKey, GameObject root, GameObject content, UnityViewBehaviour hooks, ResourceScope ownedScope)
            {
                BucketKey = bucketKey;
                Root = root;
                Content = content;
                Hooks = hooks;
                OwnedScope = ownedScope;
            }

            public PoolBucketKey BucketKey { get; }
            public GameObject Root { get; }
            public GameObject Content { get; }
            public UnityViewBehaviour Hooks { get; }
            public ResourceScope OwnedScope { get; }
        }

        private readonly RectTransform parent;
        private readonly Action<ViewRequest, GameObject> initialize;
        private readonly Func<EventSystem> eventSystem;
        private readonly UnityViewPoolOptions poolOptions;
        private readonly Dictionary<PoolBucketKey, Stack<PooledViewInstance>> idlePool = new Dictionary<PoolBucketKey, Stack<PooledViewInstance>>();
        private readonly int thread = Environment.CurrentManagedThreadId;
        private bool factoryDisposed;

        public UnityViewFactory(RectTransform parent) : this(parent, null) { }

        public UnityViewFactory(RectTransform parent, Action<ViewRequest, GameObject> initialize)
            : this(parent, initialize, () => EventSystem.current, null) { }

        /// <summary>Resolve the EventSystem that owns this view's selection. Return null until input is handed over.</summary>
        public UnityViewFactory(RectTransform parent, Action<ViewRequest, GameObject> initialize, Func<EventSystem> eventSystem)
            : this(parent, initialize, eventSystem, null) { }

        /// <summary>Creates a Unity view factory with optional controlled idle pooling for high-frequency views.</summary>
        public UnityViewFactory(
            RectTransform parent,
            Action<ViewRequest, GameObject> initialize,
            Func<EventSystem> eventSystem,
            UnityViewPoolOptions poolOptions)
        {
            this.parent = parent != null ? parent : throw new ArgumentNullException(nameof(parent));
            this.initialize = initialize;
            this.eventSystem = eventSystem ?? throw new ArgumentNullException(nameof(eventSystem));
            this.poolOptions = poolOptions;
        }

        /// <summary>Gets the total number of inactive view roots currently retained in the idle pool.</summary>
        public int IdlePooledCount
        {
            get
            {
                int total = 0;
                foreach (Stack<PooledViewInstance> stack in idlePool.Values)
                {
                    total += stack.Count;
                }

                return total;
            }
        }

        public async Task<IView> CreateAsync(ViewRequest request, ResourceScope resources, CancellationToken cancellationToken)
        {
            VerifyThread();
            if (factoryDisposed)
            {
                throw new ObjectDisposedException(nameof(UnityViewFactory));
            }

            bool usePool = ShouldUsePool(request);
            var bucketKey = new PoolBucketKey(request.Key, request.Modal);

            if (usePool && TryPopIdle(bucketKey, out PooledViewInstance recycled))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (parent == null)
                {
                    await DestroyPooledInstanceAsync(recycled);
                    throw new ObjectDisposedException("Unity view parent");
                }

                var recycledRect = (RectTransform)recycled.Root.transform;
                recycledRect.SetParent(parent, false);
                Stretch(recycledRect);
                initialize?.Invoke(request, recycled.Content);
                return new View(this, recycled.Root, recycled.Hooks, eventSystem, thread, recycled);
            }

            ResourceScope loadScope = usePool ? new ResourceScope(poolOptions.PoolResourceStore) : resources;
            bool ownsPoolScope = usePool;
            GameObject root = null;
            try
            {
                var prefab = await loadScope.LoadAsync<GameObject>(request.Key, cancellationToken);
                VerifyThread();
                cancellationToken.ThrowIfCancellationRequested();
                if (parent == null)
                {
                    throw new ObjectDisposedException("Unity view parent");
                }

                root = new GameObject(request.Key + " [view]", typeof(RectTransform), typeof(CanvasGroup));
                root.SetActive(false);
                var rect = (RectTransform)root.transform;
                rect.SetParent(parent, false);
                Stretch(rect);
                if (request.Modal)
                {
                    var shield = new GameObject("Modal shield", typeof(RectTransform), typeof(Image));
                    shield.transform.SetParent(rect, false);
                    Stretch((RectTransform)shield.transform);
                    shield.GetComponent<Image>().color = new Color(0, 0, 0, 0.35f);
                    shield.GetComponent<Image>().raycastTarget = true;
                }

                var content = UnityEngine.Object.Instantiate(prefab.Value, rect, false);
                if (!(content.transform is RectTransform))
                {
                    throw new InvalidOperationException("A Unity UI view prefab must have a RectTransform root.");
                }

                initialize?.Invoke(request, content);
                var hooks = content.GetComponent<UnityViewBehaviour>();
                PooledViewInstance pooled = ownsPoolScope ? new PooledViewInstance(bucketKey, root, content, hooks, loadScope) : null;
                return new View(this, root, hooks, eventSystem, thread, pooled);
            }
            catch
            {
                if (root != null)
                {
                    UnityEngine.Object.Destroy(root);
                }

                if (ownsPoolScope)
                {
                    await loadScope.DisposeAsync();
                }

                throw;
            }
        }

        /// <summary>Destroys all currently idle pooled views and releases their owned resource scopes.</summary>
        public async Task ClearIdlePoolAsync()
        {
            VerifyThread();
            var toRelease = new List<PooledViewInstance>();
            foreach (Stack<PooledViewInstance> stack in idlePool.Values)
            {
                while (stack.Count > 0)
                {
                    toRelease.Add(stack.Pop());
                }
            }

            idlePool.Clear();
            var errors = new List<Exception>();
            for (int i = 0; i < toRelease.Count; i++)
            {
                try
                {
                    await DestroyPooledInstanceAsync(toRelease[i]);
                }
                catch (Exception ex)
                {
                    errors.Add(ex);
                }
            }

            if (errors.Count == 1)
            {
                throw errors[0];
            }

            if (errors.Count > 1)
            {
                throw new AggregateException("Clearing pooled Unity views reported errors.", errors);
            }
        }

        /// <summary>Disposes this factory and destroys all idle pooled view instances.</summary>
        public async ValueTask DisposeAsync()
        {
            VerifyThread();
            if (factoryDisposed)
            {
                return;
            }

            factoryDisposed = true;
            await ClearIdlePoolAsync();
        }

        private bool ShouldUsePool(ViewRequest request)
        {
            if (poolOptions == null || poolOptions.MaxIdlePerKey <= 0)
            {
                return false;
            }

            return poolOptions.ShouldPool == null || poolOptions.ShouldPool(request);
        }

        private bool TryPopIdle(PoolBucketKey key, out PooledViewInstance instance)
        {
            instance = null;
            if (!idlePool.TryGetValue(key, out Stack<PooledViewInstance> stack))
            {
                return false;
            }

            while (stack.Count > 0)
            {
                PooledViewInstance candidate = stack.Pop();
                if (candidate.Root != null && candidate.Content != null)
                {
                    instance = candidate;
                    return true;
                }

                _ = candidate.OwnedScope.DisposeAsync();
            }

            return false;
        }

        private async ValueTask ReturnOrDestroyPooledAsync(PooledViewInstance pooled)
        {
            VerifyThread();
            if (pooled.Root == null || pooled.Content == null || factoryDisposed || poolOptions == null || poolOptions.MaxIdlePerKey <= 0)
            {
                await DestroyPooledInstanceAsync(pooled);
                return;
            }

            if (!idlePool.TryGetValue(pooled.BucketKey, out Stack<PooledViewInstance> stack))
            {
                stack = new Stack<PooledViewInstance>();
                idlePool.Add(pooled.BucketKey, stack);
            }

            if (stack.Count >= poolOptions.MaxIdlePerKey)
            {
                await DestroyPooledInstanceAsync(pooled);
                return;
            }

            pooled.Hooks?.OnResetForPool();
            pooled.Root.SetActive(false);
            if (poolOptions.PoolRoot != null)
            {
                pooled.Root.transform.SetParent(poolOptions.PoolRoot, false);
            }

            stack.Push(pooled);
        }

        private static async ValueTask DestroyPooledInstanceAsync(PooledViewInstance pooled)
        {
            if (pooled.Root != null)
            {
                pooled.Root.SetActive(false);
                UnityEngine.Object.Destroy(pooled.Root);
            }

            if (pooled.OwnedScope != null)
            {
                await pooled.OwnedScope.DisposeAsync();
            }
        }

        private void VerifyThread()
        {
            if (Environment.CurrentManagedThreadId != thread)
            {
                throw new InvalidOperationException("Unity views must run on the creating Unity thread.");
            }
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private sealed class View : IView
        {
            private readonly UnityViewFactory owner;
            private readonly GameObject root;
            private readonly UnityViewBehaviour hooks;
            private readonly CanvasGroup group;
            private readonly UnitySelectionScope selection;
            private readonly Func<EventSystem> eventSystem;
            private readonly int thread;
            private readonly PooledViewInstance pooled;
            private bool disposed;

            public View(
                UnityViewFactory owner,
                GameObject root,
                UnityViewBehaviour hooks,
                Func<EventSystem> eventSystem,
                int thread,
                PooledViewInstance pooled)
            {
                this.owner = owner;
                this.root = root;
                this.hooks = hooks;
                this.eventSystem = eventSystem;
                this.thread = thread;
                this.pooled = pooled;
                group = root.GetComponent<CanvasGroup>();
                selection = new UnitySelectionScope(root.transform);
            }

            private void Verify()
            {
                if (Environment.CurrentManagedThreadId != thread)
                {
                    throw new InvalidOperationException("Unity view lifecycle requires the creating thread.");
                }
            }

            public async Task ShowAsync(CancellationToken token)
            {
                Verify();
                token.ThrowIfCancellationRequested();
                root.SetActive(true);
                if (hooks != null)
                {
                    await hooks.ShowAsync(token);
                }
            }

            public async Task HideAsync(CancellationToken token)
            {
                Verify();
                try
                {
                    if (!disposed && hooks != null)
                    {
                        await hooks.HideAsync(token);
                    }
                }
                finally
                {
                    Verify();
                    selection.Release(eventSystem());
                    if (root != null)
                    {
                        root.SetActive(false);
                    }
                }
            }

            public void ApplyState(ViewState state)
            {
                Verify();
                if (disposed || root == null)
                {
                    return;
                }

                root.transform.SetSiblingIndex(state.Order);
                var system = eventSystem();
                if (!state.IsFocused)
                {
                    selection.Release(system);
                }

                group.interactable = state.IsInputEnabled;
                group.blocksRaycasts = state.IsInputEnabled;
                if (state.IsFocused)
                {
                    selection.Restore(system);
                }

                if (hooks != null)
                {
                    hooks.OnPresentationChanged(state);
                }
            }

            public bool HandleInput(ViewInput input)
            {
                Verify();
                return !disposed && hooks != null && hooks.HandleInput(input);
            }

            public ValueTask DisposeAsync()
            {
                Verify();
                if (disposed)
                {
                    return default;
                }

                disposed = true;
                selection.Release(eventSystem());
                if (pooled != null)
                {
                    return owner.ReturnOrDestroyPooledAsync(pooled);
                }

                if (root != null)
                {
                    root.SetActive(false);
                    UnityEngine.Object.Destroy(root);
                }

                return default;
            }
        }
    }
}
