(function ($) {
    'use strict';

    $(function () {
        var l = abp.localization.getResource('Product');

        $('#ProductSettingsForm').on('submit', function (event) {
            event.preventDefault();

            if (!$(this).valid()) {
                return;
            }

            var input = {
                minimumProfitMarginPercentage: parseFloat($('#ProductSettings_MinimumProfitMarginPercentage').val()) || 0,
                defaultCurrency: $('#ProductSettings_DefaultCurrency').val(),
                defaultTaxRatePercentage: parseFloat($('#ProductSettings_DefaultTaxRatePercentage').val()) || 0
            };

            restaurant.products.controllers.productSettings.update(input).then(function () {
                abp.notify.success(l('SuccessfullySaved'));
                $(document).trigger('AbpSettingSaved');
            });
        });
    });

})(jQuery);
