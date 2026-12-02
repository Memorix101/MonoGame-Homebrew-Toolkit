// Microsoft.Xna.Framework.GameServiceContainer (MonoGame 3.5 API) without reflection: the
// check that the provider implements the service type is left out.

using System;
using System.Collections.Generic;

namespace Microsoft.Xna.Framework
{
    public class GameServiceContainer : IServiceProvider
    {
        private readonly Dictionary<Type, object> services = new Dictionary<Type, object>();

        public void AddService(Type type, object provider)
        {
            if (type == null) throw new ArgumentNullException("type");
            if (provider == null) throw new ArgumentNullException("provider");
            services.Add(type, provider);
        }

        public object GetService(Type type)
        {
            if (type == null) throw new ArgumentNullException("type");
            object service;
            return services.TryGetValue(type, out service) ? service : null;
        }

        public void RemoveService(Type type)
        {
            if (type == null) throw new ArgumentNullException("type");
            services.Remove(type);
        }

        public void AddService<T>(T provider) { AddService(typeof(T), provider); }

        public T GetService<T>() where T : class
        {
            var service = GetService(typeof(T));
            return service == null ? null : (T)service;
        }
    }
}
