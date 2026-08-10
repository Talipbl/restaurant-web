(function ($) {
    'use strict';

    $(function () {
        var l = abp.localization.getResource('Inventory');

        $('#InventorySettingsForm').on('submit', function (event) {
            event.preventDefault();

            if (!$(this).valid()) {
                return;
            }

            var input = {
                allowNegativeStock: $('#InventorySettings_AllowNegativeStock').is(':checked'),
                defaultWasteRate: parseFloat($('#InventorySettings_DefaultWasteRate').val()) || 0,
                rejectSaleWithoutRecipe: $('#InventorySettings_RejectSaleWithoutRecipe').is(':checked'),
                priceDeviationWarningThreshold: parseFloat($('#InventorySettings_PriceDeviationWarningThreshold').val()) || 0,
                consumptionLookbackDays: parseInt($('#InventorySettings_ConsumptionLookbackDays').val(), 10) || 1,
                safetyStockDays: parseInt($('#InventorySettings_SafetyStockDays').val(), 10) || 0,
                defaultLeadTimeDays: parseInt($('#InventorySettings_DefaultLeadTimeDays').val(), 10) || 0,
                expirationWarningDays: parseInt($('#InventorySettings_ExpirationWarningDays').val(), 10) || 0
            };

            restaurant.inventory.controllers.inventorySettings.update(input).then(function () {
                abp.notify.success(l('SuccessfullySaved'));
                $(document).trigger('AbpSettingSaved');
            });
        });
    });

})(jQuery);
