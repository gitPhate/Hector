using System;
using System.Collections.Generic;
using System.Linq;
using FastMember;
using FluentAssertions;
using Hector;
using Hector.Reflection;

namespace Hector.Reflection.Tests
{
    public class FastMemberExtensionMethodsTests
    {
        public class AccessSample
        {
            public int ReadWrite { get; set; }
            public int GetOnly { get; } = 1;
            public int SetOnly
            {
                set { }
            }
            public int Field;
        }

        private static readonly DateTime SampleDate = new(2024, 5, 17);

        private static Member GetMember(string name) =>
            TypeAccessor.Create(typeof(AccessSample)).GetMembers().Single(x => x.Name == name);

        [Fact]
        public void CanRead_ReadWriteProperty_ReturnsTrue() =>
            GetMember(nameof(AccessSample.ReadWrite)).CanRead().Should().BeTrue();

        [Fact]
        public void CanRead_GetOnlyProperty_ReturnsTrue() =>
            GetMember(nameof(AccessSample.GetOnly)).CanRead().Should().BeTrue();

        [Fact]
        public void CanRead_SetOnlyProperty_ReturnsFalse() =>
            GetMember(nameof(AccessSample.SetOnly)).CanRead().Should().BeFalse();

        [Fact]
        public void CanRead_Field_ReturnsFalse() =>
            GetMember(nameof(AccessSample.Field)).CanRead().Should().BeFalse();

        [Fact]
        public void CanWrite_ReadWriteProperty_ReturnsTrue() =>
            GetMember(nameof(AccessSample.ReadWrite)).CanWrite().Should().BeTrue();

        [Fact]
        public void CanWrite_SetOnlyProperty_ReturnsTrue() =>
            GetMember(nameof(AccessSample.SetOnly)).CanWrite().Should().BeTrue();

        [Fact]
        public void CanWrite_GetOnlyProperty_ReturnsFalse() =>
            GetMember(nameof(AccessSample.GetOnly)).CanWrite().Should().BeFalse();

        [Fact]
        public void CanWrite_Field_ReturnsFalse() =>
            GetMember(nameof(AccessSample.Field)).CanWrite().Should().BeFalse();

        [Fact]
        public void GetMemberList_Type_ReturnsMembersOrderedByOrdinal()
        {
            Member[] result = typeof(Entity).GetMemberList();

            result.Select(x => x.Name).Should().Equal(nameof(Entity.Date), nameof(Entity.Drug), nameof(Entity.Dosage), nameof(Entity.Diagnosis));
        }

        [Fact]
        public void GetMemberList_Object_UsesRuntimeType()
        {
            object obj = new Entity();

            Member[] result = obj.GetMemberList();

            result.Select(x => x.Name).Should().Equal(nameof(Entity.Date), nameof(Entity.Drug), nameof(Entity.Dosage), nameof(Entity.Diagnosis));
        }

        [Fact]
        public void GetMemberList_TypeAccessor_ReturnsMembersOrderedByOrdinal()
        {
            Member[] result = TypeAccessor.Create(typeof(Entity)).GetMemberList();

            result.Select(x => x.Name).Should().Equal(nameof(Entity.Date), nameof(Entity.Drug), nameof(Entity.Dosage), nameof(Entity.Diagnosis));
        }

        [Fact]
        public void GetMemberList_ExcludedMember_ReturnsOtherMembersInOrder()
        {
            Member[] result = typeof(Entity).GetMemberList(nameof(Entity.Date).AsArray());

            result.Select(x => x.Name).Should().Equal(nameof(Entity.Drug), nameof(Entity.Dosage), nameof(Entity.Diagnosis));
        }

        [Fact]
        public void GetMemberList_ExcludedMemberWithDifferentCase_IsExcluded()
        {
            Member[] result = typeof(Entity).GetMemberList("dATE".AsArray());

            result.Select(x => x.Name).Should().Equal(nameof(Entity.Drug), nameof(Entity.Dosage), nameof(Entity.Diagnosis));
        }

        [Fact]
        public void GetMemberList_NullExclusions_ReturnsAllMembers()
        {
            Member[] result = typeof(Entity).GetMemberList(null);

            result.Should().HaveCount(4);
        }

        [Fact]
        public void GetMemberValues_ExcludedProperty_ReturnsOtherValues()
        {
            Entity e = new() { Dosage = 50, Drug = "Drug Z", Diagnosis = "Problem Z", Date = SampleDate };

            Dictionary<string, object> propertyValues = e.GetMemberValues(typeAccessor: TypeAccessor.Create(typeof(Entity)), propertiesToExclude: nameof(Entity.Date).AsArray());

            propertyValues.Should().BeEquivalentTo(new Dictionary<string, object>
            {
                [nameof(Entity.Drug)] = "Drug Z",
                [nameof(Entity.Dosage)] = 50,
                [nameof(Entity.Diagnosis)] = "Problem Z"
            });
            propertyValues.Keys.Should().Equal(nameof(Entity.Drug), nameof(Entity.Dosage), nameof(Entity.Diagnosis));
        }

        [Fact]
        public void GetMemberValues_ExcludedPropertyWithDifferentCase_IsExcluded()
        {
            Entity e = new() { Dosage = 50, Drug = "Drug Z", Diagnosis = "Problem Z", Date = SampleDate };

            Dictionary<string, object> propertyValues = e.GetMemberValues(propertiesToExclude: "date".AsArray());

            propertyValues.Keys.Should().Equal(nameof(Entity.Drug), nameof(Entity.Dosage), nameof(Entity.Diagnosis));
        }

        [Fact]
        public void GetMemberValues_ExplicitPropertyList_ReturnsOnlyListedValues()
        {
            Entity e = new() { Dosage = 50, Drug = "Drug Z", Diagnosis = "Problem Z", Date = SampleDate };
            TypeAccessor accessor = TypeAccessor.Create(typeof(Entity));
            Member[] list = accessor.GetMembers().Where(x => x.Name is nameof(Entity.Dosage) or nameof(Entity.Date)).ToArray();

            Dictionary<string, object> propertyValues = e.GetMemberValues(propertyList: list);

            propertyValues.Should().BeEquivalentTo(new Dictionary<string, object>
            {
                [nameof(Entity.Dosage)] = 50,
                [nameof(Entity.Date)] = SampleDate
            });
        }

        [Fact]
        public void GetMemberValues_ExplicitPropertyListWithExclusion_AppliesExclusion()
        {
            Entity e = new() { Dosage = 50, Drug = "Drug Z", Date = SampleDate };
            Member[] list = TypeAccessor.Create(typeof(Entity)).GetMembers().Where(x => x.Name is nameof(Entity.Dosage) or nameof(Entity.Date)).ToArray();

            Dictionary<string, object> propertyValues = e.GetMemberValues(propertyList: list, propertiesToExclude: nameof(Entity.Date).AsArray());

            propertyValues.Should().BeEquivalentTo(new Dictionary<string, object> { [nameof(Entity.Dosage)] = 50 });
        }

        [Fact]
        public void GetMemberValues_NullValue_ReturnsNullEntry()
        {
            Entity e = new() { Dosage = 50, Drug = null };

            Dictionary<string, object> propertyValues = e.GetMemberValues(propertiesToExclude: [nameof(Entity.Date), nameof(Entity.Diagnosis)]);

            propertyValues.Should().ContainKey(nameof(Entity.Drug)).WhoseValue.Should().BeNull();
        }

        [Fact]
        public void GetMemberValues_ObjectTypedAsObject_UsesRuntimeType()
        {
            object o = new Entity { Dosage = 50, Drug = "Drug Z" };

            Dictionary<string, object> propertyValues = o.GetMemberValues(propertiesToExclude: [nameof(Entity.Date), nameof(Entity.Diagnosis)]);

            propertyValues.Should().BeEquivalentTo(new Dictionary<string, object>
            {
                [nameof(Entity.Drug)] = "Drug Z",
                [nameof(Entity.Dosage)] = 50
            });
        }

        [Fact]
        public void GetMemberValues_ObjectTypedAsBaseClass_ReturnsDerivedProperties()
        {
            BaseEntity b = new ConcreteEntity { Name = "Hector", Dosage = 50, Drug = "Drug Z", Diagnosis = "Problem Z", Date = SampleDate };

            Dictionary<string, object> propertyValues = b.GetMemberValues();

            propertyValues.Should().BeEquivalentTo(new Dictionary<string, object>
            {
                [nameof(ConcreteEntity.Name)] = "Hector",
                [nameof(ConcreteEntity.Dosage)] = 50,
                [nameof(ConcreteEntity.Drug)] = "Drug Z",
                [nameof(ConcreteEntity.Diagnosis)] = "Problem Z",
                [nameof(ConcreteEntity.Date)] = SampleDate
            });
        }

        [Fact]
        public void SetMemberValue_ExistingProperty_UpdatesValue()
        {
            Entity e = new() { Dosage = 50 };

            e.SetMemberValue(nameof(Entity.Dosage), 30);

            e.Dosage.Should().Be(30);
        }

        [Fact]
        public void SetMemberValue_UnknownProperty_ThrowsArgumentOutOfRangeException()
        {
            Entity e = new();

            Action act = () => e.SetMemberValue("Missing", 30);

            act.Should().Throw<ArgumentOutOfRangeException>();
        }

        [Fact]
        public void SetMemberValue_ExplicitTypeAccessor_UpdatesValue()
        {
            Entity e = new();

            e.SetMemberValue(nameof(Entity.Drug), "Drug Z", TypeAccessor.Create(typeof(Entity)));

            e.Drug.Should().Be("Drug Z");
        }

        [Fact]
        public void SetMemberValue_ObjectTypedAsObject_UsesRuntimeType()
        {
            object o = new Entity();

            o.SetMemberValue(nameof(Entity.Dosage), 30);

            ((Entity)o).Dosage.Should().Be(30);
        }

        [Fact]
        public void SetMemberValue_ObjectTypedAsBaseClass_SetsDerivedProperty()
        {
            BaseEntity b = new ConcreteEntity();

            b.SetMemberValue(nameof(ConcreteEntity.Dosage), 30);

            ((ConcreteEntity)b).Dosage.Should().Be(30);
        }

        [Fact]
        public void GetMemberValues_HiddenProperty_ReturnsMostDerivedValue()
        {
            HidingEntity e = new() { X = "derived", Other = "other" };

            Dictionary<string, object> propertyValues = e.GetMemberValues();

            propertyValues.Should().BeEquivalentTo(new Dictionary<string, object> { ["X"] = "derived", ["Other"] = "other" });
        }

        [Fact]
        public void GetMemberValues_NamesDifferingInCase_ReturnsBothValues()
        {
            CaseEntity e = new() { Code = "mixed", CODE = "upper" };

            Dictionary<string, object> propertyValues = e.GetMemberValues();

            propertyValues.Should().BeEquivalentTo(new Dictionary<string, object> { ["Code"] = "mixed", ["CODE"] = "upper" });
        }
    }
}
