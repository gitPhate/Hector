using Xunit.Sdk;

namespace Hector.Testing.Xunit
{
    /// <summary>Makes <typeparamref name="TSelf"/> serializable by xUnit through its public read/write properties.</summary>
    public abstract class XunitSerializableBase<TSelf> : IXunitSerializable
        where TSelf : XunitSerializableBase<TSelf>
    {
        public void Deserialize(IXunitSerializationInfo info) => new XunitReflectionSerializer<TSelf>(this).Deserialize(info);

        public void Serialize(IXunitSerializationInfo info) => new XunitReflectionSerializer<TSelf>(this).Serialize(info);
    }
}
