using System;
using System.Linq;
using System.Reflection;
using Xunit.Sdk;

namespace Hector.Testing.Xunit
{
    /// <summary>
    /// Serializes and deserializes the public readable and writable instance properties of <typeparamref name="T"/>,
    /// for types that implement <see cref="IXunitSerializable"/>.
    /// </summary>
    public sealed class XunitReflectionSerializer<T>
    {
        private static readonly PropertyInfo[] _properties = FindProperties();

        private readonly object _instance;

        public XunitReflectionSerializer(object instance)
        {
            ArgumentNullException.ThrowIfNull(instance);
            _instance = instance;
        }

        public void Serialize(IXunitSerializationInfo info)
        {
            foreach (PropertyInfo property in _properties)
            {
                info.AddValue(property.Name, property.GetValue(_instance), property.PropertyType);
            }
        }

        public void Deserialize(IXunitSerializationInfo info)
        {
            foreach (PropertyInfo property in _properties)
            {
                property.SetValue(_instance, info.GetValue(property.Name));
            }
        }

        private static PropertyInfo[] FindProperties()
        {
            var properties =
                typeof(T)
                    .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    // A property hidden by a derived type is returned once per declaration: keep the most derived one
                    .GroupBy(x => x.Name)
                    .Select(x => x.MaxBy(p => InheritanceDepth(p.DeclaringType!))!)
                    .Where(x => x.GetMethod is { IsPublic: true } && x.SetMethod is { IsPublic: true } && x.GetIndexParameters().Length == 0)
                    .OrderBy(x => x.Name, StringComparer.Ordinal);

            return properties.ToArray();
        }

        private static int InheritanceDepth(Type type)
        {
            int depth = 0;

            for (Type? current = type.BaseType; current is not null; current = current.BaseType)
            {
                depth++;
            }

            return depth;
        }
    }
}
