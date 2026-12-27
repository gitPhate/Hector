using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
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
        public struct RowStruct
        {
            public int X { get; set; }
            public string? Name { get; set; }
        }

        private static DataTable CreateEntityTable()
        {
            DataTable table = new();
            table.Columns.Add("Dosage", typeof(int));
            table.Columns.Add("Drug", typeof(string));
            table.Columns.Add("Diagnosis", typeof(string));
            table.Columns.Add("Date", typeof(DateTime));
            return table;
        }

        [Fact]
        public void ToEntityList_FourRows_ReturnsOneEntityPerRow()
        {
            DataTable table = CreateEntityTable();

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
        public void ToEntityList_Rows_ReturnsOneEntityPerRow()
        {
            DataTable table = CreateEntityTable();
            table.Rows.Add(25, "Drug A", "Disease A", new DateTime(2024, 5, 17));
            table.Rows.Add(50, "Drug Z", "Problem Z", new DateTime(2024, 5, 18));

            Entity[] entities = table.Rows.Cast<DataRow>().ToEntityList<Entity>().ToArray();

            entities.Should().BeEquivalentTo(
                [
                    new Entity { Dosage = 25, Drug = "Drug A", Diagnosis = "Disease A", Date = new DateTime(2024, 5, 17) },
                    new Entity { Dosage = 50, Drug = "Drug Z", Diagnosis = "Problem Z", Date = new DateTime(2024, 5, 18) }
                ],
                options => options.WithStrictOrdering());
        }

        [Fact]
        public void ToEntityList_EmptyTable_ReturnsEmptySequence() =>
            CreateEntityTable().ToEntityList<Entity>().Should().BeEmpty();

        [Fact]
        public void ToEntityList_TableWithDeletedRow_SkipsIt()
        {
            DataTable table = CreateEntityTable();
            table.Rows.Add(25, "Drug A", "Disease A", new DateTime(2024, 5, 17));
            table.Rows.Add(50, "Drug Z", "Problem Z", new DateTime(2024, 5, 18));
            table.AcceptChanges();
            table.Rows[0].Delete();

            Entity[] entities = table.ToEntityList<Entity>().ToArray();

            entities.Should().ContainSingle().Which.Dosage.Should().Be(50);
        }

        [Fact]
        public void ToEntityList_RowsWithDeletedRow_SkipsIt()
        {
            DataTable table = CreateEntityTable();
            table.Rows.Add(25, "Drug A", "Disease A", new DateTime(2024, 5, 17));
            table.Rows.Add(50, "Drug Z", "Problem Z", new DateTime(2024, 5, 18));
            table.AcceptChanges();
            table.Rows[0].Delete();

            Entity[] entities = table.Rows.Cast<DataRow>().ToEntityList<Entity>().ToArray();

            entities.Should().ContainSingle().Which.Dosage.Should().Be(50);
        }

        [Fact]
        public void ToEntityList_TableWithOnlyDeletedRows_ReturnsEmptySequence()
        {
            DataTable table = CreateEntityTable();
            table.Rows.Add(25, "Drug A", "Disease A", new DateTime(2024, 5, 17));
            table.AcceptChanges();
            table.Rows[0].Delete();

            table.ToEntityList<Entity>().Should().BeEmpty();
        }

        [Fact]
        public void ToEntity_DeletedRow_ThrowsDeletedRowInaccessibleException()
        {
            DataTable table = CreateEntityTable();
            table.Rows.Add(25, "Drug A", "Disease A", new DateTime(2024, 5, 17));
            table.AcceptChanges();
            table.Rows[0].Delete();

            Action act = () => table.Rows[0].ToEntity<Entity>(false, StringComparer.OrdinalIgnoreCase, null, null);

            act.Should().Throw<DeletedRowInaccessibleException>();
        }

        [Fact]
        public void ToEntityList_ColumnNamesWithDifferentCase_AreMappedByDefault()
        {
            DataTable table = new();
            table.Columns.Add("dOSAGE", typeof(int));
            table.Rows.Add(25);

            Entity entity = table.ToEntityList<Entity>().Single();

            entity.Dosage.Should().Be(25);
        }

        [Fact]
        public void ToEntityList_CustomPropertyNameComparer_IsUsedToMatchColumns()
        {
            DataTable table = new();
            table.Columns.Add("dosage", typeof(int));
            table.Columns.Add("Drug", typeof(string));
            table.Rows.Add(25, "Drug A");

            Entity entity = table.ToEntityList<Entity>(propertyNameComparer: StringComparer.Ordinal).Single();

            entity.Should().BeEquivalentTo(new Entity { Dosage = 0, Drug = "Drug A" });
        }

        [Fact]
        public void ToEntityList_PropertyNamesMap_MapsColumnToProperty()
        {
            DataTable table = new();
            table.Columns.Add("Dose", typeof(int));
            table.Rows.Add(25);

            Entity entity = table.ToEntityList<Entity>(propertyNamesMap: new Dictionary<string, string> { ["Dose"] = nameof(Entity.Dosage) }).Single();

            entity.Dosage.Should().Be(25);
        }

        [Fact]
        public void ToEntityList_UnknownColumn_IsIgnoredByDefault()
        {
            DataTable table = new();
            table.Columns.Add("Dosage", typeof(int));
            table.Columns.Add("Unknown", typeof(string));
            table.Rows.Add(25, "x");

            Entity entity = table.ToEntityList<Entity>().Single();

            entity.Dosage.Should().Be(25);
        }

        [Fact]
        public void ToEntityList_UnknownColumnWithThrowIfPropertyNotFound_ThrowsArgumentException()
        {
            DataTable table = new();
            table.Columns.Add("Unknown", typeof(string));
            table.Rows.Add("x");

            Action act = () => table.ToEntityList<Entity>(throwIfPropertyNotFound: true).ToArray();

            act.Should().Throw<ArgumentException>().WithMessage("*Unknown*");
        }

        [Fact]
        public void ToEntityList_CellOfDifferentType_IsConvertedToPropertyType()
        {
            DataTable table = new();
            table.Columns.Add("Dosage", typeof(long));
            table.Rows.Add(25L);

            Entity entity = table.ToEntityList<Entity>().Single();

            entity.Dosage.Should().Be(25);
        }

        [Fact]
        public void ToEntityList_TypesMap_CallsTheConverterOfThePropertyType()
        {
            DataTable table = CreateEntityTable();
            table.Rows.Add(25, "drug a", "Disease A", new DateTime(2024, 5, 17));
            Dictionary<Type, Func<object, object>> typesMap = new() { [typeof(string)] = x => ((string)x).ToUpperInvariant() };

            Entity entity = table.ToEntityList<Entity>(typesMap: typesMap).Single();

            entity.Drug.Should().Be("DRUG A");
            entity.Diagnosis.Should().Be("DISEASE A");
        }

        [Fact]
        public void ToEntityList_TypesMap_FallsBackToConversionForTypesNotInTheMap()
        {
            DataTable table = new();
            table.Columns.Add("Dosage", typeof(long));
            table.Columns.Add("Drug", typeof(string));
            table.Rows.Add(25L, "drug a");
            Dictionary<Type, Func<object, object>> typesMap = new() { [typeof(string)] = x => ((string)x).ToUpperInvariant() };

            Entity entity = table.ToEntityList<Entity>(typesMap: typesMap).Single();

            entity.Should().BeEquivalentTo(new Entity { Dosage = 25, Drug = "DRUG A" });
        }

        public class NullableNumber
        {
            public int? Number { get; set; }
        }

        private static DataTable CreateNumberTable(object cell)
        {
            DataTable table = new();
            table.Columns.Add("Number", typeof(int));
            table.Rows.Add(cell);
            return table;
        }

        [Fact]
        public void ToEntityList_TypesMapWithUnderlyingType_CallsTheConverterForNullableProperty()
        {
            Dictionary<Type, Func<object, object>> typesMap = new() { [typeof(int)] = x => (int)x * 2 };

            NullableNumber entity = CreateNumberTable(21).ToEntityList<NullableNumber>(typesMap: typesMap).Single();

            entity.Number.Should().Be(42);
        }

        [Fact]
        public void ToEntityList_TypesMapWithUnderlyingAndNullableType_PrefersTheExactType()
        {
            Dictionary<Type, Func<object, object>> typesMap = new()
            {
                [typeof(int)] = x => (int)x * 2,
                [typeof(int?)] = x => (int)x * 3
            };

            NullableNumber entity = CreateNumberTable(21).ToEntityList<NullableNumber>(typesMap: typesMap).Single();

            entity.Number.Should().Be(63);
        }

        [Fact]
        public void ToEntityList_DBNullIntoNullablePropertyWithUnderlyingTypeConverter_DoesNotCallTheConverter()
        {
            Dictionary<Type, Func<object, object>> typesMap = new() { [typeof(int)] = _ => throw new InvalidOperationException() };

            NullableNumber entity = CreateNumberTable(DBNull.Value).ToEntityList<NullableNumber>(typesMap: typesMap).Single();

            entity.Number.Should().BeNull();
        }

        [Fact]
        public void ToEntityList_DBNullIntoNullableProperty_SetsNull()
        {
            DataTable table = CreateEntityTable();
            table.Rows.Add(25, "Drug A", "Disease A", DBNull.Value);

            Entity entity = table.ToEntityList<Entity>().Single();

            entity.Date.Should().BeNull();
        }

        [Fact]
        public void ToEntityList_DBNullIntoReferenceProperty_SetsNull()
        {
            DataTable table = CreateEntityTable();
            table.Rows.Add(25, DBNull.Value, "Disease A", new DateTime(2024, 5, 17));

            Entity entity = table.ToEntityList<Entity>().Single();

            entity.Drug.Should().BeNull();
        }

        [Fact]
        public void ToEntityList_DBNullIntoNonNullableValueType_ThrowsInvalidCastExceptionNamingColumnAndProperty()
        {
            DataTable table = new();
            table.Columns.Add("Dose", typeof(int));
            table.Rows.Add(DBNull.Value);
            Dictionary<string, string> propertyNamesMap = new() { ["Dose"] = nameof(Entity.Dosage) };

            Action act = () => table.ToEntityList<Entity>(propertyNamesMap: propertyNamesMap).ToArray();

            act.Should().Throw<InvalidCastException>().WithMessage("*'Dose'*'Dosage'*");
        }

        [Fact]
        public void ToEntityList_DBNullWithTypesMap_DoesNotCallTheConverter()
        {
            DataTable table = CreateEntityTable();
            table.Rows.Add(25, DBNull.Value, DBNull.Value, new DateTime(2024, 5, 17));
            Dictionary<Type, Func<object, object>> typesMap = new() { [typeof(string)] = _ => throw new InvalidOperationException() };

            Entity entity = table.ToEntityList<Entity>(typesMap: typesMap).Single();

            entity.Should().BeEquivalentTo(new Entity { Dosage = 25, Date = new DateTime(2024, 5, 17) });
        }

        [Fact]
        public void ToEntityList_Struct_ReturnsRowValues()
        {
            DataTable table = new();
            table.Columns.Add("X", typeof(int));
            table.Columns.Add("Name", typeof(string));
            table.Rows.Add(3, "three");
            table.Rows.Add(4, "four");

            RowStruct[] result = table.ToEntityList<RowStruct>().ToArray();

            result.Should().BeEquivalentTo(
                [new RowStruct { X = 3, Name = "three" }, new RowStruct { X = 4, Name = "four" }],
                options => options.WithStrictOrdering());
        }

        private static readonly DateTime SampleDate = new(2024, 5, 17);

        public class ClassWithIndexer
        {
            public string? Name { get; set; }
            public int this[int index] => index;
        }

        [Fact]
        public void GetPropertyInfoList_NoExclusions_ReturnsAllProperties()
        {
            PropertyInfo[] props = typeof(Entity).GetPropertyInfoList();

            props.Select(x => x.Name).Should().Equal(nameof(Entity.Dosage), nameof(Entity.Drug), nameof(Entity.Diagnosis), nameof(Entity.Date));
        }

        [Fact]
        public void GetPropertyInfoList_ExcludedProperty_ReturnsRemainingProperties()
        {
            PropertyInfo[] props = typeof(Entity).GetPropertyInfoList(nameof(Entity.Date));

            props.Select(x => x.Name).Should().Equal(nameof(Entity.Dosage), nameof(Entity.Drug), nameof(Entity.Diagnosis));
        }

        [Fact]
        public void GetPropertyInfoList_ExcludedPropertyThatDoesNotExist_ReturnsAllProperties()
        {
            PropertyInfo[] props = typeof(Entity).GetPropertyInfoList("Missing");

            props.Should().HaveCount(4);
        }

        [Fact]
        public void GetPropertyInfoList_NullExclusions_ReturnsAllProperties()
        {
            PropertyInfo[] props = typeof(Entity).GetPropertyInfoList(null);

            props.Should().HaveCount(4);
        }

        [Fact]
        public void GetPropertyInfoList_ExcludedPropertyWithDifferentCase_IsExcluded()
        {
            PropertyInfo[] props = typeof(Entity).GetPropertyInfoList("date");

            props.Select(x => x.Name).Should().Equal(nameof(Entity.Dosage), nameof(Entity.Drug), nameof(Entity.Diagnosis));
        }

        [Fact]
        public void GetUnorderedPropertyList_Type_ReturnsInheritedAndOwnProperties()
        {
            FastMember.Member[] result = typeof(ConcreteEntity).GetUnorderedPropertyList();

            result.Select(x => x.Name).Should().BeEquivalentTo(
                [nameof(BaseEntity.Name), nameof(ConcreteEntity.Dosage), nameof(ConcreteEntity.Drug), nameof(ConcreteEntity.Diagnosis), nameof(ConcreteEntity.Date)]);
        }

        [Fact]
        public void GetUnorderedPropertyList_ExcludedProperty_ReturnsRemainingProperties()
        {
            FastMember.Member[] result = typeof(ConcreteEntity).GetUnorderedPropertyList(nameof(ConcreteEntity.Date).AsArray());

            result.Select(x => x.Name).Should().BeEquivalentTo(
                [nameof(BaseEntity.Name), nameof(ConcreteEntity.Dosage), nameof(ConcreteEntity.Drug), nameof(ConcreteEntity.Diagnosis)]);
        }

        [Fact]
        public void GetUnorderedPropertyList_ExcludedPropertyWithDifferentCase_IsExcluded()
        {
            FastMember.Member[] result = typeof(Entity).GetUnorderedPropertyList("DATE".AsArray());

            result.Select(x => x.Name).Should().BeEquivalentTo([nameof(Entity.Dosage), nameof(Entity.Drug), nameof(Entity.Diagnosis)]);
        }

        [Fact]
        public void GetUnorderedPropertyList_Object_UsesRuntimeType()
        {
            object obj = new Entity();

            FastMember.Member[] result = obj.GetUnorderedPropertyList();

            result.Select(x => x.Name).Should().BeEquivalentTo(
                [nameof(Entity.Dosage), nameof(Entity.Drug), nameof(Entity.Diagnosis), nameof(Entity.Date)]);
        }

        [Fact]
        public void GetUnorderedPropertyList_TypeAccessor_ReturnsProperties()
        {
            FastMember.Member[] result = FastMember.TypeAccessor.Create(typeof(Entity)).GetUnorderedPropertyList(nameof(Entity.Date).AsArray());

            result.Select(x => x.Name).Should().BeEquivalentTo([nameof(Entity.Dosage), nameof(Entity.Drug), nameof(Entity.Diagnosis)]);
        }

        [Fact]
        public void GetTypeHierarchy_ThreeLevels_ReturnsBaseFirstWithoutObject() =>
            typeof(ChildEntity).GetTypeHierarchy().Should().Equal(typeof(GrandparentEntity), typeof(ParentEntity), typeof(ChildEntity));

        [Fact]
        public void GetTypeHierarchy_ConcreteType_ReturnsBaseThenType() =>
            typeof(ConcreteEntity).GetTypeHierarchy().Should().Equal(typeof(BaseEntity), typeof(ConcreteEntity));

        [Fact]
        public void GetTypeHierarchy_Object_ReturnsObject() =>
            typeof(object).GetTypeHierarchy().Should().Equal(typeof(object));

        [Fact]
        public void GetTypeHierarchy_Interface_ReturnsTheInterface() =>
            typeof(ISampleEntity).GetTypeHierarchy().Should().Equal(typeof(ISampleEntity));

        [Fact]
        public void GetHierarchicalOrderedPropertyList_ThreeLevels_ReturnsGrandparentParentThenOwnProperties()
        {
            PropertyInfo[] result = typeof(ChildEntity).GetHierarchicalOrderedPropertyList();

            result.Select(x => x.Name).Should().Equal(
                nameof(ChildEntity.GrandparentProp), nameof(ChildEntity.ParentProp), nameof(ChildEntity.ChildProp), nameof(ChildEntity.Date));
        }

        [Fact]
        public void GetHierarchicalOrderedPropertyList_ExcludedProperty_ReturnsBaseFirstWithoutIt()
        {
            PropertyInfo[] result = typeof(ConcreteEntity).GetHierarchicalOrderedPropertyList(nameof(ConcreteEntity.Date).AsArray());

            result.Select(x => x.Name).Should().Equal(
                nameof(BaseEntity.Name), nameof(ConcreteEntity.Dosage), nameof(ConcreteEntity.Drug), nameof(ConcreteEntity.Diagnosis));
        }

        [Fact]
        public void GetHierarchicalOrderedPropertyList_ExcludedPropertyWithDifferentCase_IsExcluded()
        {
            PropertyInfo[] result = typeof(ChildEntity).GetHierarchicalOrderedPropertyList("date".AsArray());

            result.Select(x => x.Name).Should().Equal(
                nameof(ChildEntity.GrandparentProp), nameof(ChildEntity.ParentProp), nameof(ChildEntity.ChildProp));
        }

        [Fact]
        public void GetHierarchicalOrderedPropertyList_TypeWithIndexer_ExcludesIndexer()
        {
            PropertyInfo[] result = typeof(ClassWithIndexer).GetHierarchicalOrderedPropertyList();

            result.Select(p => p.Name).Should().Equal(nameof(ClassWithIndexer.Name));
        }

        public interface IGrandparent
        {
            int GrandparentProp { get; }
        }

        public interface IParent : IGrandparent
        {
            int ParentProp { get; }
        }

        public interface IChild : IParent
        {
            int ChildProp { get; }
        }

        public interface ILeft : IGrandparent
        {
            int LeftProp { get; }
        }

        public interface IDiamond : ILeft, IParent
        {
            int DiamondProp { get; }
        }

        public interface IRedeclaring : IParent
        {
            new int GrandparentProp { get; }
        }

        [Fact]
        public void GetHierarchicalOrderedPropertyList_ThreeLevelInterface_ReturnsBaseInterfacePropertiesFirst()
        {
            PropertyInfo[] result = typeof(IChild).GetHierarchicalOrderedPropertyList();

            result.Select(x => x.Name).Should().Equal(
                nameof(IChild.GrandparentProp), nameof(IChild.ParentProp), nameof(IChild.ChildProp));
        }

        [Fact]
        public void GetHierarchicalOrderedPropertyList_InterfaceReachedByTwoPaths_ReturnsItsPropertiesOnce()
        {
            PropertyInfo[] result = typeof(IDiamond).GetHierarchicalOrderedPropertyList();

            result.Select(x => x.Name).Should().Equal(
                nameof(IGrandparent.GrandparentProp), nameof(ILeft.LeftProp), nameof(IParent.ParentProp), nameof(IDiamond.DiamondProp));
        }

        [Fact]
        public void GetHierarchicalOrderedPropertyList_InterfaceWithExclusions_ExcludesInheritedProperties()
        {
            PropertyInfo[] result = typeof(IChild).GetHierarchicalOrderedPropertyList(["grandparentprop", nameof(IChild.ParentProp)]);

            result.Select(x => x.Name).Should().Equal(nameof(IChild.ChildProp));
        }

        [Fact]
        public void GetHierarchicalOrderedPropertyList_RedeclaredInterfaceProperty_ReturnsOnlyTheMostDerivedOne()
        {
            PropertyInfo[] result = typeof(IRedeclaring).GetHierarchicalOrderedPropertyList();

            result.Select(x => (x.DeclaringType, x.Name)).Should().Equal(
                (typeof(IParent), nameof(IParent.ParentProp)),
                (typeof(IRedeclaring), nameof(IRedeclaring.GrandparentProp)));
        }

        [Fact]
        public void GetPropertyValues_ExcludedProperty_ReturnsOtherValuesInHierarchicalOrder()
        {
            ConcreteEntity e = new() { Name = "Hector", Dosage = 50, Drug = "Drug Z", Diagnosis = "Problem Z", Date = SampleDate };

            Dictionary<string, object?> propertyValues = e.GetPropertyValues(propertiesToExclude: nameof(ConcreteEntity.Date).AsArray());

            propertyValues.Should().BeEquivalentTo(new Dictionary<string, object?>
            {
                [nameof(ConcreteEntity.Name)] = "Hector",
                [nameof(ConcreteEntity.Dosage)] = 50,
                [nameof(ConcreteEntity.Drug)] = "Drug Z",
                [nameof(ConcreteEntity.Diagnosis)] = "Problem Z"
            });
            propertyValues.Keys.Should().Equal(
                nameof(ConcreteEntity.Name), nameof(ConcreteEntity.Dosage), nameof(ConcreteEntity.Drug), nameof(ConcreteEntity.Diagnosis));
        }

        [Fact]
        public void GetPropertyValues_ExcludedPropertyWithDifferentCase_IsExcluded()
        {
            ChildEntity e = new() { ChildProp = "c", Date = SampleDate };

            Dictionary<string, object?> propertyValues = e.GetPropertyValues(propertiesToExclude: "DATE".AsArray());

            propertyValues.Keys.Should().NotContain(nameof(ChildEntity.Date));
        }

        [Fact]
        public void GetPropertyValues_ExplicitPropertyList_ReturnsOnlyListedValues()
        {
            ChildEntity e = new() { GrandparentProp = "g", ParentProp = "p", ChildProp = "c", Date = SampleDate };
            PropertyInfo[] list = [typeof(ChildEntity).GetProperty(nameof(ChildEntity.ChildProp))!, typeof(ChildEntity).GetProperty(nameof(ChildEntity.GrandparentProp))!];

            Dictionary<string, object?> propertyValues = e.GetPropertyValues(propertyList: list);

            propertyValues.Should().BeEquivalentTo(new Dictionary<string, object?>
            {
                [nameof(ChildEntity.ChildProp)] = "c",
                [nameof(ChildEntity.GrandparentProp)] = "g"
            });
            propertyValues.Keys.Should().Equal(nameof(ChildEntity.ChildProp), nameof(ChildEntity.GrandparentProp));
        }

        [Fact]
        public void GetPropertyValues_ExplicitPropertyListWithExclusion_AppliesExclusion()
        {
            ChildEntity e = new() { ChildProp = "c", Date = SampleDate };
            PropertyInfo[] list = [typeof(ChildEntity).GetProperty(nameof(ChildEntity.ChildProp))!, typeof(ChildEntity).GetProperty(nameof(ChildEntity.Date))!];

            Dictionary<string, object?> propertyValues = e.GetPropertyValues(propertyList: list, propertiesToExclude: "date".AsArray());

            propertyValues.Should().BeEquivalentTo(new Dictionary<string, object?> { [nameof(ChildEntity.ChildProp)] = "c" });
        }

        [Fact]
        public void GetPropertyValues_NullValue_ReturnsNullEntry()
        {
            ChildEntity e = new() { ChildProp = null };

            Dictionary<string, object?> propertyValues = e.GetPropertyValues();

            propertyValues.Should().ContainKey(nameof(ChildEntity.ChildProp)).WhoseValue.Should().BeNull();
        }

        [Fact]
        public void HasAttribute_Type_DeclaredAttribute_ReturnsTrue() =>
            typeof(Entity).HasAttribute<InheritAttribute>().Should().BeTrue();

        [Fact]
        public void HasAttribute_Type_MissingAttribute_ReturnsFalse() =>
            typeof(Entity).HasAttribute<ObsoleteAttribute>().Should().BeFalse();

        [Fact]
        public void HasAttribute_Type_InheritedAttributeWithInheritTrue_ReturnsTrue() =>
            typeof(Entity5).HasAttribute<InheritAttribute>(true).Should().BeTrue();

        [Fact]
        public void HasAttribute_Type_InheritedAttributeWithInheritFalse_ReturnsFalse() =>
            typeof(Entity5).HasAttribute<InheritAttribute>(false).Should().BeFalse();

        [Fact]
        public void HasAttribute_TypeAndAttributeType_DeclaredAttribute_ReturnsTrue() =>
            typeof(Entity).HasAttribute(typeof(InheritAttribute)).Should().BeTrue();

        [Fact]
        public void HasAttribute_TypeAndAttributeType_MissingAttribute_ReturnsFalse() =>
            typeof(Entity).HasAttribute(typeof(ObsoleteAttribute)).Should().BeFalse();

        [Fact]
        public void HasAttribute_TypeAndAttributeType_InheritedAttribute_DependsOnInherit()
        {
            typeof(Entity5).HasAttribute(typeof(InheritAttribute), true).Should().BeTrue();
            typeof(Entity5).HasAttribute(typeof(InheritAttribute), false).Should().BeFalse();
        }

        [Fact]
        public void HasAttribute_PropertyInfo_AttributedProperty_ReturnsTrue() =>
            typeof(TaggedMembersEntity).GetProperty(nameof(TaggedMembersEntity.TaggedProp))!.HasAttribute<TagAttribute>().Should().BeTrue();

        [Fact]
        public void HasAttribute_PropertyInfo_PropertyWithoutAttribute_ReturnsFalse() =>
            typeof(TaggedMembersEntity).GetProperty(nameof(TaggedMembersEntity.PlainProp))!.HasAttribute<TagAttribute>().Should().BeFalse();

        [Fact]
        public void HasAttribute_PropertyInfo_OverriddenPropertyWithInheritTrue_ReturnsTrue() =>
            typeof(OverridingPropertyEntity).GetProperty(nameof(OverridingPropertyEntity.Name))!.HasAttribute<TagAttribute>(true).Should().BeTrue();

        [Fact]
        public void HasAttribute_PropertyInfo_OverriddenPropertyWithInheritFalse_ReturnsFalse() =>
            typeof(OverridingPropertyEntity).GetProperty(nameof(OverridingPropertyEntity.Name))!.HasAttribute<TagAttribute>(false).Should().BeFalse();

        [Fact]
        public void HasAttribute_PropertyInfo_OverriddenPropertyWithNotInheritedAttribute_ReturnsFalse() =>
            typeof(OverridingPropertyEntity).GetProperty(nameof(OverridingPropertyEntity.Name))!.HasAttribute<NotInheritedAttribute>(true).Should().BeFalse();

        [Fact]
        public void HasPropertyAttribute_TypeWithAttributedProperty_ReturnsTrue() =>
            typeof(Entity5).HasPropertyAttribute<JsonIgnoreAttribute>().Should().BeTrue();

        [Fact]
        public void HasPropertyAttribute_TypeWithoutAttributedProperty_ReturnsFalse() =>
            typeof(Entity).HasPropertyAttribute<JsonIgnoreAttribute>().Should().BeFalse();

        [Fact]
        public void HasPropertyAttribute_AttributeType_ReturnsExpected()
        {
            typeof(Entity5).HasPropertyAttribute(typeof(JsonIgnoreAttribute)).Should().BeTrue();
            typeof(Entity).HasPropertyAttribute(typeof(JsonIgnoreAttribute)).Should().BeFalse();
        }

        [Fact]
        public void GetAttributeOfType_Type_ReturnsAttributeInstance()
        {
            InheritAttribute? attribute = typeof(Entity).GetAttributeOfType<InheritAttribute>();

            attribute.Should().BeOfType<InheritAttribute>();
        }

        [Fact]
        public void GetAttributeOfType_Type_MissingAttribute_ReturnsNull() =>
            typeof(Entity).GetAttributeOfType<TagAttribute>().Should().BeNull();

        [Fact]
        public void GetAttributeOfType_PropertyInfo_ReturnsAttributeWithItsData()
        {
            PropertyInfo property = typeof(TaggedMembersEntity).GetProperty(nameof(TaggedMembersEntity.TaggedProp))!;

            TagAttribute? attribute = property.GetAttributeOfType<TagAttribute>();

            attribute.Should().BeOfType<TagAttribute>().Which.Value.Should().Be("prop");
        }

        [Fact]
        public void GetAttributeOfType_PropertyInfo_MissingAttribute_ReturnsNull() =>
            typeof(TaggedMembersEntity).GetProperty(nameof(TaggedMembersEntity.PlainProp))!.GetAttributeOfType<TagAttribute>().Should().BeNull();

        [Fact]
        public void GetAttributeOfType_OverriddenPropertyWithInheritTrue_ReturnsBaseAttribute()
        {
            PropertyInfo property = typeof(OverridingPropertyEntity).GetProperty(nameof(OverridingPropertyEntity.Name))!;

            property.GetAttributeOfType<TagAttribute>(true).Should().NotBeNull().And.Subject.As<TagAttribute>().Value.Should().Be("base");
        }

        [Fact]
        public void GetAttributeOfType_OverriddenPropertyWithInheritFalse_ReturnsNull()
        {
            PropertyInfo property = typeof(OverridingPropertyEntity).GetProperty(nameof(OverridingPropertyEntity.Name))!;

            property.GetAttributeOfType<TagAttribute>(false).Should().BeNull();
        }

        [Fact]
        public void GetAttributeOfType_OverriddenPropertyWithNotInheritedAttribute_ReturnsNull()
        {
            PropertyInfo property = typeof(OverridingPropertyEntity).GetProperty(nameof(OverridingPropertyEntity.Name))!;

            property.GetAttributeOfType<NotInheritedAttribute>(true).Should().BeNull();
        }

        [Fact]
        public void GetAttributeOfType_FieldInfo_ReturnsAttributeWithItsData()
        {
            FieldInfo field = typeof(TaggedMembersEntity).GetField(nameof(TaggedMembersEntity.TaggedField))!;

            TagAttribute? attribute = field.GetAttributeOfType<TagAttribute>();

            attribute.Should().BeOfType<TagAttribute>().Which.Value.Should().Be("field");
        }

        [Fact]
        public void GetAttributeOfType_FieldInfo_MissingAttribute_ReturnsNull() =>
            typeof(TaggedMembersEntity).GetField(nameof(TaggedMembersEntity.PlainField))!.GetAttributeOfType<TagAttribute>().Should().BeNull();

        [Fact]
        public void GetAllAttributesOfType_MultipleAttributes_ReturnsAllInstances()
        {
            TagAttribute[] attributes = typeof(MultiTaggedEntity).GetAllAttributesOfType<TagAttribute>();

            attributes.Select(x => x.Value).Should().BeEquivalentTo(["first", "second"]);
        }

        [Fact]
        public void GetAllAttributesOfType_NoAttributes_ReturnsEmptyArray() =>
            typeof(Entity).GetAllAttributesOfType<TagAttribute>().Should().BeEmpty();

        public class UpperCaseName
        {
            public string? Drug { get; set; }
        }

        public class LowerCaseName
        {
            public string? drug { get; set; }
        }

        public class NullableValue
        {
            public int? Value { get; set; }
        }

        public class IntValue
        {
            public int Value { get; set; }
        }

        public class LongValue
        {
            public long Value { get; set; }
        }

        public class StringValue
        {
            public string? Value { get; set; }
        }

        public enum Priority
        {
            Low,
            High
        }

        public class ConversionTarget
        {
            public Priority Level { get; set; }
            public Priority? OptionalLevel { get; set; }
            public Guid Id { get; set; }
            public Guid? OptionalId { get; set; }
            public object? Payload { get; set; }
        }

        public class LevelValues
        {
            public int Level { get; set; }
            public int OptionalLevel { get; set; }
        }

        public class DecimalValue
        {
            public decimal Value { get; set; }
        }

        public class DateValue
        {
            public DateTime Value { get; set; }
        }

        public class GetOnlyValue
        {
            public int Value { get; } = 1;
        }

        public class GetOnlySource
        {
            public int Value { get; } = 5;
        }

        public class DerivedHolder
        {
            public ParentEntity? Item { get; set; }
        }

        public class BaseHolder
        {
            public GrandparentEntity? Item { get; set; }
        }

        public class FieldHolder
        {
            public int Field;
            public int Prop { get; set; }
        }

        public class OnlyDosage
        {
            public int Dosage { get; set; }
        }

        [Fact]
        public void CopyPropertyValues_ExcludedProperty_CopiesOtherValues()
        {
            Entity2 source = new() { Dosage = 50, Drug = "Drug Z", Diagnosis = "Problem Z", Date = SampleDate };
            Entity3 dest = new();

            source.CopyPropertyValues(dest, propertiesToExclude: nameof(Entity.Date).AsArray());

            dest.Should().BeEquivalentTo(new Entity3 { Dosage = 50, Drug = "Drug Z", Diagnosis = "Problem Z", Date = null });
        }

        [Fact]
        public void CopyPropertyValues_ExcludedPropertyWithDifferentCase_IsExcluded()
        {
            Entity2 source = new() { Dosage = 50, Date = SampleDate };
            Entity3 dest = new();

            source.CopyPropertyValues(dest, propertiesToExclude: "date".AsArray());

            dest.Should().BeEquivalentTo(new Entity3 { Dosage = 50 });
        }

        [Fact]
        public void CopyPropertyValues_NullSource_LeavesDestinationUnchanged()
        {
            Entity3 dest = new() { Dosage = 3 };

            ((object?)null).CopyPropertyValues(dest);

            dest.Dosage.Should().Be(3);
        }

        [Fact]
        public void CopyPropertyValues_NullDestination_DoesNotThrow()
        {
            Entity2 source = new() { Dosage = 3 };

            Action act = () => source.CopyPropertyValues(null);

            act.Should().NotThrow();
        }

        [Fact]
        public void CopyPropertyValues_DestinationTypedAsObject_CopiesValues()
        {
            Entity2 source = new() { Dosage = 3 };
            object dest = new Entity3();

            source.CopyPropertyValues(dest);

            ((Entity3)dest).Dosage.Should().Be(3);
        }

        [Fact]
        public void CopyPropertyValues_IntToString_CopiesStringRepresentation()
        {
            IntValue source = new() { Value = 42 };
            StringValue dest = new();

            source.CopyPropertyValues(dest);

            dest.Value.Should().Be("42");
        }

        [Fact]
        public void CopyPropertyValues_StringToInt_ConvertsValue()
        {
            StringValue source = new() { Value = "5" };
            IntValue dest = new();

            source.CopyPropertyValues(dest);

            dest.Value.Should().Be(5);
        }

        [Fact]
        public void CopyPropertyValues_IntToLong_ConvertsValue()
        {
            IntValue source = new() { Value = 5 };
            LongValue dest = new();

            source.CopyPropertyValues(dest);

            dest.Value.Should().Be(5L);
        }

        [Fact]
        public void CopyPropertyValues_IntToNullableInt_CopiesValue()
        {
            IntValue source = new() { Value = 5 };
            NullableValue dest = new();

            source.CopyPropertyValues(dest);

            dest.Value.Should().Be(5);
        }

        [Fact]
        public void CopyPropertyValues_DerivedToBase_CopiesTheReference()
        {
            ChildEntity item = new() { ChildProp = "c" };
            DerivedHolder source = new() { Item = item };
            BaseHolder dest = new();

            source.CopyPropertyValues(dest);

            dest.Item.Should().BeSameAs(item);
        }

        [Fact]
        public void CopyPropertyValues_NonConvertibleTypes_ThrowsInvalidCastException()
        {
            DateValue source = new() { Value = SampleDate };
            IntValue dest = new();

            Action act = () => source.CopyPropertyValues(dest);

            act.Should().Throw<InvalidCastException>();
        }

        [Fact]
        public void CopyPropertyValues_NamesDifferingInCase_CopiesValueToDestinationMember()
        {
            UpperCaseName source = new() { Drug = "Drug Z" };
            LowerCaseName dest = new();

            source.CopyPropertyValues(dest);

            dest.drug.Should().Be("Drug Z");
        }

        [Fact]
        public void CopyPropertyValues_NullIntoNonNullableValueType_WritesDefaultOfDestinationType()
        {
            NullableValue source = new() { Value = null };
            IntValue dest = new() { Value = 9 };

            source.CopyPropertyValues(dest);

            dest.Value.Should().Be(0);
        }

        [Fact]
        public void CopyPropertyValues_NullIntoReferenceType_WritesNull()
        {
            StringValue source = new() { Value = null };
            StringValue dest = new() { Value = "x" };

            source.CopyPropertyValues(dest);

            dest.Value.Should().BeNull();
        }

        [Fact]
        public void CopyPropertyValues_GetOnlySourceProperty_IsCopied()
        {
            GetOnlySource source = new();
            IntValue dest = new();

            source.CopyPropertyValues(dest);

            dest.Value.Should().Be(5);
        }

        [Fact]
        public void CopyPropertyValues_GetOnlyDestinationProperty_IsSkipped()
        {
            IntValue source = new() { Value = 5 };
            GetOnlyValue dest = new();

            Action act = () => source.CopyPropertyValues(dest);

            act.Should().NotThrow();
            dest.Value.Should().Be(1);
        }

        [Fact]
        public void CopyPropertyValues_PublicFields_AreNotCopied()
        {
            FieldHolder source = new() { Field = 3, Prop = 4 };
            FieldHolder dest = new();

            source.CopyPropertyValues(dest);

            dest.Prop.Should().Be(4);
            dest.Field.Should().Be(0);
        }

        [Fact]
        public void CopyPropertyValues_PropertyMissingOnDestination_IsLeftAlone()
        {
            Entity2 source = new() { Dosage = 50, Drug = "Drug Z" };
            OnlyDosage dest = new();

            source.CopyPropertyValues(dest);

            dest.Dosage.Should().Be(50);
        }

        [Fact]
        public void CopyPropertyValues_ExplicitTypeAccessors_CopiesValues()
        {
            Entity2 source = new() { Dosage = 50, Drug = "Drug Z" };
            Entity3 dest = new();

            source.CopyPropertyValues(dest, FastMember.TypeAccessor.Create(typeof(Entity2)), FastMember.TypeAccessor.Create(typeof(Entity3)));

            dest.Should().BeEquivalentTo(new Entity3 { Dosage = 50, Drug = "Drug Z" });
        }

        [Theory]
        [InlineData(typeof(int), 1)]
        [InlineData(typeof(string), "High")]
        public void ToEntityList_EnumProperties_ConvertsTheCell(Type columnType, object cell)
        {
            DataTable table = new();
            table.Columns.Add("Level", columnType);
            table.Columns.Add("OptionalLevel", columnType);
            table.Rows.Add(cell, cell);

            ConversionTarget entity = table.ToEntityList<ConversionTarget>().Single();

            entity.Should().BeEquivalentTo(new ConversionTarget { Level = Priority.High, OptionalLevel = Priority.High });
        }

        [Fact]
        public void ToEntityList_StringIntoGuidProperties_ConvertsTheCell()
        {
            Guid id = new("7d9f0c1e-3b0a-4f6e-9a55-2f1c8e4b6a10");
            DataTable table = new();
            table.Columns.Add("Id", typeof(string));
            table.Columns.Add("OptionalId", typeof(string));
            table.Rows.Add(id.ToString(), id.ToString());

            ConversionTarget entity = table.ToEntityList<ConversionTarget>().Single();

            entity.Should().BeEquivalentTo(new ConversionTarget { Id = id, OptionalId = id });
        }

        [Fact]
        public void ToEntityList_GuidIntoObjectProperty_SetsTheValue()
        {
            Guid id = new("7d9f0c1e-3b0a-4f6e-9a55-2f1c8e4b6a10");
            DataTable table = new();
            table.Columns.Add("Payload", typeof(Guid));
            table.Rows.Add(id);

            ConversionTarget entity = table.ToEntityList<ConversionTarget>().Single();

            entity.Payload.Should().Be(id);
        }

        [Fact]
        public void CopyPropertyValues_IntToEnum_ConvertsValue()
        {
            LevelValues source = new() { Level = 1, OptionalLevel = 1 };
            ConversionTarget dest = new();

            source.CopyPropertyValues(dest);

            dest.Should().BeEquivalentTo(new ConversionTarget { Level = Priority.High, OptionalLevel = Priority.High });
        }

        private static void RunUnderItalianCulture(Action action)
        {
            CultureInfo previousCulture = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = new CultureInfo("it-IT");

            try
            {
                action();
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Fact]
        public void CopyPropertyValues_StringToDecimalUnderItalianCulture_ParsesWithInvariantCulture()
        {
            StringValue source = new() { Value = "1.5" };
            DecimalValue dest = new();

            RunUnderItalianCulture(() => source.CopyPropertyValues(dest));

            dest.Value.Should().Be(1.5m);
        }

        [Fact]
        public void CopyPropertyValues_DecimalToStringUnderItalianCulture_FormatsWithInvariantCulture()
        {
            DecimalValue source = new() { Value = 1.5m };
            StringValue dest = new();

            RunUnderItalianCulture(() => source.CopyPropertyValues(dest));

            dest.Value.Should().Be("1.5");
        }

        [Fact]
        public void CopyPropertyValues_StringToDateUnderItalianCulture_ParsesWithInvariantCulture()
        {
            StringValue source = new() { Value = "03/04/2026" };
            DateValue dest = new();

            RunUnderItalianCulture(() => source.CopyPropertyValues(dest));

            dest.Value.Should().Be(new DateTime(2026, 3, 4));
        }

        [Fact]
        public void CopyPropertyValues_DateToStringUnderItalianCulture_FormatsWithInvariantCulture()
        {
            DateValue source = new() { Value = new DateTime(2026, 3, 4) };
            StringValue dest = new();

            RunUnderItalianCulture(() => source.CopyPropertyValues(dest));

            dest.Value.Should().Be("03/04/2026 00:00:00");
        }

        [Fact]
        public void ToEntityList_StringToDecimalUnderItalianCulture_ParsesWithInvariantCulture()
        {
            DataTable table = new();
            table.Columns.Add("Value", typeof(string));
            table.Rows.Add("1.5");
            DecimalValue[] result = [];

            RunUnderItalianCulture(() => result = table.ToEntityList<DecimalValue>().ToArray());

            result.Single().Value.Should().Be(1.5m);
        }

        [Fact]
        public void ToEntityList_DecimalToStringUnderItalianCulture_FormatsWithInvariantCulture()
        {
            DataTable table = new();
            table.Columns.Add("Value", typeof(decimal));
            table.Rows.Add(1.5m);
            StringValue[] result = [];

            RunUnderItalianCulture(() => result = table.ToEntityList<StringValue>().ToArray());

            result.Single().Value.Should().Be("1.5");
        }

        [Fact]
        public void ToEntityList_StringToDateUnderItalianCulture_ParsesWithInvariantCulture()
        {
            DataTable table = new();
            table.Columns.Add("Value", typeof(string));
            table.Rows.Add("03/04/2026");
            DateValue[] result = [];

            RunUnderItalianCulture(() => result = table.ToEntityList<DateValue>().ToArray());

            result.Single().Value.Should().Be(new DateTime(2026, 3, 4));
        }

        [Fact]
        public void ToEntityList_DateToStringUnderItalianCulture_FormatsWithInvariantCulture()
        {
            DataTable table = new();
            table.Columns.Add("Value", typeof(DateTime));
            table.Rows.Add(new DateTime(2026, 3, 4));
            StringValue[] result = [];

            RunUnderItalianCulture(() => result = table.ToEntityList<StringValue>().ToArray());

            result.Single().Value.Should().Be("03/04/2026 00:00:00");
        }

        [Fact]
        public void CopyPropertyValues_StringToDecimalWithFormatProvider_ParsesWithThatProvider()
        {
            StringValue source = new() { Value = "1,5" };
            DecimalValue dest = new();

            source.CopyPropertyValues(dest, formatProvider: new CultureInfo("it-IT"));

            dest.Value.Should().Be(1.5m);
        }

        [Fact]
        public void CopyPropertyValues_DecimalToStringWithFormatProvider_FormatsWithThatProvider()
        {
            DecimalValue source = new() { Value = 1.5m };
            StringValue dest = new();

            source.CopyPropertyValues(dest, formatProvider: new CultureInfo("it-IT"));

            dest.Value.Should().Be("1,5");
        }

        [Fact]
        public void ToEntityList_TableWithFormatProvider_ConvertsWithThatProvider()
        {
            DataTable table = new();
            table.Columns.Add("Value", typeof(string));
            table.Rows.Add("1,5");

            DecimalValue[] result = table.ToEntityList<DecimalValue>(formatProvider: new CultureInfo("it-IT")).ToArray();

            result.Single().Value.Should().Be(1.5m);
        }

        [Fact]
        public void ToEntityList_RowsWithFormatProvider_ConvertsWithThatProvider()
        {
            DataTable table = new();
            table.Columns.Add("Value", typeof(decimal));
            table.Rows.Add(1.5m);

            StringValue[] result = table.Rows.Cast<DataRow>().ToEntityList<StringValue>(formatProvider: new CultureInfo("it-IT")).ToArray();

            result.Single().Value.Should().Be("1,5");
        }

        [Fact]
        public void GetHierarchicalOrderedPropertyList_HiddenProperty_ReturnsMostDerivedDeclaration()
        {
            PropertyInfo[] properties = typeof(HidingEntity).GetHierarchicalOrderedPropertyList();

            properties.Select(x => (x.Name, x.DeclaringType)).Should().Equal(
                (nameof(HidingEntity.Other), typeof(HidingBaseEntity)),
                (nameof(HidingEntity.X), typeof(HidingEntity)));
        }

        [Fact]
        public void GetHierarchicalOrderedPropertyList_NamesDifferingInCase_ReturnsBoth()
        {
            PropertyInfo[] properties = typeof(CaseEntity).GetHierarchicalOrderedPropertyList();

            properties.Select(x => x.Name).Should().Equal(nameof(CaseEntity.Code), nameof(CaseEntity.CODE));
        }

        [Fact]
        public void GetPropertyValues_HiddenProperty_ReturnsMostDerivedValue()
        {
            HidingEntity e = new() { X = "derived", Other = "other" };

            Dictionary<string, object?> propertyValues = e.GetPropertyValues();

            propertyValues.Should().BeEquivalentTo(new Dictionary<string, object?> { ["X"] = "derived", ["Other"] = "other" });
        }

        [Fact]
        public void GetPropertyValues_NamesDifferingInCase_ReturnsBothValues()
        {
            CaseEntity e = new() { Code = "mixed", CODE = "upper" };

            Dictionary<string, object?> propertyValues = e.GetPropertyValues();

            propertyValues.Should().BeEquivalentTo(new Dictionary<string, object?> { ["Code"] = "mixed", ["CODE"] = "upper" });
        }

        [Fact]
        public void CopyPropertyValues_HiddenProperty_CopiesMostDerivedDeclaration()
        {
            HidingEntity src = new() { X = "derived" };
            ((HidingBaseEntity)src).X = 7;
            HidingEntity dst = new();

            src.CopyPropertyValues(dst);

            dst.X.Should().Be("derived");
            ((HidingBaseEntity)dst).X.Should().Be(0);
        }

        [Fact]
        public void CopyPropertyValues_NamesDifferingInCase_CopiesEachExactName()
        {
            CaseEntity dst = new();

            new CaseEntity { Code = "mixed", CODE = "upper" }.CopyPropertyValues(dst);

            dst.Should().BeEquivalentTo(new CaseEntity { Code = "mixed", CODE = "upper" });
        }

        [Fact]
        public void CopyPropertyValues_NoExactName_CopiesToFirstCaseInsensitiveMatch()
        {
            CaseEntity dst = new();
            string firstMatch = typeof(CaseEntity).GetMemberList()[0].Name;

            new LowerCaseEntity { code = "lower" }.CopyPropertyValues(dst);

            dst.GetPropertyValues()
                .Where(x => x.Value is not null)
                .Should().ContainSingle()
                .Which.Key.Should().Be(firstMatch);
        }

        [Fact]
        public void CopyPropertyValues_SourceNamesDifferingInCase_ExactNameWins()
        {
            SingleCaseEntity dst = new();

            new CaseEntity { Code = "mixed", CODE = "upper" }.CopyPropertyValues(dst);

            dst.Code.Should().Be("mixed");
        }

        [Fact]
        public void ToEntityList_HiddenProperty_SetsMostDerivedDeclaration()
        {
            DataTable table = new();
            table.Columns.Add("X", typeof(string));
            table.Rows.Add("derived");

            HidingEntity entity = table.ToEntityList<HidingEntity>().Single();

            entity.X.Should().Be("derived");
            ((HidingBaseEntity)entity).X.Should().Be(0);
        }

        [Fact]
        public void ToEntityList_NamesDifferingInCase_SetsEachExactName()
        {
            DataTable table = new();
            table.Columns.Add("CODE", typeof(string));
            table.Columns.Add("Code", typeof(string));
            table.Rows.Add("upper", "mixed");

            CaseEntity entity = table.ToEntityList<CaseEntity>().Single();

            entity.Should().BeEquivalentTo(new CaseEntity { Code = "mixed", CODE = "upper" });
        }

        [Fact]
        public void ToEntityList_NoExactName_SetsFirstCaseInsensitiveMatch()
        {
            DataTable table = new();
            table.Columns.Add("code", typeof(string));
            table.Rows.Add("lower");
            string firstMatch = typeof(CaseEntity).GetMemberList()[0].Name;

            CaseEntity entity = table.ToEntityList<CaseEntity>().Single();

            entity.GetPropertyValues()
                .Where(x => x.Value is not null)
                .Should().ContainSingle()
                .Which.Key.Should().Be(firstMatch);
        }

        [Fact]
        public void ToEntityList_ColumnsDifferingInCase_ExactNameWins()
        {
            DataTable table = new();
            table.Columns.Add("Code", typeof(string));
            table.Columns.Add("code", typeof(string));
            table.Rows.Add("mixed", "lower");

            SingleCaseEntity entity = table.ToEntityList<SingleCaseEntity>(throwIfPropertyNotFound: true).Single();

            entity.Code.Should().Be("mixed");
        }

        [Fact]
        public void GetHierarchicalOrderedPropertyList_ResultModifiedByCaller_DoesNotAffectLaterCalls()
        {
            PropertyInfo[] first = typeof(HidingEntity).GetHierarchicalOrderedPropertyList();
            Array.Clear(first);

            typeof(HidingEntity).GetHierarchicalOrderedPropertyList().Should().NotContainNulls().And.HaveCount(2);
        }

        [Fact]
        public void ToEntityList_RowsOfDifferentTables_MatchesColumnsOfEachTable()
        {
            DataTable codeTable = new();
            codeTable.Columns.Add("Code", typeof(string));
            codeTable.Rows.Add("first");
            DataTable otherTable = new();
            otherTable.Columns.Add("Ignored", typeof(string));
            otherTable.Columns.Add("code", typeof(string));
            otherTable.Rows.Add("ignored", "second");

            var rows = codeTable.Rows.Cast<DataRow>().Concat(otherTable.Rows.Cast<DataRow>());

            rows.ToEntityList<SingleCaseEntity>().Select(x => x.Code).Should().Equal("first", "second");
        }

        public class ComputedEntity
        {
            public string? Name { get; set; }
            public string? Surname { get; set; }
            public string FullName => $"{Name} {Surname}";
        }

        public class FieldEntity
        {
            public string? Name;
        }

        private static DataTable CreateComputedTable(string computedColumnName = "FullName")
        {
            DataTable table = new();
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("Surname", typeof(string));
            table.Columns.Add(computedColumnName, typeof(string));
            table.Rows.Add("Ada", "Lovelace", "ignored");
            return table;
        }

        private static T MapSingleRow<T>(DataTable table, bool useList, bool throwIfPropertyNotFound = false, Dictionary<string, string>? propertyNamesMap = null)
            where T : new() =>
            useList
                ? table.ToEntityList<T>(throwIfPropertyNotFound, propertyNamesMap: propertyNamesMap).Single()
                : table.Rows[0].ToEntity<T>(throwIfPropertyNotFound, StringComparer.OrdinalIgnoreCase, null, propertyNamesMap);

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ToEntity_ColumnMatchingGetOnlyProperty_IsIgnored(bool useList)
        {
            ComputedEntity entity = MapSingleRow<ComputedEntity>(CreateComputedTable(), useList);

            entity.Should().BeEquivalentTo(new ComputedEntity { Name = "Ada", Surname = "Lovelace" });
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ToEntity_GetOnlyPropertyWithThrowIfPropertyNotFound_ThrowsArgumentException(bool useList)
        {
            Action act = () => MapSingleRow<ComputedEntity>(CreateComputedTable(), useList, throwIfPropertyNotFound: true);

            act.Should().ThrowExactly<ArgumentException>().WithMessage("*FullName*");
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ToEntity_ColumnMappedToGetOnlyProperty_IsIgnored(bool useList)
        {
            Dictionary<string, string> propertyNamesMap = new() { ["Display"] = nameof(ComputedEntity.FullName) };

            ComputedEntity entity = MapSingleRow<ComputedEntity>(CreateComputedTable("Display"), useList, propertyNamesMap: propertyNamesMap);

            entity.Should().BeEquivalentTo(new ComputedEntity { Name = "Ada", Surname = "Lovelace" });
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ToEntity_ColumnMappedToGetOnlyPropertyWithThrowIfPropertyNotFound_ThrowsArgumentException(bool useList)
        {
            Dictionary<string, string> propertyNamesMap = new() { ["Display"] = nameof(ComputedEntity.FullName) };

            Action act = () => MapSingleRow<ComputedEntity>(CreateComputedTable("Display"), useList, throwIfPropertyNotFound: true, propertyNamesMap);

            act.Should().ThrowExactly<ArgumentException>().WithMessage("*Display*");
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ToEntity_PublicField_IsWritten(bool useList)
        {
            DataTable table = new();
            table.Columns.Add("Name", typeof(string));
            table.Rows.Add("Ada");

            FieldEntity entity = MapSingleRow<FieldEntity>(table, useList, throwIfPropertyNotFound: true);

            entity.Name.Should().Be("Ada");
        }
    }
}
