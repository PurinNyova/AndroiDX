// SPDX-License-Identifier: GPL-3.0-only
// Hand-written AMDaemon.LazyCollection<T> (whole type listed in overrides.txt): a read-only list backed by generators.
using System;
using System.Collections;
using System.Collections.Generic;

namespace AMDaemon
{
    public partial class LazyCollection<T>
    {
        private readonly Func<int> _count;
        private readonly Func<int, T> _value;
        private readonly Dictionary<int, T> _cache;

        public LazyCollection(Func<int> countGenerator, Func<int, T> valueGenerator) : this(countGenerator, valueGenerator, true) { }

        public LazyCollection(Func<int> countGenerator, Func<int, T> valueGenerator, bool cacheEnabled)
        {
            if (countGenerator == null) throw new ArgumentNullException("countGenerator");
            if (valueGenerator == null) throw new ArgumentNullException("valueGenerator");
            _count = countGenerator;
            _value = valueGenerator;
            _cache = cacheEnabled ? new Dictionary<int, T>() : null;
        }

        public virtual int Count { get { return _count(); } }
        public bool IsCacheEnabled { get { return _cache != null; } }

        public virtual T this[int index]
        {
            get
            {
                if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException("index");
                if (_cache == null) return _value(index);
                T v;
                lock (_cache)
                    if (!_cache.TryGetValue(index, out v))
                        _cache[index] = v = _value(index);
                return v;
            }
        }

        bool ICollection<T>.IsReadOnly { get { return true; } }
        T IList<T>.this[int index] { get { return this[index]; } set { throw new NotSupportedException(); } }

        public virtual bool Contains(T item) { return IndexOf(item) >= 0; }

        public virtual void CopyTo(T[] array, int arrayIndex)
        {
            for (int i = 0, n = Count; i < n; i++) array[arrayIndex + i] = this[i];
        }

        public void ForEach(Action<T, int> action) { for (int i = 0, n = Count; i < n; i++) action(this[i], i); }
        public void ForEach(Action<T> action) { for (int i = 0, n = Count; i < n; i++) action(this[i]); }

        public virtual IEnumerator<T> GetEnumerator() { for (int i = 0, n = Count; i < n; i++) yield return this[i]; }

        public virtual int IndexOf(T item)
        {
            var eq = EqualityComparer<T>.Default;
            for (int i = 0, n = Count; i < n; i++) if (eq.Equals(this[i], item)) return i;
            return -1;
        }

        void ICollection<T>.Add(T item) { throw new NotSupportedException(); }
        void ICollection<T>.Clear() { throw new NotSupportedException(); }
        bool ICollection<T>.Remove(T item) { throw new NotSupportedException(); }
        void IList<T>.Insert(int index, T item) { throw new NotSupportedException(); }
        void IList<T>.RemoveAt(int index) { throw new NotSupportedException(); }
        IEnumerator IEnumerable.GetEnumerator() { return GetEnumerator(); }
    }
}
