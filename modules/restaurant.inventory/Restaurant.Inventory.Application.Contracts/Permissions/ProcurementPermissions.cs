using Volo.Abp.Reflection;

namespace Restaurant.Inventory.Permissions;

/// <summary>
/// Satın Alma ve Tedarik izin grubu.
/// Ayrı rollerle yönetilebilir.
/// </summary>
public class ProcurementPermissions
{
    public const string GroupName = "Procurement";

    public static class PurchaseOrders
    {
        public const string Default = GroupName + ".PurchaseOrders";
        public const string View = Default + ".View";
        public const string Create = Default + ".Create";
        public const string Update = Default + ".Update";
        public const string Delete = Default + ".Delete";
        public const string SubmitForApproval = Default + ".SubmitForApproval";

        /// <summary>
        /// Onaylama, oluşturma ve düzenleme izninden ayrıdır.
        /// Tek kademeli izin kontrolü kullanılır.
        /// </summary>
        public const string Approve = Default + ".Approve";

        public const string RevertToDraft = Default + ".RevertToDraft";
        public const string MarkAsSent = Default + ".MarkAsSent";
        public const string Close = Default + ".Close";
        public const string Cancel = Default + ".Cancel";
    }

    /// <summary>Mal kabul izin grubu.
    /// Belgeler immutable olduğundan Update/Delete yoktur.</summary>
    public static class GoodsReceipts
    {
        public const string Default = GroupName + ".GoodsReceipts";
        public const string View = Default + ".View";
        public const string Create = Default + ".Create";
    }

    /// <summary>Tedarikçiye iade izin grubu.
    /// Belgeler immutable olduğundan Update/Delete yoktur.</summary>
    public static class SupplierReturns
    {
        public const string Default = GroupName + ".SupplierReturns";
        public const string View = Default + ".View";
        public const string Create = Default + ".Create";
    }

    /// <summary>
    /// Otomatik sipariş önerisi izin grubu.
    /// Siparişe dönüştürme için sipariş izinleri de gerekir.
    /// </summary>
    public static class OrderSuggestions
    {
        public const string Default = GroupName + ".OrderSuggestions";
        public const string View = Default + ".View";
    }

    public static string[] GetAll()
    {
        return ReflectionHelper.GetPublicConstantsRecursively(typeof(ProcurementPermissions));
    }
}
