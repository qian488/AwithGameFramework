using System;
using System.Collections.Generic;

namespace AwithGameFrame.Foundation.DataPersistence
{
    /// <summary>由宿主显式注册数据库驱动，便携库不依赖驱动程序。</summary>
    public static class DatabaseFactory
    {
        private static readonly Dictionary<DatabaseType, Func<IDatabaseProvider>> Providers = new Dictionary<DatabaseType, Func<IDatabaseProvider>>();
        private static readonly object Sync = new object();

        /// <summary>初始化数据库工厂（保留的空操作入口，驱动需由宿主显式注册）。</summary>
        public static void Initialize() { }

        /// <summary>为指定数据库类型注册实现 IDatabaseProvider 的提供者类型。</summary>
        public static void RegisterProvider(DatabaseType databaseType, Type providerType)
        {
            if (providerType == null) throw new ArgumentNullException(nameof(providerType));
            if (!typeof(IDatabaseProvider).IsAssignableFrom(providerType) || providerType.IsAbstract || providerType.GetConstructor(Type.EmptyTypes) == null)
                throw new ArgumentException("Provider must implement IDatabaseProvider and have a public parameterless constructor.", nameof(providerType));
            RegisterProvider(databaseType, () => (IDatabaseProvider)Activator.CreateInstance(providerType));
        }

        /// <summary>为指定数据库类型注册提供者工厂委托。</summary>
        public static void RegisterProvider(DatabaseType databaseType, Func<IDatabaseProvider> factory)
        {
            if (factory == null) throw new ArgumentNullException(nameof(factory));
            lock (Sync) Providers[databaseType] = factory;
        }

        /// <summary>根据已注册的工厂创建指定数据库类型的提供者实例；未注册时返回 null。</summary>
        public static IDatabaseProvider CreateProvider(DatabaseType databaseType)
        {
            Func<IDatabaseProvider> factory;
            lock (Sync) Providers.TryGetValue(databaseType, out factory);
            return factory?.Invoke();
        }

        /// <summary>获取当前已注册支持的数据库类型数组。</summary>
        public static DatabaseType[] GetSupportedDatabaseTypes()
        {
            lock (Sync) return new List<DatabaseType>(Providers.Keys).ToArray();
        }

        /// <summary>检查指定的数据库类型是否已注册提供者。</summary>
        public static bool IsDatabaseTypeSupported(DatabaseType databaseType)
        {
            lock (Sync) return Providers.ContainsKey(databaseType);
        }

        internal static void Clear()
        {
            lock (Sync) Providers.Clear();
        }
    }
}
