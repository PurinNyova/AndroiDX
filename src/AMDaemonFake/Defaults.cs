// SPDX-License-Identifier: GPL-3.0-only
// Hand-written null-object defaults for generated stubs, so the game never dereferences null from the fake.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;

namespace AMDaemonFake
{
    internal static class Defaults
    {
        private static readonly Dictionary<Type, object> Cache = new Dictionary<Type, object>();

        internal static T Of<T>()
        {
            var t = typeof(T);
            if (t.IsValueType || t.IsInterface || typeof(Delegate).IsAssignableFrom(t) || typeof(Exception).IsAssignableFrom(t))
                return default(T);
            lock (Cache)
            {
                object v;
                if (!Cache.TryGetValue(t, out v))
                    Cache[t] = v = Make(t);
                return (T)v;
            }
        }

        private static object Make(Type t)
        {
            if (t == typeof(string)) return "";
            if (t.IsArray) return Array.CreateInstance(t.GetElementType(), 0);
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(AMDaemon.LazyCollection<>))
                // shortcut: MakeGenericMethod may need AOT hints under IL2CPP; add link.xml/explicit instantiations then.
                return typeof(Defaults).GetMethod("EmptyLazy", BindingFlags.NonPublic | BindingFlags.Static)
                    .MakeGenericMethod(t.GetGenericArguments()).Invoke(null, null);
            if (t.Namespace != null && t.Namespace.StartsWith("AMDaemon", StringComparison.Ordinal) && !t.IsAbstract)
                return FormatterServices.GetUninitializedObject(t);
            return null;
        }

        private static AMDaemon.LazyCollection<U> EmptyLazy<U>()
        {
            return new AMDaemon.LazyCollection<U>(() => 0, i => default(U));
        }
    }
}
