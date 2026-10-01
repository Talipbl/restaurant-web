using Volo.Abp.Reflection;

namespace Restaurant.Inventory.Permissions;

public class InventoryPermissions
{
    public const string GroupName = "Inventory";

    public static class Ingredients
    {
        public const string Default = GroupName + ".Ingredients";
        public const string View = Default + ".View";
        public const string Create = Default + ".Create";
        public const string Update = Default + ".Update";
        public const string Delete = Default + ".Delete";
        public const string Activate = Default + ".Activate";
        public const string Deactivate = Default + ".Deactivate";
        public const string Lookup = Default + ".Lookup";
    }

    public static class Suppliers
    {
        public const string Default = GroupName + ".Suppliers";
        public const string Create = Default + ".Create";
        public const string Update = Default + ".Update";
        public const string Delete = Default + ".Delete";
        public const string Activate = Default + ".Activate";
        public const string Deactivate = Default + ".Deactivate";
    }

    public static class SupplierIngredients
    {
        public const string Default = GroupName + ".SupplierIngredients";
        public const string View = Default + ".View";
        public const string Create = Default + ".Create";
        public const string Update = Default + ".Update";
        public const string Delete = Default + ".Delete";
    }

    public static class StockTransactions
    {
        public const string Default = GroupName + ".StockTransactions";
        public const string Create = Default + ".Create";
    }

    /// <summary>Envanter sayımı izin grubu.
    /// Onaylama, oluşturma ve düzenlemeden ayrıdır.</summary>
    public static class StockCounts
    {
        public const string Default = GroupName + ".StockCounts";
        public const string View = Default + ".View";
        public const string Create = Default + ".Create";
        public const string Start = Default + ".Start";
        public const string Update = Default + ".Update";
        public const string Approve = Default + ".Approve";
        public const string Cancel = Default + ".Cancel";

        /// <summary>Donmuş şubede sistem stok miktarını görme izni.
        /// Sayımı yapan personelden ayrıdır.</summary>
        public const string ViewSystemStock = Default + ".ViewSystemStock";
    }

    /// <summary>Şubeler arası stok transferi izin grubu.
    /// Send ve Receive ayrı yetkilerdir.</summary>
    public static class StockTransfers
    {
        public const string Default = GroupName + ".StockTransfers";
        public const string View = Default + ".View";
        public const string Create = Default + ".Create";
        public const string Send = Default + ".Send";
        public const string Receive = Default + ".Receive";
        public const string Cancel = Default + ".Cancel";
    }

    /// <summary>Üretim/Prep izin grubu.
    /// Tek adımda oluşturulur ve stok/maliyeti hemen günceller.</summary>
    public static class ProductionOrders
    {
        public const string Default = GroupName + ".ProductionOrders";
        public const string View = Default + ".View";
        public const string Create = Default + ".Create";
    }

    public static class Settings
    {
        public const string Default = GroupName + ".Settings";
        public const string Manage = Default + ".Manage";
    }

    /// <summary>SKT yaklaşan veya geçen parti uyarı listesi.
    /// Salt görünürlük yetkisidir.</summary>
    public static class StockBatches
    {
        public const string Default = GroupName + ".StockBatches";
        public const string View = Default + ".View";
    }

    /// <summary>Maliyet geçmişi ve trend raporu.
    /// Salt görünürlük yetkisidir.</summary>
    public static class CostReports
    {
        public const string Default = GroupName + ".CostReports";
        public const string View = Default + ".View";
    }

    /// <summary>Ürün alerjen ve besin bilgisi.
    /// Görüntüleme ve manuel düzenleme ayrıdır.</summary>
    public static class Allergens
    {
        public const string Default = GroupName + ".Allergens";
        public const string View = Default + ".View";
        public const string ManageManualOverride = Default + ".ManageManualOverride";
    }

    public static string[] GetAll()
    {
        return ReflectionHelper.GetPublicConstantsRecursively(typeof(InventoryPermissions));
    }
}
