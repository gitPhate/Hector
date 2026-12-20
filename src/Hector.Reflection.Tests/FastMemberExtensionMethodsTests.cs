using System;
using System.Collections.Generic;
using FastMember;
using FluentAssertions;
using Hector;
using Hector.Reflection;

namespace Hector.Reflection.Tests
{
    public class FastMemberExtensionMethodsTests
    {
        [Fact]
        public void GetMemberList_ExcludedMember_ReturnsOtherMembers()
        {
            Member[] result = typeof(Entity).GetMemberList(nameof(Entity.Date).AsArray());
            result.Should().NotBeNull().And.HaveCount(3);
        }

        [Fact]
        public void GetMemberValues_ExcludedProperty_ReturnsOtherValues()
        {
            TypeAccessor acc = TypeAccessor.Create(typeof(Entity));

            string[] expectedProps = [nameof(Entity.Diagnosis), nameof(Entity.Dosage), nameof(Entity.Drug)]; //order matters
            object[] expectedValues = [50, "Drug Z", "Problem Z"];

            Entity e = new()
            {
                Dosage = (int)expectedValues[0],
                Drug = (string)expectedValues[1],
                Diagnosis = (string)expectedValues[2],
                Date = new DateTime(2024, 5, 17)
            };

            Dictionary<string, object> propertyValues = e.GetMemberValues(typeAccessor: acc, propertiesToExclude: nameof(Entity.Date).AsArray());

            propertyValues.Should().NotBeNull();
            propertyValues.Keys.Should().Contain(expectedProps);
            propertyValues.Values.Should().Contain(expectedValues);
        }

        [Fact]
        public void SetMemberValue_ExistingProperty_UpdatesValue()
        {
            Entity e = new() { Dosage = 50, Drug = "Drug Z", Diagnosis = "Problem Z", Date = new DateTime(2024, 5, 17) };
            int newDosage = 30;
            e.SetMemberValue("Dosage", newDosage);
            e.Dosage.Should().Be(newDosage);
        }
    }
}
