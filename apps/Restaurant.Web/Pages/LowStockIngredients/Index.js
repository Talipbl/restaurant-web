(function () {
    'use strict';

    var l = abp.localization.getResource('Inventory');
    var ingredientApi = restaurant.inventory.controllers.ingredient;

    var groupsContainer = document.getElementById('lowStockGroups');
    var emptyMessage = document.getElementById('lowStockEmptyMessage');

    function formatQuantity(value) {
        var num = parseFloat(value) || 0;
        return (Math.round(num * 100) / 100).toString();
    }

    function renderGroup(supplierName, items) {
        var rowsHtml = items.map(function (item) {
            return '<tr>' +
                '<td>' + item.name + '</td>' +
                '<td>' + item.code + '</td>' +
                '<td>' + formatQuantity(item.currentStock) + ' ' + item.baseUnitCode + '</td>' +
                '<td>' + formatQuantity(item.reorderPoint) + ' ' + item.baseUnitCode + '</td>' +
                '<td>' + (item.targetStockLevel != null ? formatQuantity(item.targetStockLevel) + ' ' + item.baseUnitCode : '-') + '</td>' +
                '<td><strong>' + formatQuantity(item.suggestedOrderQuantity) + ' ' + item.baseUnitCode + '</strong></td>' +
                '<td>' + (item.leadTimeDays != null ? item.leadTimeDays : '-') + '</td>' +
                '</tr>';
        }).join('');

        return '<div class="mb-4">' +
            '<h5><i class="fa fa-truck"></i> ' + supplierName + ' <span class="badge bg-secondary">' + items.length + '</span></h5>' +
            '<div class="table-responsive">' +
            '<table class="table table-sm table-striped">' +
            '<thead><tr>' +
            '<th>' + l('Name') + '</th>' +
            '<th>' + l('Code') + '</th>' +
            '<th>' + l('CurrentStock') + '</th>' +
            '<th>' + l('ReorderPoint') + '</th>' +
            '<th>' + l('TargetStockLevel') + '</th>' +
            '<th>' + l('SuggestedOrderQuantity') + '</th>' +
            '<th>' + l('LeadTimeDays') + '</th>' +
            '</tr></thead>' +
            '<tbody>' + rowsHtml + '</tbody>' +
            '</table>' +
            '</div>' +
            '</div>';
    }

    // Sunucu flat liste döner (bkz. LowStockIngredientDto); tedarikçiye göre gruplama burada,
    // istemci tarafında yapılır.
    function groupBySupplier(items) {
        var groups = {};
        var order = [];

        items.forEach(function (item) {
            var key = item.preferredSupplierId || '__none__';
            if (!groups[key]) {
                groups[key] = { name: item.preferredSupplierName || l('NoSupplier'), items: [] };
                order.push(key);
            }
            groups[key].items.push(item);
        });

        return order.map(function (key) { return groups[key]; });
    }

    function loadLowStockList() {
        ingredientApi.getLowStockList().then(function (result) {
            if (!result || result.length === 0) {
                groupsContainer.innerHTML = '';
                emptyMessage.classList.remove('d-none');
                return;
            }

            emptyMessage.classList.add('d-none');

            var groups = groupBySupplier(result);
            groupsContainer.innerHTML = groups.map(function (group) {
                return renderGroup(group.name, group.items);
            }).join('');
        });
    }

    document.getElementById('refreshLowStockButton').addEventListener('click', loadLowStockList);

    loadLowStockList();
})();
