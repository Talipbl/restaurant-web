namespace Restaurant.Sync.BranchCommands;

public static class InventoryBranchCommandNames
{
    public const string CreateGoodsReceipt = "Inventory.CreateGoodsReceipt";
    public const string CreateStockCount = "Inventory.CreateStockCount";
    public const string StartStockCount = "Inventory.StartStockCount";
    public const string SetStockCountLine = "Inventory.SetStockCountLine";
    public const string ApproveStockCount = "Inventory.ApproveStockCount";
    public const string CancelStockCount = "Inventory.CancelStockCount";
    public const string CreateProductionOrder = "Inventory.CreateProductionOrder";
    public const string CreateStockTransaction = "Inventory.CreateStockTransaction";
    public const string CreateSupplierReturn = "Inventory.CreateSupplierReturn";
    public const string CreateStockTransfer = "Inventory.CreateStockTransfer";
    public const string SendStockTransfer = "Inventory.SendStockTransfer";
    public const string ReceiveStockTransfer = "Inventory.ReceiveStockTransfer";
    public const string CancelStockTransfer = "Inventory.CancelStockTransfer";
    public const string ClosePurchaseOrder = "Inventory.ClosePurchaseOrder";
    public const string CancelPurchaseOrder = "Inventory.CancelPurchaseOrder";
}

