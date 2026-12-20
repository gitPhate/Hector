using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Reflection;
using System.Text.Json.Serialization;
using FluentAssertions;
using Hector;
using Hector.Reflection;

namespace Hector.Reflection.Tests
{
    public class ReflectionExtensionMethodsTests
    {
        [Fact]
        public void ToEntityList_FourRows_ReturnsOneEntityPerRow()
        {
            DataTable table = new();
            table.Columns.Add("Dosage", typeof(int));
            table.Columns.Add("Drug", typeof(string));
            table.Columns.Add("Diagnosis", typeof(string));
            table.Columns.Add("Date", typeof(DateTime));

            DateTime date = new(2024, 5, 17, 10, 30, 0);
            table.Rows.Add(25, "Drug A", "Disease A", date);
            table.Rows.Add(50, "Drug Z", "Problem Z", date);
            table.Rows.Add(10, "Drug Q", "Disorder Q", date);
            table.Rows.Add(21, "Medicine A", "Diagnosis A", date);

            Entity[] entities = table.ToEntityList<Entity>().ToArray();

            entities.Should().BeEquivalentTo(
                [
                    new Entity { Dosage = 25, Drug = "Drug A", Diagnosis = "Disease A", Date = date },
                    new Entity { Dosage = 50, Drug = "Drug Z", Diagnosis = "Problem Z", Date = date },
                    new Entity { Dosage = 10, Drug = "Drug Q", Diagnosis = "Disorder Q", Date = date },
                    new Entity { Dosage = 21, Drug = "Medicine A", Diagnosis = "Diagnosis A", Date = date }
                ],
                options => options.WithStrictOrdering());
        }

        [Fact]
        public void GetPropertyInfoList_ExcludedProperty_ReturnsRemainingProperties()
        {
            PropertyInfo[] props = typeof(Entity).GetPropertyInfoList(nameof(Entity.Date));
            string[] expectedProps = [nameof(Entity.Dosage), nameof(Entity.Drug), nameof(Entity.Diagnosis)];

            props
                .Should().NotBeNull()
                .And.Equal(expectedProps, (x, y) => x.Name == y);
        }

        [Fact]
        public void GetTypeHierarchy_ConcreteType_ReturnsTypeAndBaseTypes()
        {
            typeof(ConcreteEntity).GetTypeHierarchy()
                .Should().NotBeNull().And.HaveCount(2);
        }

        [Fact]
        public void GetUnorderedPropertyList_ExcludedProperty_ReturnsInheritedAndOwnProperties()
        {
            string[] expectedProps = [nameof(BaseEntity.Name), nameof(ConcreteEntity.Dosage), nameof(ConcreteEntity.Drug), nameof(ConcreteEntity.Diagnosis)];

            FastMember.Member[] result = typeof(ConcreteEntity).GetUnorderedPropertyList(nameof(ConcreteEntity.Date).AsArray());

            result.Should().NotBeNull();

            var names = result.Select(x => x.Name);

            names.Should().Contain(expectedProps);
        }

        [Fact]
        public void GetHierarchicalOrderedPropertyList_ConcreteType_ReturnsBaseFirst()
        {
            string[] expectedProps = [nameof(BaseEntity.Name), nameof(ConcreteEntity.Dosage), nameof(ConcreteEntity.Drug), nameof(ConcreteEntity.Diagnosis)];

            PropertyInfo[] result = typeof(ConcreteEntity).GetHierarchicalOrderedPropertyList(nameof(ConcreteEntity.Date).AsArray());

            result.Should().NotBeNull();

            var names = result.Select(x => x.Name);

            names.Should().ContainInOrder(expectedProps);
        }

        [Fact]
        public void GetHierarchicalOrderedPropertyList_TypeWithIndexer_ExcludesIndexer()
        {
            PropertyInfo[] result = typeof(ClassWithIndexer).GetHierarchicalOrderedPropertyList();

            result.Select(p => p.Name).Should().Equal(nameof(ClassWithIndexer.Name));
        }

        [Fact]
        public void GetPropertyValues_ExcludedProperty_ReturnsOtherValues()
        {
            string[] expectedProps = [nameof(ConcreteEntity.Name), nameof(ConcreteEntity.Dosage), nameof(ConcreteEntity.Drug), nameof(ConcreteEntity.Diagnosis)]; //order matters
            object[] expectedValues = ["Hector", 50, "Drug Z", "Problem Z"];

            ConcreteEntity e = new()
            {
                Name = (string)expectedValues[0],
                Dosage = (int)expectedValues[1],
                Drug = (string)expectedValues[2],
                Diagnosis = (string)expectedValues[3],
                Date = new DateTime(2024, 5, 17)
            };

            Dictionary<string, object?> propertyValues = e.GetPropertyValues(propertiesToExclude: nameof(Entity.Date).AsArray());

            propertyValues.Should().NotBeNull();
            propertyValues.Keys.Should().ContainInOrder(expectedProps);
            propertyValues.Values.Should().ContainInOrder(expectedValues);
        }

        [Fact]
        public void HasAttribute_InheritedAndMissingAttributes_ReturnsExpected()
        {
            typeof(Entity).HasAttribute<InheritAttribute>().Should().BeTrue();
            typeof(Entity).HasAttribute<ObsoleteAttribute>().Should().BeFalse();
            typeof(Entity5).HasAttribute<InheritAttribute>(true).Should().BeTrue();
            typeof(Entity5).HasAttribute<InheritAttribute>().Should().BeFalse();

            PropertyInfo pInfo = typeof(Entity5).GetProperties().First(x => x.Name == nameof(Entity5.Prop));
            pInfo.HasAttribute<JsonIgnoreAttribute>().Should().BeTrue();
        }

        [Fact]
        public void HasPropertyAttribute_AttributedProperty_ReturnsTrue()
        {
            typeof(Entity5).HasPropertyAttribute<JsonIgnoreAttribute>().Should().BeTrue();
        }

        [Fact]
        public void GetAttributeOfType_AttributedProperty_ReturnsAttribute()
        {
            PropertyInfo pInfo = typeof(Entity5).GetProperties().First(x => x.Name == nameof(Entity5.Prop));
            pInfo.GetAttributeOfType<JsonIgnoreAttribute>().Should().NotBeNull();
        }

        [Fact]
        public void CopyPropertyValues_ExcludedProperty_CopiesOtherValues()
        {
            Entity2 source = new() { Dosage = 50, Drug = "Drug Z", Diagnosis = "Problem Z", Date = new DateTime(2024, 5, 17) };
            Entity3 dest = new();
            source.CopyPropertyValues(dest, propertiesToExclude: nameof(Entity.Date).AsArray());

            source.Date = null;
            dest.Should().BeEquivalentTo(source);
        }

        private class ClassWithIndexer
        {
            public string? Name { get; set; }
            public int this[int index] => index;
        }
    }
}
