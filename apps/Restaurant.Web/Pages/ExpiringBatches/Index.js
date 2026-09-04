(function () {
    'use strict';

    var l = abp.localization.getResource('Inventory');
    var ingredientApi = restaurant.inventory.controllers.ingredient;

    var table = document.getElementById('expiringBatchesTable');
    var tableBody = document.getElementById('expiringBatchesTableBody');
    var emptyMessage = document.getElementById('expiringBatchesEmptyMessage');
    var withinDaysInput = document.getElementById('WithinDaysInput');

    function formatQuantity(value) {
        var num = parseFloat(value) || 0;
        return (Math.round(num * 10000) / 10000).toString();
    }

    function daysBadge(days) {
        if (days < 0) {
            return '<span class="badge bg-danger">' + l('Expired') + '</span>';
        }
        if (days <= 3) {
            return '<span class="badge bg-warning text-dark">' + days + '</span>';
        }
        return '<span class="badge bg-secondary">' + days + '</span>';
    }

    function renderRows(items) {
        return items.map(function (item) {
            return '<tr>' +
                '<td>' + item.ingredientName + ' (' + item.ingredientCode + ')</td>' +
                '<td>' + (item.batchNumber || '-') + '</td>' +
                '<td>' + new Date(item.expirationDate).toLocaleDateString() + '</td>' +
                '<td>' + daysBadge(item.daysUntilExpiration) + '</td>' +
                '<td>' + formatQuantity(item.quantity) + ' ' + item.baseUnitCode + '</td>' +
                '</tr>';
        }).join('');
    }

    function loadExpiringBatches() {
        var withinDaysValue = withinDaysInput.value;
        var withinDays = withinDaysValue ? parseInt(withinDaysValue, 10) : null;

        ingredientApi.getExpiringBatches(withinDays).then(function (result) {
            if (!result || result.length === 0) {
                table.classList.add('d-none');
                tableBody.innerHTML = '';
                emptyMessage.classList.remove('d-none');
                return;
            }

            emptyMessage.classList.add('d-none');
            table.classList.remove('d-none');
            tableBody.innerHTML = renderRows(result);
        });
    }

    document.getElementById('refreshExpiringBatchesButton').addEventListener('click', loadExpiringBatches);
    withinDaysInput.addEventListener('change', loadExpiringBatches);

    loadExpiringBatches();
})();
