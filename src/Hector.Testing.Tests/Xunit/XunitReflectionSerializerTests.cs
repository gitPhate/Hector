using FluentAssertions;
using Hector.Testing.Xunit;
using System;
using System.Collections.Generic;
using Xunit.Sdk;

namespace Hector.Testing.Tests.Xunit
{
    public class XunitReflectionSerializerTests
    {
        private sealed class DictionarySerializationInfo : IXunitSerializationInfo
        {
            public Dictionary<string, object?> Values { get; } = [];

            // Add, not the indexer: a property serialized twice must fail
            public void AddValue(string key, object? value, Type? type = null) => Values.Add(key, value);

            public object? GetValue(string key) => Values.GetValueOrDefault(key);
        }

        private sealed class Dto : XunitSerializableBase<Dto>
        {
            public int Number { get; set; }
            public string? Text { get; set; }
            public DateTime? When { get; set; }
            public string Computed => $"{Number}-{Text}";
        }

        private class BaseDto
        {
            public object? Value { get; set; }
        }

        private sealed class DerivedDto : BaseDto
        {
            public new string? Value { get; set; }
        }

        [Fact]
        public void Deserialize_SerializedDto_RestoresEveryReadWriteProperty()
        {
            Dto source = new() { Number = 7, Text = "seven", When = new DateTime(2026, 1, 2) };
            DictionarySerializationInfo info = new();
            source.Serialize(info);

            Dto target = new();
            target.Deserialize(info);

            target.Should().BeEquivalentTo(source);
        }

        [Fact]
        public void Serialize_ReadOnlyProperty_IsNotSerialized()
        {
            DictionarySerializationInfo info = new();

            new Dto().Serialize(info);

            info.Values.Keys.Should().Equal(nameof(Dto.Number), nameof(Dto.Text), nameof(Dto.When));
        }

        [Fact]
        public void Serialize_HiddenProperty_IsSerializedOnceFromTheDerivedDeclaration()
        {
            DerivedDto source = new() { Value = "derived" };
            ((BaseDto)source).Value = "base";
            DictionarySerializationInfo info = new();

            new XunitReflectionSerializer<DerivedDto>(source).Serialize(info);

            info.Values.Should().ContainSingle().Which.Value.Should().Be("derived");
        }
    }
}
