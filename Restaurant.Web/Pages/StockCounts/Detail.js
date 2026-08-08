(function () {
    'use strict';

    var l = abp.localization.getResource('Inventory');

    var stockCountApi = restaurant.inventory.controllers.stockCount;

    var canUpdate = abp.auth.isGranted('Inventory.StockCounts.Update');
    var canApprove = abp.auth.isGranted('Inventory.StockCounts.Approve');
    var canCancel = abp.auth.isGranted('Inventory.StockCounts.Cancel');

    var stockCountId = document.getElementById('StockCountId').value;

    // StockCountStatus: Draft=1, Counting=2, Approved=3, Cancelled=4
    var statusLabels = {
        1: l('StockCountStatus:1'),
        2: l('StockCountStatus:2'),
        3: l('StockCountStatus:3'),
        4: l('StockCountStatus:4')
    };

    var statusBadgeClasses = {
        1: 'bg-secondary',
        2: 'bg-warning',
        3: 'bg-success',
        4: 'bg-danger'
    };

    var currentStockCount = null;

    function formatDateTime(value) {
        return value ? value.substring(0, 16).replace('T', ' ') : '-';
    }

    function formatQuantity(value) {
        return value == null ? '-' : Number(value).toFixed(4);
    }

    function isCounting(stockCount) {
        return stockCount.status === 2;
    }

    function renderHeader(stockCount) {
        document.getElementById('StockCountHeaderNumber').textContent = stockCount.countNumber;
        document.getElementById('StockCountStatusBadge').innerHTML =
            '<span class="badge ' + (statusBadgeClasses[stockCount.status] || 'bg-secondary') + '">' +
            (statusLabels[stockCount.status] || stockCount.status) + '</span>';
        document.getElementById('StockCountIsFullCount').textContent = stockCount.isFullCount ? l('FullCount') : l('PartialCount');
        document.getElementById('StockCountSnapshotTime').textContent = formatDateTime(stockCount.snapshotTime);
        document.getElementById('StockCountTotalDifferenceAmount').textContent = Number(stockCount.totalDifferenceAmount || 0).toFixed(2);
        document.getElementById('StockCountNotes').textContent = stockCount.notes || '-';

        document.getElementById('StockCountActivityWarning').classList.toggle('d-none', !stockCount.hasAnyActivitySinceSnapshot);

        var counting = isCounting(stockCount);
        document.getElementById('approveStockCountButton').classList.toggle('d-none', !(canApprove && counting));
        document.getElementById('cancelStockCountButton').classList.toggle('d-none', !(canCancel && (stockCount.status === 1 || counting)));
    }

    function renderLines(stockCount) {
        var editable = canUpdate && isCounting(stockCount);

        var html = stockCount.lines.map(function (line) {
            var diffClass = line.differenceQuantity == null ? '' : (line.differenceQuantity < 0 ? 'text-danger' : (line.differenceQuantity > 0 ? 'text-success' : ''));

            return '<tr data-ingredient-id="' + line.ingredientId + '">' +
                '<td>' + line.ingredientName + ' (' + line.ingredientCode + ')' +
                (line.hasActivitySinceSnapshot ? ' <i class="fa fa-triangle-exclamation text-warning" title="' + l('ActivitySinceSnapshotWarning') + '"></i>' : '') +
                '</td>' +
                '<td>' + formatQuantity(line.theoreticalQuantity) + ' ' + line.baseUnitCode + '</td>' +
                '<td>' +
                '<input type="number" step="0.0001" min="0" class="form-control form-control-sm actual-quantity-input" ' +
                'value="' + (line.actualQuantity == null ? '' : line.actualQuantity) + '" ' +
                'placeholder="' + l('NotCounted') + '" ' + (editable ? '' : 'disabled') + ' />' +
                '</td>' +
                '<td class="' + diffClass + '">' + (line.differenceQuantity == null ? l('NotCounted') : formatQuantity(line.differenceQuantity) + ' ' + line.baseUnitCode) + '</td>' +
                '<td class="' + diffClass + '">' + (line.differenceAmount == null ? '-' : Number(line.differenceAmount).toFixed(2)) + '</td>' +
                '<td>' +
                (editable && line.isCounted ? '<button type="button" class="btn btn-outline-secondary btn-sm action-clear-line" title="' + l('NotCounted') + '"><i class="fa fa-eraser"></i></button>' : '') +
                '</td>' +
                '</tr>';
        }).join('');

        document.getElementById('linesTableBody').innerHTML = html;
    }

    function render(stockCount) {
        currentStockCount = stockCount;
        renderHeader(stockCount);
        renderLines(stockCount);
    }

    function loadStockCount() {
        return stockCountApi.get(stockCountId).then(render);
    }

    var linesTableBody = $('#linesTableBody');

    linesTableBody.on('change', '.actual-quantity-input', function () {
        var ingredientId = $(this).closest('tr').data('ingredient-id');
        var rawValue = $(this).val();

        var dto = {
            quantity: rawValue === '' ? null : parseFloat(rawValue),
            unitCode: null // taban birim (bkz. StockCountLineDto.baseUnitCode) kullanılır
        };

        stockCountApi.setLineActualQuantity(stockCountId, ingredientId, dto).then(render);
    });

    linesTableBody.on('click', '.action-clear-line', function () {
        var ingredientId = $(this).closest('tr').data('ingredient-id');

        stockCountApi.setLineActualQuantity(stockCountId, ingredientId, { quantity: null }).then(render);
    });

    document.getElementById('approveStockCountButton').addEventListener('click', function () {
        abp.message.confirm(l('AreYouSureToApproveStockCount')).then(function (confirmed) {
            if (confirmed) {
                stockCountApi.approve(stockCountId).then(render);
            }
        });
    });

    document.getElementById('cancelStockCountButton').addEventListener('click', function () {
        abp.message.confirm(l('AreYouSureToCancelStockCount')).then(function (confirmed) {
            if (confirmed) {
                stockCountApi.cancel(stockCountId).then(render);
            }
        });
    });

    loadStockCount();
})();
