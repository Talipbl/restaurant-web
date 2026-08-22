using Volo.Abp.Reflection;

namespace Restaurant.Inventory.Permissions;

/// <summary>
/// Satın Alma & Tedarik (Procurement) izin grubu - Inventory'den ayrı, çünkü satın alma
/// onaylama gibi eylemler ayrı bir rol/yetki kümesine hitap edebilir (bkz. REST-143/155).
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
        /// Onaylama, oluşturma/düzenleme izninden AYRI tutulur (bkz. REST-153). Tutar bazında
        /// onay limiti / çok kademeli onay Faz 2 kapsamı DIŞINDA - tek kademeli izin kontrolü.
        /// </summary>
        public const string Approve = Default + ".Approve";

        public const string RevertToDraft = Default + ".RevertToDraft";
        public const string MarkAsSent = Default + ".MarkAsSent";
        public const string Close = Default + ".Close";
        public const string Cancel = Default + ".Cancel";
    }

    /// <summary>Mal kabul (bkz. REST-144/157/158). Belgeler immutable olduğundan Update/Delete yok.</summary>
    public static class GoodsReceipts
    {
        public const string Default = GroupName + ".GoodsReceipts";
        public const string View = Default + ".View";
        public const string Create = Default + ".Create";
    }

    /// <summary>Tedarikçiye iade (bkz. REST-196). GoodsReceipts ile AYNI desen - belgeler immutable olduğundan Update/Delete yok.</summary>
    public static class SupplierReturns
    {
        public const string Default = GroupName + ".SupplierReturns";
        public const string View = Default + ".View";
        public const string Create = Default + ".Create";
    }

    /// <summary>
    /// Otomatik sipariş önerisi (bkz. REST-145). Siparişe dönüştürme, PurchaseOrders.Create
    /// (ve satır eklendiği için Update) iznini de gerektirir - ayrı bir Create izni tanımlanmaz.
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
