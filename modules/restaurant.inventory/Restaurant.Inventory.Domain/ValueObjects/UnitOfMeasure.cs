using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using Volo.Abp.Domain.Values;

namespace Restaurant.Inventory.Entities
{
    [ComplexType]
    public class UnitOfMeasure : ValueObject
    {
        public string Code { get; private set; }
        public string Name { get; private set; }
        public UnitType Type { get; private set; }

        private UnitOfMeasure() { }

        public UnitOfMeasure(string code, string name, UnitType type)
        {
            Code = code;
            Name = name;
            Type = type;
        }

        protected override IEnumerable<object> GetAtomicValues()
        {
            yield return Code;
            yield return Type;
        }

        // Predefined units
        public static readonly UnitOfMeasure Kilogram = new("kg", "Kilogram", UnitType.Weight);
        public static readonly UnitOfMeasure Gram = new("g", "Gram", UnitType.Weight);
        public static readonly UnitOfMeasure Liter = new("lt", "Litre", UnitType.Volume);
        public static readonly UnitOfMeasure Milliliter = new("ml", "Mililitre", UnitType.Volume);
        public static readonly UnitOfMeasure Piece = new("pcs", "Adet", UnitType.Count);
        public static readonly UnitOfMeasure Package = new("package", "Paket", UnitType.Count);
        public static readonly UnitOfMeasure Bottle = new("btl", "Şişe", UnitType.Count);
        public static readonly UnitOfMeasure Can = new("can", "Kutu", UnitType.Count);
        public static readonly UnitOfMeasure Portion = new("portion", "Porsiyon", UnitType.Count);
    }

}
