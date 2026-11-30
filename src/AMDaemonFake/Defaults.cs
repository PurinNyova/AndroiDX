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

        // IL2CPP cannot construct generic methods that were never instantiated in IL. Make() uses
        // MakeGenericMethod(...).Invoke(...) for LazyCollection<T>, so keep a direct call for every
        // T the generated fake returns. There is no linker/stripping in this build: merely having
        // this method is enough for IL2CPP to generate those instantiations.
        private static void AotHints()
        {
            EmptyLazy<AMDaemon.AimeCampaignInfo>();
            EmptyLazy<AMDaemon.AimeCampaignProgress>();
            EmptyLazy<AMDaemon.AimeId>();
            EmptyLazy<AMDaemon.AimePayDealResult>();
            EmptyLazy<AMDaemon.AimePayDealSummary>();
            EmptyLazy<AMDaemon.AimeUnit>();
            EmptyLazy<AMDaemon.BitSet>();
            EmptyLazy<AMDaemon.CanPort>();
            EmptyLazy<AMDaemon.CanTarget>();
            EmptyLazy<AMDaemon.CoinSlotCondition>();
            EmptyLazy<AMDaemon.EMoneyBrand>();
            EmptyLazy<AMDaemon.EMoneyReport>();
            EmptyLazy<AMDaemon.EMoneyResult>();
            EmptyLazy<AMDaemon.ErrorInfo>();
            EmptyLazy<AMDaemon.ErrorTimesItem>();
            EmptyLazy<AMDaemon.InputUnit>();
            EmptyLazy<AMDaemon.JvsNode>();
            EmptyLazy<AMDaemon.NetworkTestItem>();
            EmptyLazy<AMDaemon.OptionImageInfo>();
            EmptyLazy<AMDaemon.OutputUnit>();
            EmptyLazy<AMDaemon.Player>();
            EmptyLazy<AMDaemon.Resolution>();
            EmptyLazy<AMDaemon.TimeHistogramItem>();
            EmptyLazy<AMDaemon.UsbIONode>();
            EmptyLazy<ushort>();
            EmptyLazy<uint>();
        }
    }
}
