using System;
using System.Text.Json.Serialization;
using FastMember;

namespace Hector.Reflection.Tests
{
    public abstract class BaseEntity
    {
        public string? Name { get; set; }
    }

    public class ConcreteEntity : BaseEntity
    {
        public int Dosage { get; set; }
        public string? Drug { get; set; }
        public string? Diagnosis { get; set; }
        public DateTime? Date { get; set; }
    }

    [Inherit]
    public class Entity
    {
        [Ordinal(2)]
        public int Dosage { get; set; }
        [Ordinal(1)]
        public string? Drug { get; set; }
        [Ordinal(3)]
        public string? Diagnosis { get; set; }
        public DateTime? Date { get; set; }
    }

    public class Entity2
    {
        public int Dosage { get; set; }
        public string? Drug { get; set; }
        public string? Diagnosis { get; set; }
        public DateTime? Date { get; set; }
    }

    public class Entity3
    {
        public int Dosage { get; set; }
        public string? Drug { get; set; }
        public string? Diagnosis { get; set; }
        public DateTime? Date { get; set; }
    }

    public class Entity4
    {
        public int Dosage { get; set; }
        public string? Drug { get; set; }
        public string? Diagnosis { get; set; }
        public DateTime? Date { get; set; }

        public Entity4(int dosage, string? drug, string? diagnosis, DateTime? date)
        {
            Dosage = dosage;
            Drug = drug;
            Diagnosis = diagnosis;
            Date = date;
        }
    }

    public class Entity5 : Entity
    {
        [JsonIgnore]
        public bool Prop { get; set; }
    }

    [AttributeUsage(AttributeTargets.Class, Inherited = true)]
    public class InheritAttribute : Attribute
    {
    }

    public interface ISampleEntity
    {
    }

    public class GrandparentEntity
    {
        public string? GrandparentProp { get; set; }
    }

    public class ParentEntity : GrandparentEntity
    {
        public string? ParentProp { get; set; }
    }

    public class ChildEntity : ParentEntity
    {
        public string? ChildProp { get; set; }
        public DateTime? Date { get; set; }
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = true)]
    public class TagAttribute : Attribute
    {
        public TagAttribute(string value)
        {
            Value = value;
        }

        public string Value { get; }
    }

    [Tag("first")]
    [Tag("second")]
    public class MultiTaggedEntity
    {
    }

    public class TaggedMembersEntity
    {
        public int PlainField;

        [Tag("field")]
        public int TaggedField;

        [Tag("prop")]
        public string? TaggedProp { get; set; }

        public string? PlainProp { get; set; }
    }

    [AttributeUsage(AttributeTargets.Property, Inherited = false)]
    public class NotInheritedAttribute : Attribute
    {
    }

    public class VirtualPropertyEntity
    {
        [Tag("base")]
        [NotInherited]
        public virtual string? Name { get; set; }
    }

    public class OverridingPropertyEntity : VirtualPropertyEntity
    {
        public override string? Name { get; set; }
    }

    public class HidingBaseEntity
    {
        public int X { get; set; }
        public string? Other { get; set; }
    }

    public class HidingEntity : HidingBaseEntity
    {
        public new string? X { get; set; }
    }

    public class CaseEntity
    {
        public string? Code { get; set; }
        public string? CODE { get; set; }
    }

    public class SingleCaseEntity
    {
        public string? Code { get; set; }
    }

    public class LowerCaseEntity
    {
        public string? code { get; set; }
    }
}
