using System.Collections.Generic;

namespace Restaurant.SiteController.Devices
{
    /// <summary>
    /// Basılacak fişin CİHAZDAN BAĞIMSIZ tarifi. "Akıllı sunucu, aptal adaptör" ilkesinin
    /// somut karşılığı budur: fişin ne yazacağına sunucu karar verir, adaptör yalnızca bu belgeyi
    /// kendi cihazının diline çevirir.
    ///
    /// Ham ESC/POS byte'ları bu katmana ASLA sızmaz. Sızarsa üç şey birden kaybedilir: fiş
    /// içeriği yazıcı modeline bağlanır (her yeni model şablonların yeniden yazılmasını ister),
    /// Türkçe karakter/code-page sorunu iş katmanına taşınır, ve simülatörle test edilebilirlik
    /// biter — çünkü doğrulanacak şey artık anlamlı bir belge değil, bir byte dizisi olur.
    /// </summary>
    public class PrintDocument
    {
        /// <summary>Fişin türü; yönlendirme (mutfak mı kasa mı) ve şablon seçimi buna bakar.</summary>
        public PrintDocumentKind Kind { get; set; }

        public List<PrintElement> Elements { get; set; } = new();

        /// <summary>Baskı sonunda kâğıdın kesilip kesilmeyeceği. Mutfak fişlerinde her fiş ayrı kesilir.</summary>
        public bool CutAfterPrint { get; set; } = true;

        /// <summary>Kaç kopya basılacağı (ör. mutfak + kasa kopyası).</summary>
        public int Copies { get; set; } = 1;
    }

    public enum PrintDocumentKind
    {
        /// <summary>Mutfak/bar üretim fişi.</summary>
        Production = 1,

        /// <summary>Müşteriye verilen adisyon/bilgi fişi. MALİ FİŞ DEĞİLDİR — mali belge ÖKC'den çıkar.</summary>
        CustomerReceipt = 2,

        /// <summary>Kasa raporu, gün sonu özeti gibi operasyonel çıktılar.</summary>
        Operational = 3,

        /// <summary>Kurulum doğrulaması için test baskısı.</summary>
        TestPage = 4
    }

    /// <summary>Belgeyi oluşturan tek bir öğe. Adaptör her öğeyi kendi cihazının komutuna çevirir.</summary>
    public class PrintElement
    {
        public PrintElementType Type { get; set; }

        /// <summary>Metin öğelerinde içerik; barkod/QR öğelerinde kodlanacak veri.</summary>
        public string? Value { get; set; }

        public PrintAlignment Alignment { get; set; } = PrintAlignment.Left;

        /// <summary>Kalın/büyük punto. Cihazın desteklemediği vurgu sessizce yok sayılır, baskı yine de çıkar.</summary>
        public PrintEmphasis Emphasis { get; set; } = PrintEmphasis.Normal;

        /// <summary>
        /// İki sütunlu satırlarda (ör. "Ürün adı ..... 120,00") sağa yaslanacak kısım.
        /// Doldurma karakteriyle hizalama adaptörün işidir; sunucu yalnızca iki parçayı verir,
        /// çünkü satır genişliği cihaza göre değişir (58 mm / 80 mm).
        /// </summary>
        public string? SecondaryValue { get; set; }

        public static PrintElement Text(string value, PrintAlignment alignment = PrintAlignment.Left,
            PrintEmphasis emphasis = PrintEmphasis.Normal)
            => new() { Type = PrintElementType.Text, Value = value, Alignment = alignment, Emphasis = emphasis };

        public static PrintElement TwoColumn(string left, string right)
            => new() { Type = PrintElementType.TwoColumnText, Value = left, SecondaryValue = right };

        public static PrintElement Separator()
            => new() { Type = PrintElementType.Separator };

        public static PrintElement Feed(int lines = 1)
            => new() { Type = PrintElementType.Feed, Value = lines.ToString() };

        public static PrintElement Barcode(string data)
            => new() { Type = PrintElementType.Barcode, Value = data, Alignment = PrintAlignment.Center };

        public static PrintElement QrCode(string data)
            => new() { Type = PrintElementType.QrCode, Value = data, Alignment = PrintAlignment.Center };
    }

    public enum PrintElementType
    {
        Text = 1,
        TwoColumnText = 2,
        Separator = 3,
        Feed = 4,
        Barcode = 5,
        QrCode = 6
    }

    public enum PrintAlignment
    {
        Left = 1,
        Center = 2,
        Right = 3
    }

    public enum PrintEmphasis
    {
        Normal = 1,
        Bold = 2,
        DoubleHeight = 3
    }
}
