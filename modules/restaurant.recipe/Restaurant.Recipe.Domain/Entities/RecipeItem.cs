using System;
using System.Collections.Generic;
using Volo.Abp;
using Volo.Abp.Domain.Entities;

namespace Restaurant.Recipes
{
    /// <summary>
    /// Reçetedeki tek bir malzeme kalemi
    /// </summary>
    public class RecipeItem
    {
        /// <summary>
        /// Reçete kalemi ID'si (GUID)
        /// </summary>
        public Guid Id { get; private set; }//sos ıd
        /// <summary>
        /// Hangi malzeme TANIMI (Inventory.IngredientDefinition, tenant geneli - bkz. REST-199,
        /// şubeye özel Ingredient/stok kaydı DEĞİL).
        /// </summary>
        public Guid IngredientDefinitionId { get; private set; }

        /// <summary>
        /// Miktar (ingredient'in hangi biriminde?)
        /// </summary>
        public decimal Quantity { get; private set; }

        /// <summary>
        /// Birim kodu (örn: "kg", "g", "lt", "ml")
        /// Bu, Ingredient'in UnitConversion'larından biri olmalı
        /// </summary>
        public string UnitCode { get; private set; }

        /// <summary>
        /// Sıralama (reçetede gösterim için)
        /// </summary>
        public int DisplayOrder { get; private set; }

        /// <summary>
        /// Notlar (örn: "küp doğranmış", "ince kıyılmış")
        /// </summary>
        public string? Notes { get; private set; }

        private RecipeItem() { }

        public RecipeItem(
            Guid id,
            Guid ingredientDefinitionId,
            decimal quantity,
            string unitCode,
            string? notes = null,
            int displayOrder = 0)
        {
            Id = id;
            IngredientDefinitionId = ingredientDefinitionId;
            SetQuantity(quantity);
            SetUnitCode(unitCode);
            SetNotes(notes);
            DisplayOrder = displayOrder;
        }

        public void SetQuantity(decimal quantity)
        {
            if (quantity <= 0)
                throw new ArgumentException("Quantity must be positive");

            Quantity = quantity;
        }

        public void SetUnitCode(string unitCode)
        {
            UnitCode = Check.NotNullOrWhiteSpace(unitCode, nameof(unitCode), 10);
        }

        public void SetNotes(string? notes)
        {
            Notes = notes;
        }

        public void SetDisplayOrder(int order)
        {
            DisplayOrder = order;
        }
    }
}
