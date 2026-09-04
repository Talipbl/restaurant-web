(function () {
    'use strict';

    var l = abp.localization.getResource('Order');
    var orderApi = restaurant.order.controllers.order;

    function formatMoney(value) {
        return value.toFixed(2);
    }

    function formatPercent(value) {
        return '(' + value.toFixed(2) + '%)';
    }

    function setResult(id, text) {
        document.getElementById(id).textContent = text;
    }

    document.getElementById('generateReportButton').addEventListener('click', function () {
        var fromDate = document.getElementById('Report_FromDate').value;
        var toDate = document.getElementById('Report_ToDate').value;
        var organizationUnitId = document.getElementById('Report_OrganizationUnitId').value || null;

        if (!fromDate || !toDate) {
            abp.message.warn(l('FromDate') + ' / ' + l('ToDate'));
            return;
        }

        orderApi.getDiscountMarginReport(fromDate, toDate, organizationUnitId).then(function (report) {
            setResult('Result_GrossRevenue', formatMoney(report.grossRevenue));
            setResult('Result_TotalDiscountAmount', formatMoney(report.totalDiscountAmount));
            setResult('Result_NetRevenueAfterDiscount', formatMoney(report.netRevenueAfterDiscount));
            setResult('Result_TotalCost', formatMoney(report.totalCost));
            setResult('Result_NetRevenueExcludingTax', formatMoney(report.netRevenueExcludingTax));
            setResult('Result_MarginBeforeDiscount', formatMoney(report.marginBeforeDiscount));
            setResult('Result_MarginPercentBeforeDiscount', formatPercent(report.marginPercentBeforeDiscount));
            setResult('Result_MarginAfterDiscount', formatMoney(report.marginAfterDiscount));
            setResult('Result_MarginPercentAfterDiscount', formatPercent(report.marginPercentAfterDiscount));
            setResult('Result_OrderCount', report.orderCount);
            setResult('Result_LineCount', report.lineCount);

            document.getElementById('reportResults').classList.remove('d-none');
        });
    });
})();
