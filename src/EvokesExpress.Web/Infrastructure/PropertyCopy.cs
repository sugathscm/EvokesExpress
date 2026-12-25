using System;
using System.Linq;

namespace EvokesExpress.Web.Infrastructure
{
    public static class PropertyCopy
    {
        /// <summary>Copies every property that has the same name and type on both sides. A blank number or date leaves the target as it is.</summary>
        public static T To<T>(object source, T target)
        {
            foreach (var to in typeof(T).GetProperties().Where(p => p.CanWrite))
            {
                var from = source.GetType().GetProperty(to.Name);
                if (from == null || Plain(from.PropertyType) != Plain(to.PropertyType) || (!to.PropertyType.IsValueType && to.PropertyType != typeof(string) && to.PropertyType != typeof(byte[]))) { continue; }
                var value = from.GetValue(source);
                if (value != null || !to.PropertyType.IsValueType || Nullable.GetUnderlyingType(to.PropertyType) != null) { to.SetValue(target, value); }
            }
            return target;
        }

        private static Type Plain(Type type) { return Nullable.GetUnderlyingType(type) ?? type; }
    }
}
