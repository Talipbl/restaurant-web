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
                rejectSaleWithoutRecipe: $('#InventorySettings_RejectSaleWithoutRecipe').is(':checked')
            };

            restaurant.inventory.controllers.inventorySettings.update(input).then(function () {
                abp.notify.success(l('SuccessfullySaved'));
                $(document).trigger('AbpSettingSaved');
            });
        });
    });

})(jQuery);
