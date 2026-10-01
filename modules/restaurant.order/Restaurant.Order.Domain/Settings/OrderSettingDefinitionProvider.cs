using Restaurant.Order.Localization;
using Volo.Abp.Localization;
using Volo.Abp.Settings;

namespace Restaurant.Order
{
    public class OrderSettingDefinitionProvider : SettingDefinitionProvider
    {
        public override void Define(ISettingDefinitionContext context)
        {
            // bkz. REST-221 - varsayılan 120 dakika (2 saat); şubeye göre ayarlanabilir olması için
            // sabit bir OrderConsts değeri DEĞİL, Setting olarak tanımlandı (bkz. SharedSettings.
            // TipsCountTowardCash İLE AYNI gerekçe - işletmeye göre değişen davranış).
            context.Add(
                new SettingDefinition(
                    OrderSettings.LongOpenOrderThresholdMinutes,
                    defaultValue: "120",
                    displayName: L("Setting:LongOpenOrderThresholdMinutes"),
                    isVisibleToClients: true
                )
            );

            // bkz. REST-226 - varsayılan 150 dakika (2.5 saat); tam bir öğün normal koşullarda uzun sürebilir.
            context.Add(
                new SettingDefinition(
                    OrderSettings.LongDineInSessionThresholdMinutes,
                    defaultValue: "150",
                    displayName: L("Setting:LongDineInSessionThresholdMinutes"),
                    isVisibleToClients: true
                )
            );

            // bkz. REST-294 - sipariş numarası şablonu. Varsayılan, numaranın nerede üretildiğini
            // okunur kılar: OR-SUBE1-KASA1-20260905-000001. Terminal segmenti bulutta "C" olur.
            context.Add(
                new SettingDefinition(
                    OrderSettings.OrderNumberFormat,
                    defaultValue: OrderConsts.DefaultOrderNumberFormat,
                    displayName: L("Setting:OrderNumberFormat"),
                    isVisibleToClients: false
                )
            );
        }

        private static LocalizableString L(string name)
        {
            return LocalizableString.Create<OrderResource>(name);
        }
    }
}
