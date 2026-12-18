using System;
using System.Collections.Generic;
using UnityEngine;

namespace AwithGameFrame.Unity.Pooling
{
    /// <summary>
    /// Bounded, ownership-checked Unity <see cref="GameObject"/> prefab pool.
    /// Prevents double-return, supports prewarming, and destroys all idle and active instances on disposal.
    /// </summary>
    public sealed class UnityPrefabPool : IDisposable
    {
        private readonly GameObject _prefab;
        private readonly Transform _poolRoot;
        private readonly int _maxIdle;
        private readonly Action<GameObject> _onRent;
        private readonly Action<GameObject> _onReturn;
        private readonly Stack<GameObject> _idle = new Stack<GameObject>();
        private readonly HashSet<GameObject> _active = new HashSet<GameObject>();
        private bool _disposed;

        /// <summary>Initializes a pool backed by <paramref name="prefab"/>.</summary>
        public UnityPrefabPool(
            GameObject prefab,
            Transform poolRoot = null,
            int maxIdle = 64,
            Action<GameObject> onRent = null,
            Action<GameObject> onReturn = null)
        {
            _prefab = prefab != null ? prefab : throw new ArgumentNullException(nameof(prefab));
            if (maxIdle < 0) throw new ArgumentOutOfRangeException(nameof(maxIdle));
            _poolRoot = poolRoot;
            _maxIdle = maxIdle;
            _onRent = onRent;
            _onReturn = onReturn;
        }

        /// <summary>Gets the number of instances currently checked out by callers.</summary>
        public int ActiveCount => _active.Count;

        /// <summary>Gets the number of inactive instances waiting in the pool.</summary>
        public int IdleCount => _idle.Count;

        /// <summary>Gets the maximum number of idle instances retained in the pool.</summary>
        public int MaxIdle => _maxIdle;

        /// <summary>Pre-instantiates inactive instances up to <paramref name="count"/> (clamped to <see cref="MaxIdle"/>).</summary>
        public void Prewarm(int count)
        {
            ThrowIfDisposed();
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            int target = Mathf.Min(count, _maxIdle);
            while (_idle.Count < target)
            {
                GameObject instance = UnityEngine.Object.Instantiate(_prefab, _poolRoot);
                instance.SetActive(false);
                _idle.Push(instance);
            }
        }

        /// <summary>Rents an active instance from the pool, instantiating a new one if empty.</summary>
        public GameObject Rent(Transform parent = null)
        {
            ThrowIfDisposed();
            GameObject instance = null;
            while (_idle.Count > 0 && instance == null)
                instance = _idle.Pop();

            if (instance == null)
                instance = UnityEngine.Object.Instantiate(_prefab, parent);
            else if (parent != null)
                instance.transform.SetParent(parent, false);

            instance.SetActive(true);
            _active.Add(instance);
            _onRent?.Invoke(instance);
            return instance;
        }

        /// <summary>Rents an active instance placed at the specified world position and rotation.</summary>
        public GameObject Rent(Vector3 position, Quaternion rotation, Transform parent = null)
        {
            GameObject instance = Rent(parent);
            instance.transform.SetPositionAndRotation(position, rotation);
            return instance;
        }

        /// <summary>Returns an active instance back to the pool (or destroys it if the idle pool is full).</summary>
        public void Return(GameObject instance)
        {
            ThrowIfDisposed();
            if (instance == null) throw new ArgumentNullException(nameof(instance));
            if (!_active.Remove(instance))
                throw new InvalidOperationException("Returned GameObject is not currently rented from this UnityPrefabPool.");

            _onReturn?.Invoke(instance);
            if (_idle.Count >= _maxIdle)
            {
                UnityEngine.Object.Destroy(instance);
                return;
            }

            instance.SetActive(false);
            if (_poolRoot != null) instance.transform.SetParent(_poolRoot, false);
            _idle.Push(instance);
        }

        /// <summary>Destroys all currently idle pooled instances without disturbing active checkouts.</summary>
        public void ClearIdle()
        {
            ThrowIfDisposed();
            while (_idle.Count > 0)
            {
                GameObject instance = _idle.Pop();
                if (instance != null) UnityEngine.Object.Destroy(instance);
            }
        }

        /// <summary>Destroys all idle and active instances owned by this pool.</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            while (_idle.Count > 0)
            {
                GameObject instance = _idle.Pop();
                if (instance != null) UnityEngine.Object.Destroy(instance);
            }
            foreach (GameObject instance in _active)
            {
                if (instance != null) UnityEngine.Object.Destroy(instance);
            }
            _active.Clear();
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(UnityPrefabPool));
        }
    }
}
