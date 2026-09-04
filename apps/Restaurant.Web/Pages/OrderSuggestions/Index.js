(function () {
    'use strict';

    var l = abp.localization.getResource('Inventory');
    var orderSuggestionApi = restaurant.inventory.controllers.orderSuggestion;

    var canConvert = abp.auth.isGranted('Procurement.PurchaseOrders.Create');

    var groupsContainer = document.getElementById('suggestionGroups');
    var emptyMessage = document.getElementById('suggestionsEmptyMessage');
    var convertButton = document.getElementById('convertSuggestionsButton');

    if (!canConvert) {
        convertButton.style.display = 'none';
    }

    var selectionReasonBadgeClasses = {
        1: 'bg-success',
        2: 'bg-info',
        3: 'bg-warning',
        4: 'bg-secondary'
    };

    function formatQuantity(value) {
        var num = parseFloat(value) || 0;
        return (Math.round(num * 100) / 100).toString();
    }

    function updateConvertButtonState() {
        var anyChecked = groupsContainer.querySelectorAll('.suggestion-select:checked').length > 0;
        convertButton.disabled = !anyChecked;
    }

    function renderGroup(groupKey, groupTitle, items) {
        var canSelectGroup = groupKey !== '__none__';

        var rowsHtml = items.map(function (item, index) {
            var checkboxAttrs = canSelectGroup ? '' : 'disabled';
            return '<tr>' +
                '<td>' + (canSelectGroup
                    ? '<input type="checkbox" class="form-check-input suggestion-select" data-group="' + groupKey + '" data-index="' + index + '" ' + checkboxAttrs + ' />'
                    : '') +
                '</td>' +
                '<td>' + item.ingredientName + ' (' + item.ingredientCode + ')</td>' +
                '<td>' + formatQuantity(item.currentStock) + ' ' + item.baseUnitCode + '</td>' +
                '<td>' + formatQuantity(item.dailyConsumptionRate) + ' ' + item.baseUnitCode + '</td>' +
                '<td>' + item.leadTimeDays + (item.usedDefaultLeadTime ? ' <i class="fa fa-circle-info text-muted" title="' + l('UsedDefaultLeadTimeHint') + '"></i>' : '') + '</td>' +
                '<td><strong>' + formatQuantity(item.suggestedPurchaseQuantity) + ' ' + item.purchaseUnitCode + '</strong>' +
                    '<div class="text-muted small">(' + formatQuantity(item.baseUnitEquivalentAfterRounding) + ' ' + item.baseUnitCode + ')</div></td>' +
                '<td>' + (item.unitPrice != null ? (item.currency + ' ' + Number(item.unitPrice).toFixed(4)) : '-') + '</td>' +
                '<td><span class="badge ' + (selectionReasonBadgeClasses[item.selectionReason] || 'bg-secondary') + '">' + l('SelectionReason:' + item.selectionReason) + '</span></td>' +
                '</tr>';
        }).join('');

        var selectAllHtml = canSelectGroup
            ? '<input type="checkbox" class="form-check-input select-all-in-group me-2" data-group="' + groupKey + '" />'
            : '<i class="fa fa-triangle-exclamation text-warning me-2" title="' + l('NoSupplierPriceGroup') + '"></i>';

        return '<div class="mb-4" data-group-container="' + groupKey + '">' +
            '<h5>' + selectAllHtml + groupTitle + ' <span class="badge bg-secondary">' + items.length + '</span></h5>' +
            '<div class="table-responsive">' +
            '<table class="table table-sm table-striped">' +
            '<thead><tr>' +
            '<th style="width:30px;"></th>' +
            '<th>' + l('Ingredient') + '</th>' +
            '<th>' + l('CurrentStock') + '</th>' +
            '<th>' + l('DailyConsumptionRate') + '</th>' +
            '<th>' + l('LeadTimeDays') + '</th>' +
            '<th>' + l('SuggestedQuantity') + '</th>' +
            '<th>' + l('UnitPrice') + '</th>' +
            '<th>' + l('SelectionReason') + '</th>' +
            '</tr></thead>' +
            '<tbody>' + rowsHtml + '</tbody>' +
            '</table>' +
            '</div>' +
            '</div>';
    }

    var groupedItems = {};

    function groupBySupplier(items) {
        var groups = {};
        var order = [];

        items.forEach(function (item) {
            var key = item.supplierId || '__none__';
            if (!groups[key]) {
                groups[key] = { title: item.supplierTitle || l('NoSupplierPriceGroup'), items: [] };
                order.push(key);
            }
            groups[key].items.push(item);
        });

        return order.map(function (key) { return { key: key, title: groups[key].title, items: groups[key].items }; });
    }

    function loadSuggestions() {
        convertButton.disabled = true;

        orderSuggestionApi.getList().then(function (result) {
            if (!result || result.length === 0) {
                groupsContainer.innerHTML = '';
                emptyMessage.classList.remove('d-none');
                return;
            }

            emptyMessage.classList.add('d-none');

            var groups = groupBySupplier(result);
            groupedItems = {};
            groups.forEach(function (group) { groupedItems[group.key] = group.items; });

            groupsContainer.innerHTML = groups.map(function (group) {
                return renderGroup(group.key, group.title, group.items);
            }).join('');
        });
    }

    document.getElementById('refreshSuggestionsButton').addEventListener('click', loadSuggestions);

    groupsContainer.addEventListener('change', function (e) {
        if (e.target.classList.contains('select-all-in-group')) {
            var group = e.target.getAttribute('data-group');
            var checked = e.target.checked;
            groupsContainer.querySelectorAll('.suggestion-select[data-group="' + group + '"]').forEach(function (cb) {
                cb.checked = checked;
            });
        }

        if (e.target.classList.contains('suggestion-select') || e.target.classList.contains('select-all-in-group')) {
            updateConvertButtonState();
        }
    });

    convertButton.addEventListener('click', function () {
        var lines = [];

        groupsContainer.querySelectorAll('.suggestion-select:checked').forEach(function (cb) {
            var group = cb.getAttribute('data-group');
            var index = parseInt(cb.getAttribute('data-index'), 10);
            var item = groupedItems[group][index];

            lines.push({
                ingredientDefinitionId: item.ingredientDefinitionId,
                supplierId: item.supplierId,
                quantity: item.suggestedPurchaseQuantity,
                purchaseUnitCode: item.purchaseUnitCode,
                unitPrice: item.unitPrice,
                taxRate: item.taxRate,
                currency: item.currency
            });
        });

        if (lines.length === 0) {
            return;
        }

        abp.message.confirm(l('AreYouSureToConvertToPurchaseOrders')).then(function (confirmed) {
            if (!confirmed) {
                return;
            }

            orderSuggestionApi.convertToPurchaseOrders({ lines: lines }).then(function (orders) {
                var orderNumbers = orders.map(function (order) { return order.orderNumber; }).join(', ');
                abp.notify.success(l('PurchaseOrdersCreated') + ' ' + orderNumbers);

                if (orders.length === 1) {
                    window.location.href = abp.appPath + 'PurchaseOrders/Detail?id=' + orders[0].id;
                    return;
                }

                loadSuggestions();
            });
        });
    });

    loadSuggestions();
})();
