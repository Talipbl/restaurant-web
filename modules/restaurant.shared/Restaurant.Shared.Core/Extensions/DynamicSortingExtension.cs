using System;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

namespace Restaurant.Shared.Core.Extensions
{
    public static class DynamicSortingExtension
    {
        public static IQueryable<T> OrderByDynamic<T>(this IQueryable<T> source, string sortString)
        {
            if (string.IsNullOrEmpty(sortString))
                return source;

            var parts = sortString.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var propName = parts[0];
            var ascending = parts.Length < 2 || !string.Equals(parts[1], "desc", StringComparison.OrdinalIgnoreCase);

            var prop = typeof(T).GetProperty(propName, BindingFlags.IgnoreCase | BindingFlags.Public | BindingFlags.Instance);
            if (prop is null)
                return source;

            var parameter = Expression.Parameter(typeof(T), "x");
            var propertyAccess = Expression.MakeMemberAccess(parameter, prop);
            var lambda = Expression.Lambda(propertyAccess, parameter);

            var methodName = ascending ? nameof(Queryable.OrderBy) : nameof(Queryable.OrderByDescending);
            var method = typeof(Queryable).GetMethods()
                .First(m => m.Name == methodName && m.GetParameters().Length == 2)
                .MakeGenericMethod(typeof(T), prop.PropertyType);

            return (IQueryable<T>)method.Invoke(null, new object[] { source, lambda })!;
        }
    }
}
