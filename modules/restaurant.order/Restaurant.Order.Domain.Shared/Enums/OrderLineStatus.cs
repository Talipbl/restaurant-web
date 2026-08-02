namespace Restaurant.Order
{
    /// <summary>
    /// Sipariş satırının asıl yaşam döngüsü (bkz. REST-98). Order.Status bundan türetilir.
    /// Geçerli geçişler (bkz. OrderManager/Order geçiş matrisi, REST-112):
    /// Yeni -> Mutfakta | İptal
    /// Mutfakta -> Hazır | İkram | Zayi
    /// Hazır -> Teslim | İkram | Zayi
    /// Teslim -> İkram | Zayi
    /// İptal / İkram / Zayi -> terminal, geçiş yok
    /// </summary>
    public enum OrderLineStatus
    {
        New = 1,        // Yeni - adisyona eklendi, mutfağa gitmedi
        InKitchen = 2,  // Mutfakta - mutfağa geçildi (fired), stok düşer
        Ready = 3,      // Hazır - pişti, servise hazır
        Delivered = 4,  // Teslim - müşteriye verildi
        Voided = 5,     // İptal - mutfağa gitmeden iptal
        Comp = 6,       // İkram - yapıldı, ücretsiz verildi
        Waste = 7       // Zayi - yapıldı, kullanılamadı
    }
}
