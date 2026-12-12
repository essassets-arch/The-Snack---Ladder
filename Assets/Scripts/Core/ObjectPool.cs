using System;
using System.Collections.Generic;
using UnityEngine;

namespace SnackAndLadder.Core
{
    /// <summary>
    /// Lightweight generic MonoBehaviour object pool for particles, hop puffs, and floating feedback labels.
    /// Zero GC allocations during gameplay turns.
    /// </summary>
    public sealed class ObjectPool<T> where T : Component
    {
        private readonly T _prefab;
        private readonly Transform _parent;
        private readonly Stack<T> _inactive = new Stack<T>();
        private readonly Func<Transform, T> _factory;

        public ObjectPool(T prefab, Transform parent, int initialCount = 0)
        {
            _prefab = prefab;
            _parent = parent;
            Prewarm(initialCount);
        }

        public ObjectPool(Func<Transform, T> factory, Transform parent, int initialCount = 0)
        {
            _factory = factory ?? throw new ArgumentNullException(nameof(factory));
            _parent = parent;
            Prewarm(initialCount);
        }

        public void Prewarm(int count)
        {
            for (int i = 0; i < count; i++)
            {
                T instance = CreateNew();
                instance.gameObject.SetActive(false);
                _inactive.Push(instance);
            }
        }

        public T Get()
        {
            while (_inactive.Count > 0)
            {
                T pooled = _inactive.Pop();
                if (pooled != null)
                {
                    pooled.gameObject.SetActive(true);
                    return pooled;
                }
            }

            T created = CreateNew();
            created.gameObject.SetActive(true);
            return created;
        }

        public void Release(T instance)
        {
            if (instance == null) return;
            instance.gameObject.SetActive(false);
            if (_parent != null)
            {
                instance.transform.SetParent(_parent, false);
            }
            _inactive.Push(instance);
        }

        private T CreateNew()
        {
            if (_factory != null)
            {
                return _factory(_parent);
            }
            return UnityEngine.Object.Instantiate(_prefab, _parent);
        }
    }
}
