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
}
